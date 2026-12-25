using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using js65;
using Z2Randomizer.RandomizerCore.Enemy;

namespace Z2Randomizer.RandomizerCore.Sidescroll.Palace;

using Z2Randomizer.RandomizerCore.Sidescroll.Room;

/// <summary>
/// Emits palace sideview and enemy data for the assembly linker and writes
/// room connections and item-room collectables to the ROM.
/// </summary>
internal static class PalaceRoomRomWriter
{
    private const byte OUTSIDE_ROOM_EXIT = 0b11111100;
    private const int ItemPresenceTableLength = 0x20;

    /// <summary>Emits room data and symbolic sideview pointers for the assembly linker.</summary>
    /// <remarks>Call after <see cref="Palace.RandomizeEnemies"/> has populated the enabled rooms.</remarks>
    internal static AsmModule BuildRoomDataModule(IReadOnlyList<Palace> palaces, ROM rom)
    {
        SeparateItemRoomSideviews(palaces);
        var module = new AsmModule();
        var itemPresenceTables = new Dictionary<PalaceGrouping, byte[]>
        {
            [PalaceGrouping.Palace125] = rom.GetBytes(RomMap.PALACE_ITEM_PRESENCE_BITS_P125, ItemPresenceTableLength),
            [PalaceGrouping.Palace346] = rom.GetBytes(RomMap.PALACE_ITEM_PRESENCE_BITS_P346, ItemPresenceTableLength),
            [PalaceGrouping.PalaceGp] = rom.GetBytes(RomMap.PALACE_ITEM_PRESENCE_BITS_GP, ItemPresenceTableLength),
        };

        // Regular palaces share the enemy data region. Great Palace has its own.
        var normalRooms = palaces.Where(palace => palace.Number < 7).SelectMany(palace => palace.AllRooms);
        var greatPalaceRooms = palaces.Where(palace => palace.Number == 7).SelectMany(palace => palace.AllRooms);
        WriteRoomGroup(module, normalRooms, "Sideview_", Enemies.NormalPalaceEnemyAddr, itemPresenceTables);
        WriteRoomGroup(module, greatPalaceRooms, "SideviewGP_", Enemies.GPEnemyAddr, itemPresenceTables);

        module.Segment("PRG5");
        foreach (var (group, itemPresenceBits) in itemPresenceTables)
        {
            module.RomOrg(RomMap.GetPalaceItemPresenceBitsTable(group));
            module.Byt(itemPresenceBits);
        }

        return module;
    }

    private static void SeparateItemRoomSideviews(IReadOnlyList<Palace> palaces)
    {
        // Give item rooms distinct temporary collectables before deduplication.
        // Each room needs its own sideview so its final collectable can be written independently.
        int itemRoomIndex = 0;
        Collectable[] temporaryCollectables = Enum.GetValues<Collectable>().Where(item => !item.IsInternalUse() && !item.IsMinorItem()).ToArray();
        foreach (Palace palace in palaces)
        {
            foreach (Room itemRoom in palace.ItemRooms)
            {
                while (((Collectable)itemRoomIndex).IsMinorItem())
                {
                    itemRoomIndex++;
                }
                itemRoom.UpdateSideviewItem(temporaryCollectables[itemRoomIndex++]);
            }
        }
    }

    private static void WriteRoomGroup(AsmModule module, IEnumerable<Room> rooms, string labelPrefix, int enemyAddress,
        Dictionary<PalaceGrouping, byte[]> itemPresenceTables)
    {
        var sideviews = rooms.Where(room => room.Enabled)
            .GroupBy(room => room.SideView, new Util.StandardByteArrayEqualityComparer());
        int sideviewIndex = 0;
        foreach (var sharedSideview in sideviews)
        {
            string label = labelPrefix + sideviewIndex++;
            module.Segment(["PRG1C", "PRG1D"]);
            module.Reloc();
            module.Label(label);
            module.Byt(sharedSideview.Key);

            foreach (Room room in sharedSideview)
            {
                PalaceGrouping group = GetPalaceGroup(room);
                WriteSideviewPointer(module, group, room.Map, label);
                SetRoomItemPresenceBits(itemPresenceTables[group], room.Map, room.ItemPresenceBits[0]);
                byte[] enemies = room.GeneratedEnemies!.Bytes;
                WriteEnemies(module, group, room.Map, enemyAddress, enemies);
                enemyAddress += enemies.Length;
            }
        }
    }

