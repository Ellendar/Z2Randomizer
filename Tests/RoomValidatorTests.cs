using Z2Randomizer.RandomizerCore.Sidescroll;
using Z2Randomizer.RandomizerCore.Sidescroll.Room;

namespace Z2Randomizer.Tests;

[TestClass]
public class RoomValidatorTests
{
    private static Room CreateRoom() => new()
    {
        Name = "Test room",
        Author = "Test",
        DuplicateGroup = "Test room",
        Group = RoomGroup.CUSTOM,
        SideView = [4, 0x60, 0x0F, 0x08],
        Enemies = [1],
        Connections = [0xFC, 0xFC, 0xFC, 0xFC],
    };

    private static (Room Primary, Room Secondary) CreateLinkedRooms()
    {
        var primary = CreateRoom();
        primary.Name = "Primary";
        primary.LinkedRoomName = "Secondary";
        var secondary = new Room(primary) { Name = "Secondary", LinkedRoomName = "Primary", Enabled = false };
        return (primary, secondary);
    }

    [TestMethod]
    [DataRow("07600F08900F08", "037B61", "BossDefeatPageOccupied")]
    [DataRow("06600F089005", "037B61", "BossDefeatPageOccupied")]
    [DataRow("04600F08", "057B619005", "BossDefeatPageOccupied")]
    [DataRow("04600F08", "037B21", "BossOnDefeatPage")]
    [DataRow("09600F08E200900F08", "037B61", null)]
    public void BossRoomReservesPageZero(string sideview, string enemies, string? expectedError)
    {
        var room = CreateRoom();
        room.Boss = Boss.BARBA;
        room.TargetPalaceNumber = 6;
        room.SideView = Convert.FromHexString(sideview);
        room.Enemies = Convert.FromHexString(enemies);

        var errors = RoomValidator.Validate([new(room, "barba.json")])
            .Where(diagnostic => diagnostic.Severity == RoomDiagnosticSeverity.Error)
            .Select(diagnostic => diagnostic.Id).ToArray();
        CollectionAssert.AreEqual(expectedError is null ? Array.Empty<string>() : new[] { expectedError }, errors);
    }

    [TestMethod]
    [DataRow("BARBA", 15, "01", "BossOnDefeatPage")]
    [DataRow("STRIKE_FOR_RED_JAR_OR_IRON_KNUCKLE", 15, "01", "BossDefeatPageOccupied")]
    [DataRow("BARBA", 16, "01", null)]
    [DataRow("BARBA", 16, "037B21", "BossOnDefeatPage")]
    public void BossRoomReservesPageZeroInEveryEnemyShuffleAlternative(string enemy, int x, string enemies, string? expectedError)
    {
        var room = CreateRoom();
        room.Boss = Boss.BARBA;
        room.TargetPalaceNumber = 6;
        room.Enemies = Convert.FromHexString(enemies);
        var selection = new RoomEnemySelection(x, 9, null, enemy, [], null);
        var barba = new RoomEnemySelection(20, 9, null, "BARBA", [], null);
        room.EnemyShuffle = new RoomEnemyLayout([new RoomEnemyChoice([
            [barba],
            enemy == "BARBA" ? [selection] : [barba, selection]
        ])]);

        var errors = RoomValidator.Validate([new(room, "barba.json")])
            .Where(diagnostic => diagnostic.Severity == RoomDiagnosticSeverity.Error)
            .Select(diagnostic => diagnostic.Id).ToArray();
        CollectionAssert.AreEqual(expectedError is null ? Array.Empty<string>() : new[] { expectedError }, errors);
    }

    [TestMethod]
    [DataRow("01", false)]
    [DataRow("039022", true)]
    public void GenericBossRoomValidationChecksItsPossibleDestinations(string enemies, bool expectedBossError)
    {
        var room = CreateRoom();
        room.Boss = Boss.PALACE_DEFAULT;
        room.IsBossRoom = true;
        room.Enemies = Convert.FromHexString(enemies);

        var errors = RoomValidator.Validate([new(room, "generic.json")])
            .Where(diagnostic => diagnostic.Severity == RoomDiagnosticSeverity.Error).ToArray();
        Assert.AreEqual(expectedBossError ? 1 : 0, errors.Length);
        if (expectedBossError) { Assert.AreEqual("BossOnDefeatPage", errors[0].Id); }
    }

