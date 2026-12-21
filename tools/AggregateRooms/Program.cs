using System.Text;
using System.Text.Json;
using YamlDotNet.Core;

using YamlDotNet.Core.Events;
using YamlDotNet.Serialization;
using Z2Randomizer.RandomizerCore;
using Z2Randomizer.RandomizerCore.Enemy;
using Z2Randomizer.RandomizerCore.Sidescroll;
using Z2Randomizer.RandomizerCore.Sidescroll.Palace;
using Z2Randomizer.RandomizerCore.Sidescroll.Room;

try
{
    if (args is ["--help"] or ["-h"])
    {
        PrintUsage(Console.Out);
        return 0;
    }

    var (positionals, convertEnemies, romPath, roomName, enemyBytes, palaceGroup) = ReadOptions(args);
    args = positionals;
    if (enemyBytes.Count > 0 && roomName == null)
    {
        PrintEnemyShuffle(RoomEnemyConversion.JoinLayouts(enemyBytes, palaceGroup, Console.Error));
        return 0;
    }

    bool explicitFiles = args.Length > 0 && args[0] is "--output" or "-o";
    bool printLayout = roomName != null && !explicitFiles && !Directory.Exists(args[0]);
    if (!printLayout && (explicitFiles ? args.Length < 3 : args.Length is < 2 or > 4))
    {
        PrintUsage(Console.Error);
        return 1;
    }

    string[] sources = printLayout ? args :
        explicitFiles ? args[2..] : ReadDirectory(args[0], args.Length == 4 ? args[3] : null);
    var rooms = new List<Dictionary<string, JsonElement>>();
    // Keep each file's room order. Sorting by room name changes generation order and the room hash.
    foreach (string source in sources) { ReadFile(source, rooms); }

    var selectedRooms = explicitFiles || convertEnemies || roomName != null ? rooms : SelectBundledRooms(rooms);
    var secondarySegments = FindSecondarySegments(selectedRooms).ToHashSet();
    var vanillaRooms = romPath == null ? null : new VanillaRoomData(File.ReadAllBytes(romPath));
    if (convertEnemies)
    {
        selectedRooms = RoomEnemyConversion.ConvertRooms(selectedRooms, secondarySegments, vanillaRooms, Console.Error);
    }
    else if (roomName != null)
    {
        var layout = RoomEnemyConversion.AddLayouts(selectedRooms, secondarySegments, roomName, enemyBytes, vanillaRooms, Console.Error);
        if (printLayout)
        {
            PrintEnemyShuffle(layout);
            return 0;
        }
    }

    string destination = Path.GetFullPath(args[1]);
    string extension = Path.GetExtension(destination).ToLowerInvariant();
    if (extension is not (".json" or ".yaml" or ".yml"))
    {
        throw new FormatException("Output must have a .json, .yaml, or .yml extension.");
    }

    foreach (var secondary in secondarySegments)
    {
        foreach (string field in RoomDefinitionFields.PrimaryRoomFields) { secondary.Remove(field); }
    }

    var fieldOrder = ReadOrder(!explicitFiles && args.Length >= 3 ? args[2] : null, "RoomFieldOrder");
    var canonicalNames = fieldOrder.Keys.ToDictionary(name => name, StringComparer.OrdinalIgnoreCase);
    // Explicit inputs can be used as bundled rooms or as loose rooms, which have different group defaults.
    RoomGroup? defaultGroup = explicitFiles ? null : RoomDefinitionFields.DefaultGroup;
    var outputRooms = selectedRooms
        .Select(room => OrderedFields(room, fieldOrder, canonicalNames, defaultGroup))
        .ToArray();
    byte[] bytes = extension == ".json" ? WriteJson(outputRooms) : WriteYaml(outputRooms);
    if (File.Exists(destination) && File.ReadAllBytes(destination).AsSpan().SequenceEqual(bytes)) { return 0; }

    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
    string temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
    try
    {
        File.WriteAllBytes(temporary, bytes);
        File.Move(temporary, destination, overwrite: true);
    }
    finally { File.Delete(temporary); }
    return 0;
}
catch (Exception exception) when (exception is FormatException or IOException or UnauthorizedAccessException or UserFacingException)
{
    Console.Error.WriteLine(exception.Message);
    return 1;
}