    private static void WriteSideviewPointer(AsmModule module, PalaceGrouping group, byte map, string label)
    {
        module.Segment(group == PalaceGrouping.PalaceGp ? "PRG5" : "PRG4");
        module.RomOrg(RomMap.GetPalaceSideviewPointerAddress(group, map));
        module.Word(AsmModule.Symbol(label));
    }

    private static void SetRoomItemPresenceBits(byte[] table, byte map, byte itemPresenceBits)
    {
        // Each table byte holds the even map in its upper nibble and the odd map in its lower nibble.
        int index = map / 2;
        table[index] = map % 2 == 0
            ? (byte)((table[index] & 0x0F) | (itemPresenceBits << 4))
            : (byte)((table[index] & 0xF0) | itemPresenceBits);
    }

    private static void WriteEnemies(AsmModule module, PalaceGrouping group, byte map, int enemyAddress, byte[] enemies)
    {
        int table = group switch
        {
            PalaceGrouping.Palace125 => Enemies.Palace125EnemyPtr,
            PalaceGrouping.Palace346 => Enemies.Palace346EnemyPtr,
            PalaceGrouping.PalaceGp => Enemies.GPEnemyPtr,
            _ => throw new ArgumentOutOfRangeException(nameof(group), group, null),
        };
        int pointerBase = group == PalaceGrouping.PalaceGp
            ? RomMap.VANILLA_GP_ENEMY_POINTER_BASE
            : RomMap.VANILLA_PALACE_ENEMY_POINTER_BASE;

        module.RomOrg(table + map * 2);
        module.Word((ushort)(enemyAddress - pointerBase));
        module.RomOrg(enemyAddress);
        module.Byt(enemies);
    }

    /// <summary>Writes the final room graph to the connection tables during ROM finalization.</summary>
    internal static void WriteConnections(IReadOnlyList<Room> rooms, ROM rom)
    {
        foreach (Room room in rooms)
        {
            int address = RomMap.GetPalaceConnectionAddress(GetPalaceGroup(room), room.Map);
            rom.Put(address, EncodeConnections(room));
        }
    }

