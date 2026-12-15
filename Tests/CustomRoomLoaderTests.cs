using System.Text.Json.Nodes;
using Z2Randomizer.RandomizerCore;
using Z2Randomizer.RandomizerCore.Sidescroll.Room;

namespace Z2Randomizer.Tests;

[TestClass]
public class CustomRoomLoaderTests
{
    private const string RoomJson = """
        {"name":"Test room","author":"Test","group":"V5_0","targetPalaceNumber":null,"connections":"1001","sideview":"04600F08","enemies":"01"}
        """;

    private const string RoomYaml = """
        name: Test room
        author: Test
        group: V5_0
        target_palace_number: null
        connections: "1001"
        sideview: "04600F08"
        enemies: "01"
        """;

    private static PalaceRooms Bundled() =>
        TestRoomFiles.LoadBundledWithSyntheticRom();

    private static Task<CustomRoomLoadResult> Load(PalaceRooms bundled, RoomPoolSpec spec,
        Dictionary<string, string> files)
        => CustomRoomLoader.LoadAsync(bundled, spec, "Rooms", () => Task.FromResult<IEnumerable<string>>(files.Keys),
            name => Task.FromResult(files[name]));

    [TestMethod]
    public async Task FolderRoomsDefaultToCustomAndKeepExplicitGroups()
    {
        var spec = RoomPoolSpecDeserializer.FromString("""
            groups:
            - name: CUSTOM
              priority: 1
            """);
        var result = await Load(new PalaceRooms(Array.Empty<Room>()), spec, new()
        {
            ["default.json"] = """
                {"name":"JSON","author":"Test","palaceNumber":null,"connections":"00FCFC00","sideviewData":"04600F08","enemies":"01"}
                """,
            ["default.yaml"] = """
                name: YAML
                author: Test
                palaceNumber: null
                palaceGroup: 1
                map: 12
                connections: 0b1001
                sideviewData: "04600F08"
                enemies: "01"
                """,
            ["explicit.json"] = """
                {"name":"Explicit","author":"Test","Group":"V5_0","palaceNumber":null,"enabled":true,"bitmask":"0F","connections":"00FCFC00","sideviewData":"04600F08","enemies":"01"}
                """,
        });

        var rooms = result.RequireRooms();
        CollectionAssert.AreEqual(new[] { "JSON", "YAML" },
            rooms.RoomsByGroup(RoomGroup.CUSTOM).Select(room => room.Name).ToArray());
        Assert.AreEqual(RoomGroup.V5_0, rooms.GetRoomByName("Explicit")!.Group);
        Assert.IsNull(rooms.GetRoomByName("YAML")!.VanillaMap);
        foreach (string name in new[] { "JSON", "YAML" })
        {
            var room = rooms.GetRoomByName(name)!;
            Assert.IsTrue(room.Enabled);
            Assert.IsFalse(room.Boss == Boss.THUNDERBIRD);
            Assert.AreEqual((byte)0x0F, room.ItemPresenceBits.Single());
            Assert.AreEqual(-1, room.ElevatorScreen);
        }
    }

    [TestMethod]
    public async Task MixedFormatsLoadTogetherAndFollowConditionalPoolRules()
    {
        var spec = RoomPoolSpecDeserializer.FromString("""
            groups_include: [VANILLA]
            tags_include: [Local]
            tags:
              - name: Local
                enabled: false
                condition:
                  palace: [2]
            rooms:
              - name: Disabled local
                enabled: false
            """);
        var regular = JsonNode.Parse(RoomJson)!.AsObject();
        regular["name"] = "Disabled local";
        regular["tags"] = JsonNode.Parse("""["Local"]""");
        var yaml = RoomYaml
            .Replace("Test room", "Selected local", StringComparison.Ordinal) + "\ntags: [Local]";

        var result = await Load(Bundled(), spec, new()
        {
            ["a.json"] = regular.ToJsonString(),
            ["z.YmL"] = yaml,
            ["preview.png"] = "ignored",
            ["README.md"] = "ignored",
        });
        var rooms = result.RequireRooms();
        Assert.IsNotNull(rooms.GetRoomByName("Disabled local"));
        Assert.IsNotNull(rooms.GetRoomByName("Selected local"));
        var props = new RandomizerProperties
        {
            PalaceStyles = Enumerable.Repeat(PalaceStyle.RECONSTRUCTED, 7).ToArray(),
            RemoveItems = [],
            BlockersAnywhere = true,
            ReplaceFireWithDash = true,
            KeyLogic = KeyLogicOption.FAIRY_OR_MAGICKEY,
            MarioMode = false,
        };
        var p1 = new RoomPool(rooms, 1, props, spec);
        var p2 = new RoomPool(rooms, 2, props, spec);
        Assert.IsTrue(p1.NormalRooms.Any(room => room.Name == "Selected local"));
        Assert.IsFalse(p1.NormalRooms.Any(room => room.Name == "Disabled local"));
        Assert.IsFalse(p2.NormalRooms.Any(room => room.Name == "Selected local"));
        Assert.IsTrue(rooms.GetRoomByName("Disabled local")!.Enabled);
    }