    [TestMethod]
    [DataRow(Boss.BARBA, false, 0b0111, true)]
    [DataRow(Boss.REBONACK, false, 0b1110, true)]
    [DataRow(Boss.NONE, true, 0b0111, true)]
    [DataRow(Boss.NONE, false, 0b0111, false)]
    [DataRow(Boss.BARBA, false, 0b1111, false)]
    public void BossRoomRequiresAllFourItemPresenceBits(Boss boss, bool isBossRoom, int itemBits, bool expectedError)
    {
        var room = CreateRoom();
        room.Boss = boss;
        room.IsBossRoom = isBossRoom;
        room.ItemPresenceBits = [(byte)itemBits];

        var diagnostics = RoomValidator.Validate([new(room, "rooms.json")]);
        Assert.AreEqual(expectedError, diagnostics.Any(diagnostic =>
            diagnostic.Id == "InvalidBossItemPresenceBits" && diagnostic.Severity == RoomDiagnosticSeverity.Error));
    }

    [TestMethod]
    public void ReportsMalformedRoomsAndContinuesWithValidRooms()
    {
        var badConnections = CreateRoom();
        badConnections.Connections = [0, 0xFC];
        badConnections.Enabled = false;
        badConnections.SuppressWarnings.Add("InvalidConnections");
        var laterRoom = CreateRoom();
        laterRoom.Name = "Multiple elevators";
        laterRoom.SideView = [8, 0x60, 0x0F, 0x08, 0xF1, 0x50, 0xF2, 0x50];
        laterRoom.SetConnections([0xFC, 0xFC, 0, 0xFC]);
        var badSideview = CreateRoom();
        badSideview.Name = "Invalid sideview";
        badSideview.SideView = [5, 0x60, 0, 0x08];
        var badEnemies = CreateRoom();
        badEnemies.Name = "Invalid enemies";
        badEnemies.Enemies = [3, 0];

        var diagnostics = RoomValidator.Validate([
            new(badConnections, "connections.yaml", 2),
            new(badSideview, "sideview.json"),
            new(badEnemies, "enemies.json"),
            new(laterRoom, "later.json"),
        ]);

        CollectionAssert.AreEqual(new[] { "InvalidConnections", "InvalidSideview", "InvalidEnemies" },
            diagnostics.Where(d => d.Severity == RoomDiagnosticSeverity.Error).Select(d => d.Id).ToArray());
        var connection = diagnostics.Single(d => d.Id == "InvalidConnections");
        Assert.AreEqual("connections.yaml", connection.Source);
        Assert.AreEqual(2, connection.RoomIndex);
        Assert.AreEqual(badConnections.Name, connection.RoomName);
        Assert.IsTrue(diagnostics.Any(d => d.Source == "later.json" && d.Id == "MultipleExitElevators"));
    }

    [TestMethod]
    public void MirrorWarningsUseOriginalSourceAndSuppression()
    {
        var room = CreateRoom();
        room.SideView = [4, 0x00, 0x0F, 0x08]; // One page.
        room.Enemies = [1];
        room.SetConnections([0, 0xFC, 0xFC, 0]); // Both sides: the warning also applies after mirroring.
        RoomValidationInput[] inputs = [new(room, "room.yml", 1)];

        var warnings = RoomValidator.Validate(inputs).Where(d => d.Id == "SinglePageRightExit").ToArray();
        CollectionAssert.AreEqual(new[] { false, true }, warnings.Select(d => d.IsMirrored).ToArray());
        Assert.IsTrue(warnings.All(d => d.Source == "room.yml" && d.RoomIndex == 1 && d.RoomName == room.Name));

        room.SuppressWarnings.Add("SinglePageRightExit");
        Assert.IsFalse(RoomValidator.Validate(inputs).Any(d => d.Id == "SinglePageRightExit"));
    }

    [TestMethod]
    [DataRow(22, true, false, false)]
    [DataRow(38, false, false, false)]
    [DataRow(38, true, false, true)]
    [DataRow(12, false, true, false)]
    [DataRow(54, false, true, false)]
    public void DropsUseTheMiddlePagesAndRespectTheUpElevator(int x, bool hasUpExit, bool outOfRange, bool conflict)
    {
        var room = CreateRoom();
        var layout = new SideviewEditable<PalaceObject>([4, 0x60, 0x0E, 0x08]);
        layout.Add(new SideviewMapCommand<PalaceObject>(x, 11, PalaceObject.PIT));
        room.SideView = layout.Finalize();
        room.HasDrop = true;
        room.SetConnections([0xFC, 0, hasUpExit ? (byte)0 : (byte)0xFC, 0xFC]);
        room.Tags.Add("NoMirror");

        var diagnostics = RoomValidator.Validate([new(room, "drop.json")]);
        Assert.AreEqual(outOfRange, diagnostics.Any(d => d.Id == "DropTilesOutsideRange"));
        Assert.AreEqual(conflict, diagnostics.Any(d => d.Id == "DropConnectorConflict"));
        Assert.IsFalse(diagnostics.Any(d => d.Id == "NoDropTilesInDropRoom"));
    }

