using Z2Randomizer.RandomizerCore.Sidescroll.Room;
using Z2Randomizer.RandomizerCore;
using Z2Randomizer.RandomizerCore.Enemy;
using Z2Randomizer.RandomizerCore.Sidescroll;
using Z2Randomizer.RandomizerCore.Sidescroll.Palace;
using Random = Z2Randomizer.RandomizerCore.Primitives.Random;

namespace Z2Randomizer.Tests;

[TestClass]
public class RoomEnemyLayoutTests
{
    [TestMethod]
    public void JsonAndYamlRoundTripTheSameLayout()
    {
        const string yaml = """
            name: Authored
            author: Test
            target_palace_number: 7
            sideview: "04600F08"
            connections: "1001"
            enemies: "01"
            enemy_shuffle:
              - {enemy: KING_BOT, x: 9, y: 3}
              - one_of:
                  - [{type: small, x: 10, y: 10, exclude: BOT, mix_sizes: false}]
                  - []
            """;
        const string json = """
            {"name":"Authored","author":"Test","targetPalaceNumber":7,"sideview":"04600F08","connections":"1001",
             "enemies":"01","enemyShuffle":[{"enemy":"king_bot","x":9,"y":3},
              {"oneOf":[{"type":"Small","x":10,"y":10,"exclude":["Bot"],"mixSizes":false},[]]}]}
            """;
        var rooms = new List<RoomValidationInput>();
        var diagnostics = new List<RoomDiagnostic>();
        RoomFileReader.Read("authored.yaml", yaml, rooms, diagnostics);
        RoomFileReader.Read("authored.json", json, rooms, diagnostics);
        Assert.IsEmpty(diagnostics, string.Join(Environment.NewLine, diagnostics));

        Room room = rooms[0].Room;
        Assert.AreEqual(rooms[1].Room.Serialize(), room.Serialize());
        Assert.AreEqual(rooms[1].Room.GetDeterministicHash(), room.GetDeterministicHash());
        var roundTrip = new Room(room.Serialize());
        Assert.AreEqual(room.GetDeterministicHash(), roundTrip.GetDeterministicHash());
        CollectionAssert.AreEqual(new byte[] { 1 }, roundTrip.Enemies);
        var choice = (RoomEnemyChoice)roundTrip.EnemyShuffle!.Entries[1];
        Assert.IsFalse(choice.Alternatives[0][0].MixSizes);
        Assert.IsTrue(choice.Alternatives[1].IsEmpty);
    }

    [TestMethod]
    public void DefaultEnemyIsPreservedButDoesNotAffectSelectionOrHashing()
    {
        var original = ReadLayout("[{type: Small, x: 9, y: 9}]");
        var annotated = ReadLayout("[{type: Small, x: 9, y: 9, default: ORANGE_MOA}]");
        var roundTrip = new Room(annotated.Serialize());
        var selection = roundTrip.EnemyShuffle!.AllEnemySelections().Single();

        Assert.AreEqual("ORANGE_MOA", selection.DefaultEnemy);
        Assert.IsNull(selection.EnemyId);
        Assert.IsTrue(original.EnemyShuffle!.Matches(roundTrip.EnemyShuffle));
        Assert.AreEqual(original.GetDeterministicHash(), annotated.GetDeterministicHash());
        Assert.AreEqual(annotated.Serialize(), roundTrip.Serialize());
        var first = RollEnemyLayout(original, PalaceGrouping.Palace125, false, false, new Random(11));
        var second = RollEnemyLayout(annotated, PalaceGrouping.Palace125, false, false, new Random(11));
        CollectionAssert.AreEqual(first.Bytes, second.Bytes);
    }

