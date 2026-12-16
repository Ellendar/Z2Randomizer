using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using Z2Randomizer.RandomizerCore.Sidescroll.Room;

namespace Z2Randomizer.RandomizerCore.Enemy;

/// <summary>Edits enemy positions and IDs without requiring an enemy group.</summary>
public class EnemiesEditable(byte[] bytes) : EnemiesEditableBase<EnemyEntry>(bytes) { }

/// <summary>
/// Reads and writes the length header and two-byte enemy entries shared by all enemy groups.
/// </summary>
public abstract class EnemiesEditableBase<TEntry> where TEntry : EnemyEntry, new()
{
    private readonly byte[] Header;

    public List<TEntry> Enemies { get; set; }

    /// <summary>Creates editable entries from a room's enemy data.</summary>
    /// <param name="bytes"><see cref="Room.Enemies"/> goes here.</param>
    protected EnemiesEditableBase(byte[] bytes)
    {
        if (bytes.Length < 1) { throw new ArgumentException("Enemies data has no header."); }
        if (bytes.Length != bytes[0]) { throw new ArgumentException("Enemies data length byte is incorrect."); }
        Header = bytes[0..1];
        Enemies = new List<TEntry>();
        for (int i = 1; i < bytes.Length; i += 2) // start after header
        {
            if (i + 1 == bytes.Length) { throw new ArgumentException("Enemies data contains incomplete enemy bytes data."); }
            var enemy = new TEntry();
            Array.Copy(bytes, i, enemy.Bytes, 0, 2);
            Enemies.Add(enemy);
        }
    }

    /// <summary>Encodes the enemies in their current order and updates the length byte.</summary>
    public byte[] ToBytes()
    {
        byte[] bytes = [
            .. Header,
            .. Enemies.SelectMany(o => o.Bytes)
        ];
        bytes[0] = (byte)bytes.Length;
        return bytes;
    }

    public string DebugString()
    {
        StringBuilder sb = new StringBuilder("");
        var headerBytes = Convert.ToHexString(Header);
        sb.AppendLine($"{headerBytes}");
        foreach (var c in Enemies)
        {
            sb.AppendLine(c.DebugString());
        }
        return sb.ToString();
    }
}

    /// <summary>
/// Edits enemies using the IDs in <typeparamref name="T"/> for mirroring and generator ordering.
    /// </summary>
public class EnemiesEditable<T>(byte[] bytes) : EnemiesEditableBase<Enemy<T>>(bytes) where T : Enum
{
    /// <summary>Sorts enemies by position, puts generators last and encodes the result.</summary>
    public byte[] Finalize()
    {
        Enemies.Sort((a, b) =>
        {
            // put generators last so they don't steal enemy slots
            bool aGenerator = a.IsShufflableGenerator();
            bool bGenerator = b.IsShufflableGenerator();
            if (aGenerator != bGenerator) { return aGenerator ? 1 : -1; }

            int xCompare = a.X.CompareTo(b.X);
            if (xCompare != 0) { return xCompare; }

            return a.Y.CompareTo(b.Y);
        });
        return ToBytes();
    }

    public void Mirror(int pages)
    {
        int width = pages * 16;

        foreach (var enemy in Enemies)
        {
            switch (enemy)
            {
                case Enemy<EnemiesPalace125>:
                case Enemy<EnemiesPalace346>:
                    if (enemy.IdByte == EnemiesRegularPalaceShared.ENERGY_BALL_SHOOTER_DOWN_LEFT)
                    {
                        enemy.IdByte = EnemiesRegularPalaceShared.ENERGY_BALL_SHOOTER_DOWN_RIGHT;
                    }
                    else if (enemy.IdByte == EnemiesRegularPalaceShared.ENERGY_BALL_SHOOTER_DOWN_RIGHT)
                    {
                        enemy.IdByte = EnemiesRegularPalaceShared.ENERGY_BALL_SHOOTER_DOWN_LEFT;
                    }
                    break;
            }
        }

        foreach (var enemy in Enemies)
        {
            enemy.X = width - enemy.X - 1;
        }
    }
        }

