using System.Text.Json;
using Z2Randomizer.RandomizerCore.Sidescroll.Palace;
using Z2Randomizer.RandomizerCore.Sidescroll.Room;

namespace Z2Randomizer.Tests;

[TestClass]
public class AggregateRoomsTests
{
    [TestMethod]
    [DataRow(1, "0579077205", "STRIKE_FOR_RED_JAR")]
    [DataRow(3, "0579077205", "STRIKE_FOR_RED_JAR_OR_IRON_KNUCKLE")]
    [DataRow(7, "0579067205", "STRIKE_FOR_RED_JAR_OR_FOKKA")]
    public void ConvertedRoomsRecordTheOriginalEnemyNames(int palace, string enemies, string jarName)
    {
        var room = ReadRoom($$"""
            name: Draft
            targetPalaceNumber: {{palace}}
            enemies: "{{enemies}}"
            """);
        var converted = RoomEnemyConversion.ConvertRooms([room], new HashSet<Dictionary<string, JsonElement>>(),
            null, TextWriter.Null).Single();

        AssertLayout(converted["enemyShuffle"], $$"""
            - {type: Flying, x: 9, y: 9, default: ORANGE_MOA}
            - {enemy: STRIKE_FOR_RED_JAR, x: 2, y: 9, default: {{jarName}}}
            """);
        Assert.AreEqual(enemies, converted["enemies"].GetString());
        Assert.IsFalse(room.ContainsKey("enemyShuffle"));
    }

    [TestMethod]
    public void ExtractsOnlySharedCopiesAndKeepsRepeatedEmptyAlternatives()
    {
        // The first layout has two Small selections. BOT and MYU both convert to Small.
        var result = RoomEnemyConversion.JoinLayouts(["07720579047904,0579047205", "0572057903"],
            PalaceGrouping.Palace125, TextWriter.Null);

        AssertLayout(result, """
            - {enemy: STRIKE_FOR_RED_JAR, x: 2, y: 9}
            - {type: Small, x: 9, y: 9}
            - one_of:
              - {type: Small, x: 9, y: 9}
              - []
              - []
            """);
    }

    [TestMethod]
    public void IdenticalDecodedLayoutsNeedNoChoice()
    {
        var result = RoomEnemyConversion.JoinLayouts(["0572057904,0579037205"], PalaceGrouping.Palace125, TextWriter.Null);
        AssertLayout(result, """
            - {enemy: STRIKE_FOR_RED_JAR, x: 2, y: 9}
            - {type: Small, x: 9, y: 9}
            """);
        AssertLayout(RoomEnemyConversion.JoinLayouts(["01", "01"], PalaceGrouping.Palace125, TextWriter.Null), "[]");
    }

    [TestMethod]
    [DataRow("01,,037205")]
    [DataRow("01,")]
    [DataRow("01, 037205")]
    [DataRow("01,0372")]
    public void ReportsTheInvalidLayoutInACommaSeparatedList(string lists)
    {
        var error = Assert.Throws<FormatException>(() =>
            RoomEnemyConversion.JoinLayouts([lists], PalaceGrouping.Palace125, TextWriter.Null));
        StringAssert.Contains(error.Message, "--enemy-bytes value 2");
    }

    [TestMethod]
    [DataRow(3, "STRIKE_FOR_RED_JAR_OR_IRON_KNUCKLE")]
    [DataRow(7, "STRIKE_FOR_RED_JAR_OR_FOKKA")]
    public void ExtractsSharedJarFromOlderDrafts(int palace, string jarName)
    {
        var room = ReadRoom($$"""
            name: Draft
            targetPalaceNumber: {{palace}}
            enemyShuffle:
              - {enemy: {{jarName}}, x: 2, y: 9}
            """);
        var result = RoomEnemyConversion.AddLayouts([room], new HashSet<Dictionary<string, JsonElement>>(),
            "Draft", ["0572057904,0572058904"], null, TextWriter.Null);

        AssertLayout(result, """
            - {enemy: STRIKE_FOR_RED_JAR, x: 2, y: 9}
            - one_of:
              - []
              - {type: Small, x: 9, y: 9}
              - {type: Small, x: 9, y: 10}
            """);
    }

    [TestMethod]
    public void MergesEveryAuthoredCombinationAndPreservesPoolRestrictions()
    {
        var room = ReadRoom("""
            name: Authored
            enemies: "01"
            enemyShuffle:
              - {type: Small, x: 3, y: 9, mix_sizes: true}
              - one_of:
                - {type: Small, x: 9, y: 9, mix_sizes: false}
                - {type: Small, x: 9, y: 9, exclude: BOT}
              - one_of:
                - {enemy: STRIKE_FOR_RED_JAR, x: 2, y: 9}
                - []
            """);
        var result = RoomEnemyConversion.AddLayouts([room], new HashSet<Dictionary<string, JsonElement>>(),
            "Authored", ["0579047304"], null, TextWriter.Null);

        AssertLayout(result, """
            - {type: Small, x: 3, y: 9, mix_sizes: true}
            - one_of:
              - [{type: Small, x: 9, y: 9, mix_sizes: false}, {enemy: STRIKE_FOR_RED_JAR, x: 2, y: 9}]
              - {type: Small, x: 9, y: 9, mix_sizes: false}
              - [{type: Small, x: 9, y: 9, exclude: BOT}, {enemy: STRIKE_FOR_RED_JAR, x: 2, y: 9}]
              - {type: Small, x: 9, y: 9, exclude: BOT}
              - {type: Small, x: 9, y: 9}
            """);
        Assert.AreEqual("01", room["enemies"].GetString());
    }

    [TestMethod]
    public void ClearedShuffleFallsBackToInheritedEnemyBytesAndPalace()
    {
        var original = ReadRoom("""
            name: Base
            targetPalaceNumber: 3
            enemies: "037910"
            enemyShuffle: []
            """);
        var room = ReadRoom("""
            name: Variant
            overrides: Base
            enemyShuffle: null
            """);
        RoomEnemyConversion.AddLayouts([original, room], new HashSet<Dictionary<string, JsonElement>>(),
            "Variant", ["0572057910"], null, TextWriter.Null);

        AssertLayout(room["enemyShuffle"], """
            - {enemy: FLAME, x: 9, y: 9}
            - one_of:
              - []
              - {enemy: STRIKE_FOR_RED_JAR, x: 2, y: 9}
            """);
        Assert.IsFalse(room.ContainsKey("enemies"));
        AssertLayout(original["enemyShuffle"], "[]");
    }

    private static Dictionary<string, JsonElement> ReadRoom(string yaml)
    {
        using var document = JsonDocument.Parse(RoomYamlReader.ToJson(yaml));
        return RoomDefinitionFields.Read(document.RootElement.Clone());
    }

    private static void AssertLayout(JsonElement actual, string expectedYaml)
    {
        using var expected = JsonDocument.Parse(RoomYamlReader.ToJson(expectedYaml));
        var layout = RoomEnemyLayoutConverter.ReadLayout(expected.RootElement);
        Assert.IsTrue(JsonElement.DeepEquals(RoomEnemyConversion.ToElement(layout), actual), actual.GetRawText());
    }
}
