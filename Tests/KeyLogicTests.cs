using System;
using System.Collections.Generic;
using Z2Randomizer.RandomizerCore;
using Z2Randomizer.RandomizerCore.Sidescroll;
using Random = Z2Randomizer.RandomizerCore.Primitives.Random;
using Z2Randomizer.RandomizerCore.Sidescroll.Palace;
using Z2Randomizer.RandomizerCore.Sidescroll.Room;

namespace Z2Randomizer.Tests;

[TestClass]
public class KeyLogicTests
{
    [TestMethod]
    [DataRow(KeyLogicOption.KEYS_PER_PALACE_SOLVABLE, false, false)]
    [DataRow(KeyLogicOption.KEYS_PER_PALACE_SOLVABLE, true, true)]
    [DataRow(KeyLogicOption.FAIRY_OR_MAGICKEY, false, false)]
    [DataRow(KeyLogicOption.FAIRY_OR_MAGICKEY, true, false)]
    public void SmallKeyValidationFollowsPalaceAndConfiguration(
        KeyLogicOption keyLogic, bool blockersAnywhere, bool validateP6)
    {
        var props = new RandomizerProperties
        {
            KeyLogic = keyLogic,
            BlockersAnywhere = blockersAnywhere,
        };
        for (int number = 1; number <= 5; number++)
        {
            Assert.AreEqual(keyLogic == KeyLogicOption.KEYS_PER_PALACE_SOLVABLE,
                props.RequiresSmallKeyValidation(number));
        }
        Assert.AreEqual(validateP6, props.RequiresSmallKeyValidation(6));
        Assert.IsFalse(props.RequiresSmallKeyValidation(7));
    }

    private static Room MakeRoom(string name, int keys = 0, int lockedDoors = 0, bool isEntrance = false, bool hasBoss = false)
    {
        List<byte> bytes =
        [
            0, 0x60, 0x0E, 0x08,   // header (length patched below)
            0x08, 0x44,            // a floor block so the room parses cleanly
        ];
        for (int i = 0; i < keys; i++)
        {
            // 3 byte item command with the small key collectable
            bytes.Add(0x82); bytes.Add(0x0F); bytes.Add((byte)Collectable.KEY);
        }
        for (int i = 0; i < lockedDoors; i++)
        {
            // 2 byte command whose tile is the locked door
            bytes.Add(0x83); bytes.Add(0x05);
        }
        bytes[0] = (byte)bytes.Count;
        return new Room
        {
            Name = name,
            Author = name,
            SideView = bytes.ToArray(),
            ItemPresenceBits = [0x0F],
            Enemies = [0x01],
            IsEntrance = isEntrance,
            Boss = hasBoss ? Boss.HORSEHEAD : Boss.NONE,
            LinkRequirements = Requirements.NONE,
        };
    }

    private static Palace MakePalace(params Room[] rooms)
    {
        Room entrance = rooms.First(room => room.IsEntrance);
        var palace = new Palace(1, false);
        palace.AllRooms.AddRange(rooms);
        palace.Entrance = entrance;
        palace.BossRoom = rooms.FirstOrDefault(room => room.Boss != Boss.NONE);
        return palace;
    }

     [TestMethod]
    public void PalaceWithoutLockedDoorsIsAlwaysSolvable()
    {
        var entrance = MakeRoom("E", keys: 0, isEntrance: true);
        var a = MakeRoom("A");
        entrance.Right = a;
        var palace = MakePalace(entrance, a);

        palace.SolveKeyLogic([], bossesDropKeys: false, startingKeys: 0, createKeys: true, new Random(0));
        Assert.IsTrue(palace.KeyLogicSolved);
    }

    [TestMethod]
    public void LinearChainWithKeysBetweenDoorsIsSolvable()
    {
        var entrance = MakeRoom("E", keys: 0, isEntrance: true);
        var a = MakeRoom("A", keys: 1, lockedDoors: 1);
        var b = MakeRoom("B", keys: 1, lockedDoors: 1);
        entrance.Left = a;
        a.Left = b;
        var palace = MakePalace(entrance, a, b);

        palace.SolveKeyLogic([], bossesDropKeys: false, startingKeys: 1, createKeys: true, new Random(0));
        Assert.IsTrue(palace.KeyLogicSolved);
    }

    [TestMethod]
    public void LinearChainWithTooFewKeysDeadlocks()
    {
        // Only one starting key, but the two doors in a row have no keys between them.
        var entrance = MakeRoom("E", keys: 0, isEntrance: true);
        var a = MakeRoom("A", keys: 0, lockedDoors: 1);
        var b = MakeRoom("B", keys: 5, lockedDoors: 1);
        entrance.Left = a;
        a.Left = b;
        var palace = MakePalace(entrance, a, b);

        palace.SolveKeyLogic([], bossesDropKeys: false, startingKeys: 1, createKeys: true, new Random(0));
        Assert.IsFalse(palace.KeyLogicSolved);
    }

    [TestMethod]
    public void StartingKeysDecideOutcome()
    {
        var entrance = MakeRoom("E", keys: 0, isEntrance: true);
        var a = MakeRoom("A", keys: 0, lockedDoors: 1);
        var b = MakeRoom("B", keys: 2, lockedDoors: 1);
        entrance.Left = a;
        a.Left = b;
        var palace = MakePalace(entrance, a, b);

        palace.SolveKeyLogic([], bossesDropKeys: false, startingKeys: 1, createKeys: true, new Random(0));
        Assert.IsFalse(palace.KeyLogicSolved);

        palace.SolveKeyLogic([], bossesDropKeys: false, startingKeys: 2, createKeys: true, new Random(0));
        Assert.IsTrue(palace.KeyLogicSolved);
    }