    [TestMethod]
    public async Task DisabledOverrideRemovesTargetWheneverItIsSelected()
    {
        const string target = "winterSolstice 1 M3";
        const string exclusion = "External M3 exclusion";
        var spec = RoomPoolSpecDeserializer.FromString("""
            groups_include: [VANILLA, V4_0, CUSTOM]
            """);
        var result = await Load(Bundled(), spec, new()
        {
            ["exclusion.yaml"] = """
                name: External M3 exclusion
                overrides: winterSolstice 1 M3
                enabled: false
                """,
        });
        var palaceRooms = result.RequireRooms();
        var room = palaceRooms.GetRoomByName(exclusion)!;
        Assert.IsFalse(room.Enabled);
        CollectionAssert.AreEqual(palaceRooms.GetRoomByName(target)!.SideView, room.SideView);
        Assert.AreEqual(room.GetDeterministicHash(), new Room(room.Serialize()).GetDeterministicHash());
        Assert.IsFalse(result.Diagnostics.Any(d => d.RoomName == exclusion));

        var props = new RandomizerProperties
        {
            PalaceStyles = Enumerable.Repeat(PalaceStyle.RECONSTRUCTED, 7).ToArray(),
            BlockersAnywhere = true,
            ReplaceFireWithDash = true,
            RemoveItems = [],
            KeyLogic = KeyLogicOption.FAIRY_OR_MAGICKEY,
            MarioMode = false,
        };
        bool PoolContains(string name) => new RoomPool(palaceRooms, 1, props, spec)
            .NormalRooms.Any(room => room.Name == name);

        Assert.IsFalse(PoolContains(target));
        Assert.IsFalse(PoolContains(exclusion));

        spec.GroupsInclude = ["VANILLA", "V4_0"];
        Assert.IsTrue(PoolContains(target));
        spec.Rooms = [new RoomOverride { Name = exclusion }];
        Assert.IsFalse(PoolContains(target));
        Assert.IsTrue(PoolContains(exclusion));

        spec.Rooms[0].Enabled = false;
        Assert.IsFalse(PoolContains(target));
        Assert.IsFalse(PoolContains(exclusion));

        spec.RoomsExclude = [exclusion];
        Assert.IsTrue(PoolContains(target));
        Assert.IsTrue(palaceRooms.GetRoomByName(target)!.Enabled);
    }

    [TestMethod]
    public async Task EnemyOnlyOverrideInheritsTheBundledRoomAndReplacesItInThePool()
    {
        const string target = "winterSolstice M30";
        const string variant = "M30 with different enemies";
        var bundled = Bundled();
        var spec = new RoomPoolSpec { GroupsInclude = ["VANILLA", "V4_0"] };
        var result = await Load(bundled, spec, new()
        {
            ["enemy-change.yaml"] = """
                name: M30 with different enemies
                overrides: winterSolstice M30
                enemies: "01"
                """,
        });
        var palaceRooms = result.RequireRooms();
        var original = palaceRooms.GetRoomByName(target)!;
        var replacement = palaceRooms.GetRoomByName(variant)!;
        Assert.AreEqual(RoomGroup.CUSTOM, replacement.Group);
        Assert.AreEqual(original.Author, replacement.Author);
        CollectionAssert.AreEqual(original.SuppressWarnings, replacement.SuppressWarnings);
        CollectionAssert.AreEqual(original.SideView, replacement.SideView);
        CollectionAssert.AreEqual(original.Connections, replacement.Connections);
        CollectionAssert.AreEqual(new byte[] { 1 }, replacement.Enemies);
        Assert.IsTrue(original.Enemies!.Length > 1);

        var props = new RandomizerProperties
        {
            PalaceStyles = Enumerable.Repeat(PalaceStyle.RECONSTRUCTED, 7).ToArray(),
            BlockersAnywhere = true,
            ReplaceFireWithDash = true,
            RemoveItems = [],
            KeyLogic = KeyLogicOption.FAIRY_OR_MAGICKEY,
            MarioMode = false,
        };
        var roomNames = new RoomPool(palaceRooms, 1, props, spec).NormalRooms.Select(room => room.Name).ToArray();
        CollectionAssert.Contains(roomNames, target);
        CollectionAssert.DoesNotContain(roomNames, variant);

        spec.GroupsInclude = ["VANILLA", "V4_0", "CUSTOM"];
        roomNames = new RoomPool(palaceRooms, 1, props, spec).NormalRooms.Select(room => room.Name).ToArray();
        CollectionAssert.Contains(roomNames, variant);
        CollectionAssert.DoesNotContain(roomNames, target);
    }