    [TestMethod]
    public void ExplicitNullClearsEitherInheritedEnemyField()
    {
        const string yaml = """
            - name: Base
              author: Test
              target_palace_number: 1
              sideview: "04600F08"
              connections: "1001"
              enemies: "01"
              enemy_shuffle: []
            - name: Authored only
              overrides: Base
              enemies: null
            - name: Raw only
              overrides: Base
              enemy_shuffle: null
            - name: Missing enemies
              overrides: Base
              enemies: null
              enemy_shuffle: null
            """;
        var rooms = new List<RoomValidationInput>();
        var diagnostics = new List<RoomDiagnostic>();
        RoomFileReader.Read("overrides.yaml", yaml, rooms, diagnostics);
        Assert.HasCount(3, rooms);
        Assert.HasCount(1, diagnostics);
        Assert.AreEqual("InvalidRoomDefinition", diagnostics[0].Id);
        Assert.IsNull(rooms[1].Room.Enemies);
        Assert.IsTrue(rooms[1].Room.EnemyShuffle!.Entries.IsEmpty);
        Assert.IsNull(new Room(rooms[1].Room.Serialize()).Enemies);
        Assert.IsNull(rooms[2].Room.EnemyShuffle);
        CollectionAssert.AreEqual(new byte[] { 1 }, rooms[2].Room.Enemies);
    }

    [TestMethod]
    [DataRow(PalaceGrouping.Palace125, "guma", 0x1E)]
    [DataRow(PalaceGrouping.Palace346, "guma", null)]
    [DataRow(PalaceGrouping.PalaceGp, "KING_BOT", 0x1E)]
    [DataRow(PalaceGrouping.Palace125, "FAIRY", 0)]
    [DataRow(PalaceGrouping.Palace346, "strike_for_red_jar", 0x05)]
    [DataRow(PalaceGrouping.PalaceGp, "strike_for_red_jar", 0x05)]
    [DataRow(PalaceGrouping.Palace346, "STRIKE_FOR_RED_JAR_OR_FOKKA", null)]
    [DataRow(PalaceGrouping.PalaceGp, "STRIKE_FOR_RED_JAR_OR_IRON_KNUCKLE", null)]
    [DataRow(PalaceGrouping.Palace125, "30", null)]
    [DataRow(PalaceGrouping.Palace125, "BOT, MYU", null)]
    public void FromStringReturnsAnIdForOneNamedEnemy(PalaceGrouping group, string name, int? id)
    {
        Assert.AreEqual((byte?)id, EnemyIdStringParser.FromString(group, name));
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(3)]
    [DataRow(7)]
    public void SharedJarNameValidatesAndEncodesInEachPalaceGroup(int palace)
    {
        var room = ReadLayout("[{enemy: STRIKE_FOR_RED_JAR, x: 2, y: 9}]", palace);
        var diagnostics = RoomValidator.Validate([new(room, "jar.yaml")]);
        Assert.IsFalse(diagnostics.Any(diagnostic => diagnostic.Id == "InvalidEnemyShuffle"));

        var result = RollEnemyLayout(room, room.PalaceGroup!.Value, false, false, new Random(11));
        Assert.AreEqual("037205", Convert.ToHexString(result.Bytes));
    }

    [TestMethod]
    [DataRow(1, true)]
    [DataRow(7, false)]
    public void FixedEnemyNamesUseDestinationGroup(int palace, bool expectEnemyError)
    {
        var rooms = new List<RoomValidationInput>();
        var diagnostics = new List<RoomDiagnostic>();
        RoomFileReader.Read("fixed.yaml", $$"""
            name: Fixed enemy
            author: Test
            target_palace_number: {{palace}}
            sideview: "04600008"
            connections: "1001"
            enemy_shuffle:
              - {enemy: KING_BOT, x: 9, y: 3}
            """, rooms, diagnostics);
        Assert.IsEmpty(diagnostics, string.Join(Environment.NewLine, diagnostics));
        Assert.AreEqual(expectEnemyError, RoomValidator.Validate(rooms).Any(diagnostic => diagnostic.Id == "InvalidEnemyShuffle"));
    }

    [TestMethod]
    [DataRow(1, "BLUE_DRAGON_HEAD_GENERATOR_P125", 0x0A)]
    [DataRow(3, "BLUE_DRAGON_HEAD_GENERATOR", 0x0F)]
    [DataRow(1, "SLOW_BUBBLE", 0x06)]
    [DataRow(7, "SLOW_BUBBLE", 0x14)]
    [DataRow(1, "FAST_BUBBLE", 0x0E)]
    [DataRow(7, "FAST_BUBBLE", 0x15)]
    [DataRow(1, "ORANGE_MOA", 0x07)]
    [DataRow(7, "ORANGE_MOA", 0x06)]
    public void FixedEnemyIdsAreResolvedWhenTheRoomIsRead(int palaceNumber, string enemy, int expectedId)
    {
        var room = ReadLayout($"[{{one_of: [[], [{{enemy: {enemy}, x: 8, y: 3}}]]}}]", palaceNumber);
        var selection = room.EnemyShuffle!.AllEnemySelections().Single();
        Assert.AreEqual((byte?)expectedId, selection.EnemyId);

        var roundTrip = new Room(room.Serialize());
        var restored = roundTrip.EnemyShuffle!.AllEnemySelections().Single();
        Assert.AreEqual(enemy, restored.Enemy);
        Assert.AreEqual(selection.EnemyId, restored.EnemyId);
    }

