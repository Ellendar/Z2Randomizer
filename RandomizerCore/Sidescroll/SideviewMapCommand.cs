using System;
using System.Diagnostics;

namespace Z2Randomizer.RandomizerCore.Sidescroll;

/// <summary>
/// Holds and manipulates the bytes for a sideview map command.
/// Map commands define floors, walls, decorative objects and collectables.
/// </summary>
[DebuggerDisplay("{" + nameof(DebugString) + "(),nq}")]
public class SideviewMapCommand
{
    /// <summary>
    /// Two bytes per command, with a third byte for collectables in every object set.
    /// </summary>
    public byte[] Bytes { get => field ??= new byte[2]; internal init; }

    /// <summary>
    /// The absolute X position of the map command. In the game data
    /// only 4 bits are used to represent a relative x position (from
    /// the previous map command). To be able to manipulate commands
    /// efficiently, we keep track of the absolute positions.
    /// </summary>
    public int AbsX { get; set; }

    public int Page
    {
        get => AbsX / 16;
    }

    public SideviewMapCommand() { }

    /// <summary>
    /// Create from an array of bytes making up a single map command.
    /// </summary>
    /// <param name="data">The map command bytes. Must be 2 or 3 long.</param>
    public SideviewMapCommand(byte[] data) : this(data, 0) { }

    public SideviewMapCommand(byte[] data, int absX)
    {
        Debug.Assert(data != null, "data cannot be null.");
        Debug.Assert(data.Length == 2 || data.Length == 3, "data array must be 2 or 3 long.");
        Bytes = new byte[data.Length];
        Array.Copy(data, Bytes, data.Length);
        AbsX = absX;
    }

    public SideviewMapCommand(int x, int y, byte id)
    {
        AbsX = x;
        RelX = x;
        Y = y;
        IdByte = id;
    }

    public static SideviewMapCommand CreateXSkip(int page) => CreateXSkip<SideviewMapCommand>(page);

    public static SideviewMapCommand CreateNewFloor(int x, int param) => CreateNewFloor<SideviewMapCommand>(x, param);

    public static SideviewMapCommand CreateCollectable(int x, int y, Collectable extra) =>
        CreateCollectable<SideviewMapCommand>(x, y, extra);

    internal static TCommand CreateXSkip<TCommand>(int page) where TCommand : SideviewMapCommand, new() =>
        new TCommand { Bytes = [(byte)(0xE0 + page), 0] };

    private protected static TCommand CreateNewFloor<TCommand>(int x, int param)
        where TCommand : SideviewMapCommand, new() =>
        new TCommand { Bytes = [0xD0, (byte)param], AbsX = x, RelX = x };

    private protected static TCommand CreateCollectable<TCommand>(int x, int y, Collectable extra)
        where TCommand : SideviewMapCommand, new()
    {
        Debug.Assert(y < 13, "Collectable command must have y < 13");
        return new TCommand { Bytes = [0, 0x0F, (byte)extra], AbsX = x, RelX = x, Y = y };
    }

    /// <summary>
    /// Access the y position of the map command, the first 4 bits.
    /// </summary>
    public int Y
    {
        get => (Bytes[0] & 0xF0) >> 4;
        set { Bytes[0] = (byte)((value << 4) | (Bytes[0] & 0x0F)); }
    }

    /// <summary>
    /// Access the relative x position of the map command, the second 4 bits.
    /// </summary>
    public int RelX
    {
        get => Bytes[0] & 0x0F;
        set { Bytes[0] = (byte)((Bytes[0] & 0xF0) | (value & 0x0F)); }
    }

    /// <summary>
    /// Reads the object ID without the parameter bits. Assigning an ID replaces the second byte.
    /// </summary>
    public byte IdByte
    {
        get => Bytes[1] < 0x10 ? Bytes[1] : (byte)(Bytes[1] & 0xF0);
        set => Bytes[1] = value;
    }

    /// <summary>
    /// Access the second 4 bits of the 2nd byte. Typically it's the length of platforms.
    /// </summary>
    public int Param
    {
        get
        {
            Debug.Assert(HasParam(), "This map command does not have a parameter.");
            return Bytes[1] & 0x0F;
        }
        set
        {
            Debug.Assert(HasParam(), "This map command does not have a parameter.");
            Bytes[1] = (byte)((Bytes[1] & 0xF0) + (value & 0x0F));
        }
    }

