using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Z2Randomizer.RandomizerCore.Sidescroll.Room;

/// <summary>
/// Shared room-file rules for runtime loading and bundled-room aggregation.
/// </summary>
/// <remarks>
/// Centralizes defaults, field lookup, required-field checks, and conversion of
/// supported YAML forms and override aliases to the JSON names consumed by Room.
/// The aggregation tool compiles this source directly, allowing it to apply the
/// same rules while preserving authored definitions and vanilla ROM references.
///
/// These methods inspect raw fields before Room deserialization derives exits.
/// Field presence is preserved so inheritance can distinguish an omitted value
/// from an explicitly supplied default. RoomFileReader resolves inheritance and
/// ROM references, and RoomValidator checks the resulting room data.
/// </remarks>
internal static class RoomDefinitionFields
{
    internal const byte DefaultItemBits = 0xF;
    internal const bool DefaultEnabled = true;
    internal const RoomGroup DefaultGroup = RoomGroup.NONE;
    internal const Boss DefaultBoss = Boss.NONE;
    internal const int DefaultPriority = 0;
    internal const string DefaultDuplicateGroup = "";

    // Vanilla item bits can come from the ROM.
    /// <summary>Checks whether omitting a field would restore its normal Room default.</summary>
    /// <remarks>
    /// Aggregation uses this to omit redundant fields. Override definitions retain
    /// explicit defaults so inherited values can be replaced. A null default group
    /// keeps explicit groups when the output's loading context is unknown.
    /// </remarks>
    internal static bool IsDefaultValue(string field, JsonElement value, bool vanilla, RoomGroup? defaultGroup = DefaultGroup) =>
        field.ToLowerInvariant() switch
        {
            "enabled" => value.ValueKind == (DefaultEnabled ? JsonValueKind.True : JsonValueKind.False),
            "itempresencebits" => !vanilla && value.ValueKind == JsonValueKind.String &&
                value.GetString() == FormatMask(DefaultItemBits),
            "group" when defaultGroup is RoomGroup expectedGroup => value.ValueKind switch
            {
                JsonValueKind.String => string.Equals(value.GetString(), expectedGroup.ToString(), StringComparison.OrdinalIgnoreCase),
                JsonValueKind.Number => value.TryGetInt32(out int group) && group == (int)expectedGroup,
                _ => false,
            },
            "boss" => value.ValueKind switch
            {
                JsonValueKind.String => string.Equals(value.GetString(), DefaultBoss.ToString(), StringComparison.OrdinalIgnoreCase),
                JsonValueKind.Number => value.TryGetInt32(out int boss) && boss == (int)DefaultBoss,
                _ => false,
            },
            "hasdrop" or "hasdroppableelevator" or "hasitem" or "isbossroom" or "isdropzone" or
                "isentrance" or "isstub" => value.ValueKind == JsonValueKind.False,
            "linkedroomname" or "overrides" or "mirrorsideview" or "vanillamap" or "vanillapalacenumber" =>
                value.ValueKind == JsonValueKind.Null,
            "requirements" or "mariorequirements" or "suppresswarnings" or "tags" =>
                value.ValueKind == JsonValueKind.Array && value.GetArrayLength() == 0,
            "duplicategroup" => value.ValueKind == JsonValueKind.String && value.GetString() == DefaultDuplicateGroup,
            "priority" => value.ValueKind == JsonValueKind.Number &&
                value.TryGetInt32(out int priority) && priority == DefaultPriority,
            _ => false,
        };

    /// <summary>Indexes an object's fields case-insensitively and rejects duplicate names.</summary>
    /// <remarks>The returned elements share the input element's document lifetime.</remarks>
    internal static Dictionary<string, JsonElement> Read(JsonElement definition)
    {
        if (definition.ValueKind != JsonValueKind.Object) { throw new FormatException("Expected a room object."); }
        var fields = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        foreach (var property in definition.EnumerateObject())
        {
            if (!fields.TryAdd(property.Name, property.Value)) { throw new FormatException($"Duplicate room field '{property.Name}'."); }
        }
        return fields;
    }

    /// <summary>Reads the group, using the caller's default only when the field is omitted.</summary>
    internal static bool IsVanilla(Dictionary<string, JsonElement> fields, RoomGroup? defaultGroup = null)
    {
        var group = fields.GetValueOrDefault("group");
        return group.ValueKind switch
        {
            JsonValueKind.String => string.Equals(group.GetString(), nameof(RoomGroup.VANILLA), StringComparison.OrdinalIgnoreCase),
            JsonValueKind.Number => group.TryGetInt32(out int value) && value == (int)RoomGroup.VANILLA,
            JsonValueKind.Undefined => defaultGroup == RoomGroup.VANILLA,
            _ => false,
        };
    }

