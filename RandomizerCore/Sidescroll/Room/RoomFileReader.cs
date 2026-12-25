using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using YamlDotNet.Core;
using Z2Randomizer.RandomizerCore.Enemy;
using Z2Randomizer.RandomizerCore.Sidescroll.Palace;

namespace Z2Randomizer.RandomizerCore.Sidescroll.Room;

/// <summary>File contents, source ROM, and default group used to read their definitions.</summary>
/// <remarks>IsBundled routes this file's rooms to the bundled output collection when supplied.</remarks>
internal sealed record RoomFileInput(string Filename, string Content, VanillaRoomData? VanillaRoomData,
    RoomGroup? DefaultGroup = null, bool IsBundled = false);

/// <summary>
/// Loads room definitions from supplied JSON/YAML contents, resolves inheritance
/// and vanilla ROM references, and constructs rooms with source locations.
/// </summary>
/// <remarks>
/// Reading has two passes. First, parse and normalize all supplied definitions
/// while retaining omitted fields and their file/array locations. Then resolve
/// named override targets across those definitions and any already loaded rooms.
/// This allows a target to appear later in the input or in another supplied file.
///
/// Successful rooms and diagnostics are appended to the caller's collections.
/// File and definition errors are reported while independent definitions continue.
/// Callers inspect diagnostics before publishing the result and use RoomValidator
/// for layout, duplicate-name, and linked-room checks.
///
/// The reader resolves inherited field values. The overriding definition uses
/// its own <see cref="Room.Group"/> or the file default and keeps the base's
/// <see cref="Room.TargetPalaceNumber"/>.
/// RoomPool subsequently applies pool settings, selects overrides, and removes
/// their bases from the pool.
/// </remarks>
public static class RoomFileReader
{
    private enum RoomFileFormat { Unsupported, Json, Yaml }

    private static RoomFileFormat GetFormat(string filename) => Path.GetExtension(filename).ToLowerInvariant() switch
    {
        ".json" => RoomFileFormat.Json,
        ".yaml" or ".yml" => RoomFileFormat.Yaml,
        _ => RoomFileFormat.Unsupported,
    };

    /// <summary>Recognizes .json, .yaml, and .yml extensions case-insensitively.</summary>
    public static bool IsSupported(string filename) => GetFormat(filename) != RoomFileFormat.Unsupported;

    /// <summary>Reads one file using its extension to select the parser.</summary>
    /// <remarks>
    /// Override targets must be in this file. Use the multi-file overload when
    /// targets span files or come from already loaded rooms.
    /// </remarks>
    public static void Read(string filename, string content, ICollection<RoomValidationInput> rooms,
        ICollection<RoomDiagnostic> diagnostics, VanillaRoomData? vanillaRoomData = null, RoomGroup? defaultGroup = null) =>
        Read([(filename, content)], rooms, diagnostics, vanillaRoomData, defaultGroup);

    /// <summary>Reads files together with a shared ROM and default group.</summary>
    /// <param name="files">Contents in the intended output order. Array members retain their file order.</param>
    /// <param name="rooms">Receives successful rooms with file and one-based array locations.</param>
    /// <param name="diagnostics">Receives parsing and resolution findings, including blocking errors.</param>
    /// <param name="vanillaRoomData">Supplies omitted byte data for vanilla ROM references.</param>
    /// <param name="defaultGroup">Used when a resolved definition omits group.</param>
    /// <param name="existingRooms">Already loaded rooms available as inheritance targets.</param>
    public static void Read(IEnumerable<(string Filename, string Content)> files, ICollection<RoomValidationInput> rooms,
        ICollection<RoomDiagnostic> diagnostics, VanillaRoomData? vanillaRoomData = null, RoomGroup? defaultGroup = null,
        IEnumerable<Room>? existingRooms = null) =>
        Read(files.Select(file => new RoomFileInput(file.Filename, file.Content, vanillaRoomData, defaultGroup)),
            rooms, diagnostics, existingRooms);

    /// <summary>Reads files with individual ROM/default-group contexts in one resolution session.</summary>
    /// <remarks>
    /// Both the incoming definitions and existingRooms provide target lookup.
    /// Existing entries in the output collections retain their contents and order.
    /// When bundledRooms is supplied, files marked IsBundled append to that
    /// collection while other files append to rooms.
    /// </remarks>
    internal static void Read(IEnumerable<RoomFileInput> files, ICollection<RoomValidationInput> rooms,
        ICollection<RoomDiagnostic> diagnostics, IEnumerable<Room>? existingRooms = null,
        ICollection<RoomValidationInput>? bundledRooms = null)
    {
        var definitions = new List<RoomDefinition>();
        foreach (var file in files)
        {
            ReadDefinitions(file, definitions, diagnostics);
        }
        new RoomReadSession(definitions, existingRooms, diagnostics).Read(rooms, bundledRooms);
    }