    /// <summary>
    /// Access the third byte of the map command. This only exists
    /// for special cases like items that you can pick up.
    /// </summary>
    public Collectable Extra
    {
        get
        {
            Debug.Assert(HasExtra(), "This map command does not have the extra byte.");
            return (Collectable)Bytes[2];
        }
        set
        {
            Debug.Assert(HasExtra(), "This map command does not have the extra byte.");
            Bytes[2] = (byte)value;
        }
    }

    public bool HasParam()
    {
        return (Bytes[1] & 0xF0) > 0;
    }

    public bool HasExtra()
    {
        return Bytes.Length > 2;
    }

    internal static bool IsCollectable(int y, byte secondByte) => y < 13 && secondByte == 0x0F;

    public bool IsItem() => IsCollectable(Y, Bytes[1]) && HasExtra();

    public bool IsItem(Collectable item) => IsItem() && Extra == item;

    public bool IsMinorItem() => IsItem() && Extra.IsMinorItem();

    public bool IsNewFloor()
    {
        return Y == 13;
    }

    public bool IsXSkip()
    {
        return Y == 14;
    }

    public bool IsElevator()
    {
        return Y == 15 && (Bytes[1] & 0xF0) == 0x50;
    }

    internal bool HasOpenElevatorShaft(bool[,] solidGrid) =>
        AbsX + 1 < solidGrid.GetLength(0) && (CanElevatorGoUp(solidGrid) || CanElevatorGoDown(solidGrid));

    internal bool CanElevatorGoDown(bool[,] solidGrid)
    {
        // Check for a one-tile-wide path from the default spawn height to the bottom.
        return SolidGridHelper.AreaIsOpen(solidGrid, AbsX, 8, 1, 5) ||
            SolidGridHelper.AreaIsOpen(solidGrid, AbsX + 1, 8, 1, 5);
    }

    internal bool CanElevatorGoUp(bool[,] solidGrid)
    {
        int spawnY = 10 - Param / 2;
        return SolidGridHelper.AreaIsOpen(solidGrid, AbsX, 0, 1, spawnY) ||
            SolidGridHelper.AreaIsOpen(solidGrid, AbsX + 1, 0, 1, spawnY);
    }

    protected virtual string? IdString => $"0x{IdByte:X2}";

    public String DebugString()
    {
        var bytes = Convert.ToHexString(Bytes);
        if (IsNewFloor())
        {
            return $"{bytes,-6}  {AbsX,2}     {"NewFloor",-26}{Bytes[1]}";
        }
        if (IsXSkip())
        {
            return $"{bytes,-6}         XSkip";
        }
        var idString = IsElevator() ? "Elevator" : IdString;
        var param = HasParam() ? $"{Param}" : "";
        if (HasExtra())
        {
            param = Enum.GetName(typeof(Collectable), Extra);
        }
        return $"{bytes,-6}  {AbsX,2},{Y,2}  {idString,-26}{param}";
    }
}

/// <summary>
/// Interprets a map command using the object set in <typeparamref name="T"/> to determine
/// its size, which tiles are solid and how to convert it to another object set.
/// </summary>
public class SideviewMapCommand<T> : SideviewMapCommand where T : struct, Enum
{
    public SideviewMapCommand() { }
    public SideviewMapCommand(byte[] data) : base(data) { }
    public SideviewMapCommand(byte[] data, int absX) : base(data, absX) { }
    public SideviewMapCommand(int x, int y, T id) : base(x, y, Convert.ToByte(id)) { }

    public new static SideviewMapCommand<T> CreateXSkip(int page) => CreateXSkip<SideviewMapCommand<T>>(page);

    public new static SideviewMapCommand<T> CreateNewFloor(int x, int param) =>
        CreateNewFloor<SideviewMapCommand<T>>(x, param);

    public new static SideviewMapCommand<T> CreateCollectable(int x, int y, Collectable extra) =>
        CreateCollectable<SideviewMapCommand<T>>(x, y, extra);

    public static SideviewMapCommand<T> CreateLava(int x, int param)
    {
        byte[] bytes;
        if (typeof(T) == typeof(ForestObject) || typeof(T) == typeof(CaveObject))
        {
            bytes = [0x00, 0x20];
        }
        else if (typeof(T) == typeof(PalaceObject) || typeof(T) == typeof(GreatPalaceObject))
        {
            bytes = [0x00, 0x10];
        }
        else
        {
            throw new NotImplementedException();
        }
        var obj = new SideviewMapCommand<T>(bytes);
        obj.RelX = x;
        obj.AbsX = x;
        obj.Y = 15;
        obj.Param = param;
        return obj;
    }