    private static Room ReadLayout(string layout, int palace = 1)
    {
        var rooms = new List<RoomValidationInput>();
        var diagnostics = new List<RoomDiagnostic>();
        RoomFileReader.Read("test.yaml", $$"""
            name: Layout
            author: Test
            target_palace_number: {{palace}}
            sideview: "04600008"
            connections: "1001"
            enemy_shuffle: {{layout}}
            """, rooms, diagnostics);
        Assert.IsEmpty(diagnostics, string.Join(Environment.NewLine, diagnostics));
        return new Room(rooms.Single().Room) { FinalPalaceNumber = palace };
    }

    private static RandomizerProperties EnemySettings(bool shuffle, bool noDuplicates = false) => new()
    {
        ShufflePalaceEnemies = shuffle,
        MixLargeAndSmallEnemies = false,
        GeneratorsAlwaysMatch = false,
        NoDuplicateRooms = noDuplicates
    };

    private static GeneratedEnemyData RollEnemyLayout(Room room, PalaceGrouping group, bool mixSizes, bool matchGenerators, Random random) =>
        PalaceEnemyShuffler.ShuffleEnemyLayout(room, group, mixSizes, matchGenerators, random);

    [TestMethod]
    [DataRow(true, true, "037904")]
    [DataRow(false, true, "01")]
    [DataRow(true, false, "037904")]
    [DataRow(false, false, "037904")]
    public void EnemyLayoutSelectionUsesEffectiveFallback(bool shuffle, bool fallback, string expected)
    {
        var room = ReadLayout("[{enemy: BOT, x: 9, y: 9}]");
        if (fallback) { room.Enemies = [1]; }
        var palace = new Palace(1, false);
        palace.AllRooms.Add(room);
        var props = EnemySettings(shuffle);
        var random = new Random(11);
        palace.RandomizeEnemies(props, random);
        Assert.AreEqual(expected, Convert.ToHexString(room.GeneratedEnemies!.Bytes));
    }

    [TestMethod]
    [DataRow("Small", "", false, false)]
    [DataRow("Small", "", true, true)]
    [DataRow("Small", ", mix_sizes: true", false, false)]
    [DataRow("Small", ", mix_sizes: true", true, true)]
    [DataRow("Small", ", mix_sizes: false", false, false)]
    [DataRow("Small", ", mix_sizes: false", true, false)]
    [DataRow("Ground", "", false, true)]
    public void MixingRespectsGlobalFlagAndExclusions(string type, string option, bool mix, bool hasLarge)
    {
        var room = ReadLayout($"[{{type: {type}, x: 15, y: 9, exclude: [MYU, ROPE_STATIONARY, ROPE_MOVING]{option}}}]");
        var grid = new SideviewEditable<PalaceObject>(room.SideView).CreateSolidGrid();
        var pools = Enemies.GroupedPalace125Enemies;
        var selection = room.EnemyShuffle!.AllEnemySelections().Single();
        var candidates = PalaceEnemyPlacement.GetEligibleEnemies(room, grid, selection, pools, mix).ToArray();

        CollectionAssert.AreEqual(new[] { EnemiesPalace125.BOT }, candidates.Where(pools.SmallEnemies.Contains).ToArray());
        Assert.AreEqual(hasLarge, candidates.Any(pools.LargeEnemies.Contains));
    }

    [TestMethod]
    public void RoomValidationRejectsSelectionsThatNeedSizeMixing()
    {
        var room = ReadLayout("[{type: Small, x: 15, y: 9, exclude: [MYU, BOT, ROPE_STATIONARY, ROPE_MOVING]}]");
        var error = RoomValidator.Validate([new(room, "test.yaml")])
            .Single(diagnostic => diagnostic.Id == "InvalidEnemyShuffle" && !diagnostic.IsMirrored);

        StringAssert.Contains(error.Message, "No eligible enemy for Small at (15, 9)");
    }