    [TestMethod]
    public async Task BundledOverrideCanInheritFromAnExternalRoom()
    {
        var bundled = new PalaceRooms("""
            {"name":"Bundled variant","overrides":"External base","enemies":"01"}
            """, false);
        var original = JsonNode.Parse(RoomJson)!.AsObject();
        original["name"] = "External base";
        original.Remove("group");

        var result = await Load(bundled, new RoomPoolSpec(), new() { ["base.json"] = original.ToJsonString() });
        var palaceRooms = result.RequireRooms();
        var variant = palaceRooms.GetRoomByName("Bundled variant")!;
        Assert.IsFalse(result.Diagnostics.Any(d => d.Id == "MissingOverrideTarget"));
        Assert.AreEqual(RoomGroup.NONE, variant.Group);
        CollectionAssert.AreEqual(palaceRooms.GetRoomByName("External base")!.SideView, variant.SideView);
        CollectionAssert.AreEqual(new byte[] { 1 }, variant.Enemies);
    }

    [TestMethod]
    public async Task OverrideReferencesAreCheckedAcrossTheBundledAndExternalRooms()
    {
        var original = JsonNode.Parse(RoomJson)!.AsObject();
        original["name"] = "Bundled target";
        original["enabled"] = false;
        var bundled = new PalaceRooms(original.ToJsonString(), false);
        var replacement = RoomYaml
            .Replace("Test room", "Replacement", StringComparison.Ordinal);

        var result = await Load(bundled, new RoomPoolSpec(), new()
        {
            ["replacement.yaml"] = replacement + "\noverrides: Bundled target",
        });
        var room = result.RequireRooms().GetRoomByName("Replacement")!;
        Assert.AreEqual("Bundled target", room.Overrides);
        Assert.IsFalse(result.Diagnostics.Any(d => d.Id == "MissingOverrideTarget"));
        Assert.AreEqual(room.Overrides, new Room(room.Serialize()).Overrides);
        Assert.AreEqual(room.GetDeterministicHash(), new Room(room.Serialize()).GetDeterministicHash());
        Assert.AreNotEqual(room.GetDeterministicHash(), new Room(room) { Overrides = null }.GetDeterministicHash());

        var missing = await Load(bundled, new RoomPoolSpec(), new()
        {
            ["replacement.yaml"] = replacement + "\noverrides: bundled target",
        });
        Assert.IsNotNull(missing.Rooms);
        var warning = missing.Diagnostics.Single(d => d.Id == "MissingOverrideTarget");
        Assert.AreEqual(RoomDiagnosticSeverity.Warning, warning.Severity);
        Assert.AreEqual("replacement.yaml", warning.Source);
        Assert.AreEqual("Replacement", warning.RoomName);
    }

    [TestMethod]
    [DataRow("Replacement")]
    [DataRow("Bundled target")]
    public async Task OverrideCyclesBlockLoading(string replacementTarget)
    {
        var original = JsonNode.Parse(RoomJson)!.AsObject();
        original["name"] = "Bundled target";
        original["overrides"] = "Replacement";
        var replacement = new Room(RoomJson)
        {
            Name = "Replacement",
            Overrides = replacementTarget,
            Enabled = false,
        };

        var result = await Load(new PalaceRooms(original.ToJsonString(), false), new RoomPoolSpec(), new()
        {
            ["replacement.json"] = replacement.Serialize(),
        });
        Assert.IsNull(result.Rooms);
        Assert.IsTrue(result.Diagnostics.Any(d => d.Id == "CyclicRoomOverride" &&
            d.Severity == RoomDiagnosticSeverity.Error && d.RoomName == replacement.Name));
    }

