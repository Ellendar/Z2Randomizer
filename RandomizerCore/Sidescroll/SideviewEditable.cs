using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;

namespace Z2Randomizer.RandomizerCore.Sidescroll;

//TODO:Restructure this as a Sideview class that understands how the format actually works
//has properties that describe things about it, and can answer questions about the net result of the format
//then replace all instances of the Sideview byte[] with references to that class.
//This will allow us to ask questions of it like "does this room contain a key door"
//or "can you get from the left to right side of this room without fairy"
//these will be very useful for the future (as well as just being easier to read)

/// <summary>
/// Edits the sideview as stored, keeping any background map reference intact.
/// </summary>
public class SideviewEditable : SideviewEditableBase<SideviewMapCommand>
{
    public SideviewEditable(byte[] bytes) : base(bytes)
    {
        ReadCommands(bytes);
    }
}

/// <summary>
/// Reads and edits the sideview header and map commands shared by all object sets.
/// <see cref="Finalize"/> must be called after editing to retrieve the updated bytes for the room.
/// </summary>
public abstract class SideviewEditableBase<TCommand> where TCommand : SideviewMapCommand, new()
{
    internal const int HeaderSize = 4;

    private protected byte[] Header;
    public List<TCommand> Commands { get; set; } = [];

    protected SideviewEditableBase(byte[] bytes)
    {
        if (bytes.Length < HeaderSize) { throw new ArgumentException("Sideview data has no header."); }
        Header = bytes[..HeaderSize];
        if (bytes.Length != Length) { throw new ArgumentException("Sideview data has bad length in header."); }
    }

    /// <summary>Reads the commands after any background map expansion.</summary>
    protected void ReadCommands(byte[] bytes)
    {
        int i = HeaderSize;
        int xCursor = 0;
        while (i < bytes.Length)
        {
            if (i + 2 > bytes.Length) { throw new ArgumentException("Sideview data contains incomplete map command."); }
            int y = bytes[i] >> 4;
            int length = SideviewMapCommand.IsCollectable(y, bytes[i + 1]) ? 3 : 2;
            if (i + length > bytes.Length) { throw new ArgumentException("Sideview data contains incomplete map command."); }

            var command = new TCommand { Bytes = bytes[i..(i + length)] };
            // An "x skip" command resets the cursor to the start of a page.
            xCursor = command.IsXSkip() ? 16 * command.RelX : xCursor + command.RelX;
            command.AbsX = xCursor;
            Commands.Add(command);
            i += length;
        }
    }

    public byte Length { get => Header[0]; }

    public byte ObjectSet
    {
        get => (byte)((Header[1] & 0b10000000) >> 7);
        set { Header[1] = (byte)((Header[1] & 0b01111111) | (((value) << 7) & 0b10000000)); }
    }

    public byte PageCount
    {
        get => (byte)(((Header[1] & 0b01100000) >> 5) + 1);
        set { Header[1] = (byte)((Header[1] & 0b10011111) | (((value - 1) << 5) & 0b01100000)); }
    }

    public byte FloorHeader
    {
        get { return (byte)(Header[2] & 0b10001111); }
        set { Header[2] = (byte)((Header[2] & 0b01110000) | (value & 0b10001111)); }
    }

    public byte TilesHeader
    {
        get { return (byte)((Header[2] & 0b01110000) >> 4); }
        set { Header[2] = (byte)((Header[2] & 0b10001111) | ((value & 0b0111) << 4)); }
    }

    public byte SpritePalette
    {
        get { return (byte)((Header[3] & 0b11000000) >> 6); }
        set { Header[3] = (byte)((Header[3] & 0b00111111) | ((value & 0b11) << 6)); }
    }

    public byte BackgroundPalette
    {
        get { return (byte)((Header[3] & 0b00111000) >> 3); }
        set { Header[3] = (byte)((Header[3] & 0b11000111) | ((value & 0b111) << 3)); }
    }

    public byte BackgroundMap
    {
        get { return (byte)(Header[3] & 0b00000111); }
        set { Header[3] = (byte)((Header[3] & 0b11111000) + (value & 0b00000111)); }
    }

    public TCommand? Find(Predicate<TCommand> match)
    {
        return Commands.Find(match);
    }

    public List<TCommand> FindAll(Predicate<TCommand> match)
    {
        return Commands.FindAll(match);
    }

    public void Add(TCommand command)
    {
        Commands.Add(command);
    }

    public void Add(TCommand[] commands)
    {
        Commands.AddRange(commands);
    }