static void PrintUsage(TextWriter writer)
{
    writer.WriteLine("Usage: AggregateRooms --output <output.json|output.yaml> <input-file> [input-file ...] [--convert-enemies [--rom <base.nes>]]");
    writer.WriteLine("       AggregateRooms <bundled-room-directory> <output-file> [field-order-file] [file-order-file] [--convert-enemies [--rom <base.nes>]]");
    writer.WriteLine("       AggregateRooms [--palace <1-7>] --enemy-bytes <hex[,hex...]>");
    writer.WriteLine("       AggregateRooms [--output <output-file>] <input-file> [input-file ...] --room <name> --enemy-bytes <hex[,hex...]> [--rom <base.nes>]");
    writer.WriteLine("Separate complete layouts with commas and no spaces, or repeat --enemy-bytes.");
    writer.WriteLine("Without --output, enemy lists print as YAML enemy_shuffle. Use --palace for standalone lists (default 1).");
}

static (string[] Positionals, bool ConvertEnemies, string? RomPath, string? RoomName, List<string> EnemyBytes, PalaceGrouping PalaceGroup)
    ReadOptions(string[] args)
{
    var positionals = new List<string>();
    bool convertEnemies = false;
    string? romPath = null;
    string? roomName = null;
    PalaceGrouping? palaceGroup = null;
    var enemyBytes = new List<string>();
    for (int i = 0; i < args.Length; i++)
    {
        switch (args[i])
        {
            case "--convert-enemies":
                convertEnemies = true;
                break;
            case "--rom":
                if (romPath != null || ++i == args.Length || args[i].StartsWith("--", StringComparison.Ordinal))
                {
                    throw new FormatException("Supply one base ROM path with --rom.");
                }
                romPath = args[i];
                break;
            case "--room":
                if (roomName != null || ++i == args.Length || args[i].StartsWith("--", StringComparison.Ordinal))
                {
                    throw new FormatException("Supply one room name with --room.");
                }
                roomName = args[i];
                break;
            case "--palace":
                if (palaceGroup != null || ++i == args.Length || !int.TryParse(args[i], out int palace) ||
                    PalaceGroupingExtension.FromNumber(palace) is not { } group)
                {
                    throw new FormatException("Supply one palace number from 1 to 7 with --palace.");
                }
                palaceGroup = group;
                break;
            case "--enemy-bytes":
                if (++i == args.Length || args[i].StartsWith("--", StringComparison.Ordinal))
                {
                    throw new FormatException("Supply one or more comma-separated hexadecimal layouts after --enemy-bytes.");
                }
                enemyBytes.Add(args[i]);
                break;
            default:
                positionals.Add(args[i]);
                break;
        }
    }
    if (romPath != null && !convertEnemies && roomName == null)
    {
        throw new FormatException("--rom requires --convert-enemies or --room.");
    }
    if (roomName != null && (enemyBytes.Count == 0 || positionals.Count == 0))
    {
        throw new FormatException("--room requires a room file and --enemy-bytes.");
    }
    if (enemyBytes.Count > 0 && convertEnemies)
    {
        throw new FormatException("Choose either --convert-enemies or --enemy-bytes.");
    }
    if (enemyBytes.Count > 0 && roomName == null && positionals.Count > 0)
    {
        throw new FormatException("Use --room to add enemy lists to a room file, or omit files to print a standalone layout.");
    }
    if (palaceGroup != null && (roomName != null || enemyBytes.Count == 0))
    {
        throw new FormatException("--palace is for standalone --enemy-bytes. With --room the room determines the palace.");
    }
    return (positionals.ToArray(), convertEnemies, romPath, roomName, enemyBytes, palaceGroup ?? PalaceGrouping.Palace125);
}

static string[] ReadDirectory(string directory, string? fileOrderPath)
{
    var fileOrder = ReadOrder(fileOrderPath, "RoomFileOrder");
    var sources = Directory.EnumerateFiles(directory)
        .Where(path => Path.GetExtension(path).ToLowerInvariant() is ".json" or ".yaml" or ".yml")
        .OrderBy(path => fileOrder.GetValueOrDefault(Path.GetFileName(path), int.MaxValue))
        .ThenBy(path => path, StringComparer.Ordinal).ToArray();
    return sources.Length == 0 ? throw new FormatException("No bundled room files found.") : sources;
}

