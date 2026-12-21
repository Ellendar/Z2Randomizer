using Z2Randomizer.RandomizerCore;
using Z2Randomizer.RandomizerCore.Enemy;
using Z2Randomizer.RandomizerCore.Sidescroll.Palace;
using Z2Randomizer.RandomizerCore.Sidescroll.Room;
using Random = Z2Randomizer.RandomizerCore.Primitives.Random;

namespace Z2Randomizer.Tests;

[TestClass]
public class RoomEnemyTests
{
    [TestMethod]
    [DataRow(1, false)]
    [DataRow(1, true)]
    [DataRow(2, false)]
    [DataRow(2, true)]
    [DataRow(5, false)]
    [DataRow(5, true)]
    public void CompatiblePalacePreservesHorseheadItemRoomEnemyPositions(int palace, bool shuffled)
    {
        var room = CreateRoom(1, "0549047A60", hasBoss: true, hasItem: true);
        room.FinalPalaceNumber = palace;

        PlaceEnemies(room, shuffled);

        var original = new EnemiesEditable<EnemiesPalace125>(room.Enemies!).Enemies;
        var placed = new EnemiesEditable<EnemiesPalace125>(room.GeneratedEnemies!.Bytes).Enemies;
        CollectionAssert.AreEqual(original.Select(enemy => (enemy.X, enemy.Y)).ToArray(),
            placed.Select(enemy => (enemy.X, enemy.Y)).ToArray());
        Assert.AreEqual(EnemiesPalace125.HORSEHEAD, placed[1].Id);
    }

    [TestMethod]
    [DataRow("leftOpenItemRooms M39", 1)]
    [DataRow("leftOpenItemRooms M39", 2)]
    [DataRow("leftOpenItemRooms M39", 5)]
    [DataRow("leftOpenItemRooms M13", 1)]
    [DataRow("leftOpenItemRooms M13", 2)]
    [DataRow("leftOpenItemRooms M13", 5)]
    [DataRow("Outside rebo with left/right ceilings item room Horsehead", 1)]
    [DataRow("Outside rebo with left/right ceilings item room Horsehead", 2)]
    [DataRow("Outside rebo with left/right ceilings item room Horsehead", 5)]
    public void BundledHorseheadItemRoomPreservesPositionInCompatiblePalaces(string name, int palace)
    {
        var definition = TestRoomFiles.LoadNonVanillaRooms().GetRoomByName(name);
        Assert.IsNotNull(definition);
        var room = new Room(definition) { FinalPalaceNumber = palace };
        Assert.AreEqual(Boss.HORSEHEAD, room.Boss);
        Assert.IsTrue(room.HasItem);
        byte[] expected = [3, 0x6C, 0x60];
        CollectionAssert.AreEqual(expected, room.Enemies);
        PlaceEnemies(room);

        CollectionAssert.AreEqual(expected, room.GeneratedEnemies!.Bytes);
    }