    /// <summary>Access the object ID as its enum representation.</summary>
    public T Id
    {
        get => (T)Enum.ToObject(typeof(T), IdByte);
        set => IdByte = Convert.ToByte(value);
    }

    protected override string? IdString => IsLava() ? "Lava" : Enum.GetName(typeof(T), Id);

    public bool IsLockedDoor()
    {
        return Y < 13 && Bytes[1] == PalaceObjectShared.LOCKED_DOOR;
    }

    public bool IsLava()
    {
        switch (this)
        {
            case SideviewMapCommand<ForestObject>:
            case SideviewMapCommand<CaveObject>:
                return Y == 15 && (Bytes[1] & 0xF0) == 0x20;
            case SideviewMapCommand<PalaceObject>:
            case SideviewMapCommand<GreatPalaceObject>:
                return Y == 15 && (Bytes[1] & 0xF0) == 0x10;
            default:
                throw new NotImplementedException();
        }
    }

    public int Width
    {
        get
        {
            if (Y < 13)
            {
                switch (this)
                {
                    case SideviewMapCommand<ForestObject>:
                        return ForestObjectExtensions.Width((this as SideviewMapCommand<ForestObject>)!);
                    case SideviewMapCommand<CaveObject>:
                        return CaveObjectExtensions.Width((this as SideviewMapCommand<CaveObject>)!);
                    case SideviewMapCommand<PalaceObject>:
                        return PalaceObjectExtensions.Width((this as SideviewMapCommand<PalaceObject>)!);
                    case SideviewMapCommand<GreatPalaceObject>:
                        return GreatPalaceObjectExtensions.Width((this as SideviewMapCommand<GreatPalaceObject>)!);
                    default:
                        throw new NotImplementedException();
                }
            }
            else if (Y < 15)
            {
                return 0;
            }
            else
            {
                if (IsElevator())
                {
                    return 2;
                }
                else if (IsLava())
                {
                    return 1 + Param;
                }
            }
            throw new NotImplementedException();
        }
    }

    public int Height
    {
        get
        {
            if (Y < 13)
            {
                switch (this)
                {
                    case SideviewMapCommand<ForestObject>:
                        return ForestObjectExtensions.Height((this as SideviewMapCommand<ForestObject>)!);
                    case SideviewMapCommand<CaveObject>:
                        return CaveObjectExtensions.Height((this as SideviewMapCommand<CaveObject>)!);
                    case SideviewMapCommand<PalaceObject>:
                        return PalaceObjectExtensions.Height((this as SideviewMapCommand<PalaceObject>)!);
                    case SideviewMapCommand<GreatPalaceObject>:
                        return GreatPalaceObjectExtensions.Height((this as SideviewMapCommand<GreatPalaceObject>)!);
                    default:
                        throw new NotImplementedException();
                }
            }
            else if (Y < 15)
            {
                return 0;
            }
            else
            {
                if (IsElevator())
                {
                    return 3;
                }
                else if (IsLava())
                {
                    return 13;
                }
            }
            throw new NotImplementedException();
        }
    }

    public bool IsSolid
    {
        get
        {
            if (Y < 13)
            {
                switch (this)
                {
                    case SideviewMapCommand<ForestObject>:
                        return ForestObjectExtensions.IsSolid((this as SideviewMapCommand<ForestObject>)!);
                    case SideviewMapCommand<CaveObject>:
                        return CaveObjectExtensions.IsSolid((this as SideviewMapCommand<CaveObject>)!);
                    case SideviewMapCommand<PalaceObject>:
                        return PalaceObjectExtensions.IsSolid((this as SideviewMapCommand<PalaceObject>)!);
                    case SideviewMapCommand<GreatPalaceObject>:
                        return GreatPalaceObjectExtensions.IsSolid((this as SideviewMapCommand<GreatPalaceObject>)!);
                    default:
                        throw new NotImplementedException();
                }
            }
            else
            {
                return false;
            }
        }
    }

    public bool IsSolidAt(int x, int y)
    {
        if (Y < 13)
        {
            switch (this)
            {
                case SideviewMapCommand<ForestObject>:
                    return ForestObjectExtensions.IsSolidAt((this as SideviewMapCommand<ForestObject>)!, x, y);
                case SideviewMapCommand<CaveObject>:
                    return CaveObjectExtensions.IsSolidAt((this as SideviewMapCommand<CaveObject>)!, x, y);
                case SideviewMapCommand<PalaceObject>:
                    return PalaceObjectExtensions.IsSolidAt((this as SideviewMapCommand<PalaceObject>)!, x, y);
                case SideviewMapCommand<GreatPalaceObject>:
                    return GreatPalaceObjectExtensions.IsSolidAt((this as SideviewMapCommand<GreatPalaceObject>)!, x, y);
                default:
                    throw new NotImplementedException();
            }
        }
        else
        {
            return false;
        }
    }