    [TestMethod]
    public void WorstCaseOrderingCanDeadlock()
    {
        // From the entrance there is a keyless door leading to another keyless door, and a door
        // leading to a treasure room. A player who opens the two keyless doors in a row runs out
        // of keys before reaching any treasure, so worst-case key usage is not solvable.
        var entrance = MakeRoom("E", keys: 0, isEntrance: true);
        var a = MakeRoom("A", keys: 0, lockedDoors: 1);
        var c = MakeRoom("C", keys: 5, lockedDoors: 1);
        var d = MakeRoom("D", keys: 0, lockedDoors: 1);
        entrance.Left = a;
        entrance.Right = c;
        a.Left = d;
        var palace = MakePalace(entrance, a, c, d);

        palace.SolveKeyLogic([], bossesDropKeys: false, startingKeys: 2, createKeys: true, new Random(0));
        Assert.IsFalse(palace.KeyLogicSolved);
    }

    [TestMethod]
    public void BranchingDoorsWithKeysOnEveryPathIsSolvable()
    {
        var entrance = MakeRoom("E", keys: 1, isEntrance: true);
        var a = MakeRoom("A", keys: 2, lockedDoors: 1);
        var b = MakeRoom("B", keys: 1, lockedDoors: 1);
        entrance.Left = b;
        entrance.Right = a;
        var palace = MakePalace(entrance, a, b);

        palace.SolveKeyLogic([], bossesDropKeys: false, startingKeys: 0, createKeys: true, new Random(0));
        Assert.IsTrue(palace.KeyLogicSolved);
    }

