using System.Text.Json;
using Z2Randomizer.RandomizerCore.Sidescroll.Room;

namespace Z2Randomizer.Tests;

[TestClass]
public class RoomBossTests
{
    private const string BaseYaml = """
        name: Boss metadata
        author: Test
        palaceNumber: null
        connections: "00FCFC00"
        sideviewData: "04600F08"
        enemies: "01"
        """;

    [TestMethod]
    public void BossValuesRoundTripThroughJsonYamlAndCopying()
    {
        foreach (var boss in Enum.GetValues<Boss>())
        {
            var room = Read(BaseYaml + $"\nboss: {boss}");
            var copy = new Room(room);
            var json = room.Serialize();
            var roundTripped = new Room(json);
            Assert.AreEqual(boss, room.Boss);
            Assert.AreEqual(boss, copy.Boss);
            Assert.AreEqual(boss, roundTripped.Boss);
            Assert.AreEqual(room.GetDeterministicHash(), copy.GetDeterministicHash());
            Assert.AreEqual(room.GetDeterministicHash(), roundTripped.GetDeterministicHash());
            using var document = JsonDocument.Parse(json);
            Assert.AreEqual(boss.ToString(), document.RootElement.GetProperty("boss").GetString());
            Assert.IsFalse(document.RootElement.TryGetProperty("hasBoss", out _));
            Assert.IsFalse(document.RootElement.TryGetProperty("isThunderBirdRoom", out _));
        }
    }

    [TestMethod]
    [DataRow("", Boss.HORSEHEAD)]
    [DataRow("boss: NONE", Boss.NONE)]
    [DataRow("boss: THUNDERBIRD", Boss.THUNDERBIRD)]
    public void OverrideInheritsOrExplicitlyReplacesBoss(string field, Boss expected)
    {
        var inputs = new List<RoomValidationInput>();
        var diagnostics = new List<RoomDiagnostic>();
        RoomFileReader.Read([
            ("original.yaml", BaseYaml + "\nboss: HORSEHEAD"),
            ("variant.yaml", "name: Variant\noverrides: Boss metadata\n" + field),
        ], inputs, diagnostics);
        Assert.IsEmpty(diagnostics, string.Join(Environment.NewLine, diagnostics));
        Assert.AreEqual(expected, inputs.Single(input => input.Room.Name == "Variant").Room.Boss);
    }

    [TestMethod]
    [DataRow(null, false, false, false, Boss.NONE)]
    [DataRow(null, true, true, false, Boss.PALACE_DEFAULT)]
    [DataRow(1, true, true, false, Boss.HORSEHEAD)]
    [DataRow(2, true, true, false, Boss.HELMETHEAD)]
    [DataRow(3, true, true, false, Boss.REBONACK)]
    [DataRow(4, true, true, false, Boss.CAROCK)]
    [DataRow(5, true, true, false, Boss.GOOMA)]
    [DataRow(6, true, true, false, Boss.BARBA)]
    [DataRow(7, true, true, false, Boss.DARK_LINK)]
    [DataRow(null, true, false, false, Boss.REBONACK)]
    [DataRow(1, true, false, false, Boss.HORSEHEAD)]
    [DataRow(7, true, false, true, Boss.THUNDERBIRD)]
    [DataRow(7, false, false, true, Boss.THUNDERBIRD)]
    public void LegacyBossFlagsAreTranslated(int? palace, bool hasBoss, bool finalRoom, bool thunderbird, Boss expected)
    {
        string yaml = BaseYaml.Replace("palaceNumber: null", $"palaceNumber: {palace?.ToString() ?? "null"}", StringComparison.Ordinal)
            + $"\nhasBoss: {hasBoss.ToString().ToLowerInvariant()}"
            + $"\nisBossRoom: {finalRoom.ToString().ToLowerInvariant()}"
            + $"\nisThunderBirdRoom: {thunderbird.ToString().ToLowerInvariant()}";
        Assert.AreEqual(expected, Read(yaml).Boss);
    }

    [TestMethod]
    public void MixingBossWithLegacyFlagsIsRejected()
    {
        var inputs = new List<RoomValidationInput>();
        var diagnostics = new List<RoomDiagnostic>();
        RoomFileReader.Read("mixed.yaml", BaseYaml + "\nboss: HORSEHEAD\nhasBoss: true", inputs, diagnostics);
        Assert.IsEmpty(inputs);
        Assert.IsTrue(diagnostics.Any(diagnostic => diagnostic.Severity == RoomDiagnosticSeverity.Error));
    }

    [TestMethod]
    public void UndefinedNumericBossProducesAValidationError()
    {
        var room = Read(BaseYaml);
        room.Boss = (Boss)999;
        Assert.IsTrue(RoomValidator.Validate([new(room, "invalid.yaml")])
            .Any(diagnostic => diagnostic.Id == "InvalidBoss" && diagnostic.Severity == RoomDiagnosticSeverity.Error));
    }

    [TestMethod]
    public void OmittedBossMeansNoneAndIsIndependentOfFinalRoomRole()
    {
        var room = Read(BaseYaml + "\nisBossRoom: true");
        Assert.AreEqual(Boss.NONE, room.Boss);
        Assert.IsTrue(room.IsBossRoom);
        room.Boss = Boss.PALACE_DEFAULT;
        Assert.IsTrue(room.IsBossRoom);
    }