    public void Remove(TCommand item)
    {
        Commands.Remove(item);
    }

    public void RemoveAll(Predicate<TCommand> match)
    {
        Commands.RemoveAll(match);
    }

    public bool HasItem()
    {
        return Find(o => o.IsItem() && !o.Extra.IsMinorItem()) != null;
    }

    /// <summary>
    /// Rebuild the side view bytes with our updated list of map commands.
    /// 
    /// We iterate through every map command and make sure all of the
    /// relative x positions are updated to match their absolute x position.
    /// </summary>
    /// <returns>The final room side view bytes</returns>
    public byte[] Finalize()
    {
        // remove "x skip" commands before sorting
        // they are easily re-created if needed
        Commands.RemoveAll(command => command.IsXSkip());

        // map commands must be sorted left-to-right
        Commands.Sort((a, b) =>
            {
                if (a.AbsX != b.AbsX)
                {
                    return a.AbsX.CompareTo(b.AbsX);
                }
                else
                {
                    int aYOffset = (a.Y + 3) % 16;
                    int bYOffset = (b.Y + 3) % 16;
                    return aYOffset.CompareTo(bYOffset);
                }
            });
        int i = 0;
        int xCursor = 0;
        while (i < Commands.Count)
        {
            TCommand o = Commands[i];
            if (xCursor + o.RelX != o.AbsX)
            {
                int xDiff = o.AbsX - xCursor;
                if (xDiff > 15) // create new "x skip" command
                {
                    var xSkip = SideviewMapCommand.CreateXSkip<TCommand>(o.AbsX / 16);
                    Commands.Insert(i, xSkip);
                    i++;
                    xDiff = o.AbsX & 0xF;
                }
                o.RelX = xDiff;
            }
            xCursor = o.AbsX;
            i++;
        }
        byte[] bytes = [
            .. Header,
            .. Commands.SelectMany(o => o.Bytes)
        ];
        bytes[0] = (byte)bytes.Length;
        return bytes;
    }

    public String DebugString()
    {
        StringBuilder sb = new StringBuilder("");
        var headerBytes = Convert.ToHexString(Header);
        sb.AppendLine($"{headerBytes}       {"Floor",-26}{FloorHeader}");

        foreach (var c in Commands)
        {
            sb.AppendLine(c.DebugString());
        }
        return sb.ToString();
    }
}

/// <summary>
/// Interprets sideview commands using the object set in <typeparamref name="T"/>
/// for mirroring, building a solid grid and converting between object sets.
/// Regular palace sideviews expand background maps by default.
/// </summary>
public class SideviewEditable<T> : SideviewEditableBase<SideviewMapCommand<T>> where T : struct, Enum
{
    /// <summary>
    /// Create a SideViewEditable from an array of bytes for a side view.
    /// </summary>
    /// <param name="bytes"><see cref="Room.Room.SideView"/> goes here.</param>
    public SideviewEditable(byte[] bytes) : this(bytes, expandBackgroundMap: true)
    {
    }

    internal SideviewEditable(byte[] bytes, bool expandBackgroundMap) : base(bytes)
    {
        var bgMap = BackgroundMap;
        // (bg maps in the overworld are never solid)
        if (expandBackgroundMap && bgMap != 0 && this is SideviewEditable<PalaceObject>)
        {
            byte[] bgMapBytes = [];
            switch (bgMap)
            {
                case 1: // from 0x1062f
                    bgMapBytes = [
                        0x1A, 0x60, 0x0F, 0x08, 0xD6, 0x08, 0xA2, 0x45,
                        0x84, 0xC1, 0xD4, 0x0E, 0xD4, 0x08, 0xE3, 0x00,
                        0xA8, 0x77, 0x94, 0x73, 0x50, 0x21, 0x30, 0x09,
                        0xD2, 0x0C
                    ];
                    break;
                case 2: // from 0x1210c
                    bgMapBytes = [
                        0x18, 0x60, 0x0E, 0x10, 0xE1, 0x00, 0xD0, 0x00,
                        0x5F, 0x09, 0x70, 0x20, 0xD1, 0x0E, 0xE3, 0x00,
                        0xD0, 0x00, 0xA2, 0x45, 0x81, 0xC1, 0xD7, 0x0F
                    ];
                    break;
                case 3: // from 0x12173
                    bgMapBytes = [
                        0x18, 0x60, 0x00, 0x10, 0xDD, 0x0E, 0xDC, 0x00,
                        0x6A, 0x02, 0xD1, 0x0E, 0x03, 0xF1, 0xB0, 0x71,
                        0xF0, 0x50, 0x84, 0x05, 0xD1, 0x00, 0x60, 0x01
                    ];
                    break;
                default:
                    throw new NotImplementedException();
            }
            byte[] xSkip = [0xE0, 0]; // insert after bgmap to set x cursor back to 0
            bytes = [(byte)(bytes[0] + bgMapBytes[0] - 2), .. bgMapBytes[1..], .. xSkip, .. bytes[HeaderSize..]];
            Header = bytes[..HeaderSize];
            if (bytes.Length != Length) { throw new ArgumentException("Sideview background map has bad length in header."); }
            BackgroundMap = 0;
        }
        ReadCommands(bytes);
    }