    [TestMethod]
    public async Task AggregatesInputAndOverrideErrorsBeforeReturningRooms()
    {
        var bundled = Bundled();
        var result = await Load(bundled, RoomPoolSpecDeserializer.FromString("""
            groups_include: [FakeGroup]
            rooms_include: [TriforceOfCourage M5]
            rooms_exclude: [Missing excluded room]
            rooms:
              - name: triforceOfCourage M5
                enemies: "03"
              - name: Missing room
            """), new()
        {
            ["bad.json"] = "!",
            ["malformed.json"] = RoomJson.Replace("1001", "00FC", StringComparison.Ordinal),
            ["collision.yaml"] = RoomYaml.Replace("Test room", "aaron jam 4_4 P1_M1", StringComparison.Ordinal),
        });
        var errors = result.Diagnostics.Where(d => d.Severity == RoomDiagnosticSeverity.Error).ToArray();

        Assert.IsNull(result.Rooms);
        CollectionAssert.AreEquivalent(new[] { "InvalidRoomFile", "InvalidConnections", "DuplicateRoomName",
            "UnknownRoomGroup", "UnknownRoomName", "UnknownRoomName", "UnknownRoomOverride", "InvalidEnemies" },
            errors.Select(d => d.Id).ToArray());
        StringAssert.Contains(errors.Single(d => d.RoomName == "TriforceOfCourage M5").Message, "rooms_include");
        StringAssert.Contains(errors.Single(d => d.RoomName == "Missing excluded room").Message, "rooms_exclude");
        var effective = errors.Single(d => d.Id == "InvalidEnemies");
        Assert.AreEqual("CustomRoomPool.yaml", effective.Source);
        Assert.AreEqual("triforceOfCourage M5", effective.RoomName);
        Assert.AreNotEqual(1, bundled.GetRoomByName("triforceOfCourage M5")!.Enemies!.Length);
    }

    [TestMethod]
    public async Task EmptyFolderPreservesBundledIdentityAndSuppressesBundledAdvisories()
    {
        var bundled = Bundled();
        var result = await CustomRoomLoader.LoadAsync(bundled, new RoomPoolSpec(), "Rooms",
            () => throw new DirectoryNotFoundException(), _ => throw new InvalidOperationException());
        Assert.AreEqual(bundled.Hash, result.RequireRooms().Hash);
        Assert.AreEqual(0, result.Diagnostics.Count);
    }

