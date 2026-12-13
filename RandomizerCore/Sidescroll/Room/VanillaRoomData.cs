using System;
using System.Buffers.Binary;
using Z2Randomizer.RandomizerCore.Enemy;
using Z2Randomizer.RandomizerCore.Sidescroll.Palace;

namespace Z2Randomizer.RandomizerCore.Sidescroll.Room;

/// <summary>Reads vanilla room data at a palace group and map index.</summary>
public sealed class VanillaRoomData
{
    public const byte LastMap = 62;

    private readonly ReadOnlyMemory<byte> romBytes;

    public VanillaRoomData(byte[] baseRom)
    {
        var bytes = baseRom.AsSpan().ToArray();
        VanillaRom.Validate(ref bytes);
        romBytes = bytes;
    }

    internal VanillaRoomData(ReadOnlyMemory<byte> bytes) => romBytes = bytes;

    public byte[] ReadSideview(PalaceGrouping group, byte map)
    {
        int pointer = RomMap.GetPalaceSideviewPointerAddress(group, map);
        int offset = group == PalaceGrouping.PalaceGp ? RomMap.VANILLA_GP_SIDEVIEW_POINTER_BASE : RomMap.VANILLA_PALACE_SIDEVIEW_POINTER_BASE;
        return ReadRecord(pointer, offset, map);
    }

    public byte[] ReadEnemies(PalaceGrouping group, byte map)
    {
        int table = group switch
        {
            PalaceGrouping.Palace125 => Enemies.Palace125EnemyPtr,
            PalaceGrouping.Palace346 => Enemies.Palace346EnemyPtr,
            PalaceGrouping.PalaceGp => Enemies.GPEnemyPtr,
            _ => throw new ArgumentOutOfRangeException(nameof(group)),
        };
        int offset = group == PalaceGrouping.PalaceGp ? RomMap.VANILLA_GP_ENEMY_POINTER_BASE : RomMap.VANILLA_PALACE_ENEMY_POINTER_BASE;
        return ReadRecord(table + map * 2, offset, map);
    }

    public byte[] ReadConnections(PalaceGrouping group, byte map)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(map, LastMap);
        return romBytes.Span.Slice(RomMap.GetPalaceConnectionAddress(group, map), 4).ToArray();
    }

    public byte ReadItemBits(PalaceGrouping group, byte map)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(map, LastMap);
        int table = RomMap.GetPalaceItemPresenceBitsTable(group);
        byte bothMaps = romBytes.Span[table + map / 2];
        return (byte)(map % 2 == 0 ? bothMaps >> 4 : bothMaps & 0xF);
    }

    private byte[] ReadRecord(int pointer, int offset, byte map)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(map, LastMap);
        var bytes = romBytes.Span;
        int address = offset + BinaryPrimitives.ReadUInt16LittleEndian(bytes[pointer..]);
        if (address >= VanillaRom.ChrOffset)
        {
            throw new FormatException($"Vanilla room map {map} has a pointer outside PRG ROM.");
        }
        int length = bytes[address];
        if (length == 0 || address + length > VanillaRom.ChrOffset)
        {
            throw new FormatException($"Vanilla room map {map} has an invalid data length.");
        }
        return bytes.Slice(address, length).ToArray();
    }
}