    /// <summary>
    /// A normalized definition with its source location and explicit fields.
    /// Its JSON data owns a clone that survives disposal of the file's parse document.
    /// </summary>
    private sealed record RoomDefinition(RoomFileInput File, int? Index, string? Name,
        JsonElement Data, Dictionary<string, JsonElement> Fields, bool LegacyConnectionsOptional);

    /// <summary>Parses one object or an ordered list, converts supported aliases, and records parse errors.</summary>
    private static void ReadDefinitions(RoomFileInput file, List<RoomDefinition> definitions,
        ICollection<RoomDiagnostic> diagnostics)
    {
        var filename = file.Filename;
        var format = GetFormat(filename);
        if (format == RoomFileFormat.Unsupported)
        {
            Error("UnsupportedRoomFile", "Room files must use the .json, .yaml, or .yml extension.");
            return;
        }

        bool fromYaml = format == RoomFileFormat.Yaml;
        try
        {
            // Normalize YAML to the same schema used by the generated room deserializer.
            using var document = JsonDocument.Parse(fromYaml ? RoomYamlReader.ToJson(file.Content) : file.Content);
            var root = document.RootElement;
            if (root.ValueKind == JsonValueKind.Array)
            {
                int index = 0;
                foreach (var definition in root.EnumerateArray()) { AddDefinition(definition, ++index); }
            }
            else { AddDefinition(root, null); }
        }
        catch (YamlException exception)
        {
            Error("InvalidRoomFile", $"YAML line {exception.Start.Line}, column {exception.Start.Column}: {exception.Message}");
        }
        catch (Exception exception) when (exception is JsonException or FormatException)
        {
            Error("InvalidRoomFile", exception.Message);
        }

        void AddDefinition(JsonElement definition, int? index)
        {
            string? name = null;
            try
            {
                definition = definition.Clone();
                var fields = RoomDefinitionFields.Read(definition);
                if (fields.GetValueOrDefault("name") is { ValueKind: JsonValueKind.String } nameField)
                {
                    name = nameField.GetString();
                }
                bool legacyConnectionsOptional = fields.ContainsKey("palaceNumber");
                var data = ToElement(RoomDefinitionFields.Normalize(definition, fromYaml));
                definitions.Add(new(file, index, name, data, RoomDefinitionFields.Read(data), legacyConnectionsOptional));
            }
            catch (FormatException exception)
            {
                Error("InvalidRoomDefinition", exception.Message, index, name);
            }
        }

        void Error(string id, string message, int? index = null, string? name = null) =>
            diagnostics.Add(new(id, RoomDiagnosticSeverity.Error, filename, index, name, false, message));
    }