    internal SideviewEditable<T> Copy()
    {
        var copy = (SideviewEditable<T>)MemberwiseClone();
        copy.Header = (byte[])Header.Clone();
        copy.Commands = Commands.Select(command => new SideviewMapCommand<T>(command.Bytes, command.AbsX)).ToList();
        return copy;
    }

    public void Mirror()
    {
        int width = PageCount * 16;

        List<SideviewMapCommand<T>> floors = FindAll(o => o.IsNewFloor());
        if (floors.Count > 0)
        {
            // shift floor param to the next object (since they go left->right)
            var startFloor = SideviewMapCommand<T>.CreateNewFloor(0, FloorHeader);
            byte nextFloorParam = startFloor.Bytes[1];
            for (int i = 0; i < floors.Count; i++)
            {
                var floor = floors[i];
                byte oldFloorParam = floor.Bytes[1];
                floor.Bytes[1] = nextFloorParam;
                nextFloorParam = oldFloorParam;
            }
            FloorHeader = (byte)((FloorHeader & 0b01110000) + (nextFloorParam & 0b10001111));
        }

        foreach (var cmd in Commands.Where(o => o.Y < 13))
        {
            switch (cmd)
            {
                case SideviewMapCommand<PalaceObject>:
                    var cmd1 = cmd as SideviewMapCommand<PalaceObject>;
                    if (cmd1!.Id == PalaceObject.DRAGON_HEAD)
                    {
                        cmd1.Id = PalaceObject.WOLF_HEAD;
                    }
                    else if (cmd1!.Id == PalaceObject.WOLF_HEAD)
                    {
                        cmd1.Id = PalaceObject.DRAGON_HEAD;
                    }
                    break;
            }
        }

        foreach (var cmd in Commands)
        {
            cmd.AbsX = width - 1 - cmd.AbsX - (cmd.Width - 1);
        }
    }

    public bool[,] CreateSolidGrid()
    {
        int width = PageCount * 16;
        const int height = 13;
        bool[,] result = new bool[width, height];
        var floor = SideviewMapCommand<T>.CreateNewFloor(0, FloorHeader);
        List<SideviewMapCommand<T>> floors = FindAll(o => o.IsNewFloor());
        for (var x = 0; x < width; x++)
        {
            while (floors.Count > 0 && floors[0].AbsX == x)
            {
                floor = floors[0];
                floors.RemoveAt(0);
            }
            for (int y = 0; y < height; y++)
            {
                result[x, y] = floor.IsFloorSolidAt(this, y);
            }
        }
        // Lava replaces the bottom two rows in regular palaces and three in GP.
        int lavaSurfaceY = typeof(T) == typeof(PalaceObject) ? 11 : 10;
        foreach (var cmd in Commands)
        {
            bool isLava = cmd.IsLava();
            if (!cmd.IsSolid && !cmd.IsPit && !isLava)
            {
                continue;
            }

            int endX = Math.Min(width, cmd.AbsX + cmd.Width);
            int startY = isLava ? lavaSurfaceY : cmd.Y;
            int endY = isLava ? height : Math.Min(height, cmd.Y + cmd.Height);
            for (int x = cmd.AbsX; x < endX; x++)
            {
                for (int y = startY; y < endY; y++)
                {
                    result[x, y] = cmd.IsSolidAt(x, y);
                }
            }
        }
        return result;
    }