    private static byte[] EncodeConnections(Room room)
    {
        byte leftByte = OUTSIDE_ROOM_EXIT;
        if (room.Left is { } leftRoom)
        {
            // Enter the room to the left on its rightmost page.
            int lastPage = (leftRoom.SideView[1] >> 5) & 0b11;
            leftByte = (byte)(leftRoom.Map * 4 + lastPage);
        }

        byte downByte = (byte)(room.Down == null ? OUTSIDE_ROOM_EXIT : (room.Down.Map * 4));
        byte upByte = (byte)(room.Up == null ? OUTSIDE_ROOM_EXIT : (room.Up.Map * 4));
        byte rightByte = (byte)(room.Right == null ? OUTSIDE_ROOM_EXIT : (room.Right.Map * 4));

        //if the up/down exit is an elevator type, go to the page the elevator is on on that screen
        if (room.Down?.ElevatorScreen >= 0)
        {
            downByte = (byte)(downByte + room.Down.ElevatorScreen);
        }
        if (room.Up?.ElevatorScreen >= 0)
        {
            upByte = (byte)(upByte + room.Up.ElevatorScreen);
        }

        if (room.HasDroppableElevator)
        {
            byte? elevatorDropByte = null;
            if (room.Down?.ElevatorScreen == room.ElevatorScreen)
            {
                // best option: drop into the room below if the elevator screen is the same
                elevatorDropByte = downByte;
            }
            else if (room.HasUpExit || room.IsDropZone)
            {
                // 2nd best option: loop onto self
                elevatorDropByte = (byte)(room.Map * 4);
            }
            if (elevatorDropByte.HasValue)
            {
                switch (room.ElevatorScreen)
                {
                    case 0:
                        if (leftByte == OUTSIDE_ROOM_EXIT) { leftByte = elevatorDropByte.Value; }
                        break;
                    case 2:
                        if (upByte == OUTSIDE_ROOM_EXIT) { upByte = elevatorDropByte.Value; }
                        break;
                    case 3:
                        if (rightByte == OUTSIDE_ROOM_EXIT) { rightByte = elevatorDropByte.Value; }
                        break;
                }
            }
        }

        // Drops look up the slot for the page Link falls from. Both middle pages
        // can lead down unless the third page's slot is occupied by an up elevator.
        if (room.HasDrop && room.Up == null)
        {
            upByte = downByte;
        }

        // How the connection bytes work: Each byte can be
        // multipurpose, and you generally should only use them
        // for one of the things in each room.
        //
        // Byte 0, "left" can be:
        //   - The room to the left
        //   - A drop on the first page
        //
        // Byte 1, "down" can be:
        //   - If the room has an elevator going down: the room below
        //   - A drop on the second page
        //
        // Byte 2, "up" can be:
        //   - If the room has an elevator going up: the room above
        //   - A drop on the third page
        //
        // Byte 3, "right" can be:
        //   - The room to the right
        //   - A drop on the fourth page

        return [leftByte, downByte, upByte, rightByte];
    }

    /// <summary>Writes a final collectable using the sideview pointer resolved by the linker.</summary>
    internal static void WriteItemRoomCollectable(Room room, Collectable item, ROM rom)
    {
        int sideviewPtrAddr = RomMap.GetPalaceSideviewPointerAddress(GetPalaceGroup(room), room.Map);
        int sideviewNesPtr = rom.GetShort(sideviewPtrAddr + 1, sideviewPtrAddr);
        // Bank $1d follows $1c in the ROM, so $1c is the base for both expanded banks.
        // Pointers at $C000 and above are in fixed bank 7.
        int sideviewBank = sideviewNesPtr >= 0xC000 ? 0x7 : 0x1c;
        int sideviewRomPtr = NesPointer.ConvertNesPtrToPrgRomAddr(sideviewBank, sideviewNesPtr);

        byte[] sideview = rom.GetBytes(sideviewRomPtr, rom.GetByte(sideviewRomPtr));
        int itemOffset = room.GetItemRoomCollectableOffset(sideview);
        rom.Put(sideviewRomPtr + itemOffset, item.GetROMCollectableIndex());
    }

    [Conditional("DEBUG")]
    internal static void AssertItemRoomsAreUnique(IReadOnlyList<Room> itemRooms, ROM rom)
    {
        var sideviewComparer = new Util.StandardByteArrayEqualityComparer();
        HashSet<byte[]> usedBytes = new(sideviewComparer);
        foreach (var room in itemRooms)
        {
            if (!usedBytes.Add(room.SideView))
            {
                Debug.Assert(false, "Item rooms share sideview bytes");
            }
        }

        HashSet<int> usedPtrs = new();
        foreach (var room in itemRooms)
        {
            int sideviewPtrAddr = RomMap.GetPalaceSideviewPointerAddress(GetPalaceGroup(room), room.Map);
            int sideviewNesPtr = rom.GetShort(sideviewPtrAddr + 1, sideviewPtrAddr);
            if (!usedPtrs.Add(sideviewNesPtr))
            {
                Debug.Assert(false, "Item rooms share a sideview pointer");
            }
        }
    }

    private static PalaceGrouping GetPalaceGroup(Room room) =>
        room.PalaceGroup ?? throw new ImpossibleException($"Room {room.Name} has no assigned palace group.");
}
