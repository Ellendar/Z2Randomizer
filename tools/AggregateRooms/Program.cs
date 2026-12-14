using System.Text;
using System.Text.Json;
using YamlDotNet.Core;

using YamlDotNet.Core.Events;
using YamlDotNet.Serialization;
using Z2Randomizer.RandomizerCore.Sidescroll;
using Z2Randomizer.RandomizerCore.Sidescroll.Room;

try
{
    if (args is ["--help"] or ["-h"])
    {
        PrintUsage(Console.Out);
        return 0;
    }

    bool explicitFiles = args.Length > 0 && args[0] is "--output" or "-o";
    if ((explicitFiles && args.Length < 3) || (!explicitFiles && args.Length is < 2 or > 4))
    {
        PrintUsage(Console.Error);
    return 1;
}

    string destination = Path.GetFullPath(args[1]);
    string extension = Path.GetExtension(destination).ToLowerInvariant();
    if (extension is not (".json" or ".yaml" or ".yml"))
{
        throw new FormatException("Output must have a .json, .yaml, or .yml extension.");
    }

    var fieldOrder = ReadOrder(!explicitFiles && args.Length >= 3 ? args[2] : null, "RoomFieldOrder");
    string[] sources = explicitFiles ? args[2..] : ReadDirectory(args[0], args.Length == 4 ? args[3] : null);
    var rooms = new List<Dictionary<string, JsonElement>>();
    // Keep each file's room order. Sorting by room name changes generation order and the room hash.
    foreach (string source in sources) { ReadFile(source, rooms); }

    var canonicalNames = fieldOrder.Keys.ToDictionary(name => name, StringComparer.OrdinalIgnoreCase);
    // Explicit inputs can be used as bundled rooms or as loose rooms, which have different group defaults.
    RoomGroup? defaultGroup = explicitFiles ? null : RoomDefinitionFields.DefaultGroup;
    var selectedRooms = explicitFiles ? rooms : SelectBundledRooms(rooms);
    RemoveSecondarySegmentFields(selectedRooms);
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
catch (Exception exception) when (exception is FormatException or IOException or UnauthorizedAccessException)
{
    Console.Error.WriteLine(exception.Message);
    return 1;
}

static void PrintUsage(TextWriter writer)
{
    writer.WriteLine("Usage: AggregateRooms --output <output.json|output.yaml> <input-file> [input-file ...]");
    writer.WriteLine("       AggregateRooms <bundled-room-directory> <output-file> [field-order-file] [file-order-file]");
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

static void RemoveSecondarySegmentFields(List<Dictionary<string, JsonElement>> rooms)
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
        if (!primaryEnabled) { continue; }

        foreach (string field in RoomDefinitionFields.PrimaryRoomFields) { room.Remove(field); }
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
            WriteYamlValue(emitter, value, stringSerializer, quoteStrings);
        }
        emitter.Emit(new MappingEnd());
    }
    emitter.Emit(new SequenceEnd());
    emitter.Emit(new DocumentEnd(true));
    emitter.Emit(new StreamEnd());
    return Encoding.UTF8.GetBytes(output.ToString());
}

static void WriteYamlValue(IEmitter emitter, JsonElement value, IValueSerializer stringSerializer, bool quoteStrings = false)
{
    switch (value.ValueKind)
    {
        case JsonValueKind.Object:
            emitter.Emit(new MappingStart());
            foreach (var field in value.EnumerateObject())
            {
                emitter.Emit(new Scalar(field.Name));
                WriteYamlValue(emitter, field.Value, stringSerializer);
            }
            emitter.Emit(new MappingEnd());
            break;
        case JsonValueKind.Array:
            emitter.Emit(new SequenceStart(AnchorName.Empty, TagName.Empty, true, SequenceStyle.Block));
            foreach (var element in value.EnumerateArray()) { WriteYamlValue(emitter, element, stringSerializer, quoteStrings); }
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