static Dictionary<string, int> ReadOrder(string? path, string resourceName)
{
    using var input = path == null
        ? typeof(JsonNodeContext).Assembly.GetManifestResourceStream(resourceName)!
        : File.OpenRead(path);
    using var reader = new StreamReader(input);
    var order = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
    while (reader.ReadLine() is { } line)
    {
        string entry = line.Trim();
        if (entry.Length == 0) { continue; }
        if (!order.TryAdd(entry, order.Count))
        {
            throw new FormatException($"Duplicate entry '{entry}' in {path ?? resourceName}.");
    }
    }
    return order;
}

static void ReadFile(string source, List<Dictionary<string, JsonElement>> rooms)
{
    int? roomIndex = null;
    try
    {
        string extension = Path.GetExtension(source).ToLowerInvariant();
        if (extension is not (".json" or ".yaml" or ".yml"))
        {
            throw new FormatException("Input must have a .json, .yaml, or .yml extension.");
        }
        bool yaml = extension is ".yaml" or ".yml";
        string text = File.ReadAllText(source);
        using var document = JsonDocument.Parse(yaml ? RoomYamlReader.ToJson(text) : text);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            rooms.Add(ReadRoom(document.RootElement, yaml));
            return;
        }
        roomIndex = 0;
        foreach (var definition in document.RootElement.EnumerateArray())
        {
            roomIndex++;
            rooms.Add(ReadRoom(definition, yaml));
        }
    }
    catch (Exception exception) when (exception is FormatException or JsonException or YamlException)
    {
        string location = roomIndex.HasValue ? $"{source}, room {roomIndex}" : source;
        throw new FormatException($"{location}: {exception.Message}", exception);
    }
}

static Dictionary<string, JsonElement> ReadRoom(JsonElement definition, bool yaml)
{
    var normalized = RoomDefinitionFields.Normalize(definition, yaml);
    var element = JsonSerializer.SerializeToElement(normalized, JsonNodeContext.Default.JsonObject);
    var fields = RoomDefinitionFields.Read(element);
    bool vanilla = RoomDefinitionFields.IsVanilla(fields);
    bool isSecondarySegment = RoomDefinitionFields.LinkedPrimaryName(fields) != null;
    if (!isSecondarySegment) { RoomDefinitionFields.CheckItemPresenceBits(fields); }
    if (RoomDefinitionFields.OverrideTarget(fields) == null)
    {
        RoomDefinitionFields.CheckRequired(fields, vanilla, isSecondarySegment);
        if (!isSecondarySegment) { RoomDefinitionFields.ReadTargetPalaceNumber(fields); }
        if (vanilla) { RoomDefinitionFields.ReadVanillaPalaceNumber(fields); }
        if (!fields.ContainsKey("connections")) { throw new FormatException("A base room needs connections."); }
    }

    if (fields.TryGetValue("connections", out var connections))
    {
        if (connections.ValueKind != JsonValueKind.String)
        {
            throw new FormatException("connections must be a quoted string of four 0 or 1 characters.");
        }
        normalized["connections"] = RoomDefinitionFields.FormatConnections(RoomDefinitionFields.ReadConnections(connections.GetString()));
        element = JsonSerializer.SerializeToElement(normalized, JsonNodeContext.Default.JsonObject);
        fields = RoomDefinitionFields.Read(element);
    }

    if (fields.TryGetValue("enemyShuffle", out var layout) && layout.ValueKind != JsonValueKind.Null)
    {
        var target = fields.GetValueOrDefault("targetPalaceNumber");
        var enemyGroup = target.ValueKind == JsonValueKind.Number && target.GetInt32() == 7
            ? EnemyGroup.PalaceGp : EnemyGroup.PalaceRegular;
        fields["enemyShuffle"] = RoomEnemyConversion.ToElement(RoomEnemyLayoutConverter.ReadLayout(layout, enemyGroup));
    }

    return fields;
}