public class EnemyEntry
{
    /// <summary>
    /// The bytes making up the enemy definition
    /// </summary>
    public byte[] Bytes { get; } = new byte[2];

    public EnemyEntry() { }

    /// <summary>
    /// Create from an array of bytes making up the enemy definition.
    /// </summary>
    /// <param name="data">The two bytes of the enemy entry.</param>
    public EnemyEntry(byte[] data)
    {
        Debug.Assert(data != null, "data cannot be null.");
        Debug.Assert(data.Length == 2, "data array must be 2 long.");
        Array.Copy(data, Bytes, data.Length);
    }

    /// <summary>
    /// Access the y position of the enemy, the first 4 bits.
    /// </summary>
    public int Y
    {
        get
        {
            int rawY = (Bytes[0] & 0xF0) >> 4;
            return rawY == 0 ? 1 : rawY + 2;
        }
        set
        {
            int rawY = value < 3 ? 0 : value - 2;
            Bytes[0] = (byte)(rawY << 4 | Bytes[0] & 0x0F);
        }
    }

    /// <summary>
    /// Access the x position of the enemy, which is determined by
    /// the first 2 bits of the second byte (page number), and
    /// the second 4 bits of the first byte.
    /// </summary>
    public int X
    {
        get => (Bytes[1] & 0b11000000) >> 2 | Bytes[0] & 0x0F;
        set
        {
            Bytes[1] = (byte)((value & 0b110000) << 2 | Bytes[1] & 0b00111111);
            Bytes[0] = (byte)(Bytes[0] & 0xF0 | value & 0x0F);
        }
    }

    public int Page
    {
        get => (Bytes[1] & 0b11000000) >> 6;
        set { Bytes[1] = (byte)((value & 0b11) << 6 | Bytes[1] & 0b00111111); }
    }

    /// <summary>
    /// Access the enemy ID as a byte
    /// </summary>
    public byte IdByte
    {
        get => (byte)(Bytes[1] & 0b00111111);
        set { Bytes[1] = (byte)(Bytes[1] & 0b11000000 | value & 0b00111111); }
    }

    protected virtual string IdString => $"0x{IdByte:X2}";

    public string DebugString()
    {
        var bytes = Convert.ToHexString(Bytes);
        return $"{bytes,-4}  {X,2},{Y,2}  {IdString}";
    }
}

/// <summary>Interprets the enemy ID as <typeparamref name="T"/> and checks which shuffle pools it belongs to.</summary>
public class Enemy<T> : EnemyEntry where T : Enum
{
    public Enemy() { }
    public Enemy(byte[] data) : base(data) { }

    /// <summary>
    /// Access the enemy ID as its enum representation
    /// </summary>
    public T Id
    {
        get => (T)Enum.ToObject(typeof(T), IdByte);
        set => IdByte = Convert.ToByte(value);
    }

    protected override string IdString => Id.ToString();

    /// <summary>
    /// Is this a shufflable small enemy? EnemiesPalace125 and EnemiesPalace346 IDs may be mixed.
    /// </summary>
    public bool IsShufflableSmall()
    {
        switch (this)
        {
            case Enemy<EnemiesWest>:
                return Enemies.WestSmallEnemies.Any(e => e.Equals(Id));
            case Enemy<EnemiesEast>:
                return Enemies.EastSmallEnemies.Any(e => e.Equals(Id));
            case Enemy<EnemiesPalace125>:
                return Enemies.StandardPalaceSmallEnemies.Contains(IdByte);
            case Enemy<EnemiesPalace346>:
                return Enemies.StandardPalaceSmallEnemies.Contains(IdByte);
            case Enemy<EnemiesGreatPalace>:
                return Enemies.GPSmallEnemies.Any(e => e.Equals(Id));
            default:
                throw new NotImplementedException();
        }
    }

