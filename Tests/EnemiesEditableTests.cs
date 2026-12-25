using Z2Randomizer.RandomizerCore.Enemy;

namespace Z2Randomizer.Tests;

[TestClass]
public class EnemiesEditableTests
{
    [TestMethod]
    public void CanEditSharedEnemiesWithoutKnowingTheEnemyGroup()
    {
        byte[] original = [3, 0x3F, 0x42]; // Locked door at (31, 5)
        var editor = new EnemiesEditable(original);
        var door = editor.Enemies.Single(enemy => enemy.IdByte == EnemiesShared.LOCKED_DOOR);

        door.X++;
        Assert.AreEqual(2, door.Page);
        editor.Enemies.Add(new EnemyEntry { X = 6, Y = 8, IdByte = EnemiesShared.BOT });

        CollectionAssert.AreEqual(new byte[] { 5, 0x30, 0x82, 0x66, 0x04 }, editor.ToBytes());
        CollectionAssert.AreEqual(new byte[] { 3, 0x3F, 0x42 }, original);
    }

    [TestMethod]
    public void TypedAndSharedIdEditsUseTheSameEntryAndPreserveItsPage()
    {
        var editor = new EnemiesEditable<EnemiesPalace125>([3, 0x32, 0xC2]);
        var enemy = editor.Enemies.Single();
        EnemyEntry entry = enemy;

        enemy.Id = EnemiesPalace125.GUMA;
        Assert.AreEqual((byte)EnemiesPalace125.GUMA, entry.IdByte);
        Assert.AreEqual(3, entry.Page);

        entry.IdByte = EnemiesShared.BOT;
        Assert.AreEqual(EnemiesPalace125.BOT, enemy.Id);
        CollectionAssert.AreEqual(new byte[] { 3, 0x32, 0xC4 }, editor.ToBytes());
    }

    [TestMethod]
    public void ToBytesPreservesOrderAndFinalizePutsGeneratorsLast()
    {
        const byte generator = (byte)EnemiesPalace125.TINSUIT_GENERATOR;
        const byte bot = (byte)EnemiesPalace125.BOT;
        byte[] original = [7, 0x21, generator, 0x38, bot, 0x35, bot];
        var editor = new EnemiesEditable<EnemiesPalace125>(original);

        CollectionAssert.AreEqual(original, editor.ToBytes());
        CollectionAssert.AreEqual(new byte[] { 7, 0x35, bot, 0x38, bot, 0x21, generator }, editor.Finalize());
    }

    [TestMethod]
    [DataRow(1, 13, 9)]
    [DataRow(2, 29, 25)]
    [DataRow(3, 45, 41)]
    [DataRow(4, 61, 57)]
    public void MirrorUsesRoomWidthAndReversesShooterDirections(int pages, int rightShooterX, int leftShooterX)
    {
        byte[] original =
        [
            5,
            0x32, (byte)EnemiesPalace125.ENERGY_BALL_SHOOTER_DOWN_LEFT,  // X = 2, Y = 5
            0x66, (byte)EnemiesPalace125.ENERGY_BALL_SHOOTER_DOWN_RIGHT // X = 6, Y = 8
        ];
        var enemies = new EnemiesEditable<EnemiesPalace125>(original);

        enemies.Mirror(pages);
        var mirrored = new EnemiesEditable<EnemiesPalace125>(enemies.Finalize());

        var rightShooter = mirrored.Enemies.Single(enemy => enemy.Id == EnemiesPalace125.ENERGY_BALL_SHOOTER_DOWN_RIGHT);
        var leftShooter = mirrored.Enemies.Single(enemy => enemy.Id == EnemiesPalace125.ENERGY_BALL_SHOOTER_DOWN_LEFT);
        Assert.AreEqual((rightShooterX, 5), (rightShooter.X, rightShooter.Y));
        Assert.AreEqual((leftShooterX, 8), (leftShooter.X, leftShooter.Y));

        mirrored.Mirror(pages);
        CollectionAssert.AreEqual(original, mirrored.Finalize());
    }
}