    [TestMethod]
    [DataRow(Boss.NONE, new int[] { 1, 2, 3, 4, 5, 6 })]
    [DataRow(Boss.HORSEHEAD, new int[] { 1, 2, 5 })]
    [DataRow(Boss.HELMETHEAD, new int[] { 1, 2, 5 })]
    [DataRow(Boss.REBONACK, new int[] { 3, 4, 6 })]
    [DataRow(Boss.BARBA, new int[] { 6 })]
    [DataRow(Boss.THUNDERBIRD, new int[] { 7 })]
    public void MinibossEligibilityStaysWithinCompatiblePalaces(Boss boss, int[] expected)
    {
        var room = new Room
        {
            Boss = boss,
            TargetPalaceNumber = boss == Boss.THUNDERBIRD ? 7 : null,
        };
        var eligible = Enumerable.Range(1, 7).Where(room.InPoolForPalace).ToArray();
        CollectionAssert.AreEqual(expected, eligible);
    }

    [TestMethod]
    [DataRow(Boss.GOOMA)]
    [DataRow(Boss.CAROCK)]
    [DataRow(Boss.PALACE_DEFAULT)]
    [DataRow(Boss.DARK_LINK)]
    public void FinalBossOnlyValuesAreRejectedInMinibossRooms(Boss boss)
    {
        var room = new Room { Boss = boss };
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => room.InPoolForPalace(1));
    }

    [TestMethod]
    public void ExplicitPalaceNumberStillRestrictsAMinibossWithinItsGroup()
    {
        var room = new Room { Boss = Boss.HORSEHEAD, TargetPalaceNumber = 1 };
        CollectionAssert.AreEqual(new[] { 1 }, Enumerable.Range(1, 7).Where(room.InPoolForPalace).ToArray());
    }

    [TestMethod]
    [DataRow(Boss.HORSEHEAD, 1, false)]
    [DataRow(Boss.HELMETHEAD, 2, false)]
    [DataRow(Boss.REBONACK, 6, false)]
    [DataRow(Boss.CAROCK, 4, true)]
    [DataRow(Boss.GOOMA, 5, false)]
    [DataRow(Boss.BARBA, 6, true)]
    [DataRow(Boss.THUNDERBIRD, 7, true)]
    [DataRow(Boss.DARK_LINK, 7, false)]
    [DataRow(Boss.PALACE_DEFAULT, 3, false)]
    [DataRow(Boss.PALACE_DEFAULT, 4, true)]
    [DataRow(Boss.PALACE_DEFAULT, 6, true)]
    public void DefeatFlagFollowsTheBossAndDestination(Boss boss, int palaceNumber, bool expected)
    {
        Assert.AreEqual(expected, boss.UsesDefeatFlag(palaceNumber));
    }

    [TestMethod]
    public void SpecificBossChecksAllowAnOmittedPalaceNumber()
    {
        Assert.IsTrue(Boss.BARBA.UsesDefeatFlag());
        Assert.IsTrue(Boss.BARBA.IsBossEnemy(0x21));
        Assert.IsTrue(Boss.REBONACK.IsBossEnemy(0x20));
        Assert.IsFalse(Boss.REBONACK.IsBossEnemy(0x22));
    }

    [TestMethod]
    public void DefaultBossChecksRequireAPalaceNumber()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => Boss.PALACE_DEFAULT.UsesDefeatFlag());
        Assert.ThrowsExactly<ArgumentNullException>(() => Boss.PALACE_DEFAULT.IsBossEnemy(0x22));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Boss.PALACE_DEFAULT.UsesDefeatFlag(0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Boss.PALACE_DEFAULT.IsBossEnemy(0x22, 8));
    }

    [TestMethod]
    [DataRow(1, 0x20)]
    [DataRow(2, 0x21)]
    [DataRow(3, 0x20)]
    [DataRow(4, 0x22)]
    [DataRow(5, 0x21)]
    [DataRow(6, 0x21)]
    [DataRow(7, 0x23)]
    public void DefaultBossMatchesTheDestinationEnemy(int palaceNumber, int enemyId)
    {
        Assert.IsTrue(Boss.PALACE_DEFAULT.IsBossEnemy((byte)enemyId, palaceNumber));
        Assert.IsFalse(Boss.PALACE_DEFAULT.IsBossEnemy(0x1F, palaceNumber));
    }

    [TestMethod]
    public void FinalBossRoomsKeepTheirExistingPalaceRestrictions()
    {
        var generic = new Room { Boss = Boss.PALACE_DEFAULT, IsBossRoom = true };
        CollectionAssert.AreEqual(new[] { 1, 2, 3, 4, 5 }, Enumerable.Range(1, 7).Where(generic.InPoolForPalace).ToArray());
        var gooma = new Room { Boss = Boss.GOOMA, IsBossRoom = true, TargetPalaceNumber = 5 };
        CollectionAssert.AreEqual(new[] { 5 }, Enumerable.Range(1, 7).Where(gooma.InPoolForPalace).ToArray());
    }

    private static Room Read(string yaml)
    {
        var inputs = new List<RoomValidationInput>();
        var diagnostics = new List<RoomDiagnostic>();
        RoomFileReader.Read("room.yaml", yaml, inputs, diagnostics);
        Assert.IsEmpty(diagnostics, string.Join(Environment.NewLine, diagnostics));
        return inputs.Single().Room;
    }
}