    [TestMethod]
    public void OneOfSelectsAWholeGroupASingleEnemyOrNothing()
    {
        var room = ReadLayout("""
            [{one_of: [
              [{enemy: BOT, x: 8, y: 9}, {enemy: MYU, x: 20, y: 9}],
              [{enemy: ORANGE_MOA, x: 8, y: 5}, {enemy: SLOW_BUBBLE, x: 20, y: 6}],
              {enemy: RED_IRON_KNUCKLE, x: 16, y: 9},
              []
            ]}]
            """);
        var outcomes = new HashSet<string>();
        var random = new Random(12);
        for (int i = 0; i < 32; i++)
        {
            var layout = RollEnemyLayout(room, PalaceGrouping.Palace125, false, false, random);
            var enemies = new EnemiesEditable<EnemiesPalace125>(layout.Bytes).Enemies;
            outcomes.Add(string.Join(",", enemies.Select(enemy => enemy.Id)));
        }
        CollectionAssert.AreEquivalent(
            new[] { "BOT,MYU", "ORANGE_MOA,SLOW_BUBBLE", "RED_IRON_KNUCKLE", "" }, outcomes.ToArray());
    }

    [TestMethod]
    [DataRow(30, 10, "No eligible enemy")]
    [DataRow(30, 13, "outside the room")]
    [DataRow(30, 9, null)]
    public void RoomValidationChecksPlacementInEveryAlternative(int x, int y, string? expectedError)
    {
        var room = ReadLayout($"[{{one_of: [[], [{{type: Large, x: {x}, y: {y}, mix_sizes: false}}]]}}]");
        var errors = RoomValidator.Validate([new(room, "test.yaml")])
            .Where(diagnostic => diagnostic.Id == "InvalidEnemyShuffle" && !diagnostic.IsMirrored).ToArray();

        if (expectedError == null) { Assert.IsEmpty(errors); }
        else
        {
            StringAssert.Contains(errors.Single().Message, expectedError);
            StringAssert.Contains(errors.Single().Message, $"({x}, {y})");
        }
    }

    [TestMethod]
    public void RoomValidationChecksEachEligiblePalaceGroup()
    {
        var room = ReadLayout("[{type: Generator, x: 8, y: 3, exclude: [TINSUIT_GENERATOR, WOLF_HEAD_GENERATOR, BLUE_DRAGON_HEAD_GENERATOR]}]");
        room.TargetPalaceNumber = null;
        room.FinalPalaceNumber = null;

        var errors = RoomValidator.Validate([new(room, "test.yaml")])
            .Where(diagnostic => diagnostic.Id == "InvalidEnemyShuffle" && !diagnostic.IsMirrored).ToArray();

        StringAssert.Contains(errors.Single().Message, nameof(PalaceGrouping.Palace346));
    }

    [TestMethod]
    public void RoomValidationUsesLinkedExitsForEnemyPlacement()
    {
        var primary = ReadLayout("[{enemy: RED_STALFOS, x: 8, y: 9}]");
        primary.SideView = [4, 0x60, 0x0B, 0x08]; // The ceiling would trap a Stalfos away from an entry page.
        primary.SetConnections([0xFC, 0xFC, 0xFC, 0]);
        var secondary = new Room(primary)
        {
            Name = "Linked", Enabled = false, LinkedRoomName = primary.Name, SideView = [], EnemyShuffle = null,
        };
        secondary.SetConnections([0, 0xFC, 0xFC, 0xFC]);
        primary.LinkedRoomName = secondary.Name;

        var linkedDiagnostics = RoomValidator.Validate([new(primary, "test.yaml"), new(secondary, "test.yaml")]);
        Assert.IsFalse(linkedDiagnostics.Any(diagnostic => diagnostic.Id == "InvalidEnemyShuffle"));

        primary.LinkedRoomName = null;
        var separateDiagnostics = RoomValidator.Validate([new(primary, "test.yaml")]);
        Assert.IsTrue(separateDiagnostics.Any(diagnostic => diagnostic.Id == "InvalidEnemyShuffle" && !diagnostic.IsMirrored));
    }