    [TestMethod]
    public void DisabledSecondaryIsCheckedWhenItsPrimaryIsEnabled()
    {
        var (primary, secondary) = CreateLinkedRooms();
        secondary.SetConnections([0xFC, 0xFC, 0, 0xFC]);
        secondary.SideView = [4, 0x60, 0x0F, 0x08];
        RoomValidationInput[] inputs = [new(secondary, "secondary.json")];

        Assert.IsTrue(RoomValidator.Validate(inputs).Any(d => d.Id == "InvalidLinkedRoom"));
        var diagnostics = RoomValidator.Validate(inputs, [primary]);
        Assert.IsFalse(diagnostics.Any(d => d.Severity == RoomDiagnosticSeverity.Error));
        Assert.IsTrue(diagnostics.Any(d => d.Id == "ElevatorMissing" && d.RoomName == secondary.Name));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void DisabledOverrideIsCheckedOnlyWhenReferencedByAnEnabledRoom(bool primaryReferencesOverride)
    {
        var (primary, secondary) = CreateLinkedRooms();
        var disabledOverride = new Room(secondary)
        {
            Name = "Disabled secondary override",
            Overrides = secondary.Name,
            SideView = [4, 0x60, 0x0F, 0x08],
        };
        disabledOverride.SetConnections([0xFC, 0xFC, 0, 0xFC]);
        if (primaryReferencesOverride) { primary.LinkedRoomName = disabledOverride.Name; }

        var diagnostics = RoomValidator.Validate([new(disabledOverride, "disabled.json")], [primary, secondary]);

        Assert.IsFalse(diagnostics.Any(d => d.Severity == RoomDiagnosticSeverity.Error));
        Assert.AreEqual(primaryReferencesOverride, diagnostics.Any(d => d.Id == "ElevatorMissing"));
    }

    [TestMethod]
    public void DisabledCompanionIsCheckedWhenReferencedByAnEnabledOverride()
    {
        var (primary, secondary) = CreateLinkedRooms();
        primary.Enabled = false;
        var replacement = new Room(primary) { Name = "Enabled primary override", Overrides = primary.Name, Enabled = true };
        secondary.SetConnections([0xFC, 0xFC, 0, 0xFC]);
        secondary.SideView = [4, 0x60, 0x0F, 0x08];

        var diagnostics = RoomValidator.Validate([new(secondary, "secondary.json")], [primary, replacement]);

        Assert.IsFalse(diagnostics.Any(d => d.Severity == RoomDiagnosticSeverity.Error));
        Assert.IsTrue(diagnostics.Any(d => d.Id == "ElevatorMissing"));
    }

    [TestMethod]
    public void OverrideAncestorsDoNotRequireDuplicateGroups()
    {
        var original = CreateRoom();
        original.DuplicateGroup = "";
        var replacement = new Room(original) { Name = "Replacement", Overrides = original.Name };
        var latest = new Room(replacement) { Name = "Latest replacement", Overrides = replacement.Name };
        Room[] rooms = [original, replacement, latest];

        foreach (var room in rooms)
        {
            var diagnostics = RoomValidator.Validate([new(room, "rooms.json")], rooms.Where(other => other != room));
            Assert.IsFalse(diagnostics.Any(d => d.Id is "DuplicateGroupMismatch" or "DuplicateGroupOverlap"), room.Name);
        }
    }

    [TestMethod]
    public void OverridesOfTheSameBaseStillRequireDuplicateGroups()
    {
        var original = CreateRoom();
        original.DuplicateGroup = "";
        var first = new Room(original) { Name = "First replacement", Overrides = original.Name };
        var second = new Room(original) { Name = "Second replacement", Overrides = original.Name };

        var diagnostics = RoomValidator.Validate([new(first, "first.json"), new(second, "second.json")], [original]);

        CollectionAssert.AreEquivalent(new[] { first.Name, second.Name },
            diagnostics.Where(d => d.Id == "DuplicateGroupMismatch").Select(d => d.RoomName).ToArray());
    }

    [TestMethod]
    [DataRow("gtmNewgpRooms M10 modified mirror")]
    [DataRow("gtmNewgpRooms M10 Modified Mirror (SGL)")]
    [DataRow("flippedGp M41 segmented room left side DISABLE")]
    [DataRow("GP segmented drop/1up room right side DISABLE")]
    public void BundledOverridesDoNotReportSpuriousWarnings(string name)
    {
        var rooms = TestRoomFiles.LoadBundledWithSyntheticRom().RoomsInInputOrder;
        var room = rooms.Single(room => room.Name == name);

        var diagnostics = RoomValidator.Validate([new(room, "PalaceRooms.json")], rooms.Where(other => other != room));

        Assert.IsFalse(diagnostics.Any(d => d.Id is "DuplicateGroupMismatch" or "WalkthroughWall"),
            string.Join(Environment.NewLine, diagnostics));
        Assert.IsFalse(diagnostics.Any(d => d.Severity == RoomDiagnosticSeverity.Error),
            string.Join(Environment.NewLine, diagnostics));
    }

    [TestMethod]
    public void ContextRoomsResolveNamesAndLayoutsWithoutReportingTheirWarnings()
    {
        var room = CreateRoom();
        var bundled = CreateRoom();
        RoomValidationInput[] inputs = [new(room, "custom.json")];
        Assert.IsTrue(RoomValidator.Validate(inputs, [bundled]).Any(d => d.Id == "DuplicateRoomName"));

        bundled.Name = "Bundled room";
        bundled.DuplicateGroup = "";
        var context = RoomValidator.Validate(inputs, [bundled]);
        Assert.IsFalse(context.Any(d => d.Id == "DuplicateGroupMismatch"));
        Assert.IsTrue(context.All(d => d.Source == "custom.json" && d.RoomName == room.Name));

        room.DuplicateGroup = "";
        bundled.DuplicateGroup = "Shared layout";
        var first = RoomValidator.Validate(inputs, [bundled]);
        Assert.AreEqual("\"duplicateGroup\": \"Shared layout\"",
            first.Single(d => d.Id == "DuplicateGroupMismatch").SuggestedChange);
        Assert.AreEqual("duplicate_group: \"Shared layout\"",
            RoomValidator.Validate([new(room, "custom.yaml")], [bundled])
                .Single(d => d.Id == "DuplicateGroupMismatch").SuggestedChange);
        CollectionAssert.AreEqual(first.ToArray(), RoomValidator.Validate(inputs, [bundled]).ToArray());
    }

    [TestMethod]
    public void SuggestedRepairLeavesLaterChecksAndInputsUnchanged()
    {
        var room = CreateRoom();
        room.SideView = [8, 0x60, 0x0F, 0x08, 0xE4, 0, 0xF0, 0x50]; // Elevator starts at x=64.
        room.Tags.Add("NoMirror");
        var before = room.Serialize();
        RoomValidationInput[] inputs = [new(room, "overflow.json")];

        var first = RoomValidator.Validate(inputs);
        Assert.IsTrue(first.Any(d => d.Id == "PageOverflow" && d.Message.Contains("Fixed bytes:")));
        Assert.IsTrue(first.Any(d => d.Id == "ElevatorOutsideRoom"));
        Assert.IsFalse(first.Any(d => d.Severity == RoomDiagnosticSeverity.Error));
        Assert.AreEqual(before, room.Serialize());
        CollectionAssert.AreEqual(first.ToArray(), RoomValidator.Validate(inputs).ToArray());
    }

    [TestMethod]
    public void GreatPalaceChecksRetainLockedDoorRequirementWarning()
    {
        var room = CreateRoom();
        room.TargetPalaceNumber = 7;
        room.SideView = [6, 0x60, 0x0F, 0x48, 0x85, (byte)PalaceObjectShared.LOCKED_DOOR];
        room.Enemies = [1];

        Assert.IsTrue(RoomValidator.Validate([new(room, "gp.json")])
            .Any(d => d.Id == "LockedDoorNotInRequirements" && !d.IsMirrored));
    }

    [TestMethod]
    public void UnsafeEnemyCountBlocksWhenTheRoomCanBeUsed()
    {
        var room = CreateRoom();
        room.Enemies = new byte[25]; // Length header and twelve enemy records.
        room.Enemies[0] = 25;
        room.Enabled = false;
        room.SuppressWarnings.Add("UnsafeEnemyCount");
        RoomValidationInput[] inputs = [new(room, "enemies.json")];

        Assert.AreEqual(0, RoomValidator.Validate(inputs).Count);
        room.Enabled = true;
        var diagnostic = RoomValidator.Validate(inputs).Single();
        Assert.AreEqual("UnsafeEnemyCount", diagnostic.Id);
        Assert.AreEqual(RoomDiagnosticSeverity.Error, diagnostic.Severity);
    }
}