    [TestMethod]
    public void MultipleLockedDoorsInOneRoomCostMultipleKeys()
    {
        var entrance = MakeRoom("E", keys: 0, isEntrance: true);
        var d = MakeRoom("D", keys: 0, lockedDoors: 2);
        var a = MakeRoom("A", keys: 2, lockedDoors: 1);
        entrance.Left = d;
        d.Left = a;
        var palace = MakePalace(entrance, d, a);

        palace.SolveKeyLogic([], bossesDropKeys: false, startingKeys: 2, createKeys: true, new Random(0));
        Assert.IsFalse(palace.KeyLogicSolved);

        palace.SolveKeyLogic([], bossesDropKeys: false, startingKeys: 3, createKeys: true, new Random(0));
        Assert.IsTrue(palace.KeyLogicSolved);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ItemReachabilityUsesTheSameBossKeyPolicyAsGeneration(bool bossItem)
    {
        var entrance = MakeRoom("E", keys: bossItem ? 1 : 0, isEntrance: true);
        var boss = MakeRoom("Boss", hasBoss: true);
        var item = MakeRoom("Item", lockedDoors: 1);
        item.Collectable = Collectable.MAGIC_CONTAINER;
        item.LinkRequirements = new Requirements([RequirementType.KEY]);
        entrance.Right = boss;
        boss.Left = entrance;
        boss.Right = item;
        item.Left = boss;
        var palace = MakePalace(entrance, boss, item);
        palace.ItemRooms.Add(item);
        var props = new RandomizerProperties
        {
            KeyLogic = KeyLogicOption.KEYS_PER_PALACE_SOLVABLE,
            BossItem = bossItem,
        };

        // A randomized boss item needs a floor key; a vanilla boss supplies its own.
        Assert.IsTrue(new ReconstructedPalaceGenerator(System.Threading.CancellationToken.None).AddKeysForKeyLogic(props, palace, createKeys: true, r: new Random(0)));
        CollectionAssert.AreEqual(new[] { Collectable.MAGIC_CONTAINER },
            palace.GetGettableItems(props, new HashSet<RequirementType>(), false));
    }

    [TestMethod]
    public void BossDropsKeys()
    {
        // Two locked doors in a row, but the only keys are the starting key and the one the
        // boss drops. Whether the boss drops a key decides the outcome.
        var entrance = MakeRoom("E", keys: 0, isEntrance: true);
        var boss = MakeRoom("Boss", keys: 0, lockedDoors: 1, hasBoss: true);
        var after = MakeRoom("C", keys: 0, lockedDoors: 1);
        entrance.Down = boss;
        boss.Right = after;
        var palace = MakePalace(entrance, boss, after);

        palace.SolveKeyLogic([], bossesDropKeys: false, startingKeys: 1, createKeys: true, new Random(0));
        Assert.IsFalse(palace.KeyLogicSolved);

        palace.SolveKeyLogic([], bossesDropKeys: true, startingKeys: 1, createKeys: true, new Random(0));
        Assert.IsTrue(palace.KeyLogicSolved);
    }

    [TestMethod]
    [DataRow(true, 0, false)]
    [DataRow(true, 1, true)]
    [DataRow(false, 0, true)]
    public void ContinuingBossKeyRequiresAnAccessibleEntry(bool enterFromEast, int startingKeys, bool expected)
    {
        var entrance = MakeRoom("E", isEntrance: true);
        var boss = MakeRoom("Boss", hasBoss: true);
        boss.AdjustContinuingBossRoom();
        var after = MakeRoom("D", lockedDoors: 1);
        if (enterFromEast)
        {
            entrance.Left = boss;
            boss.Left = after;
        }
        else
        {
            entrance.Right = boss;
            boss.Right = after;
        }
        var palace = MakePalace(entrance, boss, after);

        Assert.AreEqual(expected, palace.SolveKeyLogic([], bossesDropKeys: true, startingKeys: startingKeys, createKeys: false, r: null));
    }

    [TestMethod]
    public void BossDropRespectsKeyRequirements()
    {
        var entrance = MakeRoom("E", isEntrance: true);
        var boss = MakeRoom("Boss", hasBoss: true);
        boss.LinkRequirements = new Requirements([], [],
            [new ComplexRequirement(RequirementTarget.KEY, [RequirementType.GLOVE], [])]);
        var after = MakeRoom("D", lockedDoors: 1);
        entrance.Right = boss;
        boss.Right = after;
        var palace = MakePalace(entrance, boss, after);

        Assert.IsFalse(palace.SolveKeyLogic([], bossesDropKeys: true, startingKeys: 0, createKeys: false, r: null));
        Assert.IsTrue(palace.SolveKeyLogic([RequirementType.GLOVE], bossesDropKeys: true, startingKeys: 0, createKeys: false, r: null));
    }

    //      D  E
    //      #2 |
    //      |  |
    //   W--b--J
    //   |  |  |
    //   A--C--F
    //
    // The elevator from E leads to J, so b is first entered from the east,
    // where its key is out of reach. The lower corridor gives access from the
    // south and west. The two doors in D require one more key than b drops.
    [TestMethod]
    public void BossKeyIsCountedOnceAcrossMultipleEntries()
    {
        var entrance = MakeRoom("E", isEntrance: true);
        var doorRoom = MakeRoom("D", lockedDoors: 2);
        var west = MakeRoom("W");
        var boss = MakeRoom("b", hasBoss: true);
        boss.AdjustContinuingBossRoom();
        var junction = MakeRoom("J");
        var lowerWest = MakeRoom("A");
        var lowerMiddle = MakeRoom("C");
        var lowerEast = MakeRoom("F");

        entrance.Down = junction;
        junction.Up = entrance;
        boss.Up = doorRoom;
        doorRoom.Down = boss;

        west.Right = boss;
        boss.Left = west;
        boss.Right = junction;
        junction.Left = boss;

        west.Down = lowerWest;
        lowerWest.Up = west;
        boss.Down = lowerMiddle;
        lowerMiddle.Up = boss;
        junction.Down = lowerEast;
        lowerEast.Up = junction;

        lowerWest.Right = lowerMiddle;
        lowerMiddle.Left = lowerWest;
        lowerMiddle.Right = lowerEast;
        lowerEast.Left = lowerMiddle;

        var palace = MakePalace(entrance, doorRoom, west, boss, junction, lowerWest, lowerMiddle, lowerEast);

        Assert.IsFalse(palace.SolveKeyLogic([], bossesDropKeys: true, startingKeys: 0, createKeys: false, r: null));
        Assert.IsTrue(palace.SolveKeyLogic([], bossesDropKeys: true, startingKeys: 1, createKeys: false, r: null));
    }

    [TestMethod]
    [DataRow(Direction.WEST, true)]
    [DataRow(Direction.NORTH, true)]
    [DataRow(Direction.SOUTH, true)]
    [DataRow(Direction.EAST, false)]
    public void LeavingAndReturningToBossUsesTheReturnEntry(Direction exit, bool expected)
    {
        var entrance = MakeRoom("E", isEntrance: true);
        var boss = MakeRoom("Boss", hasBoss: true);
        boss.AdjustContinuingBossRoom();
        var sideRoom = MakeRoom("Side");
        var door = MakeRoom("D", lockedDoors: 1);
        entrance.Left = boss;
        boss.Right = entrance;
        entrance.Up = door;
        switch (exit)
        {
            case Direction.WEST: boss.Left = sideRoom; sideRoom.Right = boss; break;
            case Direction.NORTH: boss.Up = sideRoom; sideRoom.Down = boss; break;
            case Direction.SOUTH: boss.Down = sideRoom; sideRoom.Up = boss; break;
            // The entrance already provides an east-side round trip.
        }
        var palace = MakePalace(entrance, boss, sideRoom, door);

        Assert.AreEqual(expected, palace.SolveKeyLogic([], bossesDropKeys: true, startingKeys: 0, createKeys: false, r: null));
    }

    [TestMethod]
    [DataRow(false, 1, false)]
    [DataRow(true, 0, false)]
    [DataRow(true, 1, true)]
    public void LockedBossDoorMustBePaidBeforeRoundTripCanRecoverKey(bool canReturn, int startingKeys, bool expected)
    {
        var entrance = MakeRoom("E", isEntrance: true);
        var boss = MakeRoom("Boss", hasBoss: true, lockedDoors: 1);
        boss.AdjustContinuingBossRoom();
        var sideRoom = MakeRoom("Side");
        var after = MakeRoom("D", lockedDoors: 1);
        entrance.Left = boss;
        boss.Right = entrance;
        boss.Left = sideRoom;
        if (canReturn)
        {
            sideRoom.Right = boss;
        }
        sideRoom.Left = after;
        var palace = MakePalace(entrance, boss, sideRoom, after);

        Assert.AreEqual(expected, palace.SolveKeyLogic([], bossesDropKeys: true, startingKeys: startingKeys, createKeys: false, r: null));
    }

    private static Room MakeKeyPlacementRoom(string name, bool isEntrance = false, int minorItems = 0)
    {
        var room = MakeRoom(name, isEntrance: isEntrance);
        // Flat floor with a left exit; each blue jar is on page zero.
        List<byte> bytes = [0, 0x60, 0x00, 0x08];
        for (int i = 0; i < minorItems; i++)
        {
            bytes.AddRange([0x82, 0x0F, (byte)Collectable.BLUE_JAR]);
        }
        bytes[0] = (byte)bytes.Count;
        room.SideView = bytes.ToArray();
        room.SetConnections([0, 0xFC, 0xFC, 0xFC]);
        return room;
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    public void KeyPlacementClonesMutableBuffers(int minorItems)
    {
        var entrance = MakeKeyPlacementRoom("E", isEntrance: true, minorItems: minorItems);
        // Floor placement must turn an initially clear presence bit on.
        if (minorItems == 0) entrance.ItemPresenceBits = [0];
        var door = MakeRoom("Door", lockedDoors: 1);
        entrance.Right = door;
        var palace = MakePalace(entrance, door);
        var sharedSideView = entrance.SideView;
        var sharedBits = entrance.ItemPresenceBits;
        var originalSideView = sharedSideView.ToArray();
        var originalBits = sharedBits.ToArray();

        Assert.IsTrue(palace.SolveKeyLogic([], false, 0, true, new Random(0)));
        Assert.AreEqual(1, entrance.Keys([], false));
        Assert.AreNotSame(sharedSideView, entrance.SideView);
        Assert.AreNotSame(sharedBits, entrance.ItemPresenceBits);
        CollectionAssert.AreEqual(originalSideView, sharedSideView);
        CollectionAssert.AreEqual(originalBits, sharedBits);
        Assert.IsTrue(palace.SolveKeyLogic([], false, 0, false, null));
    }

    //      E
    //      |
    //   A#-J-#B
    //
    // The player starts with one key, and J has two jars on separate pages.
    // A costs one key and gives one back. B costs two keys.
    // The first new key makes B affordable, but opening B first leaves no key for A.
    [TestMethod]
    public void CreatedKeysMustAlsoCoverNewlyAffordableDoorOrders()
    {
        var entrance = MakeRoom("E", isEntrance: true);
        var junction = MakeRoom("J");
        var sideview = new SideviewEditable<PalaceObject>(junction.SideView);
        sideview.Commands.Add(SideviewMapCommand<PalaceObject>.CreateCollectable(2, 8, Collectable.BLUE_JAR));
        sideview.Commands.Add(SideviewMapCommand<PalaceObject>.CreateCollectable(18, 8, Collectable.BLUE_JAR));
        junction.SideView = sideview.Finalize();

        var oneKeyDoor = MakeRoom("A", keys: 1, lockedDoors: 1);
        var twoKeyDoor = MakeRoom("B", lockedDoors: 2);

        entrance.Down = junction;
        junction.Up = entrance;
        junction.Left = oneKeyDoor;
        oneKeyDoor.Right = junction;
        junction.Right = twoKeyDoor;
        twoKeyDoor.Left = junction;
        var palace = MakePalace(entrance, junction, oneKeyDoor, twoKeyDoor);

        Assert.IsTrue(palace.SolveKeyLogic([], false, 1, true, new Random(0)));
        Assert.AreEqual(2, junction.Keys([], bossesDropKeys: false));
        Assert.IsTrue(palace.SolveKeyLogic([], false, 1, false, null));
    }

    [TestMethod]
    public void FullInventoryCannotSatisfyOutOfLogic()
    {
        Assert.IsFalse(RequirementTypeExtensions.ALL.Contains(RequirementType.OUT_OF_LOGIC));
        foreach (var requirement in Enum.GetValues<RequirementType>().Where(r => r != RequirementType.OUT_OF_LOGIC))
        {
            Assert.IsTrue(RequirementTypeExtensions.ALL.Contains(requirement), $"Missing {requirement}");
        }
        Assert.IsFalse(new Requirements([RequirementType.OUT_OF_LOGIC]).AreSatisfiedBy(RequirementTypeExtensions.ALL));
    }

    [TestMethod]
    public void GenerationDoesNotRelyOnOutOfLogicKeys()
    {
        var entrance = MakeKeyPlacementRoom("E", isEntrance: true, minorItems: 1);
        var inaccessibleKey = MakeRoom("Out of logic key", keys: 1);
        inaccessibleKey.LinkRequirements = new Requirements([], [],
            [new ComplexRequirement(RequirementTarget.KEY, [RequirementType.OUT_OF_LOGIC], [], [])]);
        var door = MakeRoom("Door", lockedDoors: 1);
        entrance.Right = inaccessibleKey;
        inaccessibleKey.Right = door;
        var palace = MakePalace(entrance, inaccessibleKey, door);
        var props = new RandomizerProperties { KeyLogic = KeyLogicOption.KEYS_PER_PALACE_SOLVABLE, BossItem = false };
        var generator = new ReconstructedPalaceGenerator(System.Threading.CancellationToken.None);

        Assert.IsTrue(generator.AddKeysForKeyLogic(props, palace, createKeys: true, r: new Random(0)));
        Assert.AreEqual(1, entrance.Keys([], false));
        Assert.IsTrue(generator.AddKeysForKeyLogic(props, palace, createKeys: false, r: new Random(0)));
    }

    [TestMethod]
    public void ValidateKeyLogicHonorsCreateKeys()
    {
        var entrance = MakeKeyPlacementRoom("E", isEntrance: true, minorItems: 1);
        var door = MakeRoom("Door", lockedDoors: 1);
        entrance.Right = door;
        var palace = MakePalace(entrance, door);
        var props = new RandomizerProperties { KeyLogic = KeyLogicOption.KEYS_PER_PALACE_SOLVABLE, BossItem = false };
        var generator = new ReconstructedPalaceGenerator(System.Threading.CancellationToken.None);
        var originalSideView = entrance.SideView;
        var originalBits = entrance.ItemPresenceBits;

        Assert.IsFalse(generator.AddKeysForKeyLogic(props, palace, createKeys: false, r: new Random(0)));
        Assert.AreSame(originalSideView, entrance.SideView);
        Assert.AreSame(originalBits, entrance.ItemPresenceBits);
        Assert.AreEqual(0, entrance.Keys([], false));
        Assert.IsTrue(generator.AddKeysForKeyLogic(props, palace, createKeys: true, r: new Random(0)));
        Assert.AreEqual(1, entrance.Keys([], false));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void KeySolverReservesPagesFromEnemyLayoutAlternatives(bool shufflePalaceEnemies)
    {
        var entrance = MakeKeyPlacementRoom("E", isEntrance: true);
        entrance.TargetPalaceNumber = 1;
        entrance.EnemyShuffle = new RoomEnemyLayout(
            [new RoomEnemyChoice([[], [new RoomEnemySelection(7, 9, null, "STRIKE_FOR_RED_JAR", [], null)]])]);
        var door = MakeRoom("Door", lockedDoors: 1);
        entrance.Right = door;
        var palace = MakePalace(entrance, door);
        var props = new RandomizerProperties
        {
            KeyLogic = KeyLogicOption.KEYS_PER_PALACE_SOLVABLE,
            BossItem = false,
            ShufflePalaceEnemies = shufflePalaceEnemies,
        };
        var generator = new ReconstructedPalaceGenerator(System.Threading.CancellationToken.None);

        Assert.IsFalse(generator.AddKeysForKeyLogic(props, palace, createKeys: true, r: new Random(0)));
        Assert.IsNull(entrance.GeneratedEnemies);
    }

    [TestMethod]
    public void TransmutationAcrossRoomsPrecedesFloorPlacement()
    {
        // Try several shuffles so either room can be considered first.
        for (int seed = 0; seed < 12; seed++)
        {
            var entrance = MakeKeyPlacementRoom("E", isEntrance: true);
            var jars = MakeKeyPlacementRoom("Jars", minorItems: 2);
            var door = MakeRoom("D", lockedDoors: 2);
            entrance.Right = jars;
            entrance.Up = door;
            var palace = MakePalace(entrance, jars, door);
            var originalEntrance = entrance.SideView.ToArray();

            Assert.IsTrue(palace.SolveKeyLogic([], bossesDropKeys: false, startingKeys: 0, createKeys: true, r: new Random(seed)));
            Assert.AreEqual(2, jars.Keys([], false));
            CollectionAssert.AreEqual(originalEntrance, entrance.SideView);
        }
    }

    [TestMethod]
    public void FloorPlacementIsUsedAfterTransmutationRunsOut()
    {
        var entrance = MakeKeyPlacementRoom("E", isEntrance: true);
        var jars = MakeKeyPlacementRoom("Jars", minorItems: 1);
        var door = MakeRoom("D", lockedDoors: 2);
        entrance.Right = jars;
        entrance.Up = door;
        var palace = MakePalace(entrance, jars, door);

        Assert.IsTrue(palace.SolveKeyLogic([], bossesDropKeys: false, startingKeys: 0, createKeys: true, r: new Random(0)));
        Assert.AreEqual(1, jars.Keys([], false));
        Assert.AreEqual(1, entrance.Keys([], false));
    }

    [TestMethod]
    public void KeyPlacementSkipsMinibossRooms()
    {
        var entrance = MakeKeyPlacementRoom("E", isEntrance: true);
        var miniboss = MakeKeyPlacementRoom("Miniboss");
        miniboss.Boss = Boss.HORSEHEAD;
        miniboss.SideView = [9, 0x60, 0, 0x08, 0xE2, 0, 0x82, 0x0F, (byte)Collectable.BLUE_JAR];
        Assert.IsFalse(miniboss.TryTransmuteMinorItemToKey(new Random(0)));
        Assert.IsFalse(miniboss.TryAddKeyOnFloor());

        var door = MakeRoom("Door", lockedDoors: 1);
        entrance.Right = miniboss;
        entrance.Up = door;
        var palace = MakePalace(entrance, miniboss, door);

        Assert.IsTrue(palace.SolveKeyLogic([], bossesDropKeys: false, startingKeys: 0, createKeys: true, r: new Random(0)));
        Assert.AreEqual(1, entrance.Keys([], false));
        Assert.AreEqual(0, miniboss.Keys([], false));
    }

    [TestMethod]
    public void KeyTargetRequirementPreventsBothKindsOfKeyCreation()
    {
        var jars = MakeKeyPlacementRoom("Jars", minorItems: 1);
        var floor = MakeKeyPlacementRoom("Floor", isEntrance: true);
        foreach (var room in new[] { jars, floor })
        {
            // This requirement is satisfied and only applies to one entry; placement
            // must still skip the entire room.
            room.LinkRequirements = new Requirements([], [],
                [new ComplexRequirement(RequirementTarget.KEY, [RequirementType.GLOVE], [],
                    [new RequirementRoute([Direction.EAST], null)])]);
            var original = room.SideView.ToArray();
            Assert.IsFalse(room.TryTransmuteMinorItemToKey(new Random(0)));
            Assert.IsFalse(room.TryAddKeyOnFloor());
            CollectionAssert.AreEqual(original, room.SideView);
        }
        floor.Right = jars;
        var door = MakeRoom("D", lockedDoors: 1);
        floor.Up = door;
        var palace = MakePalace(floor, jars, door);
        Assert.IsFalse(palace.SolveKeyLogic([RequirementType.GLOVE], bossesDropKeys: false, startingKeys: 0, createKeys: true, r: new Random(0)));
    }

    [TestMethod]
    public void FloorKeyInDmInPalacesM15IsPlacedOnTheBridge()
    {
        var rooms = TestRoomFiles.LoadNonVanillaRooms();
        var room = rooms.GetRoomByName("dmInPalaces M15");
        Assert.IsNotNull(room);

        Assert.IsTrue(room.TryAddKeyOnFloor());

        var sideview = new SideviewEditable<PalaceObject>(room.SideView);
        var key = sideview.Commands.Single(command => command.IsItem(Collectable.KEY));
        Assert.AreEqual(5, key.AbsX);
        Assert.AreEqual(8, key.Y);
        Assert.IsTrue(room.GetItemBit(key.Page));
    }

    [TestMethod]
    public void FloorKeyFromSecondaryExitIsWrittenToThePrimarySideview()
    {
        var rooms = TestRoomFiles.LoadNonVanillaRooms();
        var primary = new Room(rooms.GetRoomByName("dmInPalaces M15")!) { ItemPresenceBits = [0] };
        primary.LinkedRoomName = "Secondary";
        var secondary = new Room("""
            {"name":"Secondary","author":"Test","enabled":false,"linkedRoomName":"dmInPalaces M15","connections":"1000"}
            """);
        primary.LinkedRoom = secondary;
        secondary.LinkedRoom = primary;

        Assert.IsTrue(secondary.TryAddKeyOnFloor());

        Assert.IsEmpty(secondary.SideView);
        Assert.IsEmpty(secondary.ItemPresenceBits);
        Assert.IsTrue(primary.GetItemBit(0));
        Assert.AreEqual(1, secondary.CountSmallKeys());
        var sideview = new SideviewEditable<PalaceObject>(primary.SideView);
        Assert.AreEqual(5, sideview.Commands.Single(command => command.IsItem(Collectable.KEY)).AbsX);
        primary.SetItemBit(0, false);
        Assert.AreEqual(0, secondary.CountSmallKeys());
    }

    [TestMethod]
    [DataRow("dmInPalaces M5")]
    [DataRow("winterSolstice M10")]
    public void FloorKeysUsePlatformsOnBothSidesOfRoom(string roomName)
    {
        var rooms = TestRoomFiles.LoadNonVanillaRooms();
        var room = rooms.GetRoomByName(roomName);
        Assert.IsNotNull(room);

        Assert.IsTrue(room.TryAddKeyOnFloor(), "Left key placement failed.");
        Assert.IsTrue(room.TryAddKeyOnFloor(), "Right key placement failed.");

        var sideview = new SideviewEditable<PalaceObject>(room.SideView);
        var keyPositions = sideview.Commands
            .Where(command => command.IsItem(Collectable.KEY))
            .Select(command => (command.AbsX, command.Y))
            .ToArray();

        CollectionAssert.AreEqual(new[] { (5, 7), (58, 7) }, keyPositions);
        Assert.AreEqual(2, room.Keys([], bossesDropKeys: false));
    }

    [TestMethod]
    public void FloorKeyCannotBeAddedInWinterSolstice2M2()
    {
        var rooms = TestRoomFiles.LoadNonVanillaRooms();
        var room = rooms.GetRoomByName("winterSolstice 2 M2");
        Assert.IsNotNull(room);
        Assert.IsFalse(room.HasLeftExit);
        Assert.IsTrue(room.HasRightExit);

        var grid = new SideviewEditable<PalaceObject>(room.SideView).CreateSolidGrid();
        Assert.AreEqual(9, SolidGridHelper.FindFloor(grid, 5, 10, 1, 1));
        Assert.AreEqual(0, SolidGridHelper.FindFloor(grid, 58, 10, 1, 1));

        byte[] originalSideView = room.SideView.ToArray();
        byte originalItemBits = room.ItemPresenceBits[0];
        Assert.IsFalse(room.TryAddKeyOnFloor());
        CollectionAssert.AreEqual(originalSideView, room.SideView);
        Assert.AreEqual(originalItemBits, room.ItemPresenceBits[0]);
    }

    [TestMethod]
    public void FloorKeyIsNotPlacedOverUnbridgedLava()
    {
        var room = MakeKeyPlacementRoom("Lava");
        room.SideView = Convert.FromHexString("08600308D400F01F");
        var originalSideView = room.SideView;
        byte originalItemBits = room.ItemPresenceBits[0];

        Assert.IsFalse(room.TryAddKeyOnFloor());
        Assert.AreSame(originalSideView, room.SideView);
        Assert.AreEqual(originalItemBits, room.ItemPresenceBits[0]);
    }

    [TestMethod]
    public void NoKeyTransformStillAllowsFloorPlacement()
    {
        var room = MakeKeyPlacementRoom("E", isEntrance: true);
        room.Tags.Add("NoKeyTransform");
        Assert.IsFalse(room.TryTransmuteMinorItemToKey(new Random(0)));
        Assert.IsTrue(room.TryAddKeyOnFloor());
    }

    [TestMethod]
    public void RequirementsGateWhetherKeysAreFindable()
    {
        var entrance = MakeRoom("E", keys: 1, isEntrance: true);
        var h = MakeRoom("H");
        var b = MakeRoom("B", keys: 1, lockedDoors: 1);
        var a = MakeRoom("A", keys: 2, lockedDoors: 1);
        h.LinkRequirements = new Requirements([RequirementType.JUMP]);
        entrance.Left = b;
        entrance.Right = h;
        h.Right = a;
        var palace = MakePalace(entrance, h, b, a);

        // Without JUMP the treasure room is unreachable, so its door can never be paid for.
        palace.SolveKeyLogic([], bossesDropKeys: false, startingKeys: 0, createKeys: true, new Random(0));
        Assert.IsFalse(palace.KeyLogicSolved);
        // With JUMP (and its implicit 2-container requirement) both branches are reachable.
        var withJump = new HashSet<RequirementType> { RequirementType.JUMP, RequirementType.TWO_CONTAINERS };
        palace.SolveKeyLogic(withJump, bossesDropKeys: false, startingKeys: 0, createKeys: true, new Random(0));
        Assert.IsTrue(palace.KeyLogicSolved);
    }

    //   North entry          East entry
    //
    //      E                   E
    //      |                   |
    //   A--D#-X          A--D#-X
    //
    // # marks the locked door on D's east side. From the north, the player
    // can reach the key in A through D's west exit and then open the door.
    [TestMethod]
    [DataRow(Direction.NORTH, true)]
    [DataRow(Direction.EAST, false)]
    public void LockedRoomFreeExitDependsOnEntryDirection(Direction enterFrom, bool expected)
    {
        var entrance = MakeRoom("E", isEntrance: true);
        var doorRoom = MakeRoom("D", lockedDoors: 1);
        doorRoom.LinkRequirements = EastGateComplexRequirements(RequirementType.KEY);
        var keyRoom = MakeRoom("A", keys: 1);
        var eastRoom = MakeRoom("X");

        Room elevatorExit = enterFrom == Direction.EAST ? eastRoom : doorRoom;
        entrance.Down = elevatorExit;
        elevatorExit.Up = entrance;
        doorRoom.Left = keyRoom;
        keyRoom.Right = doorRoom;
        doorRoom.Right = eastRoom;
        eastRoom.Left = doorRoom;
        var palace = MakePalace(entrance, doorRoom, keyRoom, eastRoom);

        Assert.AreEqual(expected, palace.SolveKeyLogic([], bossesDropKeys: false, startingKeys: 0, createKeys: false, r: null));
    }

    [TestMethod]
    public void PalaceLayoutShowsKeysAndLocksOnTheExitingRoomsSide()
    {
        var entrance = PlaceRoom(MakeRoom("E", isEntrance: true), 3, 1, Direction.SOUTH);
        var upperRoom = PlaceRoom(MakeRoom("G", lockedDoors: 1), 0, 1, Direction.SOUTH);
        var corridorStart = PlaceRoom(MakeRoom("H", lockedDoors: 1), 0, 0, Direction.NORTH, Direction.EAST);
        corridorStart.LinkRequirements = KeyGatedExits(Direction.NORTH);
        var keyRoom = PlaceRoom(MakeRoom("A", keys: 1, lockedDoors: 1), 1, 0, Direction.WEST, Direction.EAST);
        keyRoom.LinkRequirements = EastGateComplexRequirements(RequirementType.KEY);
        var corridor = PlaceRoom(MakeRoom("C", keys: 1), 2, 0, Direction.WEST, Direction.EAST);
        corridor.ItemPresenceBits = [0];
        var dropRoom = PlaceRoom(MakeRoom("D", lockedDoors: 1), 3, 0, Direction.NORTH, Direction.WEST, Direction.SOUTH);
        dropRoom.LinkRequirements = KeyGatedExits(Direction.WEST, Direction.SOUTH);
        dropRoom.HasDrop = true;
        var landing = PlaceRoom(MakeRoom("L"), 3, -1, Direction.EAST);
        var boss = PlaceRoom(MakeRoom("B", keys: 1, hasBoss: true), 4, -1, Direction.WEST);
        boss.IsBossRoom = true;
        var palace = MakePalace(entrance, upperRoom, corridorStart, keyRoom, corridor, dropRoom, landing, boss);

        string[] map = palace.GetLayoutDebug(PalaceStyle.TOWER, includeCoordinateGrid: false)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Skip(1)
            .Select(line => line.TrimEnd())
            .Where(line => line.Length > 0)
            .ToArray();
        int margin = map.Min(line => line.Length - line.TrimStart().Length);

        CollectionAssert.AreEqual(
            new[]
            {
                "X        E",
                "#        |",
                "#        |",
                "X--K#-X-#X",
                "         #",
                "         v",
                "         X--B",
            },
            map.Select(line => line[margin..]).ToArray());

        static Room PlaceRoom(Room room, int x, int y, params Direction[] exits)
        {
            room.coords = new(x, y);
            room.SetConnections([
                exits.Contains(Direction.WEST) ? (byte)0 : (byte)0xFC,
                exits.Contains(Direction.SOUTH) ? (byte)0 : (byte)0xFC,
                exits.Contains(Direction.NORTH) ? (byte)0 : (byte)0xFC,
                exits.Contains(Direction.EAST) ? (byte)0 : (byte)0xFC,
            ]);
            return room;
        }

        static Requirements KeyGatedExits(params Direction[] exits) => new([], [],
            [new ComplexRequirement(RequirementTarget.EXIT, [RequirementType.KEY], [],
                [new RequirementRoute(null, exits)])]);
    }

    [TestMethod]
    public void KeyGatedExitStillCostsASmallKey()
    {
        // The door room's only exit is gated by a KEY requirement and there are no other ways in.
        // Without a small key the player is stuck; with one, opening the door lets them through.
        var entrance = MakeRoom("E", keys: 0, isEntrance: true);
        var d = MakeRoom("D", keys: 0, lockedDoors: 1);
        d.LinkRequirements = EastGateComplexRequirements(RequirementType.KEY);
        var a = MakeRoom("A");
        entrance.Right = d;
        d.Right = a;
        var palace = MakePalace(entrance, d, a);

        palace.SolveKeyLogic([], bossesDropKeys: false, startingKeys: 0, createKeys: true, new Random(0));
        Assert.IsFalse(palace.KeyLogicSolved);

        palace.SolveKeyLogic([], bossesDropKeys: false, startingKeys: 1, createKeys: true, new Random(0));
        Assert.IsTrue(palace.KeyLogicSolved);
    }

    [TestMethod]
    public void ComplexRequirementsWithoutKeyDoNotFreeExits()
    {
        // A locked-door room whose complex requirements contain no KEY requirement is still a hard
        // barrier: no carried requirement opens it without spending a small key on the door.
        var entrance = MakeRoom("E", keys: 0, isEntrance: true);
        var d = MakeRoom("D", keys: 0, lockedDoors: 1);
        d.LinkRequirements = EastGateComplexRequirements(RequirementType.GLOVE);
        var a = MakeRoom("A", keys: 1);
        entrance.Right = d;
        d.Right = a;
        var palace = MakePalace(entrance, d, a);

        palace.SolveKeyLogic([], bossesDropKeys: false, startingKeys: 0, createKeys: true, new Random(0));
        Assert.IsFalse(palace.KeyLogicSolved);

        palace.SolveKeyLogic([RequirementType.GLOVE], bossesDropKeys: false, startingKeys: 0, createKeys: true, new Random(0));
        Assert.IsFalse(palace.KeyLogicSolved);
    }

    [TestMethod]
    public void MagicKeyDoesNotStandInForSmallKey()
    {
        // The magic key must not stand in for a small key: this check confirms the palace is
        // solvable with the keys found within it, not by leaning on the magic key.
        var entrance = MakeRoom("E", keys: 0, isEntrance: true);
        var d = MakeRoom("D", keys: 0, lockedDoors: 1);
        var a = MakeRoom("A");
        entrance.Right = d;
        d.Right = a;
        var palace = MakePalace(entrance, d, a);

        palace.SolveKeyLogic([RequirementType.MAGIC_KEY], bossesDropKeys: false, startingKeys: 0, createKeys: true, new Random(0));
        Assert.IsFalse(palace.KeyLogicSolved);

        palace.SolveKeyLogic([RequirementType.MAGIC_KEY], bossesDropKeys: false, startingKeys: 1, createKeys: true, new Random(0));
        Assert.IsTrue(palace.KeyLogicSolved);
    }

    [TestMethod]
    public void MagicKeyCollectableMapsToMagicKeyRequirement()
    {
        Assert.AreEqual(RequirementType.MAGIC_KEY, Collectable.MAGIC_KEY.AsRequirement());
    }

    [TestMethod]
    public void SmallKeyCollectableIsNotARequireable()
    {
        Assert.IsNull(Collectable.KEY.AsRequirement());
    }

    [TestMethod]
    public void MagicKeyRequirementMapsBackToItsCollectable()
    {
        Assert.AreEqual(Collectable.MAGIC_KEY, RequirementType.MAGIC_KEY.AsCollectable());
    }

    [TestMethod]
    public void LockedDoorsOnlyCountsDoorsOnPagesWithItemBitSet()
    {
        // Create a room with a locked door on page 3
        var room = MakeRoom("triforceOfCourage M12");
        room.SideView = Convert.FromHexString("24600E08D20892737473F01F5473543FF81F583FD808F01FD808507374739473D60E8005");
        room.ItemPresenceBits = [0x0F];
        // The locked door should be counted since page 3 has item bit set
        Assert.IsTrue(room.GetItemBit(3));
        Assert.AreEqual(1, room.LockedDoors());

        // Now clear the item bit for page 3
        room.ItemPresenceBits = [0x0E];
        Assert.IsFalse(room.GetItemBit(3));
        Assert.AreEqual(0, room.LockedDoors());
        
        // Clear all item bits
        room.ItemPresenceBits = [0x00];
        Assert.IsFalse(room.GetItemBit(3));
        Assert.AreEqual(0, room.LockedDoors());
    }

    [TestMethod]
    public void SmallKeyRequirementIsNotACollectable()
    {
        Assert.IsNull(RequirementType.KEY.AsCollectable());
    }

    [TestMethod]
    public void DefaultPalaceRequirementsAreSatisfiedByFairyOrMagicKey()
    {
        Requirements requirements = Requirements.DEFAULT_PALACE_REQUIREMENTS;

        // FAIRY carries an implicit FOUR_CONTAINERS requirement, hence the extra requireable.
        Assert.IsTrue(requirements.AreSatisfiedBy([RequirementType.FAIRY, RequirementType.FOUR_CONTAINERS]));
        Assert.IsFalse(requirements.AreSatisfiedBy([RequirementType.FAIRY]));
        Assert.IsTrue(requirements.AreSatisfiedBy([RequirementType.MAGIC_KEY]));
        Assert.IsFalse(requirements.AreSatisfiedBy([RequirementType.KEY]));
        Assert.IsFalse(requirements.AreSatisfiedBy(new HashSet<RequirementType>()));
    }

    [TestMethod]
    public void MagicKeyGatedAccessIsNotSatisfiedByASmallKey()
    {
        // Mirrors P6's AccessRequirements under KEYS_PER_PALACE_SOLVABLE.
        Requirements magicKeyGate = new([RequirementType.MAGIC_KEY]);

        Assert.IsTrue(magicKeyGate.AreSatisfiedBy([RequirementType.MAGIC_KEY]));
        Assert.IsFalse(magicKeyGate.AreSatisfiedBy([RequirementType.KEY]));
        Assert.IsFalse(magicKeyGate.AreSatisfiedBy(new HashSet<RequirementType>()));
    }

    private static Requirements EastGateComplexRequirements(params RequirementType[] individual)
    {
        return new Requirements(
            [],
            [],
            [
                new ComplexRequirement(
                    RequirementTarget.EXIT,
                    individual,
                    [],
                    [new RequirementRoute([Direction.EAST], []), new RequirementRoute([], [Direction.EAST])]),
            ]);
    }
}

/// <summary>Checks key placement against room geometry loaded from a vanilla Zelda II ROM.</summary>
[TestClass]
[TestCategory("RequiresVanillaRom")]
public class FloorKeyTests
{
    [TestMethod]
    public void FloorKeyInVanillaP2M32IsPlacedOnTheRight()
    {
        var rooms = TestRoomFiles.LoadBundledWithBaseRom();
        var room = rooms.GetRoomByName("Vanilla P2 M32");
        Assert.IsNotNull(room);

        Assert.IsTrue(room.TryAddKeyOnFloor());

        var sideview = new SideviewEditable<PalaceObject>(room.SideView);
        var key = sideview.Commands.Single(command => command.IsItem(Collectable.KEY));
        Assert.AreEqual(58, key.AbsX);
        Assert.AreEqual(9, key.Y);
        Assert.IsTrue(room.GetItemBit(3));
        Assert.IsTrue(sideview.Commands.Any(command => command.Page == 0 && command.IsItem(Collectable.MEDIUM_BAG)));
    }
}