    [TestMethod]
    [DataRow(1, "ELEVATOR", 0x13)]
    [DataRow(7, "GP_BARRIER", 0x20)]
    public void RoomValidationPreservesRequiredEnemiesAtTheirOriginalPositions(int palace, string enemy, int id)
    {
        var room = ReadLayout($"[{{one_of: [{{enemy: {enemy}, x: 9, y: 9}}, {{enemy: {enemy}, x: 10, y: 9}}]}}]", palace);
        room.Enemies = [3, 0x79, (byte)id];

        var errors = RoomValidator.Validate([new(room, "test.yaml")])
            .Where(diagnostic => diagnostic.Id == "InvalidEnemyShuffle" && !diagnostic.IsMirrored).ToArray();

        StringAssert.Contains(errors.Single().Message, $"keep 1 {enemy} at (9, 9)");
    }

    [TestMethod]
    [DataRow("[{one_of: [[], [{enemy: BARBA, x: 20, y: 9}]]}]", "exactly one")]
    [DataRow("[{enemy: BARBA, x: 20, y: 9}, {enemy: BARBA, x: 36, y: 9}]", "exactly one")]
    [DataRow("[{enemy: BARBA, x: 20, y: 9}, {enemy: REBONAK, x: 36, y: 9}]", "conflicts with Boss BARBA")]
    [DataRow("[{one_of: [{enemy: BARBA, x: 20, y: 9}, {enemy: BARBA, x: 36, y: 9}]}]", null)]
    public void RoomValidationRequiresExactlyTheDeclaredBossInEveryAlternative(string layout, string? expectedError)
    {
        var room = ReadLayout(layout, palace: 6);
        room.Boss = Boss.BARBA;

        var errors = RoomValidator.Validate([new(room, "test.yaml")])
            .Where(diagnostic => diagnostic.Id == "InvalidEnemyShuffle").ToArray();

        if (expectedError == null) { Assert.IsEmpty(errors); }
        else { StringAssert.Contains(errors.Single().Message, expectedError); }
    }

    [TestMethod]
    [DataRow(Boss.PALACE_DEFAULT, "specific Boss and TargetPalaceNumber")]
    [DataRow(Boss.BARBA, "requires Palace346")]
    public void RoomValidationRequiresASpecificBossCompatibleWithTheTargetPalace(Boss boss, string expectedError)
    {
        var room = ReadLayout("[]", palace: 1);
        room.Boss = boss;
        room.IsBossRoom = true;

        var errors = RoomValidator.Validate([new(room, "test.yaml")])
            .Where(diagnostic => diagnostic.Id == "InvalidEnemyShuffle").ToArray();

        StringAssert.Contains(errors.Single().Message, expectedError);
    }

    [TestMethod]
    public void ChecksTheLargestOutcomeAgainstBankLimits()
    {
        string selections = string.Join(", ", Enumerable.Range(5, 11).Select(x => $"{{type: Small, x: {x}, y: 9}}"));
        var room = ReadLayout($"[{{one_of: [[], [{selections}]]}}]");
        var palace = new Palace(1, false);
        var gp = new Palace(7, false);
        foreach (var (target, capacity) in new[] { (palace, Enemies.MAXIMUM_ENEMY_BYTES), (gp, Enemies.MAXIMUM_ENEMY_BYTES_GP) })
        {
            target.AllRooms.AddRange(Enumerable.Range(0, capacity / 23).Select(_ => new Room(room) { TargetPalaceNumber = target.Number }));
            Assert.IsNull(Palaces.CheckEnemyBudget([target], shufflePalaceEnemies: true));
            target.AllRooms.Add(new Room(room) { TargetPalaceNumber = target.Number });
            Assert.IsNotNull(Palaces.CheckEnemyBudget([target], shufflePalaceEnemies: true));
        }
    }

