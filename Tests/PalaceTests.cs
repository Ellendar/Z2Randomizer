using FluentAssertions;
using Z2Randomizer.RandomizerCore;
using Z2Randomizer.RandomizerCore.Sidescroll.Palace;
using Z2Randomizer.RandomizerCore.Sidescroll.Room;

namespace Z2Randomizer.Tests;

[TestClass]
public class PalaceTests
{
    private static readonly (PalaceLengthOption Option, bool VanillaPool, int[] Min, int[] Max)[] EXPECTED_LENGTHS = [
        (PalaceLengthOption.SHORT, true,   [11, 16, 10, 19, 23, 20, 31], [11, 16, 12, 19, 23, 20, 36]),
        (PalaceLengthOption.MEDIUM, true,  [11, 16, 10, 19, 23, 20, 33], [13, 17, 13, 19, 23, 20, 44]),
        (PalaceLengthOption.FULL, true,    [14, 21, 15, 21, 28, 27, 55], [14, 21, 15, 21, 28, 27, 55]),
        (PalaceLengthOption.RANDOM, true,  [11, 16, 10, 19, 23, 20, 31], [14, 21, 15, 21, 28, 27, 55]),
        (PalaceLengthOption.SHORT, false,  [9, 10, 9, 10, 12, 12, 28],   [11, 14, 12, 14, 16, 16, 36]),
        (PalaceLengthOption.MEDIUM, false, [10, 13, 10, 13, 16, 15, 33], [13, 17, 13, 17, 21, 20, 44]),
        (PalaceLengthOption.FULL, false,   [12, 18, 13, 18, 24, 23, 47], [16, 24, 17, 24, 23, 22, 61]),
        (PalaceLengthOption.RANDOM, false, [8, 10, 8, 10, 14, 14, 28],   [16, 24, 17, 24, 23, 22, 61]),
    ];

    [TestMethod]
    public void RollPalaceLengths_AllLowSeed_MatchesExpected()
    {
        foreach ((PalaceLengthOption option, bool vanillaPool, int[] min, _) in EXPECTED_LENGTHS)
        {
            int[] sizes = Palaces.RollPalaceLengths(
                BuildConfig(option), BuildProps(vanillaPool), new MockRandomMinRoll());

            sizes.Should().Equal(min, $"{option} pool={vanillaPool}");
        }
    }

    [TestMethod]
    public void RollPalaceLengths_AllHighSeed_MatchesExpected()
    {
        foreach ((PalaceLengthOption option, bool vanillaPool, _, int[] max) in EXPECTED_LENGTHS)
        {
            int[] sizes = Palaces.RollPalaceLengths(
                BuildConfig(option), BuildProps(vanillaPool), new MockRandomMaxRoll());

            sizes.Should().Equal(max, $"{option} pool={vanillaPool}");
        }
    }

    private static RandomizerConfiguration BuildConfig(PalaceLengthOption option) => new()
    {
        NormalPalaceLength = option,
        GpLength = option
    };

    private static RandomizerProperties BuildProps(bool vanillaPool)
    {
        PalaceStyle style = vanillaPool ? PalaceStyle.VANILLA : PalaceStyle.SEQUENTIAL;
        return new RandomizerProperties
        {
            PalaceStyles = Enumerable.Range(0, 7).Select(_ => style).ToArray()
        };
    }

    private static RandomizerProperties ReachabilityProps(bool dropsMayBypassBosses = false, bool tBirdRequired = false) => new()
    {
        KeyLogic = KeyLogicOption.FAIRY_OR_MAGICKEY,
        DropsMayBypassBosses = dropsMayBypassBosses,
        RequireTbird = tBirdRequired,
    };