    /// <summary>
    /// Is this a shufflable large enemy? EnemiesPalace125 and EnemiesPalace346 IDs may be mixed.
    /// </summary>
    public bool IsShufflableLarge()
    {
        switch (this)
        {
            case Enemy<EnemiesWest>:
                return Enemies.WestLargeEnemies.Any(e => e.Equals(Id));
            case Enemy<EnemiesEast>:
                return Enemies.EastLargeEnemies.Any(e => e.Equals(Id));
            case Enemy<EnemiesPalace125>:
                return Enemies.StandardPalaceLargeEnemies.Contains(IdByte);
            case Enemy<EnemiesPalace346>:
                return Enemies.StandardPalaceLargeEnemies.Contains(IdByte);
            case Enemy<EnemiesGreatPalace>:
                return Enemies.GPLargeEnemies.Any(e => e.Equals(Id));
            default:
                throw new NotImplementedException();
        }
    }

    /// <summary>
    /// Is this a shufflable regular large or small enemy? EnemiesPalace125 and EnemiesPalace346 IDs may be mixed.
    /// </summary>
    public bool IsShufflableSmallOrLarge()
    {
        switch (this)
        {
            case Enemy<EnemiesWest>:
                return Enemies.WestGroundEnemies.Any(e => e.Equals(Id));
            case Enemy<EnemiesEast>:
                return Enemies.EastGroundEnemies.Any(e => e.Equals(Id));
            case Enemy<EnemiesPalace125>:
                return Enemies.StandardPalaceGroundEnemies.Contains(IdByte);
            case Enemy<EnemiesPalace346>:
                return Enemies.StandardPalaceGroundEnemies.Contains(IdByte);
            case Enemy<EnemiesGreatPalace>:
                return Enemies.GPGroundEnemies.Any(e => e.Equals(Id));
            default:
                throw new NotImplementedException();
        }
    }

    /// <summary>
    /// Is this a shufflable flying enemy? EnemiesPalace125 and EnemiesPalace346 IDs may be mixed.
    /// </summary>
    public bool IsShufflableFlying()
    {
        switch (this)
        {
            case Enemy<EnemiesWest>:
                return Enemies.WestFlyingEnemies.Any(e => e.Equals(Id));
            case Enemy<EnemiesEast>:
                return Enemies.EastFlyingEnemies.Any(e => e.Equals(Id));
            case Enemy<EnemiesPalace125>:
                return Enemies.StandardPalaceFlyingEnemies.Contains(IdByte);
            case Enemy<EnemiesPalace346>:
                return Enemies.StandardPalaceFlyingEnemies.Contains(IdByte);
            case Enemy<EnemiesGreatPalace>:
                return Enemies.GPFlyingEnemies.Any(e => e.Equals(Id));
            default:
                throw new NotImplementedException();
        }
    }

    /// <summary>
    /// Is this a shufflable enemy generator? EnemiesPalace125 and EnemiesPalace346 IDs may be mixed.
    /// </summary>
    public bool IsShufflableGenerator()
    {
        switch (this)
        {
            case Enemy<EnemiesWest>:
                return Enemies.WestGenerators.Any(e => e.Equals(Id));
            case Enemy<EnemiesEast>:
                return Enemies.EastGenerators.Any(e => e.Equals(Id));
            case Enemy<EnemiesPalace125>:
                return Enemies.StandardPalaceGenerators.Contains(IdByte);
            case Enemy<EnemiesPalace346>:
                return Enemies.StandardPalaceGenerators.Contains(IdByte);
            case Enemy<EnemiesGreatPalace>:
                return Enemies.GPGenerators.Any(e => e.Equals(Id));
            default:
                throw new NotImplementedException();
        }
    }

    public bool IsStrikeForJarLike()
    {
        return Id switch
        {
            EnemiesPalace125.STRIKE_FOR_RED_JAR => true,
            EnemiesPalace346.STRIKE_FOR_RED_JAR_OR_IRON_KNUCKLE => true,
            EnemiesGreatPalace.STRIKE_FOR_RED_JAR_OR_FOKKA => true,
            _ => false,
        };
    }
}