    [TestMethod]
    public void LinkedRoomsGenerateEnemiesForThePrimaryAndBudgetTheLargestAlternative()
    {
        var primary = ReadLayout("[{one_of: [[], [{type: Large, x: 34, y: 9}, {enemy: STRIKE_FOR_RED_JAR, x: 7, y: 9}]]}]");
        primary.SetConnections([0, 0xFC, 0xFC, 0xFC]);
        var secondary = new Room(primary)
        {
            Name = "Linked", Enabled = false, LinkedRoom = primary, LinkedRoomName = primary.Name,
            EnemyShuffle = null,
        };
        primary.LinkedRoom = secondary;
        primary.LinkedRoomName = secondary.Name;
        var palace = new Palace(1, false);
        palace.AllRooms.AddRange([secondary, primary]);
        var props = EnemySettings(true, noDuplicates: true);
        var lengths = new HashSet<int>();
        for (int seed = 0; seed < 10; seed++)
        {
            palace.RandomizeEnemies(props, new Random(seed));
            Assert.IsNull(secondary.GeneratedEnemies);
            Assert.AreEqual(5, palace.EnemyBudget(shufflePalaceEnemies: true));
            lengths.Add(primary.GeneratedEnemies!.Bytes.Length);
        }
        CollectionAssert.AreEquivalent(new[] { 1, 5 }, lengths.ToArray());

        secondary.EnemyShuffle = ReadLayout("[{enemy: KING_BOT, x: 7, y: 9}]").EnemyShuffle;
        var diagnostics = RoomValidator.Validate([new(primary, "test.yaml"), new(secondary, "test.yaml")]);
        Assert.IsFalse(diagnostics.Any(d => d.Id == "InvalidEnemyShuffle"));
    }

    [TestMethod]
    [DataRow(false, 1)]
    [DataRow(true, 1)]
    [DataRow(true, 3)]
    public void FloorKeysReserveJarPagesAcrossAlternatives(bool fallback, int palaceNumber)
    {
        string enemy = palaceNumber == 1 ? "STRIKE_FOR_RED_JAR" : "STRIKE_FOR_RED_JAR_OR_IRON_KNUCKLE";
        var room = ReadLayout($"[{{one_of: [{{enemy: {enemy}, x: 7, y: 9}}, {{enemy: {enemy}, x: 55, y: 9}}]}}]", palaceNumber);
        room.FinalPalaceNumber = null;
        if (fallback) { room.Enemies = [1]; }

        Assert.IsFalse(room.TryAddKeyOnFloor());
        Assert.IsNull(room.GeneratedEnemies);
    }

    [TestMethod]
    public void FloorKeyCanUseAPageReservedOnlyByFallbackEnemies()
    {
        var room = ReadLayout("[]");
        room.FinalPalaceNumber = null;
        room.TargetPalaceNumber = null;
        room.Enemies = [3, 0x77, 0x05];

        Assert.IsTrue(room.TryAddKeyOnFloor());
        var sideview = new SideviewEditable<PalaceObject>(room.SideView);
        var key = sideview.Commands.Single(command => command.IsItem(Collectable.KEY));
        Assert.AreEqual(0, key.Page);
    }

    [TestMethod]
    public void ValidationSkipsMirroringWhenTheLinkedSegmentCannotBeMirrored()
    {
        var primary = ReadLayout("[]");
        var secondary = new Room(primary) { Name = "Linked", Enabled = false, LinkedRoomName = primary.Name, HasDrop = true };
        primary.LinkedRoomName = secondary.Name;
        secondary.SetConnections([0xFC, 0, 0, 0xFC]);

        var diagnostics = RoomValidator.Validate([new(primary, "test.yaml"), new(secondary, "test.yaml")]);

        Assert.IsFalse(diagnostics.Any(d => d.RoomName == primary.Name && d.IsMirrored));
    }

    [TestMethod]
    public void MirroringTransformsAllChoicesAndPreservesTheDefinition()
    {
        var room = ReadLayout("[{one_of: [[{enemy: ENERGY_BALL_SHOOTER_DOWN_LEFT, x: 5, y: 6, default: ENERGY_BALL_SHOOTER_DOWN_LEFT}], [{type: Small, x: 20, y: 10, default: BOT}]]}]");
        var mirrored = room.Mirror<PalaceObject, EnemiesPalace125>();
        var selections = mirrored.EnemyShuffle!.AllEnemySelections().ToArray();
        Assert.AreEqual(58, selections[0].X);
        Assert.AreEqual("ENERGY_BALL_SHOOTER_DOWN_RIGHT", selections[0].Enemy);
        Assert.AreEqual((byte?)EnemiesPalace125.ENERGY_BALL_SHOOTER_DOWN_RIGHT, selections[0].EnemyId);
        Assert.AreEqual("ENERGY_BALL_SHOOTER_DOWN_RIGHT", selections[0].DefaultEnemy);
        Assert.AreEqual(43, selections[1].X);
        Assert.AreEqual("BOT", selections[1].DefaultEnemy);
        Assert.AreEqual(5, room.EnemyShuffle!.AllEnemySelections().First().X);
        Assert.IsTrue(room.EnemyShuffle.Matches(mirrored.Mirror<PalaceObject, EnemiesPalace125>().EnemyShuffle));
    }

