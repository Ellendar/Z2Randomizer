using System.Diagnostics;
using System.Text.Json;
using Z2Randomizer.RandomizerCore;
using Z2Randomizer.RandomizerCore.Enemy;
using Z2Randomizer.RandomizerCore.Sidescroll;
using Z2Randomizer.RandomizerCore.Sidescroll.Palace;
using Z2Randomizer.RandomizerCore.Sidescroll.Room;

namespace Z2Randomizer.Tests;

[TestClass]
public class RoomSerializationTests
{
    [TestMethod]
    [DataRow("07600F08A00F0A", "no major item")]
    [DataRow("04600F08", "no major item")]
    [DataRow("0A600F08A00F00A10F01", "more than one major item")]
    public void BothItemRoomWritesRequireExactlyOneNonMinorItem(string sideview, string expectedMessage)
    {
        var room = new Room($$"""
            {"name":"Test item room","author":"Test","targetPalaceNumber":6,"connections":"1001",
             "hasItem":true,"sideview":"{{sideview}}","enemies":"01"}
            """)
        {
            Collectable = Collectable.HAMMER,
            FinalPalaceNumber = 6,
        };
        var (rom, sideviewAddress) = CreateLinkedItemRoom(room, sideview);

        var temporaryError = Assert.ThrowsExactly<UserFacingException>(() => room.UpdateSideviewItem(Collectable.HAMMER));
        var finalError = Assert.ThrowsExactly<UserFacingException>(() =>
            PalaceRoomRomWriter.WriteItemRoomCollectable(room, Collectable.BOOTS, rom));

        StringAssert.Contains(temporaryError.Message, room.Name);
        StringAssert.Contains(temporaryError.Message, expectedMessage);
        Assert.AreEqual(temporaryError.Message, finalError.Message);
        Assert.AreEqual(sideview, Convert.ToHexString(room.SideView));
        Assert.AreEqual(sideview, Convert.ToHexString(rom.GetBytes(sideviewAddress, sideview.Length / 2)));
    }

    [TestMethod]
    public void ItemRoomWritesPreserveMinorItemsAndBackgroundMap()
    {
        var room = new Room("""
            {"name":"Item room","author":"Test","targetPalaceNumber":6,"connections":"1001",
             "hasItem":true,"sideview":"0A600F09A00F0AA10F00","enemies":"01"}
            """)
        {
            Collectable = Collectable.HAMMER,
            FinalPalaceNumber = 6,
        };
        const string linkedSideview = "0C600F09E100A00F0AA10F06";
        var (rom, sideviewAddress) = CreateLinkedItemRoom(room, linkedSideview);

        room.UpdateSideviewItem(Collectable.HAMMER);
        PalaceRoomRomWriter.WriteItemRoomCollectable(room, Collectable.LARGE_BAG, rom);

        Assert.AreEqual("0A600F09A00F0AA10F06", Convert.ToHexString(room.SideView));
        Assert.AreEqual("0C600F09E100A00F0AA10F0C",
            Convert.ToHexString(rom.GetBytes(sideviewAddress, linkedSideview.Length / 2)));
    }

    private static (ROM Rom, int SideviewAddress) CreateLinkedItemRoom(Room room, string sideview)
    {
        var rom = new ROM(new byte[ROM.RomSize]);
        const int pointer = 0xA000;
        int sideviewAddress = NesPointer.ConvertNesPtrToPrgRomAddr(0x1C, pointer);
        int pointerAddress = RomMap.GetPalaceSideviewPointerAddress(PalaceGrouping.Palace346, room.Map);
        rom.Put(pointerAddress, (byte)(pointer & 0xFF), (byte)(pointer >> 8));
        rom.Put(sideviewAddress, sideview);
        return (rom, sideviewAddress);
    }