    /// <summary>Reads the pool restriction. Null allows sharing across regular palaces.</summary>
    internal static int? ReadTargetPalaceNumber(Dictionary<string, JsonElement> fields)
    {
        var value = fields.GetValueOrDefault("targetPalaceNumber");
        if (value.ValueKind == JsonValueKind.Null) { return null; }
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number) && number is >= 1 and <= 7)
        {
            return number;
        }

        throw new FormatException("Room needs a targetPalaceNumber field. Use null for a shared regular-palace room or a number from 1–7.");
    }

    /// <summary>Reads the required vanilla ROM source palace.</summary>
    internal static int ReadVanillaPalaceNumber(Dictionary<string, JsonElement> fields)
    {
        var value = fields.GetValueOrDefault("vanillaPalaceNumber");
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number) && number is >= 1 and <= 7)
        {
            return number;
        }

        throw new FormatException("A vanilla room needs its vanillaPalaceNumber (1–7).");
    }

    /// <summary>Returns the target name when overrides contains a string.</summary>
    internal static string? OverrideTarget(Dictionary<string, JsonElement> fields) =>
        fields.GetValueOrDefault("overrides") is { ValueKind: JsonValueKind.String } target ? target.GetString() : null;

    internal static string? LinkedPrimaryName(Dictionary<string, JsonElement> fields) =>
        fields.GetValueOrDefault("enabled").ValueKind == JsonValueKind.False &&
        fields.GetValueOrDefault("linkedRoomName") is { ValueKind: JsonValueKind.String } linkedName &&
        !string.IsNullOrWhiteSpace(linkedName.GetString()) ? linkedName.GetString() : null;

    internal static IReadOnlyList<string> PrimaryRoomFields { get; } =
        ["sideview", "mirrorSideview", "enemies", "enemyShuffle", "targetPalaceNumber", "itemPresenceBits"];

    internal static void RemovePrimaryRoomFields(JsonObject room)
    {
        foreach (string field in PrimaryRoomFields) { room.Remove(field); }
    }

    internal static void CheckItemPresenceBits(Dictionary<string, JsonElement> fields)
    {
        if (fields.TryGetValue("itemPresenceBits", out var bits))
        {
            ReadMask(bits.ValueKind == JsonValueKind.String ? bits.GetString() : null, "itemPresenceBits");
        }
    }

    /// <summary>Checks the required name, author, sideview data, and enemy fields.</summary>
    /// <remarks>
    /// Vanilla definitions may leave their byte data for ROM lookup. Callers check
    /// targetPalaceNumber and connections separately and resolve inherited fields before
    /// applying this check to an override.
    /// </remarks>
    internal static void CheckRequired(Dictionary<string, JsonElement> fields, bool vanilla, bool isSecondarySegment = false)
    {
        if (fields.GetValueOrDefault("name") is not { ValueKind: JsonValueKind.String } name ||
            string.IsNullOrWhiteSpace(name.GetString()))
        {
            throw new FormatException("Room needs a name.");
        }
        // Some existing rooms have no credited author and use an explicit empty string.
        if (fields.GetValueOrDefault("author").ValueKind != JsonValueKind.String)
        {
            throw new FormatException("Room needs an author field.");
        }
        if (!isSecondarySegment)
        {
            CheckData("sideview");
            if (fields.GetValueOrDefault("enemies").ValueKind is JsonValueKind.Undefined or JsonValueKind.Null &&
                fields.GetValueOrDefault("enemyShuffle").ValueKind == JsonValueKind.Array)
            {
                return;
            }
            CheckData("enemies");
        }

        void CheckData(string field)
        {
            var value = fields.GetValueOrDefault(field);
            if (vanilla && value.ValueKind == JsonValueKind.Undefined) { return; }
            if (value.ValueKind != JsonValueKind.String || string.IsNullOrEmpty(value.GetString()))
            {
                if (field == "enemies") { throw new FormatException("Room needs enemies as a hexadecimal string or enemy_shuffle as a list."); }
                throw new FormatException($"Room needs a {field} hexadecimal string.");
            }
        }
    }

    /// <summary>Normalizes field names and legacy values while preserving omitted fields.</summary>
    internal static JsonObject Normalize(JsonElement definition, bool fromYaml)
    {
        var input = Read(definition);
        var original = ParseObject(definition);
        var room = new JsonObject(new JsonNodeOptions { PropertyNameCaseInsensitive = true });
        foreach (var (key, value) in input)
        {
            string field = fromYaml ? JsonFieldName(key) : key;
            string canonicalName = field.ToLowerInvariant() switch
            {
                "palacenumber" => "targetPalaceNumber",
                "map" => "vanillaMap",
                "sideviewdata" => "sideview",
                "mirrorsideviewdata" => "mirrorSideview",
                "suppresswarning" => "suppressWarnings",
                "bitmask" or "itembits" => "itemPresenceBits",
                _ => field,
            };
            if (room.ContainsKey(canonicalName))
            {
                throw new FormatException($"Specify {canonicalName} only once, including its legacy aliases.");
            }

            JsonNode? converted = original[key]?.DeepClone();
            if (field.Equals("bitmask", StringComparison.OrdinalIgnoreCase))
            {
                if (value.ValueKind != JsonValueKind.String ||
                    !byte.TryParse(value.GetString(), NumberStyles.AllowHexSpecifier,
                        CultureInfo.InvariantCulture, out byte mask) || mask > 0xF)
                {
                    throw new FormatException("bitmask must be a hexadecimal value from 00 to 0F.");
                }
                converted = JsonValue.Create(FormatMask(mask));
            }
            else if (field.Equals("itembits", StringComparison.OrdinalIgnoreCase) ||
                fromYaml && field.Equals("connections", StringComparison.OrdinalIgnoreCase) && IsLegacyMask(value))
            {
                converted = JsonValue.Create(FormatMask(ReadLegacyMask(value, field)));
            }
            room.Add(canonicalName, converted);
        }

        NormalizeLegacyVanillaOrigin(input, room);
        if (input.ContainsKey("hasBoss") || input.ContainsKey("isThunderBirdRoom"))
        {
            if (room.ContainsKey("boss")) { throw new FormatException("Specify boss or its legacy flags only once."); }
            room["boss"] = ReadLegacyBoss(input, room).ToString();
            room.Remove("hasBoss");
            room.Remove("isThunderBirdRoom");
        }
        if (room.ContainsKey("isUpDownReversed"))
        {
            if (room["isUpDownReversed"] is not JsonValue flag || !flag.TryGetValue<bool>(out bool reversed))
            {
                throw new FormatException("isUpDownReversed must be true or false.");
            }
            if (reversed && room["connections"] is JsonValue value && value.TryGetValue<string>(out string? text))
            {
                // Older definitions used the third slot for a drop on page 2.
                var connections = ReadConnections(text);
                (connections[1], connections[2]) = (connections[2], connections[1]);
                room["connections"] = text.Length == 8 ? Convert.ToHexString(connections) : FormatConnections(connections);
            }
            room.Remove("isUpDownReversed");
        }
        room.Remove("palaceGroup");
        room.Remove("memoryAddress");
        room.Remove("elevatorScreen");
        return room;
    }

    // The old room definitions used palaceNumber for fixed rooms and
    // palaceGroup plus map for shared regular rooms.
    private static void NormalizeLegacyVanillaOrigin(Dictionary<string, JsonElement> input, JsonObject room)
    {
        if (!IsVanilla(input) || !input.ContainsKey("palaceNumber") || room.ContainsKey("vanillaPalaceNumber") ||
            !input.TryGetValue("map", out var mapValue) || mapValue.ValueKind != JsonValueKind.Number ||
            !mapValue.TryGetInt32(out int map) ||
            input.GetValueOrDefault("connections") is not { ValueKind: JsonValueKind.String } connections ||
            connections.GetString() is not { Length: 8 })
        {
            return;
        }

        if (input["palaceNumber"] is { ValueKind: JsonValueKind.Number } number && number.TryGetInt32(out int palace))
        {
            room["vanillaPalaceNumber"] = palace;
            if (palace < 7 && input.GetValueOrDefault("isEntrance").ValueKind != JsonValueKind.True &&
                input.GetValueOrDefault("isBossRoom").ValueKind != JsonValueKind.True)
            {
                room["targetPalaceNumber"] = null;
            }
            return;
        }

        var palaceGroup = input.GetValueOrDefault("palaceGroup");
        if (palaceGroup.ValueKind == JsonValueKind.Number && palaceGroup.TryGetInt32(out int group))
        {
            room["vanillaPalaceNumber"] = group switch
            {
                1 => map <= 13 ? 1 : map <= 34 ? 2 : 5,
                2 => map <= 14 ? 3 : map <= 35 ? 4 : 6,
                3 => 7,
                _ => throw new FormatException($"Invalid legacy palaceGroup {group}."),
            };
        }
        else if (input.GetValueOrDefault("hasItem").ValueKind == JsonValueKind.True)
        {
            // The six legacy vanilla item rooms omit palaceGroup.
            int? origin = map switch { 8 => 1, 20 => 2, 11 => 3, 31 => 4, 61 => 5, 44 => 6, _ => null };
            if (origin.HasValue) { room["vanillaPalaceNumber"] = origin.Value; }
        }
    }

    internal static string YamlFieldName(string field)
    {
        var name = new StringBuilder();
        foreach (char character in field)
        {
            if (char.IsUpper(character) && name.Length > 0) { name.Append('_'); }
            name.Append(char.ToLowerInvariant(character));
        }
        return name.ToString();
    }

    private static string JsonFieldName(string field)
    {
        if (!field.Contains('_')) { return field; }

        var words = field.Split('_');
        return words[0] + string.Concat(words.Skip(1)
            .Where(word => word.Length > 0)
            .Select(word => char.ToUpperInvariant(word[0]) + word[1..]));
    }

    /// <summary>Converts the former boss flags while retaining generic final-boss definitions.</summary>
    private static Boss ReadLegacyBoss(Dictionary<string, JsonElement> fields, JsonObject room)
    {
        bool ReadFlag(string field) => fields.GetValueOrDefault(field).ValueKind switch
        {
            JsonValueKind.Undefined or JsonValueKind.False => false,
            JsonValueKind.True => true,
            _ => throw new FormatException($"{field} must be true or false."),
        };

        if (ReadFlag("isThunderBirdRoom")) { return Boss.THUNDERBIRD; }
        if (!ReadFlag("hasBoss")) { return Boss.NONE; }
        int? source = room[IsVanilla(fields) ? "vanillaPalaceNumber" : "targetPalaceNumber"] is JsonValue palace &&
            palace.TryGetValue<int>(out int number) ? number : null;
        if (!ReadFlag("isBossRoom"))
        {
            // Legacy shared miniboss rooms contain the Rebonack/Horsehead enemy ID.
            if (source is 1 or 2 or 5) { return Boss.HORSEHEAD; }
            return Boss.REBONACK;
        }
        return source switch
        {
            1 => Boss.HORSEHEAD,
            2 => Boss.HELMETHEAD,
            3 => Boss.REBONACK,
            4 => Boss.CAROCK,
            5 => Boss.GOOMA,
            6 => Boss.BARBA,
            7 => Boss.DARK_LINK,
            _ => Boss.PALACE_DEFAULT,
        };
    }

    /// <summary>Creates an editable copy with case-insensitive field lookup.</summary>
    internal static JsonObject ParseObject(JsonElement definition) =>
        JsonNode.Parse(definition.GetRawText(), new JsonNodeOptions { PropertyNameCaseInsensitive = true })!.AsObject();

    private static byte ReadLegacyMask(JsonElement value, string field)
    {
        if (value.ValueKind == JsonValueKind.Number && value.TryGetByte(out byte bits) && bits <= 0xF)
        {
            return bits;
        }
        if (value.ValueKind == JsonValueKind.String && value.GetString() is { Length: 6 } binary &&
            binary.StartsWith("0b", StringComparison.Ordinal))
        {
            byte mask = 0;
            foreach (char digit in binary.AsSpan(2))
            {
                if (digit is not ('0' or '1')) { throw InvalidMask(); }
                mask = (byte)((mask << 1) | (digit - '0'));
            }
            return mask;
        }
        throw InvalidMask();

        FormatException InvalidMask() => new($"{field} must be a four-bit mask written as 0b0000 through 0b1111 or an integer from 0 to 15.");
    }
    private static bool IsLegacyMask(JsonElement value) => value.ValueKind == JsonValueKind.Number ||
        value.ValueKind == JsonValueKind.String && value.GetString()!.StartsWith("0b", StringComparison.Ordinal);

    internal static byte ReadMask(string? value, string field)
    {
        if (value is not { Length: 4 })
        {
            throw new FormatException($"{field} must be a quoted string of four 0 or 1 characters.");
        }

        byte mask = 0;
        foreach (char digit in value)
        {
            if (digit is not ('0' or '1'))
            {
                throw new FormatException($"{field} must be a quoted string of four 0 or 1 characters.");
            }
            mask = (byte)((mask << 1) | (digit - '0'));
        }
        return mask;
    }

    internal static string FormatMask(int mask) => Convert.ToString(mask, 2).PadLeft(4, '0');

    internal const byte ClosedConnection = 0xFC;

    internal static byte[] ReadConnections(string? value)
    {
        if (value is { Length: 8 }) { return Convert.FromHexString(value); }
        byte mask = ReadMask(value, "connections");
        var exits = new byte[4];
        for (int slot = 0; slot < exits.Length; slot++)
        {
            exits[slot] = (mask & (0b1000 >> slot)) != 0 ? (byte)0 : ClosedConnection;
        }
        return exits;
    }

    internal static string FormatConnections(byte[] connections)
    {
        int mask = 0;
        foreach (byte value in connections)
        {
            mask = (mask << 1) | (value < ClosedConnection ? 1 : 0);
        }
        return FormatMask(mask);
    }
}