    [TestMethod]
    public void GeneratorsUseTheIntersectionOfSelectedPools()
    {
        var room = ReadLayout("[{type: Generator, x: 8, y: 3, exclude: TINSUIT_GENERATOR}, {type: Generator, x: 25, y: 4, exclude: WOLF_HEAD_GENERATOR}]",
            palace: 3);
        var placed = RollEnemyLayout(room, PalaceGrouping.Palace346, false, true, new Random(12));
        var enemies = new EnemiesEditable<EnemiesPalace346>(placed.Bytes).Enemies;
        Assert.IsTrue(enemies.All(enemy => enemy.Id == EnemiesPalace346.BLUE_DRAGON_HEAD_GENERATOR));
        Assert.IsFalse(RoomValidator.Validate([new(room, "test.yaml")]).Any(diagnostic => diagnostic.Id == "InvalidEnemyShuffle"));
    }

    [TestMethod]
    public void RoomValidationRequiresACommonGeneratorInEveryOutcome()
    {
        var room = ReadLayout("""
            [{one_of: [[], {type: Generator, x: 8, y: 3, exclude: TINSUIT_GENERATOR}]},
             {one_of: [[], {type: Generator, x: 25, y: 4, exclude: [WOLF_HEAD_GENERATOR, BLUE_DRAGON_HEAD_GENERATOR]}]}]
            """, 3);
        var error = RoomValidator.Validate([new(room, "test.yaml")])
            .Single(diagnostic => diagnostic.Id == "InvalidEnemyShuffle" && !diagnostic.IsMirrored);

        StringAssert.Contains(error.Message, "Generators Always Match");
    }

    [TestMethod]
    public void SharedRoomResolvesNamesInEachDestinationBeforeEncoding()
    {
        var room = ReadLayout("[{type: Generator, x: 8, y: 3, exclude: [TINSUIT_GENERATOR, WOLF_HEAD_GENERATOR, BAGO_BAGO_GENERATOR]}]");
        room.TargetPalaceNumber = null;
        var first = RollEnemyLayout(room, PalaceGrouping.Palace125, false, false, new Random(7));
        var second = RollEnemyLayout(room, PalaceGrouping.Palace346, false, false, new Random(7));
        Assert.AreEqual((byte)EnemiesPalace125.BLUE_DRAGON_HEAD_GENERATOR_P125, first.Bytes[2]);
        Assert.AreEqual((byte)EnemiesPalace346.BLUE_DRAGON_HEAD_GENERATOR, second.Bytes[2]);
    }

    [TestMethod]
    [DataRow(true, false)]
    [DataRow(false, false)]
    [DataRow(false, true)]
    public void DuplicateCheckSeesFixedEnemiesInLaterRooms(bool shuffle, bool useOriginalEnemies)
    {
        var first = ReadLayout("[{type: Small, x: 9, y: 9, exclude: [ROPE_STATIONARY, ROPE_MOVING]}]");
        var second = ReadLayout("[{enemy: BOT, x: 9, y: 9}]");
        var palace = new Palace(1, false);
        palace.AllRooms.AddRange([first, second]);
        var props = EnemySettings(shuffle, noDuplicates: true);
        var fixedBot = RollEnemyLayout(second, PalaceGrouping.Palace125, false, false, new Random(0)).Bytes;
        var initial = RollEnemyLayout(first, PalaceGrouping.Palace125, false, false, new Random(0)).Bytes;
        CollectionAssert.AreEqual(fixedBot, initial);
        if (useOriginalEnemies) { second.Enemies = fixedBot; }

        palace.RandomizeEnemies(props, new Random(0));

        CollectionAssert.AreNotEqual(fixedBot, first.GeneratedEnemies!.Bytes);
        CollectionAssert.AreEqual(fixedBot, second.GeneratedEnemies!.Bytes);
    }