    [TestMethod]
    public void ElevatorPageFollowsSideviewAndMirroredWidth()
    {
        var room = new Room("""
            {"name":"Elevator","author":"Test","targetPalaceNumber":null,"connections":"0010",
             "sideview":"06208808F754","enemies":"01","elevatorScreen":3}
            """);

        Assert.AreEqual(0, room.ElevatorScreen);
        Assert.AreEqual(1, room.Mirror<PalaceObject, EnemiesPalace125>().ElevatorScreen);
        using var serialized = JsonDocument.Parse(room.Serialize());
        Assert.IsFalse(serialized.RootElement.TryGetProperty("elevatorScreen", out _));

        room.SideView = Convert.FromHexString("08208808E100F754");
        Assert.AreEqual(1, room.ElevatorScreen);

        room.SetConnections([0xFC, 0, 0xFC, 0xFC]);
        room.HasDrop = true;
        Assert.AreEqual(-1, room.ElevatorScreen);

        room.LinkedRoomName = "Companion";
        Assert.AreEqual(1, room.ElevatorScreen);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void DisabledSegmentHasNoRoomDataWhenPrimaryIsInAnotherFile(bool hasOldFields)
    {
        const string primary = """
            {"name":"Primary","author":"Test","linkedRoomName":"Secondary","targetPalaceNumber":7,
             "connections":"1000","sideview":"04600F08","mirrorSideview":"04600F09",
             "enemies":"035A04","itemPresenceBits":"0101"}
            """;
        const string secondary = """
            name: Secondary
            author: Test
            linked_room_name: Primary
            enabled: false
            connections: "0001"
            """;
        const string oldFields = """

            target_palace_number: 1
            sideview: "ignored"
            mirror_sideview: "ignored"
            enemies: "ignored"
            enemy_shuffle: []
            item_presence_bits: "ignored"
            """;
        var rooms = new List<RoomValidationInput>();
        var diagnostics = new List<RoomDiagnostic>();

        RoomFileReader.Read([("secondary.yaml", secondary + (hasOldFields ? oldFields : "")),
            ("primary.json", primary)], rooms, diagnostics);

        Assert.IsEmpty(diagnostics, string.Join(Environment.NewLine, diagnostics));
        var secondaryRoom = rooms[0].Room;
        var enabled = rooms[1].Room;
        Assert.AreEqual("Secondary", secondaryRoom.Name);
        Assert.IsTrue(secondaryRoom.HasRightExit);
        Assert.IsFalse(secondaryRoom.HasLeftExit);
        Assert.IsNull(secondaryRoom.TargetPalaceNumber);
        Assert.IsEmpty(secondaryRoom.SideView);
        Assert.IsNull(secondaryRoom.MirrorSideView);
        Assert.IsNull(secondaryRoom.Enemies);
        Assert.IsNull(secondaryRoom.EnemyShuffle);
        Assert.IsEmpty(secondaryRoom.ItemPresenceBits);
        Assert.AreEqual(7, enabled.TargetPalaceNumber);
        Assert.AreEqual(0b0101, enabled.ItemPresenceBits[0]);
        Assert.AreEqual("04600F08", Convert.ToHexString(enabled.SideView));
        CollectionAssert.AreEqual(Convert.FromHexString("04600F09"), enabled.MirrorSideView);
        Assert.AreEqual("035A04", Convert.ToHexString(enabled.Enemies!));
        using var serialized = JsonDocument.Parse(secondaryRoom.Serialize());
        foreach (string field in new[] { "sideview", "mirrorSideview", "enemies", "enemyShuffle", "targetPalaceNumber", "itemPresenceBits" })
        {
            Assert.IsFalse(serialized.RootElement.TryGetProperty(field, out _), field);
        }
    }

    [TestMethod]
    public void DuplicateLinkedPrimaryReportsAmbiguousNameRatherThanMissingSharedFields()
    {
        const string definitions = """
            - name: Primary
              author: Test
              linked_room_name: Secondary
              target_palace_number: null
              connections: "1000"
              sideview: "04600F08"
              enemies: "01"
            - name: Secondary
              author: Test
              linked_room_name: Primary
              enabled: false
              connections: "0001"
            """;
        var rooms = new List<RoomValidationInput>();
        var diagnostics = new List<RoomDiagnostic>();

        RoomFileReader.Read([("older.yaml", definitions), ("newer.yaml", definitions)], rooms, diagnostics);

        Assert.HasCount(2, diagnostics);
        foreach (var diagnostic in diagnostics)
        {
            Assert.AreEqual("Secondary", diagnostic.RoomName);
            Assert.AreEqual(RoomDiagnosticSeverity.Error, diagnostic.Severity);
            StringAssert.Contains(diagnostic.Message, "Linked room \"Primary\" is ambiguous");
        }
    }

    [TestMethod]
    public void OmittedOptionalFieldsMatchExplicitDefaultsInBothFormats()
    {
        const string explicitDefaults = """
            {
                "name": "Example",
                "author": "Test",
                "connections": "1001",
                "sideview": "04600F08",
                "enemies": "01",
                "enabled": true,
                "group": "NONE",
                "itemPresenceBits": "1111",
                "boss": "NONE",
                "hasDrop": false,
                "hasDroppableElevator": false,
                "hasItem": false,
                "isBossRoom": false,
                "isDropZone": false,
                "isEntrance": false,
                "isStub": false,
                "priority": 0,
                "duplicateGroup": "",
                "requirements": [],
                "suppressWarnings": [],
                "tags": [],
                "linkedRoomName": null,
                "mirrorSideview": null,
                "targetPalaceNumber": null,
                "vanillaMap": null
            }
            """;
        const string minimalJson = """
            {"name":"Example","author":"Test","targetPalaceNumber":null,"connections":"1001","sideview":"04600F08","enemies":"01"}
            """;
        const string minimalYaml = """
            name: Example
            author: Test
            target_palace_number: null
            connections: "1001"
            sideview: "04600F08"
            enemies: "01"
            """;

        using var document = JsonDocument.Parse(explicitDefaults);
        var fields = RoomDefinitionFields.Read(document.RootElement);
        CollectionAssert.AreEquivalent(
            new[] { "name", "author", "targetPalaceNumber", "connections", "sideview", "enemies" },
            fields.Where(field => !RoomDefinitionFields.IsDefaultValue(field.Key, field.Value, vanilla: false))
                .Select(field => field.Key).ToArray());

        var rooms = new List<RoomValidationInput>();
        var diagnostics = new List<RoomDiagnostic>();
        RoomFileReader.Read("explicit.json", explicitDefaults, rooms, diagnostics);
        RoomFileReader.Read("minimal.json", minimalJson, rooms, diagnostics);
        RoomFileReader.Read("minimal.yaml", minimalYaml, rooms, diagnostics);
        Assert.IsEmpty(diagnostics, string.Join(Environment.NewLine, diagnostics));

        var expected = rooms[0].Room;
        foreach (var input in rooms.Skip(1))
        {
            Assert.AreEqual(expected.GetDeterministicHash(), input.Room.GetDeterministicHash(), input.Source);
            Assert.AreEqual(expected.Serialize(), input.Room.Serialize(), input.Source);
        }
    }

    [TestMethod]
    [DataRow(RoomGroup.CUSTOM, null, 3, 6)]
    [DataRow(RoomGroup.CUSTOM, null, null, 2)]
    [DataRow(RoomGroup.V5_0, null, 7, 3)]
    [DataRow(RoomGroup.VANILLA, 1, null, 3)]
    [DataRow(RoomGroup.VANILLA, 3, 5, 5)]
    public void PlacementAndCopyPreserveRomOriginAndPoolRestriction(
        RoomGroup group, int? vanillaPalace, int? sourcePalace, int placedPalace)
    {
        string palaceField = sourcePalace?.ToString() ?? "null";
        string vanillaPalaceField = vanillaPalace?.ToString() ?? "null";
        var room = new Room($$"""
            {
                "name":"Source room", "author":"Test", "group":"{{group}}",
                "targetPalaceNumber":{{palaceField}}, "vanillaPalaceNumber":{{vanillaPalaceField}},
                "vanillaMap":0, "connections":"1001", "sideview":"04600F08", "enemies":"01"
            }
            """);
        Assert.IsNull(room.FinalPalaceNumber);
        int definitionHash = room.GetDeterministicHash();

        room.FinalPalaceNumber = placedPalace;
        var copy = new Room(room);

        Assert.AreEqual(vanillaPalace, copy.VanillaPalaceNumber);
        Assert.AreEqual(sourcePalace, copy.TargetPalaceNumber);
        Assert.AreEqual(placedPalace, copy.FinalPalaceNumber);
        Assert.AreEqual(PalaceGroupingExtension.FromNumber(placedPalace), copy.PalaceGroup);
        Assert.AreEqual(definitionHash, copy.GetDeterministicHash());
        using var serialized = JsonDocument.Parse(copy.Serialize());
        Assert.AreEqual(palaceField, serialized.RootElement.GetProperty("targetPalaceNumber").GetRawText());
        Assert.AreEqual(vanillaPalaceField, serialized.RootElement.GetProperty("vanillaPalaceNumber").GetRawText());
        Assert.IsFalse(serialized.RootElement.TryGetProperty("finalPalaceNumber", out _));
    }

    [TestMethod]
    public void CopyPreservesRoomDataAndKeepsMutableFieldsSeparate()
    {
        var source = new Room
        {
            Name = "Room to copy",
            SideView = [4, 0x60, 0x0F, 0x08],
            Enemies = [1],
            GeneratedEnemies = new GeneratedEnemyData([1]),
            ItemPresenceBits = [0x0F],
            Priority = 7,
            Tags = ["Custom"],
            SuppressWarnings = ["ElevatorMissing"],
            Left = new Room(),
            LinkRequirements = new Requirements([RequirementType.JUMP]),
        };
        source.SetConnections([0, 0xFC, 0, 0xFC]);
        source.SetEffectiveRequirements(new Requirements([RequirementType.TANOOKI]), isMario: true);

        var copy = new Room(source);

        Assert.AreEqual(source.GetDeterministicHash(), copy.GetDeterministicHash());
        Assert.AreEqual(7, copy.Priority);
        Assert.IsTrue(copy.GetEffectiveRequirements(isMario: true).Contains(RequirementType.TANOOKI));
        Assert.IsTrue(copy.HasUpExit);
        Assert.IsFalse(copy.HasDownExit);
        Assert.IsNull(copy.Left);
        Assert.IsNull(copy.GeneratedEnemies);

        copy.Connections[2] = 0xFC;
        copy.Tags.Clear();
        copy.SuppressWarnings.Clear();
        Assert.AreEqual((byte)0, source.Connections[2]);
        CollectionAssert.AreEqual(new[] { "Custom" }, source.Tags);
        CollectionAssert.AreEqual(new[] { "ElevatorMissing" }, source.SuppressWarnings);
    }

    [TestMethod]
    public void TestSerialization()
    {
        string roomJson = """
{
    "name": "testName",
    "enabled": true,
    "group": "vanilla",
    "author": "palace1vanilla",
    "vanillaMap": 4,
    "connections": "0F000214",
    "enemies": "050F0B00CB",
    "sideview": "3A600E08D208420022C8420022C8420022C8420022C8420022C8420022C84200D40E07F1F050B071D708420022C8420022C8420022C84200D20E",
    "itemPresenceBits": "1111",
    "isFairyBlocked": false,
    "isGloveBlocked": false,
    "isDownstabBlocked": false,
    "isUpstabBlocked": false,
    "isJumpBlocked": false,
    "hasItem": false,
    "boss": "NONE",
    "hasDrop": false,
    "elevatorScreen": 2,
    "memoryAddress": 67387,
    "IsUpDownReversed": false,
    "isDropZone": false
}
""";

        Room room = new Room(roomJson);
        String serialized = room.Serialize();
        Debug.WriteLine(serialized);
        room = new Room(serialized);
    }

    [TestMethod]
    public void TestDeserialization()
    {
        //string roomJson = "{\"name\": \"testName\", \"enabled\": true, \"group\": \"palace1vanilla\", \"map\": 4, \"connections\": \"0F000214\", \"enemies\": \"050F0B00CB\", \"sideviewData\": \"3A600E08D208420022C8420022C8420022C8420022C8420022C8420022C84200D40E07F1F050B071D708420022C8420022C8420022C84200D20E\", \"bitmask\": \"0F\", \"isFairyBlocked\": false, \"isGloveBlocked\": false, \"isDownstabBlocked\": false, \"isUpstabBlocked\": false, \"isJumpBlocked\": false, \"hasItem\": false, \"hasBoss\": false, \"hasDrop\": false, \"elevatorScreen\": 2, \"memoryAddress\": \"01073B\", \"IsUpDownReversed\": false, \"isDropZone\": false}";
        string roomJson = """
            {
            "itemPresenceBits": "1111",
            "connections": "0F000214",
            "elevatorScreen": 2,
            "enabled": true,
            "enemies": "050F0B00CB",
            "group": "VANILLA", 
            "author": "vanilla",
            "boss": "NONE",
            "hasDrop": false,
            "hasItem": false,
            "targetPalaceNumber": null,
            "linkedRoomName": null,
            "isDropZone": false,
            "isEntrance": false,
            "IsUpDownReversed": false,
            "vanillaMap": 4,
            "memoryAddress": 67387,
            "name": "testName",
            "requirements":
                [
                ],
            "sideview": "3A600E08D208420022C8420022C8420022C8420022C8420022C8420022C84200D40E07F1F050B071D708420022C8420022C8420022C84200D20E"
            }
            """;

        Room room = new Room(roomJson);
        Assert.AreEqual("testName", room.Name);
    }

    [TestMethod]
    public void TestBulkDeserialization()
    {
        //Deserialization has changed and so this test is now outdated.
        //TODO: Replace this with a proper test.
        /*
        Dictionary<RoomGroup, List<Room>> roomsByGroup = new();
        string roomsJson = File.ReadAllText("PalaceRooms.json");
        dynamic rooms = JsonConvert.DeserializeObject(roomsJson)!;
        foreach (var obj in rooms)
        {
            Room room = new(obj.ToString());
            if (!roomsByGroup.ContainsKey(room.Group))
            {
                roomsByGroup.Add(room.Group, new List<Room>());
            }
            roomsByGroup[room.Group].Add(room);
        }
        */
    }

    public class StandardByteArrayEqualityComparer : IEqualityComparer<byte[]>
    {
        public bool Equals(byte[]? x, byte[]? y)
        {
            if (x == null)
            {
                return y == null;
            }
            if (y == null)
            {
                return false;
            }
            if (x.Length != y.Length)
            {
                return false;
            }
            for (int i = 0; i < x.Length; i++)
            {
                if (x[i] != y[i])
                {
                    return false;
                }
            }
            return true;
        }

        public int GetHashCode(byte[] room)
        {
            int result = 17;
            for (int i = 0; i < room.Length; i++)
            {
                unchecked
                {
                    result = result * 23 + room[i];
                }
            }
            return result;
        }
    }

    [TestMethod]
    public void RoomsContainsNoDuplcateRooms()
    {
        //TODO: REIMPLEMENT THIS
        /*
        bool useCustomRooms = false;
        List<Room> rooms = new List<Room>();
        rooms.AddRange(PalaceRooms.Palace1Vanilla(useCustomRooms));
        rooms.AddRange(PalaceRooms.Palace2Vanilla(useCustomRooms));
        rooms.AddRange(PalaceRooms.Palace3Vanilla(useCustomRooms));
        rooms.AddRange(PalaceRooms.Palace4Vanilla(useCustomRooms));
        rooms.AddRange(PalaceRooms.Palace5Vanilla(useCustomRooms));
        rooms.AddRange(PalaceRooms.Palace6Vanilla(useCustomRooms));
        rooms.AddRange(PalaceRooms.RoomJamGTM(useCustomRooms));
        rooms.AddRange(PalaceRooms.DMInPalaces(useCustomRooms));
        rooms.AddRange(PalaceRooms.WinterSolstice(useCustomRooms));
        rooms.AddRange(PalaceRooms.MaxRoomJam(useCustomRooms));
        rooms.AddRange(PalaceRooms.DusterRoomJam(useCustomRooms));
        rooms.AddRange(PalaceRooms.AaronRoomJam(useCustomRooms));
        rooms.AddRange(PalaceRooms.KnightcrawlerRoomJam(useCustomRooms));
        rooms.AddRange(PalaceRooms.TriforceOfCourage(useCustomRooms));
        rooms.AddRange(PalaceRooms.BenthicKing(useCustomRooms));
        rooms.AddRange(PalaceRooms.EasternShadow(useCustomRooms));
        rooms.AddRange(PalaceRooms.EunosRooms(useCustomRooms));

        for (int i = 0; i < rooms.Count; i++)
        {
            for (int j = 0; j < rooms.Count; j++)
            {
                if(i != j)
                {
                    Assert.IsFalse(Util.byteArrayEqualityComparer.Equals(rooms[i].SideView, rooms[j].SideView)
                        && Util.byteArrayEqualityComparer.Equals(rooms[i].Enemies, rooms[j].Enemies)
                        && !(rooms[i].Group.EndsWith("vanilla") && rooms[j].Group.EndsWith("vanilla"))
                        , "Room# " + i + " (" + Util.ByteArrayToHexString(rooms[i].SideView) + "/" + Util.ByteArrayToHexString(rooms[i].Enemies) + ") " +
                        " is a duplicate of Room# " + j + " (" + Util.ByteArrayToHexString(rooms[j].SideView) + "/" + Util.ByteArrayToHexString(rooms[j].Enemies) + ")");
                }
            }
        }
        */
    }
}