    /// <summary>
    /// Resolves definitions through shared name indexes, caching successes and
    /// failures. The active resolution path identifies cycles in override chains.
    /// </summary>
    private sealed class RoomReadSession(List<RoomDefinition> definitions, IEnumerable<Room>? existingRooms,
        ICollection<RoomDiagnostic> diagnostics)
    {
        private readonly ILookup<string?, RoomDefinition> definitionsByName = definitions.ToLookup(room => room.Name, StringComparer.Ordinal);
        private readonly ILookup<string, Room> existingRoomsByName = (existingRooms ?? []).ToLookup(room => room.Name, StringComparer.Ordinal);
        private readonly Dictionary<RoomDefinition, Room?> resolved = new(ReferenceEqualityComparer.Instance);
        private readonly List<RoomDefinition> resolving = [];

        /// <summary>Emits resolved rooms in input order within each destination collection.</summary>
        internal void Read(ICollection<RoomValidationInput> rooms, ICollection<RoomValidationInput>? bundledRooms)
        {
            foreach (var definition in definitions)
            {
                if (Resolve(definition) is not { } room) { continue; }
                var destination = definition.File.IsBundled ? bundledRooms ?? rooms : rooms;
                destination.Add(new(room, definition.File.Filename, definition.Index));
            }
        }

        /// <summary>Resolves a definition once, reporting cycles and definition failures.</summary>
        /// <returns>The resolved room, or null when the definition failed or was skipped.</returns>
        private Room? Resolve(RoomDefinition definition)
        {
            if (resolved.TryGetValue(definition, out var room)) { return room; }
            int cycleStart = resolving.FindIndex(room => ReferenceEquals(room, definition));
            if (cycleStart >= 0)
            {
                foreach (var member in resolving.Skip(cycleStart))
                {
                    Report(member, "CyclicRoomOverride", RoomDiagnosticSeverity.Error, "The override chain returns to this room.");
                }
                return null;
            }
            resolving.Add(definition);
            try
            {
                room = BuildRoom(definition);
            }
            catch (Exception exception) when (exception is JsonException or ArgumentException or FormatException
                or InvalidOperationException or KeyNotFoundException)
            {
                Report(definition, "InvalidRoomDefinition", RoomDiagnosticSeverity.Error, exception.Message);
            }
            finally
            {
                resolving.RemoveAt(resolving.Count - 1);
                resolved.Add(definition, room);
            }
            return room;
        }

        /// <summary>
        /// Overlays supplied fields on the resolved target, fills omitted vanilla
        /// bytes, and checks fields needed before Room deserialization derives exits.
        /// </summary>
        /// <remarks>
        /// An unresolved partial override is skipped with a warning because its
        /// inherited values are unavailable. A self-contained definition can still
        /// load, with missing-reference reporting handled by the caller's validator.
        /// </remarks>
        private Room? BuildRoom(RoomDefinition definition)
        {
            var fields = definition.Fields;
            var data = definition.Data;
            byte[]? inheritedVanillaConnections = null;
            Room? overrideTarget = null;
            if (RoomDefinitionFields.OverrideTarget(fields) is { } targetName)
            {
                if (string.IsNullOrWhiteSpace(definition.Name)) { throw new FormatException("Room needs a name."); }
                var sourceTargets = definitionsByName[targetName];
                var existingTargets = existingRoomsByName[targetName];
                int matches = sourceTargets.Count() + existingTargets.Count();
                if (matches > 1) { throw new FormatException($"Room to override \"{targetName}\" is ambiguous."); }
                if (matches == 0)
                {
                    // A complete definition can enter the pool on its own. The validator reports its missing reference.
                    if (!HasRequiredFields(fields, definition.File.DefaultGroup))
                    {
                        Report(definition, "MissingOverrideTarget", RoomDiagnosticSeverity.Warning,
                            $"Room to override \"{targetName}\" was not found. This override was skipped.");
                        return null;
                    }
                }
                else
                {
                    var sourceTarget = sourceTargets.FirstOrDefault();
                    var target = sourceTarget == null ? existingTargets.First() : Resolve(sourceTarget);
                    if (target == null) { return null; }
                    overrideTarget = target;

                    if (target.Group == RoomGroup.VANILLA && !fields.ContainsKey("connections") &&
                        !fields.ContainsKey("vanillaPalaceNumber") && !fields.ContainsKey("vanillaMap"))
                    {
                        inheritedVanillaConnections = target.Connections;
                    }

                    var merged = JsonNode.Parse(target.Serialize(), new JsonNodeOptions { PropertyNameCaseInsensitive = true })!.AsObject();
                    // Group controls pool selection, so it belongs to this definition rather than its base.
                    merged.Remove("group");
                    foreach (var (field, value) in RoomDefinitionFields.ParseObject(data))
                    {
                        merged[field] = value?.DeepClone();
                    }
                    data = ToElement(merged);
                    fields = RoomDefinitionFields.Read(data);
                }
            }

            bool isSecondarySegment = HasEnabledLinkedPrimary(fields);
            if (!isSecondarySegment) { RoomDefinitionFields.CheckItemPresenceBits(fields); }
            if (!isSecondarySegment && overrideTarget != null && definition.Fields.ContainsKey("targetPalaceNumber") &&
                RoomDefinitionFields.ReadTargetPalaceNumber(fields) != overrideTarget.TargetPalaceNumber)
            {
                throw new FormatException($"An override must keep the targetPalaceNumber of its base room \"{overrideTarget.Name}\".");
            }

            if (fields.TryGetValue("requirements", out var requirements)) { CheckRequirements(requirements, allowComplex: true); }

            var defaultGroup = definition.File.DefaultGroup;
            bool isVanilla = RoomDefinitionFields.IsVanilla(fields, defaultGroup);
            var connectionField = fields.GetValueOrDefault("connections");
            if (connectionField.ValueKind != JsonValueKind.String &&
                !(connectionField.ValueKind == JsonValueKind.Undefined && isVanilla && definition.LegacyConnectionsOptional))
            {
                Report(definition, "InvalidConnections", RoomDiagnosticSeverity.Error,
                    "Room needs connections as a quoted string of four 0 or 1 characters.");
                return null;
            }
            string? connectionText = connectionField.ValueKind == JsonValueKind.String ? connectionField.GetString() : null;
            byte[]? connections = null;
            try
            {
                if (connectionText != null) { connections = RoomDefinitionFields.ReadConnections(connectionText); }
            }
            catch (FormatException exception)
            {
                Report(definition, "InvalidConnections", RoomDiagnosticSeverity.Error, exception.Message);
                return null;
            }

            if (!isSecondarySegment) { RoomDefinitionFields.ReadTargetPalaceNumber(fields); }
            RoomDefinitionFields.CheckRequired(fields, isVanilla, isSecondarySegment);
            var roomData = RoomDefinitionFields.ParseObject(data);
            if (isSecondarySegment) { RoomDefinitionFields.RemovePrimaryRoomFields(roomData); }
            if (!fields.ContainsKey("group") && defaultGroup is { } fallback)
            {
                roomData["group"] = fallback.ToString();
            }

            if (isVanilla)
            {
                // Older materialized definitions already supply their destination bytes.
                byte[]? destinations = inheritedVanillaConnections;
                if (connectionText is { Length: 8 }) { destinations = connections; }
                ResolveVanillaFields(roomData, fields, definition.File.VanillaRoomData, connections, destinations, isSecondarySegment);
            }
            else
            {
                roomData["connections"] = RoomDefinitionFields.FormatConnections(connections!);
            }
            var enemyGroup = roomData["targetPalaceNumber"]?.GetValue<int>() == 7 ? EnemyGroup.PalaceGp : EnemyGroup.PalaceRegular;
            return roomData.Deserialize(RoomSerializationContext.GetRoomTypeInfo(enemyGroup))!;
        }

        private bool HasEnabledLinkedPrimary(Dictionary<string, JsonElement> fields)
        {
            if (RoomDefinitionFields.LinkedPrimaryName(fields) is not { } name) { return false; }

            var sourceTargets = definitionsByName[name];
            var existingTargets = existingRoomsByName[name];
            int matches = sourceTargets.Count() + existingTargets.Count();
            if (matches > 1)
            {
                throw new FormatException($"Linked room \"{name}\" is ambiguous. Room names must be unique across bundled and custom room files.");
            }
            if (matches == 0) { return false; }

            if (sourceTargets.FirstOrDefault() is not { } source) { return existingTargets.First().Enabled; }

            // Both segments can start disabled. In that case either may be enabled by the pool.
            if (source.Fields.GetValueOrDefault("enabled").ValueKind == JsonValueKind.False ||
                resolving.Any(definition => ReferenceEquals(definition, source))) { return false; }
            return Resolve(source) is { Enabled: true };
        }

        /// <summary>Checks whether an override can load independently of a missing target.</summary>
        private static bool HasRequiredFields(Dictionary<string, JsonElement> fields, RoomGroup? defaultGroup)
        {
            bool isSecondarySegment = RoomDefinitionFields.LinkedPrimaryName(fields) != null;
            return fields.ContainsKey("name") && fields.ContainsKey("author") && fields.ContainsKey("connections") &&
                (isSecondarySegment || fields.ContainsKey("targetPalaceNumber")) &&
                (RoomDefinitionFields.IsVanilla(fields, defaultGroup)
                    ? fields.ContainsKey("vanillaMap") && fields.ContainsKey("vanillaPalaceNumber")
                    : isSecondarySegment || fields.ContainsKey("sideview") &&
                        (fields.GetValueOrDefault("enemies").ValueKind == JsonValueKind.String ||
                         fields.GetValueOrDefault("enemyShuffle").ValueKind == JsonValueKind.Array));
        }

        private void Report(RoomDefinition definition, string id, RoomDiagnosticSeverity severity, string message) =>
            diagnostics.Add(new(id, severity, definition.File.Filename, definition.Index, definition.Name, false, message));
    }