static List<Dictionary<string, JsonElement>> SelectBundledRooms(List<Dictionary<string, JsonElement>> rooms)
{
    var includedNames = rooms.Where(room => RoomDefinitionFields.OverrideTarget(room) != null ||
            room.GetValueOrDefault("enabled").ValueKind != JsonValueKind.False)
        .Select(room => room["name"].GetString()!).ToHashSet(StringComparer.Ordinal);

    // Keep dependencies of retained rooms, including override chains and disabled linked rooms.
    // A disabled linked pair does not keep itself alive merely by naming each other.
    bool addedDependency;
    do
    {
        addedDependency = false;
        foreach (var room in rooms)
        {
            if (!includedNames.Contains(room["name"].GetString()!)) { continue; }
            foreach (string field in new[] { "overrides", "linkedRoomName" })
            {
                var reference = room.GetValueOrDefault(field);
                if (reference.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(reference.GetString()))
                {
                    addedDependency |= includedNames.Add(reference.GetString()!);
                }
            }
        }
    }
    while (addedDependency);

    return rooms.Where(room => includedNames.Contains(room["name"].GetString()!)).ToList();
}

static IEnumerable<Dictionary<string, JsonElement>> FindSecondarySegments(List<Dictionary<string, JsonElement>> rooms)
{
    var roomsByName = rooms.Where(room => room.GetValueOrDefault("name").ValueKind == JsonValueKind.String)
        .ToLookup(room => room["name"].GetString(), StringComparer.Ordinal);
    foreach (var room in rooms)
    {
        if (RoomDefinitionFields.LinkedPrimaryName(room) is not { } primaryName ||
            room.GetValueOrDefault("name") is not { ValueKind: JsonValueKind.String } name ||
            roomsByName[name.GetString()].Count() != 1) { continue; }

        var candidates = roomsByName[primaryName];
        if (candidates.Count() != 1) { continue; }
        var primary = candidates.First();
        if (primary.GetValueOrDefault("linkedRoomName") is not { ValueKind: JsonValueKind.String } linkedName ||
            !string.Equals(linkedName.GetString(), name.GetString(), StringComparison.Ordinal)) { continue; }

        // An override can inherit its enabled state from a definition outside the input.
        var enabled = primary.GetValueOrDefault("enabled").ValueKind;
        bool primaryEnabled = enabled == JsonValueKind.True ||
            (enabled == JsonValueKind.Undefined && RoomDefinitionFields.OverrideTarget(primary) == null);
        if (primaryEnabled) { yield return room; }
    }
}

static KeyValuePair<string, JsonElement>[] OrderedFields(Dictionary<string, JsonElement> fields,
    Dictionary<string, int> order, Dictionary<string, string> canonicalNames, RoomGroup? defaultGroup)
{
    bool vanilla = RoomDefinitionFields.IsVanilla(fields);
    // Overrides retain explicit defaults so they can replace inherited values.
    var fieldsToWrite = RoomDefinitionFields.OverrideTarget(fields) != null
        ? fields
        : fields.Where(pair => (vanilla || !pair.Key.Equals("vanillaMap", StringComparison.OrdinalIgnoreCase)) &&
            !RoomDefinitionFields.IsDefaultValue(pair.Key, pair.Value, vanilla, defaultGroup));
    return fieldsToWrite
        .OrderBy(pair => order.GetValueOrDefault(pair.Key, int.MaxValue))
        .ThenBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
        .Select(pair => KeyValuePair.Create(canonicalNames.GetValueOrDefault(pair.Key, pair.Key), pair.Value))
        .ToArray();
    }

static byte[] WriteJson(KeyValuePair<string, JsonElement>[][] rooms)
{
    using var output = new MemoryStream();
    using (var writer = new Utf8JsonWriter(output, new JsonWriterOptions { Indented = true }))
    {
        writer.WriteStartArray();
        foreach (var room in rooms)
        {
    writer.WriteStartObject();
            foreach (var (field, value) in room)
    {
        writer.WritePropertyName(field);
        RoomJsonWriter.WriteValue(writer, value);
    }
    writer.WriteEndObject();
}
        writer.WriteEndArray();
    }
    return output.ToArray();
}

static void PrintEnemyShuffle(JsonElement layout)
{
    var emitter = new Emitter(Console.Out, EmitterSettings.Default.WithIndentedSequences());
    var stringSerializer = new SerializerBuilder().WithQuotingNecessaryStrings(quoteYaml1_1Strings: true).BuildValueSerializer();
    emitter.Emit(new StreamStart());
    emitter.Emit(new DocumentStart());
    emitter.Emit(new MappingStart());
    emitter.Emit(new Scalar("enemy_shuffle"));
    WriteYamlValue(emitter, layout, stringSerializer, quoteStrings: false, enemyLayout: true, compactSelections: true);
    emitter.Emit(new MappingEnd());
    emitter.Emit(new DocumentEnd(true));
    emitter.Emit(new StreamEnd());
}