    [TestMethod]
    public async Task LoadedHashCoversAllDefinitionsAndIgnoresFormatAndSuppressions()
    {
        var bundled = new PalaceRooms(Array.Empty<Room>());
        const string alpha = """
            {"name":"Alpha","author":"Test","group":"NONE","palaceNumber":null,"bitmask":"0F","connections":"00FCFC00","enemies":"01","sideviewData":"04600F08"}
            """;
        const string beta = """
            {"name":"Beta","author":"Test","group":"NONE","palaceNumber":null,"bitmask":"0F","connections":"00FCFC00","enemies":"01","sideviewData":"04600F08"}
            """;
        const string yamlAlpha = """
            name: Alpha
            author: Test
            palaceNumber: null
            group: NONE
            itembits: 0b1111
            connections: 0b1001
            enemies: "01"
            sideviewData: "04600F08"
            suppress_warnings: [Existing]
            """;
        var expected = await Load(bundled, new RoomPoolSpec(), new()
        {
            ["both.json"] = $"[{beta},{alpha}]",
        });
        var same = await Load(bundled, new RoomPoolSpec { TagsInclude = ["Local"] }, new()
        {
            ["alpha.yml"] = yamlAlpha,
            ["beta.json"] = beta,
        });
        var changed = await Load(bundled, new RoomPoolSpec(), new()
        {
            ["alpha.yml"] = yamlAlpha + "\nmirrorSideviewData: \"04600F08\"",
            ["beta.json"] = beta,
        });
        Assert.IsNotNull(expected.LoadedRoomsHash);
        Assert.AreEqual(expected.LoadedRoomsHash, same.LoadedRoomsHash);
        Assert.IsNotNull(changed.LoadedRoomsHash);
        Assert.AreNotEqual(expected.LoadedRoomsHash, changed.LoadedRoomsHash);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task SuppressionLinesPreserveExistingIdsAndApplyOnReload(bool useOverride)
    {
        const string definition = """
            name: Example
            author: Test
            palaceNumber: null
            group: NONE
            enabled: true
            itembits: 0b1111
            connections: 0b1001
            enemies: "01"
            sideviewData: "04000F08"
            elevatorScreen: -1
            hasItem: true
            suppress_warnings: [Existing]
            """;
        var files = new Dictionary<string, string> { ["room.yaml"] = definition };
        var bundled = new PalaceRooms(Array.Empty<Room>());
        var spec = new RoomPoolSpec
        {
            Rooms = useOverride ? [new RoomOverride { Name = "Example", Enemies = "01" }] : null,
        };
        var first = await Load(bundled, spec, files);
        var warning = first.Diagnostics.First(d => d.Id == "SinglePageRightExit");
        Assert.AreEqual("room.yaml", warning.Source);
        Assert.AreEqual("suppress_warnings: [\"Existing\", \"SinglePageRightExit\"]", warning.SuppressionLine);
        var hasItem = first.Diagnostics.Single(d => d.Id == "HasItemMismatch");
        Assert.AreEqual("has_item: false", hasItem.SuggestedChange);
        var combined = warning.AllRoomWarningsSuppressionLine!;
        Assert.StartsWith("suppress_warnings: [\"Existing\",", combined);
        StringAssert.Contains(combined, "\"HasItemMismatch\"");
        StringAssert.Contains(combined, "\"SinglePageRightExit\"");

        files["room.yaml"] = definition.Replace("suppress_warnings: [Existing]", combined);
        var reloaded = await Load(bundled, spec, files);
        Assert.AreEqual(first.LoadedRoomsHash, reloaded.LoadedRoomsHash);
        Assert.IsFalse(reloaded.Diagnostics.Any(d => d.Severity == RoomDiagnosticSeverity.Warning));

        if (useOverride)
        {
            var bundledOverride = await Load(first.RequireRooms(), spec, []);
            var bundledWarning = bundledOverride.Diagnostics.First(d => d.Id == warning.Id);
            Assert.AreEqual(CustomRoomLoader.SpecFilename, bundledWarning.Source);
            Assert.IsNull(bundledWarning.SuppressionLine);
            Assert.IsNull(bundledWarning.AllRoomWarningsSuppressionLine);
        }
    }

    [TestMethod]
    public async Task CustomPoolOverridesStayWithinTheMatchingPalaceAndPool()
    {
        var bundled = Bundled();
        var room = bundled.GetRoomByName("triforceOfCourage M5")!;
        var original = room.Serialize();
        int initialPriority = room.Priority;
        var spec = RoomPoolSpecDeserializer.FromString("""
            groups_include: [VANILLA, V4_0, V5_0]
            groups:
              - name: V5_0
                priority: 9
                condition:
                  palace: [1]
            rooms:
              - name: triforceOfCourage M5
                itembits: 3
            """);
        var result = await Load(bundled, spec, []);
        var palaceRooms = result.RequireRooms();
        var props = new RandomizerProperties
        {
            PalaceStyles = Enumerable.Repeat(PalaceStyle.RECONSTRUCTED, 7).ToArray(),
            RemoveItems = [],
            BlockersAnywhere = true,
            ReplaceFireWithDash = true,
            KeyLogic = KeyLogicOption.FAIRY_OR_MAGICKEY,
            MarioMode = false,
        };
        var first = new RoomPool(palaceRooms, 1, props, spec);
        var second = new RoomPool(palaceRooms, 2, props, spec);
        var firstRoom = first.NormalRooms.Concat(first.ItemRooms).Single(r => r.Name == room.Name);
        var secondRoom = second.NormalRooms.Concat(second.ItemRooms).Single(r => r.Name == room.Name);
        var firstPrioritized = first.NormalRooms.First(r => r.Group == RoomGroup.V5_0 && r.TargetPalaceNumber == null);
        var secondEquivalent = second.NormalRooms.Single(r => r.Name == firstPrioritized.Name);
        Assert.AreEqual(9, firstPrioritized.Priority);
        Assert.AreEqual(palaceRooms.GetRoomByName(firstPrioritized.Name)!.Priority, secondEquivalent.Priority);
        Assert.AreEqual((byte)3, firstRoom.ItemPresenceBits[0]);
        firstRoom.ItemPresenceBits[0] = 0;
        Assert.AreEqual((byte)3, secondRoom.ItemPresenceBits[0]);
        Assert.AreEqual(initialPriority, palaceRooms.GetRoomByName(room.Name)!.Priority);
        Assert.AreEqual(original, palaceRooms.GetRoomByName(room.Name)!.Serialize());
        Assert.AreEqual(original, room.Serialize());
    }
}