    /// <summary>Creates an element whose lifetime is independent of the temporary document.</summary>
    private static JsonElement ToElement(JsonObject data)
    {
        using var document = JsonDocument.Parse(data.ToJsonString());
        return document.RootElement.Clone();
    }

    /// <summary>Fills omitted vanilla bytes and applies the exit mask to the ROM destinations.</summary>
    private static void ResolveVanillaFields(JsonObject roomData, Dictionary<string, JsonElement> fields,
        VanillaRoomData? vanillaRoomData, byte[]? mask, byte[]? destinations, bool isSecondarySegment)
    {
        int vanillaPalaceNumber = RoomDefinitionFields.ReadVanillaPalaceNumber(fields);
        var mapNumber = fields.GetValueOrDefault("vanillaMap");
        if (mapNumber.ValueKind != JsonValueKind.Number || !mapNumber.TryGetByte(out byte map) || map > VanillaRoomData.LastMap)
        {
            throw new FormatException($"A vanilla ROM reference needs a vanillaMap from 0–{VanillaRoomData.LastMap}.");
        }

        bool needsSideview = !isSecondarySegment && !fields.ContainsKey("sideview");
        bool needsEnemies = !isSecondarySegment && !fields.ContainsKey("enemies");
        bool needsItemBits = !isSecondarySegment && !fields.ContainsKey("itemPresenceBits");
        if (vanillaRoomData == null && (destinations == null || needsSideview || needsEnemies || needsItemBits))
        {
            throw new FormatException("A base ROM is required to load this vanilla room.");
        }

        var sourceGroup = PalaceGroupingExtension.FromNumber(vanillaPalaceNumber)!.Value;
        byte[] sourceConnections = destinations ?? vanillaRoomData!.ReadConnections(sourceGroup, map);
        if (destinations == null && fields.GetValueOrDefault("hasDrop").ValueKind == JsonValueKind.True &&
            sourceConnections[1] == 0 && sourceConnections[2] is > 0 and < RoomDefinitionFields.ClosedConnection)
        {
            // Vanilla drop rooms have one middle-slot destination and a zero in the unused slot.
            // Move a page-2 drop into the logical down slot before applying the authored mask.
            (sourceConnections[1], sourceConnections[2]) = (sourceConnections[2], sourceConnections[1]);
        }
        byte[] resolvedConnections = new byte[4];
        for (int slot = 0; slot < resolvedConnections.Length; slot++)
        {
            bool open = mask != null
                ? mask[slot] < RoomDefinitionFields.ClosedConnection
                : sourceConnections[slot] < RoomDefinitionFields.ClosedConnection;
            if (open && sourceConnections[slot] >= RoomDefinitionFields.ClosedConnection)
            {
                throw new FormatException($"The connections mask opens slot {slot + 1}, which has no ROM destination.");
            }
            resolvedConnections[slot] = open ? sourceConnections[slot] : RoomDefinitionFields.ClosedConnection;
        }

        roomData["connections"] = Convert.ToHexString(resolvedConnections);
        if (needsSideview) { roomData["sideview"] = Convert.ToHexString(vanillaRoomData!.ReadSideview(sourceGroup, map)); }
        if (needsEnemies) { roomData["enemies"] = Convert.ToHexString(vanillaRoomData!.ReadEnemies(sourceGroup, map)); }
        if (needsItemBits) { roomData["itemPresenceBits"] = RoomDefinitionFields.FormatMask(vanillaRoomData!.ReadItemBits(sourceGroup, map)); }
    }