    [TestMethod]
    [DataRow(3, "035A4A", false)]
    [DataRow(4, "037B62", true)]
    public void ExactPalaceMatchPreservesEnemyIdsAndPositions(int palaceNumber, string enemies, bool hardCarock)
    {
        var room = CreateRoom(palaceNumber, enemies);
        var expected = room.Enemies!.ToArray();
        PlaceEnemies(room, hardBosses: hardCarock);

        CollectionAssert.AreEqual(expected, room.GeneratedEnemies!.Bytes);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CrossPalaceRoomStillConvertsTheP125GeneratorToAP346Generator(bool hasItem)
    {
        var room = CreateRoom(1, "035A4A", hasItem: hasItem);
        room.FinalPalaceNumber = 3;
        PlaceEnemies(room);

        CollectionAssert.AreEqual(new byte[] { 3, 0x5A, 0x4F }, room.GeneratedEnemies!.Bytes);
        CollectionAssert.AreEqual(new byte[] { 3, 0x5A, 0x4A }, room.Enemies);
    }

    [TestMethod]
    [DataRow(false, "037B62")]
    [DataRow(true, "036C62")]
    public void CrossPalaceCarockPlacementUsesHardBosses(bool hardBosses, string expected)
    {
        var room = CreateRoom(4, "037B62");
        room.Boss = Boss.CAROCK;
        room.FinalPalaceNumber = 3;

        PlaceEnemies(room, hardBosses: hardBosses);

        Assert.AreEqual(expected, Convert.ToHexString(room.GeneratedEnemies!.Bytes));
        Assert.AreEqual("037B62", Convert.ToHexString(room.Enemies!));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void LegacyRoomsStoreTheirPlacedEnemiesAndPreserveTheOriginalBytes(bool shuffle)
    {
        var room = CreateRoom(1, "037904");
        var palace = new Palace(1, false);
        palace.AllRooms.Add(room);
        var props = new RandomizerProperties
        {
            ShufflePalaceEnemies = shuffle,
            MixLargeAndSmallEnemies = false,
            GeneratorsAlwaysMatch = false,
            NoDuplicateRooms = false
        };
        var random = new Random(0);
        Assert.IsNull(room.GeneratedEnemies);

        palace.RandomizeEnemies(props, random);

        Assert.IsNotNull(room.GeneratedEnemies);
        Assert.IsFalse(room.GeneratedEnemies.UsesComplexShuffle);
        CollectionAssert.AreEqual(new byte[] { 3, 0x79, 0x04 }, room.Enemies);
        Assert.AreEqual(!shuffle, room.Enemies.AsSpan().SequenceEqual(room.GeneratedEnemies.Bytes));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void EnemyDuplicateRetriesUseTheirOwnLimitAndRequireMatchingSideviews(bool sameSideview)
    {
        var palace = new Palace(1, false);
        palace.AllRooms.AddRange(Enumerable.Range(0, 10).Select(_ => CreateRoom(1, "01")));
        var first = CreateRoom(1, "037904");
        var second = CreateRoom(1, "037904");
        if (!sameSideview) { second.SideView = [4, 0x60, 0x0F, 0x09]; }
        palace.AllRooms.AddRange([first, second]);

        ShuffleEnemies(noDuplicates: false);
        CollectionAssert.AreEqual(first.GeneratedEnemies!.Bytes, second.GeneratedEnemies!.Bytes);

        ShuffleEnemies(noDuplicates: true);
        Assert.AreEqual(!sameSideview, first.GeneratedEnemies!.Bytes.AsSpan().SequenceEqual(second.GeneratedEnemies!.Bytes));

        void ShuffleEnemies(bool noDuplicates) => palace.RandomizeEnemies(new RandomizerProperties
        {
            ShufflePalaceEnemies = true,
            MixLargeAndSmallEnemies = false,
            GeneratorsAlwaysMatch = false,
            NoDuplicateRooms = noDuplicates,
        }, new Random(1));
    }

    [TestMethod]
    [DataRow(13, true)]
    [DataRow(14, false)]
    public void KingBotPlacementRequiresItsFullWidth(int x, bool fits)
    {
        var room = CreateRoom(7, "01");
        var enemy = new Enemy<EnemiesGreatPalace>([0, 0]) { X = x, Y = 6, Id = EnemiesGreatPalace.KING_BOT };
        var grid = new bool[16, 13];

        Assert.AreEqual(fits, PalaceEnemyShuffler.PositionKingBot(ref enemy, room, grid));
    }

    private static void PlaceEnemies(Room room, bool shuffled = false, bool hardBosses = false)
    {
        var palace = new Palace(room.FinalPalaceNumber!.Value, false);
        palace.AllRooms.Add(room);
        palace.RandomizeEnemies(new RandomizerProperties
        {
            ShufflePalaceEnemies = shuffled,
            MixLargeAndSmallEnemies = false,
            GeneratorsAlwaysMatch = false,
            NoDuplicateRooms = false,
            HardBosses = hardBosses
        }, new Random(0));
    }

    [TestMethod]
    public void EnemyShuffleSkipsTheDisabledLinkedSegment()
    {
        var primary = CreateRoom(1, "037904");
        primary.LinkedRoomName = "Secondary";
        var secondary = new Room("""
            {"name":"Secondary","author":"Test","enabled":false,"linkedRoomName":"Authored enemies","connections":"1000"}
            """);
        primary.LinkedRoom = secondary;
        secondary.LinkedRoom = primary;
        var palace = new Palace(1, false);
        palace.AllRooms.AddRange([secondary, primary]);

        palace.RandomizeEnemies(new RandomizerProperties
        {
            MixLargeAndSmallEnemies = false,
            GeneratorsAlwaysMatch = false,
            NoDuplicateRooms = true,
            ShufflePalaceEnemies = true,
        }, new Random(0));

        Assert.AreEqual(3, primary.GeneratedEnemies!.Bytes.Length);
        Assert.IsNull(secondary.GeneratedEnemies);
    }

    private static Room CreateRoom(int palaceNumber, string enemies, bool hasBoss = false, bool hasItem = false)
    {
        var room = new Room($$"""
            {
                "name":"Authored enemies", "author":"Test", "group":"CUSTOM", "palaceNumber":{{palaceNumber}},
                "connections":"00FCFC00", "sideviewData":"04600F08", "enemies":"{{enemies}}"
            }
            """) { Boss = hasBoss ? Boss.HORSEHEAD : Boss.NONE, HasItem = hasItem, FinalPalaceNumber = palaceNumber };
        return room;
    }
}