    [TestMethod]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    public void WriteConnections_KeepsRightExitSeparateFromElevators(int pageCount)
    {
        var palace = new Palace(1, false);
        var center = AddRoom(palace, 0, 0, "Center", hasLeftExit: true, hasDownExit: true, hasUpExit: true, hasRightExit: true);
        center.SideView[1] = (byte)((pageCount - 1) << 5);
        var left = AddRoom(palace, -1, 0, "Left", hasRightExit: true);
        var down = AddRoom(palace, 0, -1, "Down", hasUpExit: true);
        var up = AddRoom(palace, 0, 1, "Up", hasDownExit: true);
        var right = AddRoom(palace, 1, 0, "Right", hasLeftExit: true);
        for (byte map = 0; map < palace.AllRooms.Count; map++)
        {
            palace.AllRooms[map].FinalPalaceNumber = 1;
            palace.AllRooms[map].Map = map;
        }
        center.Left = left;
        center.Down = down;
        center.Up = up;
        center.Right = right;
        right.Left = center;

        var rom = new ROM(new byte[VanillaRom.Size]);
        PalaceRoomRomWriter.WriteConnections(palace.AllRooms, rom);

        byte[] ReadSlots(Room room) =>
            rom.GetBytes(RomMap.GetPalaceConnectionAddress(PalaceGrouping.Palace125, room.Map), 4);

        ReadSlots(center).Should().Equal(7, 8, 12, 16);
        ReadSlots(right).Should().Equal((byte)(pageCount - 1), 0xFC, 0xFC, 0xFC);
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void WriteConnections_FillsMiddleDropSlotsWithoutOverwritingUpElevator(bool linkedDrop, bool hasUpExit)
    {
        var palace = new Palace(1, false);
        var room = AddRoom(palace, 0, 0, "Room", hasDrop: !linkedDrop, hasDownExit: !linkedDrop, hasUpExit: hasUpExit);
        var dropZone = AddRoom(palace, 0, -1, "Landing", hasRightExit: true, isDropZone: true);
        dropZone.Map = 1;
        if (hasUpExit)
        {
            room.Up = AddRoom(palace, 0, 1, "Upstairs", hasDownExit: true);
            room.Up.Map = 2;
        }
        if (linkedDrop)
        {
            var linked = AddRoom(palace, 0, 0, "Linked drop", hasDrop: true, hasDownExit: true);
            linked.Enabled = false;
            linked.Down = dropZone;
            room.LinkedRoomName = linked.Name;
            room.LinkedRoom = linked;
            palace.MergeLinkedRooms();
        }
        else
        {
            room.Down = dropZone;
        }
        foreach (var placed in palace.AllRooms) { placed.FinalPalaceNumber = 1; }

        var rom = new ROM(new byte[VanillaRom.Size]);
        PalaceRoomRomWriter.WriteConnections(palace.AllRooms, rom);

        byte[] slots = rom.GetBytes(RomMap.GetPalaceConnectionAddress(PalaceGrouping.Palace125, room.Map), 4);
        slots.Should().Equal(0xFC, 4, hasUpExit ? (byte)8 : (byte)4, 0xFC);
    }

    #region Drop bypasses boss

    // The test layouts put their elevator connectors on the first page.
    private static byte[] SideviewWithElevator() => [0x06, 0x60, 0x88, 0x08, 0xF7, 0x54];

    private static Room AddRoom(
    Palace palace, int x, int y, string name,
    bool isEntrance = false, bool hasItem = false,
    bool hasBoss = false, bool isBossRoom = false, bool isThunderBirdRoom = false,
    bool hasDrop = false, bool isDropZone = false,
    bool hasLeftExit = false, bool hasRightExit = false,
    bool hasUpExit = false, bool hasDownExit = false)
    {
        Room room = new()
        {
            Name = name,
            Group = RoomGroup.VANILLA,
            Enabled = true,
            IsEntrance = isEntrance,
            HasItem = hasItem,
            Boss = isThunderBirdRoom ? Boss.THUNDERBIRD : hasBoss ? Boss.HORSEHEAD : Boss.NONE,
            IsBossRoom = isBossRoom,
            HasDrop = hasDrop,
            IsDropZone = isDropZone,
            coords = new(x, y),
            SideView = hasUpExit || (hasDownExit && !hasDrop)
                ? SideviewWithElevator()
                : [0x04, 0x60, 0x00, 0x08],
            Enemies = [0x01],
            ItemPresenceBits = [0x0F],
            Connections = BuildConnections(hasLeftExit, hasRightExit, hasUpExit, hasDownExit),
        };
        room.OnDeserialized();
        palace.AllRooms.Add(room);
        if (isEntrance) { palace.Entrance = room; }
        if (isBossRoom) { palace.BossRoom = room; }
        return room;
    }

    private static byte[] BuildConnections(bool hasLeftExit=false, bool hasRightExit=false, bool hasUpExit=false, bool hasDownExit=false)
    {
        return [
                hasLeftExit ? (byte)0 : (byte)0xFC,
                hasDownExit ? (byte)0 : (byte)0xFC,
                hasUpExit ? (byte)0 : (byte)0xFC,
                hasRightExit ? (byte)0 : (byte)0xFC,
            ];
    }

    // Base palace skeleton
    //
    //   E
    //   |
    //   A--C--D--F--I
    //   |
    //   G--b--H--B
    //
    private static Palace PalaceSkeleton(int palaceNumber)
    {
        Palace palace = new(palaceNumber, false);

        AddRoom(palace, 0, 0, "Entrance", isEntrance: true, hasDownExit: true);
        AddRoom(palace, 0, -1, "A", hasUpExit: true, hasRightExit: true, hasDownExit: true);
        AddRoom(palace, 1, -1, "C", hasLeftExit: true, hasRightExit: true);
        AddRoom(palace, 2, -1, "D", hasLeftExit: true, hasRightExit: true);
        AddRoom(palace, 3, -1, "F", hasLeftExit: true, hasRightExit: true);
        AddRoom(palace, 4, -1, "I", hasLeftExit: true, hasItem: true);
        AddRoom(palace, 0, -2, "G", hasUpExit: true, hasRightExit: true);
        if (palaceNumber == 7)
        {
            AddRoom(palace, 1, -2, "T", hasLeftExit: true, hasRightExit: true, isThunderBirdRoom: true);
        }
        else
        {
            AddRoom(palace, 1, -2, "b", hasLeftExit: true, hasRightExit: true, hasBoss: true);
        }
        AddRoom(palace, 2, -2, "H", hasLeftExit: true, hasRightExit: true);
        AddRoom(palace, 3, -2, "B", hasLeftExit: true, hasBoss: true, isBossRoom: true);
        ShapeFirstCoordinatePalaceGenerator.ConnectRooms(palace).Wait();
        return palace;
    }

    // Palace continues after final boss
    //
    //   E
    //   |
    //   A--C--D--F--I
    //   |
    //   G--b--H--B--J
    //
    private static Palace ContinueAfterBoss(int palaceNumber)
    {
        Palace palace = PalaceSkeleton(palaceNumber);
        AddRoom(palace, 4, -2, "J", hasLeftExit: true);
        var B = palace.AllRooms.First(room => room.Name == "B");
        B.SetConnections(BuildConnections(hasLeftExit: true, hasRightExit: true));
        ShapeFirstCoordinatePalaceGenerator.ConnectRooms(palace).Wait();
        return palace;
    }

    //   E
    //   |
    //   A--C--D--F--I
    //   |     v     v
    //   G--b--H--B--J
    //
    private static Palace BuildDoubleDropBypassPalace(int palaceNumber)
    {
        Palace palace = ContinueAfterBoss(palaceNumber);
        var D = palace.AllRooms.First(room => room.Name == "D");
        var H = palace.AllRooms.First(room => room.Name == "H");
        D.SetConnections(BuildConnections(hasLeftExit: true, hasRightExit: true, hasDownExit: true));
        D.HasDrop = true;
        H.IsDropZone = true;
        var I = palace.AllRooms.First(room => room.Name == "I");
        var J = palace.AllRooms.First(room => room.Name == "J");
        I.SetConnections(BuildConnections(hasLeftExit: true, hasDownExit: true));
        I.HasDrop = true;
        J.IsDropZone = true;
        ShapeFirstCoordinatePalaceGenerator.ConnectRooms(palace).Wait();
        return palace;
    }

    // Drop bypass MiniBoss (b) (palace 7 draws T in b's slot)
    //
    //   E
    //   |
    //   A--C--D--F--I
    //   |     v
    //   G--b--H--B--J
    //
    private static Palace BuildDropBypassPalace(int palaceNumber)
    {
        Palace palace = ContinueAfterBoss(palaceNumber);
        var D = palace.AllRooms.First(room => room.Name == "D");
        var H = palace.AllRooms.First(room => room.Name == "H");
        D.SetConnections(BuildConnections(hasLeftExit: true, hasRightExit: true, hasDownExit: true));
        D.HasDrop = true;
        H.IsDropZone = true;
        ShapeFirstCoordinatePalaceGenerator.ConnectRooms(palace).Wait();
        return palace;
    }

    // Drop bypass FinalBoss
    //
    //   E
    //   |
    //   A--C--D--F--I
    //   |           v
    //   G--b--H--B--J
    //
    private static Palace BuildFinalBossDropBypassPalace(int palaceNumber)
    {
        Palace palace = ContinueAfterBoss(palaceNumber);
        var I = palace.AllRooms.First(room => room.Name == "I");
        var J = palace.AllRooms.First(room => room.Name == "J");
        I.SetConnections(BuildConnections(hasLeftExit: true, hasDownExit: true));
        I.HasDrop = true;
        J.IsDropZone = true;
        ShapeFirstCoordinatePalaceGenerator.ConnectRooms(palace).Wait();
        return palace;
    }

    // Elevator past MiniBoss
    //
    //   E
    //   |
    //   A--C--D--F--I
    //   |     |
    //   G--b--H--B--J
    //
    private static Palace BuildCorridorBypassPalace(int palaceNumber)
    {
        Palace palace = ContinueAfterBoss(palaceNumber);
        var D = palace.AllRooms.First(room => room.Name == "D");
        var H = palace.AllRooms.First(room => room.Name == "H");
        D.SetConnections(BuildConnections(hasLeftExit: true, hasRightExit: true, hasDownExit: true));
        H.SetConnections(BuildConnections(hasLeftExit: true, hasRightExit: true, hasUpExit: true));
        D.SideView = SideviewWithElevator();
        H.SideView = SideviewWithElevator();
        ShapeFirstCoordinatePalaceGenerator.ConnectRooms(palace).Wait();
        return palace;
    }

    // Elevator past FinalBoss
    //
    //   E
    //   |
    //   A--C--D--F--I
    //   |           |
    //   G--b--H--B--J
    //
    private static Palace BuildFinalBossCorridorBypassPalace(int palaceNumber)
    {
        Palace palace = ContinueAfterBoss(palaceNumber);
        var I = palace.AllRooms.First(room => room.Name == "I");
        var J = palace.AllRooms.First(room => room.Name == "J");
        I.SetConnections(BuildConnections(hasLeftExit: true, hasDownExit: true));
        J.SetConnections(BuildConnections(hasLeftExit: true, hasUpExit: true));
        I.SideView = SideviewWithElevator();
        J.SideView = SideviewWithElevator();
        ShapeFirstCoordinatePalaceGenerator.ConnectRooms(palace).Wait();
        return palace;
    }

    // Mini boss no entrance going right (the door left of b is removed):
    //
    //   E
    //   |
    //   A--C--D--F--I
    //   |     v
    //   G  b--H--B--J
    //
    private static Palace BuildLeftOnlyBossPalace(int palaceNumber)
    {
        Palace palace = ContinueAfterBoss(palaceNumber);
        var D = palace.AllRooms.First(room => room.Name == "D");
        var H = palace.AllRooms.First(room => room.Name == "H");
        D.SetConnections(BuildConnections(hasLeftExit: true, hasRightExit: true, hasDownExit: true));
        D.HasDrop = true;
        H.IsDropZone = true;
        var G = palace.AllRooms.First(room => room.Name == "G");
        string miniName = palaceNumber == 7 ? "T" : "b";
        var mini = palace.AllRooms.First(room => room.Name == miniName);
        G.SetConnections(BuildConnections(hasUpExit: true));
        mini.SetConnections(BuildConnections(hasRightExit: true));
        G.Right = null;
        mini.Left = null;
        ShapeFirstCoordinatePalaceGenerator.ConnectRooms(palace).Wait();
        return palace;
    }

    // FinalBoss (the door left of B is removed):
    //
    //   E
    //   |
    //   A--C--D--F--I
    //   |           v
    //   G--b--H  B--J
    //
    private static Palace BuildFinalBossLeftOnlyPalace(int palaceNumber)
    {
        Palace palace = ContinueAfterBoss(palaceNumber);
        var I = palace.AllRooms.First(room => room.Name == "I");
        var J = palace.AllRooms.First(room => room.Name == "J");
        I.SetConnections(BuildConnections(hasLeftExit: true, hasDownExit: true));
        I.HasDrop = true;
        J.IsDropZone = true;
        var H = palace.AllRooms.First(room => room.Name == "H");
        var B = palace.AllRooms.First(room => room.Name == "B");
        H.SetConnections(BuildConnections(hasLeftExit: true));
        B.SetConnections(BuildConnections(hasRightExit: true));
        H.Right = null;
        B.Left = null;
        ShapeFirstCoordinatePalaceGenerator.ConnectRooms(palace).Wait();
        return palace;
    }

    // An unsolvable palace: the final boss's half of the map is walled off from the entrance,
    // so no amount of boss-entry leniency can make every room reachable. The miniboss b sits in
    // the reachable half, entered from the west with no room east of it, so it passes every boss
    // check and only the missing rooms can reject the palace.
    //
    //   E--A--b     B--C
    //
    private static Palace BuildUnreachableBossPalace()
    {
        Palace palace = new(1, false);
        AddRoom(palace, 0, 0, "Entrance", isEntrance: true, hasRightExit: true);
        AddRoom(palace, 1, 0, "A", hasLeftExit: true, hasRightExit: true);
        AddRoom(palace, 2, 0, "b", hasBoss: true, hasLeftExit: true);
        AddRoom(palace, 4, 0, "B", hasBoss: true, isBossRoom: true, hasRightExit: true);
        AddRoom(palace, 5, 0, "C", hasLeftExit: true);
        ShapeFirstCoordinatePalaceGenerator.ConnectRooms(palace).Wait();
        return palace;
    }

    //   Thunderbird gates Dark Link     Thunderbird not required
    //
    //   E                               E
    //   |                               |
    //   A--T--B                         A--B
    //                                   |
    //                                   C--T
    private static Palace BuildThunderbirdGatePalace(bool tbirdGates)
    {
        Palace palace = new(7, false);
        AddRoom(palace, 0, 0, "Entrance", isEntrance: true, hasDownExit: true);
        AddRoom(palace, 0, -1, "A", hasUpExit: true, hasRightExit: true, hasDownExit: !tbirdGates);
        if (tbirdGates)
        {
            AddRoom(palace, 1, -1, "T", isThunderBirdRoom: true, hasLeftExit: true, hasRightExit: true);
            AddRoom(palace, 2, -1, "B", hasBoss: true, isBossRoom: true, hasLeftExit: true);
        }
        else
        {
            AddRoom(palace, 1, -1, "B", hasBoss: true, isBossRoom: true, hasLeftExit: true);
            AddRoom(palace, 0, -2, "C", hasUpExit: true, hasRightExit: true);
            AddRoom(palace, 1, -2, "T", isThunderBirdRoom: true, hasLeftExit: true);
        }
        ShapeFirstCoordinatePalaceGenerator.ConnectRooms(palace).Wait();
        return palace;
    }

    [TestMethod]
    public void DropBypass_BossWithCorridorToItsEast_IsNeverReachable()
    {
        Palace palace = BuildCorridorBypassPalace(1);
        palace.AllReachable(ReachabilityProps(dropsMayBypassBosses: false)).Should().BeFalse();
        palace.AllReachable(ReachabilityProps(dropsMayBypassBosses: true)).Should().BeFalse();
    }

    [TestMethod]
    public void DropBypass_BossEastSideReachableOnlyByDrop_RequiresOption()
    {
        Palace palace = BuildDropBypassPalace(1);
        Room boss = palace.AllRooms.First(room => room.Name == "b");

        //Without the option, the drop does not excuse reaching the boss's east side.
        palace.AllReachable(ReachabilityProps(dropsMayBypassBosses: false)).Should().BeFalse();

        //With the option the drop bypass is allowed, and the boss is still enterable going right.
        palace.AllReachable(ReachabilityProps(dropsMayBypassBosses: true)).Should().BeTrue();
        palace.GetReachableRooms(dropsMayBypassMiniBosses: true).Should().Contain([boss]);
    }

    [TestMethod]
    public void DropBypass_DarkLinkBossRoom_IsNotRelaxedByMiniOption()
    {
        Palace palace = BuildFinalBossDropBypassPalace(7);
        palace.AllReachable(ReachabilityProps(dropsMayBypassBosses: true)).Should().BeFalse();
    }

    [TestMethod]
    public void DropBypass_MiniOption_DoesNotRelaxRequiredThunderbird()
    {
        Palace palace = BuildDropBypassPalace(7);
        palace.AllReachable(ReachabilityProps(dropsMayBypassBosses: true, tBirdRequired: true)).Should().BeFalse();
    }

    [TestMethod]
    public void DropBypass_OptionalThunderbird_IsRelaxed()
    {
        Palace palace = BuildDropBypassPalace(7);
        palace.AllReachable(ReachabilityProps(dropsMayBypassBosses: true, tBirdRequired: false)).Should().BeTrue();
    }

    [TestMethod]
    public void DropBypass_BossOnlyEnterableGoingLeft_IsRejectedEvenWithOption()
    {
        Palace palace = BuildLeftOnlyBossPalace(1);
        palace.AllReachable(ReachabilityProps(dropsMayBypassBosses: true)).Should().BeFalse();
    }

    [TestMethod]
    public void AllowMiniBossEnterGoingLeft_AcceptsBossBypassPalaces()
    {
        //For mini bosses the option turns off the strict check, the drop-aware check and the
        //"every boss needs a non-left entry" requirement, leaving only plain reachability. The
        //final boss is still validated (see the _IsRejected test below).
        Palace corridor = BuildCorridorBypassPalace(1);
        corridor.AllReachable(ReachabilityProps(), allowMiniBossEnterGoingLeft: true).Should().BeTrue();

        Palace drop = BuildDropBypassPalace(1);
        drop.AllReachable(ReachabilityProps(), allowMiniBossEnterGoingLeft: true).Should().BeTrue();

        Palace leftOnly = BuildLeftOnlyBossPalace(1);
        leftOnly.AllReachable(ReachabilityProps(), allowMiniBossEnterGoingLeft: true).Should().BeTrue();
    }

    [TestMethod]
    public void AllowMiniBossEnterGoingLeft_RequiredThunderbird_IsNotRelaxed()
    {
        //A Thunderbird that isn't required is a mini boss, so the mini option covers it. A
        //required one is a gate, so the mini option leaves the strict check in place: the drop
        //route reaches the east side without fighting it, which rejects the layout.
        Palace tbird = BuildDropBypassPalace(7);
        tbird.AllReachable(ReachabilityProps(tBirdRequired: true), allowMiniBossEnterGoingLeft: true).Should().BeFalse();
        tbird.AllReachable(ReachabilityProps(tBirdRequired: false), allowMiniBossEnterGoingLeft: true).Should().BeTrue();
    }

    [TestMethod]
    public void AllowFinalBossEnterGoingLeft_AcceptsRequiredThunderbird()
    {
        //The required Thunderbird is in the final bucket for both leniencies, since it is not a
        //mini boss (see DropBypass_FinalOption_RelaxesRequiredThunderbird).
        Palace tbird = BuildDropBypassPalace(7);
        tbird.AllReachable(ReachabilityProps(tBirdRequired: true), allowFinalBossEnterGoingLeft: true).Should().BeTrue();
    }

    [TestMethod]
    public void AllowMiniBossEnterGoingLeft_FinalBossEnteredGoingLeft_IsRejected()
    {
        //The miniboss option is out of scope for the final boss: it must never be enterable going
        //left, so it is still validated even when the miniboss option is on.
        Palace finalBoss = BuildFinalBossDropBypassPalace(1);
        finalBoss.AllReachable(ReachabilityProps(), allowMiniBossEnterGoingLeft: true).Should().BeFalse();
    }

    [TestMethod]
    public void AllowFinalBossEnterGoingLeft_Tests()
    {
        Palace p1 = BuildFinalBossDropBypassPalace(1);
        Room bossRoom = p1.AllRooms.First(room => room.Name == "B");
        p1.AllReachable(ReachabilityProps()).Should().BeFalse();

        // tbh this is not a realistic case, allowing the final boss but not mini bosses
        p1.AllReachable(ReachabilityProps(), allowMiniBossEnterGoingLeft: false, allowFinalBossEnterGoingLeft: true).Should().BeFalse();
        p1.AllReachable(ReachabilityProps(dropsMayBypassBosses: false)).Should().BeFalse();

        p1.AllReachable(ReachabilityProps(), allowMiniBossEnterGoingLeft: true, allowFinalBossEnterGoingLeft: true).Should().BeTrue();
        p1.AllReachable(ReachabilityProps(dropsMayBypassBosses: true)).Should().BeTrue();

        Palace p7 = BuildFinalBossDropBypassPalace(7);
        p7.AllReachable(ReachabilityProps()).Should().BeFalse();

        p7.AllReachable(ReachabilityProps(), allowMiniBossEnterGoingLeft: false, allowFinalBossEnterGoingLeft: true).Should().BeFalse();
        p7.AllReachable(ReachabilityProps(), allowMiniBossEnterGoingLeft: true, allowFinalBossEnterGoingLeft: true).Should().BeTrue();
        p7.AllReachable(ReachabilityProps(dropsMayBypassBosses: false)).Should().BeFalse();
    }

    [TestMethod]
    public void AllowMiniBossEnterGoingLeft_UnsolvablePalace_StillReturnsFalse()
    {
        Palace palace = BuildUnreachableBossPalace();
        palace.AllReachable(ReachabilityProps()).Should().BeFalse();
        palace.AllReachable(ReachabilityProps(), allowMiniBossEnterGoingLeft: true).Should().BeFalse();
    }

    [TestMethod]
    public void RequiredThunderbird_StillGatesTheBoss()
    {
        //The gate is enforced by RequiresThunderbird (a tree walk that treats the Thunderbird
        //room as a wall), not by AllReachable, so boss-entry leniency cannot bypass it.
        Palace gated = BuildThunderbirdGatePalace(tbirdGates: true);
        gated.RequiresThunderbird().Should().BeTrue();

        Palace sideBranch = BuildThunderbirdGatePalace(tbirdGates: false);
        sideBranch.RequiresThunderbird().Should().BeFalse();
    }

    #endregion
}