    /// <summary>
    /// Checks requirement-array shapes and ability names before invoking the
    /// requirements converter. Targeted requirements permit a single complex level.
    /// </summary>
    private static void CheckRequirements(JsonElement requirements, bool allowComplex)
    {
        if (requirements.ValueKind != JsonValueKind.Array) { throw new FormatException("Room requirements must be an array."); }
        foreach (var requirement in requirements.EnumerateArray())
        {
            switch (requirement.ValueKind)
            {
                case JsonValueKind.String:
                    CheckRequirementName(requirement);
                    break;
                case JsonValueKind.Array:
                    foreach (var member in requirement.EnumerateArray()) { CheckRequirementName(member); }
                    break;
                case JsonValueKind.Object when allowComplex:
                    if (!requirement.TryGetProperty("requires", out var alternatives))
                    {
                        throw new FormatException("A complex requirement must contain a 'requires' array.");
                    }
                    CheckRequirements(alternatives, allowComplex: false);
                    break;
                default:
                    throw new FormatException("Expected a requirement name, a list of names, or a complex requirement.");
            }
        }
    }

    private static void CheckRequirementName(JsonElement name)
    {
        if (name.ValueKind != JsonValueKind.String || !Enum.TryParse<RequirementType>(name.GetString(), true, out var type)
            || !Enum.IsDefined(type) || !string.Equals(name.GetString(), type.ToString(), StringComparison.OrdinalIgnoreCase))
        {
            throw new FormatException($"Unrecognized requirement {name.GetRawText()}.");
        }
    }
}