    public SideviewEditable<O> ConvertTo<O>() where O : struct, Enum
    {
        SideviewEditable<O> converted = new([4, .. Header[1..4]]);
        foreach (var cmd in Commands)
        {
            var iId = cmd.Id.ToString();

            if (cmd.IsItem())
            {
                converted.Add(new SideviewMapCommand<O>(cmd.Bytes, cmd.AbsX));
            }
            else if (cmd.IsNewFloor())
            {
                converted.Add(new SideviewMapCommand<O>(cmd.Bytes, cmd.AbsX));
            }
            else if (cmd.IsXSkip())
            {
                continue;
            }
            else if (cmd.IsLava())
            {
                converted.Add(SideviewMapCommand<O>.CreateLava(cmd.AbsX, cmd.Param));
            }
            else if (cmd.IsElevator())
            {
                converted.Add(new SideviewMapCommand<O>(cmd.Bytes, cmd.AbsX));
            }
            else if (Enum.TryParse(iId, out O oId))
            {
                var convertedCmd = new SideviewMapCommand<O>(cmd.AbsX, cmd.Y, oId);
                if (cmd.HasParam()) { convertedCmd.Param = cmd.Param; }
                converted.Add(convertedCmd);
            }
            else
            {
                var convetedCmds = cmd.ConvertTo<O>();
                if (convetedCmds.Length > 0)
                {
                    converted.Add(convetedCmds);
                }
                else
                {
                    // Console.WriteLine($"{iId} could not be converted");
                }
            }
        }
        return converted;
    }
}

/// <summary>Combines sideview solid grids and finds openings and positions with floor support.</summary>
/// <remarks>
/// A solid grid represents sideview terrain as room tiles indexed by <c>[x, y]</c>,
/// with <c>true</c> marking a solid tile. Enemy placement uses the grid to check
/// clearance and find positions above a floor. Room validation uses it to check
/// openings at exits, elevator shafts, and drop zones.
/// </remarks>
public static class SolidGridHelper
{
    public static bool[,] GridUnion(bool[,] gridA, bool[,] gridB)
    {
        int widthA = gridA.GetLength(0);
        int widthB = gridB.GetLength(0);
        int widthMin = Math.Min(widthA, widthB);
        int widthMax = Math.Max(widthA, widthB);
        const int height = 13;
        var result = new bool[widthMax, height];

        for (int x = 0; x < widthMin; x++)
        {
            for (int y = 0; y < height; y++)
            {
                result[x, y] = gridA[x, y] || gridB[x, y];
            }
        }
        if (widthA != widthB)
        {
            var longerGrid = widthA > widthB ? gridA : gridB;
            for (int x = widthMin; x < widthMax; x++)
            {
                for (int y = 0; y < height; y++)
                {
                    result[x, y] = longerGrid[x, y];
                }
            }
        }
        return result;
    }

    /// <summary>
    /// Check if solidGrid has a w x h opening at x, y.
    /// </summary>
    public static bool AreaIsOpen(bool[,] solidGrid, int x, int y, int w, int h)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(x);
        ArgumentOutOfRangeException.ThrowIfNegative(y);
        ArgumentOutOfRangeException.ThrowIfNegative(w);
        ArgumentOutOfRangeException.ThrowIfNegative(h);

        if (x > solidGrid.GetLength(0) - w || y > solidGrid.GetLength(1) - h)
        {
            return false;
        }

        int xEnd = x + w;
        int yEnd = y + h;
        for (int i = x; i < xEnd; i++)
        {
            for (int j = y; j < yEnd; j++)
            {
                if (solidGrid[i, j]) { return false; }
            }
        }
        return true;
    }

    /// <summary>
    /// Find the top of a w x h opening with a solid tile directly below it.
    /// Prefer the floor near y, then the lowest supported opening. Return 0 if none fits.
    /// </summary>
    public static int FindFloor(bool[,] solidGrid, int x, int y, int w, int h)
    {
        int height = solidGrid.GetLength(1);
        Debug.Assert(y >= 0 && y < height);

        bool RowIsOpen(int row) => AreaIsOpen(solidGrid, x, row, w, 1);

        bool HasSupportedOpening(int floorY) =>
            floorY >= h && floorY < height && !RowIsOpen(floorY)
            && AreaIsOpen(solidGrid, x, floorY - h, w, h);

        int nearbyFloor = y;
        while (nearbyFloor < height && RowIsOpen(nearbyFloor))
        {
            nearbyFloor++;
        }
        if (HasSupportedOpening(nearbyFloor))
        {
            return nearbyFloor - h;
        }

        for (int floorY = height - 1; floorY >= h; floorY--)
        {
            if (HasSupportedOpening(floorY))
            {
                return floorY - h;
            }
        }

        return 0;
    }
}