    [TestMethod]
    public void DuplicateCheckSeesStandardShuffleEnemiesInLaterRooms()
    {
        var first = ReadLayout("[{type: Small, x: 9, y: 9, exclude: [ROPE_STATIONARY, ROPE_MOVING]}]");
        var second = ReadLayout("[]");
        second.EnemyShuffle = null;
        second.Enemies = [3, 0x79, 0x04];
        var palace = new Palace(1, false);
        palace.AllRooms.AddRange([first, second]);

        palace.RandomizeEnemies(EnemySettings(true), new Random(10));
        Assert.AreEqual("037904", Convert.ToHexString(first.GeneratedEnemies!.Bytes));
        Assert.AreEqual("037904", Convert.ToHexString(second.GeneratedEnemies!.Bytes));

        palace.RandomizeEnemies(EnemySettings(true, noDuplicates: true), new Random(10));
        Assert.AreEqual("037903", Convert.ToHexString(first.GeneratedEnemies!.Bytes));
        Assert.AreEqual("037904", Convert.ToHexString(second.GeneratedEnemies!.Bytes));
    }

    [TestMethod]
    public void DuplicateRetriesCanChooseADifferentWholeAlternative()
    {
        const string left = "[{enemy: BOT, x: 6, y: 9}, {enemy: MYU, x: 17, y: 9}]";
        const string right = "[{enemy: MYU, x: 37, y: 9}, {enemy: BOT, x: 42, y: 9}]";
        var room = ReadLayout($"[{{one_of: [{left}, {right}]}}]");
        var original = RollEnemyLayout(room, PalaceGrouping.Palace125, false, false, new Random(16)).Bytes;
        var initialEnemies = new EnemiesEditable<EnemiesPalace125>(original).Enemies;
        bool startedOnLeft = initialEnemies[0].X == 6;
        var duplicate = ReadLayout(startedOnLeft ? left : right);
        var expected = RollEnemyLayout(ReadLayout(startedOnLeft ? right : left), PalaceGrouping.Palace125, false, false, new Random(16)).Bytes;
        var palace = new Palace(1, false);
        palace.AllRooms.AddRange([room, duplicate]);
        var props = EnemySettings(true, noDuplicates: true);

        palace.RandomizeEnemies(props, new Random(16));

        CollectionAssert.AreEqual(expected, room.GeneratedEnemies!.Bytes);
        CollectionAssert.AreEqual(original, duplicate.GeneratedEnemies!.Bytes);
    }

    [TestMethod]
    public void DestinationIdsAndFixedPositionsSurvivePreparation()
    {
        var room = ReadLayout("[{enemy: REBO_UNHORSED, x: 20, y: 9}]", 3);
        room.TargetPalaceNumber = null;
        var palace = new Palace(3, false);
        palace.AllRooms.Add(room);
        var props = EnemySettings(false);
        var random = new Random(12);
        palace.RandomizeEnemies(props, random);
        Assert.AreEqual("03744A", Convert.ToHexString(room.GeneratedEnemies!.Bytes));
    }

    [TestMethod]
    [DataRow("[{type: Small, enemy: BOT, x: 9, y: 3}]")]
    [DataRow("[{type: Small, x: 9, y: 2}]")]
    [DataRow("[{one_of: []}]")]
    [DataRow("[{one_of: [null]}]")]
    [DataRow("[{one_of: [{one_of: []}]}]")]
    [DataRow("[{one_of: [[{one_of: []}]]}]")]
    [DataRow("[{type: Small, x: 9, y: 3, mix_sizes: false, mixSizes: true}]")]
    public void RejectsMalformedEntries(string layout)
    {
        var rooms = new List<RoomValidationInput>();
        var diagnostics = new List<RoomDiagnostic>();
        RoomFileReader.Read("invalid.yaml", $$"""
            name: Invalid
            author: Test
            target_palace_number: 1
            sideview: "04600F08"
            connections: "1001"
            enemy_shuffle: {{layout}}
            """, rooms, diagnostics);
        Assert.IsEmpty(rooms);
        Assert.HasCount(1, diagnostics);
        Assert.AreEqual("InvalidRoomDefinition", diagnostics[0].Id);
    }
}