static byte[] WriteYaml(KeyValuePair<string, JsonElement>[][] rooms)
{
    using var output = new StringWriter();
    var emitter = new Emitter(output);
    var stringSerializer = new SerializerBuilder().WithQuotingNecessaryStrings(quoteYaml1_1Strings: true).BuildValueSerializer();
    emitter.Emit(new StreamStart());
    emitter.Emit(new DocumentStart());
    emitter.Emit(new SequenceStart(AnchorName.Empty, TagName.Empty, true, SequenceStyle.Block));
    foreach (var room in rooms)
    {
        emitter.Emit(new MappingStart());
        foreach (var (field, value) in room)
        {
            emitter.Emit(new Scalar(RoomDefinitionFields.YamlFieldName(field)));
            // Quote every byte-data and bit-string field consistently, even when it contains A-F.
            bool quoteStrings = field is "sideview" or "mirrorSideview" or "enemies" or "connections" or "itemPresenceBits";
            bool enemyLayout = field.Equals("enemyShuffle", StringComparison.OrdinalIgnoreCase);
            bool requirementLayout = field is "requirements" or "marioRequirements";
            WriteYamlValue(emitter, value, stringSerializer, quoteStrings, enemyLayout, compactSelections: enemyLayout,
                compactRequirementGroups: requirementLayout);
        }
        emitter.Emit(new MappingEnd());
    }
    emitter.Emit(new SequenceEnd());
    emitter.Emit(new DocumentEnd(true));
    emitter.Emit(new StreamEnd());
    // Only the outer room sequence has its item markers at column zero.
    string newline = EmitterSettings.Default.NewLine;
    return Encoding.UTF8.GetBytes(output.ToString().Replace($"{newline}- ", $"{newline}{newline}- ", StringComparison.Ordinal));
}

static void WriteYamlValue(IEmitter emitter, JsonElement value, IValueSerializer stringSerializer, bool quoteStrings,
    bool enemyLayout, bool compactSelections = false, bool compactRequirementGroups = false,
    SequenceStyle sequenceStyle = SequenceStyle.Block)
{
    switch (value.ValueKind)
    {
        case JsonValueKind.Object:
            emitter.Emit(compactSelections && value.TryGetProperty("x", out _)
                ? new MappingStart(AnchorName.Empty, TagName.Empty, true, MappingStyle.Flow)
                : new MappingStart());
            foreach (var field in value.EnumerateObject())
            {
                emitter.Emit(new Scalar(enemyLayout ? RoomDefinitionFields.YamlFieldName(field.Name) : field.Name));
                WriteYamlValue(emitter, field.Value, stringSerializer, quoteStrings: false, enemyLayout, compactSelections,
                    compactRequirementGroups);
            }
            emitter.Emit(new MappingEnd());
            break;
        case JsonValueKind.Array:
            emitter.Emit(new SequenceStart(AnchorName.Empty, TagName.Empty, true, sequenceStyle));
            foreach (var element in value.EnumerateArray())
            {
                // In a one_of, a single selection can stand alone without a surrounding list.
                var item = compactSelections && element.ValueKind == JsonValueKind.Array && element.GetArrayLength() == 1
                    ? element[0] : element;
                // Keep the OR list in block style, but put each nested AND group on one line.
                var nestedStyle = compactRequirementGroups ? SequenceStyle.Flow : SequenceStyle.Block;
                WriteYamlValue(emitter, item, stringSerializer, quoteStrings, enemyLayout, compactSelections,
                    compactRequirementGroups, nestedStyle);
            }
            emitter.Emit(new SequenceEnd());
            break;
        case JsonValueKind.String:
            if (quoteStrings)
            {
                emitter.Emit(new Scalar(AnchorName.Empty, TagName.Empty, value.GetString()!, ScalarStyle.DoubleQuoted, false, true));
            }
            else { stringSerializer.SerializeValue(emitter, value.GetString(), typeof(string)); }
            break;
        default:
            emitter.Emit(new Scalar(value.GetRawText()));
            break;
    }
}

[System.Text.Json.Serialization.JsonSerializable(typeof(System.Text.Json.Nodes.JsonObject))]
internal partial class JsonNodeContext : System.Text.Json.Serialization.JsonSerializerContext;