    public bool IsBreakable
    {
        get
        {
            if (Y < 13)
            {
                switch (this)
                {
                    case SideviewMapCommand<ForestObject>:
                        return ForestObjectExtensions.IsBreakable((this as SideviewMapCommand<ForestObject>)!);
                    case SideviewMapCommand<CaveObject>:
                        return CaveObjectExtensions.IsBreakable((this as SideviewMapCommand<CaveObject>)!);
                    case SideviewMapCommand<PalaceObject>:
                        return PalaceObjectExtensions.IsBreakable((this as SideviewMapCommand<PalaceObject>)!);
                    case SideviewMapCommand<GreatPalaceObject>:
                        return GreatPalaceObjectExtensions.IsBreakable((this as SideviewMapCommand<GreatPalaceObject>)!);
                    default:
                        throw new NotImplementedException();
                }
            }
            else
            {
                return false;
            }
        }
    }

    public bool IsPit
    {
        get
        {
            if (Y < 13)
            {
                switch (this)
                {
                    case SideviewMapCommand<ForestObject>:
                        return ForestObjectExtensions.IsPit((this as SideviewMapCommand<ForestObject>)!);
                    case SideviewMapCommand<CaveObject>:
                        return CaveObjectExtensions.IsPit((this as SideviewMapCommand<CaveObject>)!);
                    case SideviewMapCommand<PalaceObject>:
                        return PalaceObjectExtensions.IsPit((this as SideviewMapCommand<PalaceObject>)!);
                    case SideviewMapCommand<GreatPalaceObject>:
                        return GreatPalaceObjectExtensions.IsPit((this as SideviewMapCommand<GreatPalaceObject>)!);
                    default:
                        throw new NotImplementedException();
                }
            }
            else
            {
                return false;
            }
        }
    }

    public bool IsFloorSolidAt(SideviewEditable<T> sv, int y)
    {
        Debug.Assert(IsNewFloor());
        var floorByte = Bytes[1];
        if ((floorByte & 0b10000000) == 0b10000000) // 8th bit == 1 means open sky
        {
            // the 2nd row is normally solid when the "floor" grows from the top,
            // but open sky overrides that row specifically
            // (Z2Edit is incorrect when growing from the top with no ceiling)
            if (y < 2) { return false; }
        }
        else
        {
            if (y == 0) { return true; }
        }
        if ((floorByte & 0xf) == 0xf) { return true; } // xf = complete wall
        if ((floorByte & 0b1000) == 0) // 4th bit branches logic
        {
            if ((sv.TilesHeader == 0x03 /* swamp */ || sv.TilesHeader == 0x04 /* sand */) && (sv is SideviewEditable<ForestObject> || sv is SideviewEditable<CaveObject>))
            {
                // in swamp and sand tilesets, floors start 1 step lower (because of course they do)
                return y > 11 - (floorByte & 0b0111);
            }
            else
            {
                return y > 10 - (floorByte & 0b0111);
            }
        }
        else
        {
            if (y > 10) { return true; } // bottom 2 rows are always floor
            return y < (floorByte & 0b0111) + 2;
        }
    }

    public bool Intersects(int x1, int x2, int y1, int y2)
    {
        if ((Y + Height <= y1) || Y > y2) { return false; }
        if ((AbsX + Width) <= x1 || AbsX > x2) { return false; }
        return true;
    }

    public SideviewMapCommand<O>[] ConvertTo<O>() where O : struct, Enum
    {
        switch (this)
        {
            case SideviewMapCommand<ForestObject>:
                return ForestObjectExtensions.ConvertTo<O>((this as SideviewMapCommand<ForestObject>)!);
            case SideviewMapCommand<CaveObject>:
                return CaveObjectExtensions.ConvertTo<O>((this as SideviewMapCommand<CaveObject>)!);
            case SideviewMapCommand<PalaceObject>:
                return PalaceObjectExtensions.ConvertTo<O>((this as SideviewMapCommand<PalaceObject>)!);
            case SideviewMapCommand<GreatPalaceObject>:
                return GreatPalaceObjectExtensions.ConvertTo<O>((this as SideviewMapCommand<GreatPalaceObject>)!);
            default:
                throw new NotImplementedException();
        }
    }
}
