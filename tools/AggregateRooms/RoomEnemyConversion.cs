using System.Collections.Immutable;
using System.Text.Json;
using Z2Randomizer.RandomizerCore.Enemy;
using Z2Randomizer.RandomizerCore.Sidescroll.Palace;
using Z2Randomizer.RandomizerCore.Sidescroll.Room;

/// <summary>
/// Converts hexadecimal enemy data to <c>Room.EnemyShuffle</c> for AggregateRooms
/// and adds imported layouts as alternatives.
/// </summary>
internal static class RoomEnemyConversion
{
    internal static List<Dictionary<string, JsonElement>> ConvertRooms(List<Dictionary<string, JsonElement>> rooms,
        IReadOnlySet<Dictionary<string, JsonElement>> secondarySegments, VanillaRoomData? vanillaRooms, TextWriter diagnostics)
    {
        var roomsByName = RoomsByName(rooms);
        var output = new List<Dictionary<string, JsonElement>>(rooms.Count);
        foreach (var room in rooms)
        {
            if (secondarySegments.Contains(room))
            {
                output.Add(room);
                continue;
            }

            var nameField = room.GetValueOrDefault("name");
            string name = nameField.ValueKind == JsonValueKind.String ? nameField.GetString()! : "Unnamed room";
            try
            {
                var chain = GetOverrideChain(room, roomsByName);
                var authored = chain.FirstOrDefault(definition => definition.ContainsKey("enemyShuffle"));
                if (authored?.GetValueOrDefault("enemyShuffle").ValueKind == JsonValueKind.Array)
                {
                    diagnostics.WriteLine($"{name}: Kept the authored enemy_shuffle.");
                    output.Add(room);
                    continue;
                }

                var layout = new RoomEnemyLayout([.. ConvertEnemyData(ReadSource(chain, vanillaRooms), name, diagnostics, includeDefaults: true)]);
                // Keep the input definitions stable so sibling overrides resolve the original data.
                output.Add(new Dictionary<string, JsonElement>(room, StringComparer.OrdinalIgnoreCase)
                {
                    ["enemyShuffle"] = ToElement(layout),
                });
            }
            catch (Exception exception) when (exception is FormatException or ArgumentException)
            {
                diagnostics.WriteLine($"{name}: {exception.Message}");
                output.Add(room);
            }
        }
        return output;
    }

    internal static JsonElement AddLayouts(List<Dictionary<string, JsonElement>> rooms,
        IReadOnlySet<Dictionary<string, JsonElement>> secondarySegments, string name, IReadOnlyList<string> enemyBytes,
        VanillaRoomData? vanillaRooms, TextWriter diagnostics)
    {
        var roomsByName = RoomsByName(rooms);
        var matches = roomsByName[name].ToArray();
        if (matches.Length != 1)
        {
            throw new FormatException(matches.Length == 0 ? $"Room '{name}' was not found." : $"Room name '{name}' is ambiguous.");
        }

        var room = matches[0];
        if (secondarySegments.Contains(room))
        {
            throw new FormatException($"Room '{name}' is a secondary segment. Add enemy layouts to its primary room.");
        }

        var chain = GetOverrideChain(room, roomsByName);
        JsonElement GetField(string field) =>
            chain.FirstOrDefault(definition => definition.ContainsKey(field))?.GetValueOrDefault(field) ?? default;

        var shuffle = GetField("enemyShuffle");
        if (shuffle.ValueKind == JsonValueKind.Undefined && RoomDefinitionFields.OverrideTarget(chain[^1]) is { } missing)
        {
            throw new FormatException($"Include the override target '{missing}' to resolve the existing enemy_shuffle for room '{name}'.");
        }

        var group = ReadGroup(GetField("targetPalaceNumber")) ?? ReadGroup(GetField("vanillaPalaceNumber")) ?? PalaceGrouping.Palace125;
        RoomEnemyLayout? existing = null;
        if (shuffle.ValueKind == JsonValueKind.Array)
        {
            var enemyGroup = group == PalaceGrouping.PalaceGp ? EnemyGroup.PalaceGp : EnemyGroup.PalaceRegular;
            existing = RoomEnemyLayoutConverter.ReadLayout(shuffle, enemyGroup);
        }
        else if (GetField("enemies").ValueKind != JsonValueKind.Null)
        {
            try
            {
                existing = new RoomEnemyLayout([.. ConvertEnemyData(ReadSource(chain, vanillaRooms), name, diagnostics)]);
            }
            catch (Exception exception) when (exception is FormatException or ArgumentException)
            {
                throw new FormatException($"Room '{name}': {exception.Message}", exception);
            }
        }

        var layout = JoinLayouts(enemyBytes, group, diagnostics, existing, name);
        room["enemyShuffle"] = layout;
        return layout;
    }

    internal static JsonElement JoinLayouts(IReadOnlyList<string> enemyBytes, PalaceGrouping group,
        TextWriter diagnostics, RoomEnemyLayout? existing = null, string? roomName = null)
    {
        var alternatives = new List<List<RoomEnemySelection>>();
        if (existing != null)
        {
            alternatives.AddRange(ExpandAlternatives(existing).Select(branch => branch.Select(UseSharedJarName).ToList()));
        }

        var layouts = enemyBytes.SelectMany(value => value.Trim().Split(','));
        foreach (var (i, hex) in layouts.Index())
        {
            try
            {
                if (hex.Length == 0) { throw new FormatException("Missing layout. Use 01 for an empty layout."); }
                byte[] bytes = Convert.FromHexString(hex);
                alternatives.Add(ConvertEnemyData((bytes, group), roomName ?? $"--enemy-bytes {i + 1}", diagnostics).ToList());
            }
            catch (Exception exception) when (exception is FormatException or ArgumentException)
            {
                string context = roomName == null ? "" : $" for room '{roomName}'";
                throw new FormatException($"Invalid --enemy-bytes value {i + 1}{context}. {exception.Message}", exception);
            }
        }

        var entries = ImmutableArray.CreateBuilder<RoomEnemyEntry>();
        // Take one matching occurrence per branch, in the first layout's order.
        foreach (var selection in alternatives[0].ToArray())
        {
            if (!alternatives.All(branch => branch.Any(selection.Matches))) { continue; }
            entries.Add(selection);
            foreach (var branch in alternatives)
            {
                branch.RemoveAt(branch.FindIndex(selection.Matches));
            }
        }

        // Empty and repeated branches still carry their share of the roll.
        if (alternatives.Any(branch => branch.Count > 0))
        {
            entries.Add(new RoomEnemyChoice([.. alternatives.Select(branch => branch.ToImmutableArray())]));
        }
        return ToElement(new RoomEnemyLayout(entries.ToImmutable()));
    }

    // Older drafts use the group-specific jar names. Match those entries to newly imported bytes.
    private static RoomEnemySelection UseSharedJarName(RoomEnemySelection selection)
    {
        const string sharedName = nameof(EnemiesPalaceShared.STRIKE_FOR_RED_JAR);
        if (selection.EnemyId != EnemiesPalaceShared.STRIKE_FOR_RED_JAR || selection.Enemy == sharedName) { return selection; }
        return new RoomEnemySelection(selection.X, selection.Y, null, sharedName, [], null, selection.EnemyGroup, selection.DefaultEnemy);
    }

    private static IEnumerable<ImmutableArray<RoomEnemySelection>> ExpandAlternatives(RoomEnemyLayout layout)
    {
        IEnumerable<ImmutableArray<RoomEnemySelection>> layouts = [ImmutableArray<RoomEnemySelection>.Empty];
        foreach (var entry in layout.Entries)
        {
            ImmutableArray<ImmutableArray<RoomEnemySelection>> alternatives = entry switch
            {
                RoomEnemySelection selection => [[selection]],
                RoomEnemyChoice choice => choice.Alternatives,
                _ => throw new InvalidOperationException("Unknown room enemy entry."),
            };
            // Existing one_of entries are independent. Preserve every complete combination.
            layouts = layouts.SelectMany(prefix => alternatives, (prefix, alternative) => prefix.AddRange(alternative));
        }
        return layouts;
    }

    private static ILookup<string, Dictionary<string, JsonElement>> RoomsByName(List<Dictionary<string, JsonElement>> rooms) =>
        rooms.Where(room => room.GetValueOrDefault("name").ValueKind == JsonValueKind.String)
            .ToLookup(room => room["name"].GetString()!, StringComparer.Ordinal);

    internal static JsonElement ToElement(RoomEnemyLayout layout)
    {
        using var output = new MemoryStream();
        using (var writer = new Utf8JsonWriter(output)) { RoomEnemyLayoutConverter.WriteLayout(writer, layout); }
        using var document = JsonDocument.Parse(output.ToArray());
        return document.RootElement.Clone();
    }

    private static List<Dictionary<string, JsonElement>> GetOverrideChain(Dictionary<string, JsonElement> room,
        ILookup<string, Dictionary<string, JsonElement>> roomsByName)
    {
        var chain = new List<Dictionary<string, JsonElement>> { room };
        var seen = new HashSet<Dictionary<string, JsonElement>> { room };
        while (RoomDefinitionFields.OverrideTarget(room) is { } target)
        {
            var matches = roomsByName[target];
            if (!matches.Any()) { break; }
            if (matches.Skip(1).Any()) { throw new FormatException($"Override target '{target}' is ambiguous."); }
            room = matches.First();
            if (!seen.Add(room)) { throw new FormatException($"Override chain cycles through '{target}'."); }
            chain.Add(room);
        }
        return chain;
    }

    private static (byte[] Bytes, PalaceGrouping Group) ReadSource(List<Dictionary<string, JsonElement>> chain, VanillaRoomData? vanillaRooms)
    {
        for (int i = 0; i < chain.Count; i++)
        {
            var definition = chain[i];
            var raw = definition.GetValueOrDefault("enemies");
            if (raw.ValueKind == JsonValueKind.String)
            {
                var group = ReadGroup(definition.GetValueOrDefault("vanillaPalaceNumber")) ??
                    chain.Skip(i).Select(room => ReadGroup(room.GetValueOrDefault("targetPalaceNumber")))
                        .FirstOrDefault(candidate => candidate.HasValue) ?? PalaceGrouping.Palace125;
                return (System.Convert.FromHexString(raw.GetString()!), group);
            }
            if (raw.ValueKind != JsonValueKind.Undefined)
            {
                throw new FormatException("No hexadecimal enemies to convert.");
            }
        }

        var source = chain[^1];
        if (!RoomDefinitionFields.IsVanilla(source))
        {
            string? missing = RoomDefinitionFields.OverrideTarget(chain[^1]);
            throw new FormatException(missing == null ? "No hexadecimal enemies to convert." :
                $"Override target '{missing}' is unavailable to supply enemies.");
        }
        if (vanillaRooms == null) { throw new FormatException("Use --rom to convert enemy data from the base ROM."); }
        // The base room fills its omitted enemies from the ROM before an override inherits them.
        var sourceGroup = ReadGroup(source.GetValueOrDefault("vanillaPalaceNumber"));
        var mapValue = source.GetValueOrDefault("vanillaMap");
        if (sourceGroup == null || mapValue.ValueKind != JsonValueKind.Number ||
            !mapValue.TryGetByte(out byte map) || map > VanillaRoomData.LastMap)
        {
            throw new FormatException("The vanilla enemy reference needs a source palace and a map from 0 to 62.");
        }
        return (vanillaRooms.ReadEnemies(sourceGroup.Value, map), sourceGroup.Value);
    }

    private static PalaceGrouping? ReadGroup(JsonElement value) => value.ValueKind == JsonValueKind.Number &&
        value.TryGetInt32(out int palace) ? PalaceGroupingExtension.FromNumber(palace) : null;

    private static ImmutableArray<RoomEnemySelection> ConvertEnemyData((byte[] Bytes, PalaceGrouping Group) source,
        string room, TextWriter diagnostics, bool includeDefaults = false) => source.Group switch
    {
        PalaceGrouping.Palace125 => ConvertEnemyData(source, Enemies.GroupedPalace125Enemies, room, diagnostics, includeDefaults),
        PalaceGrouping.Palace346 => ConvertEnemyData(source, Enemies.GroupedPalace346Enemies, room, diagnostics, includeDefaults),
        PalaceGrouping.PalaceGp => ConvertEnemyData(source, Enemies.GroupedGreatPalaceEnemies, room, diagnostics, includeDefaults),
        _ => throw new ArgumentOutOfRangeException(nameof(source.Group)),
    };

    private static ImmutableArray<RoomEnemySelection> ConvertEnemyData<T>((byte[] Bytes, PalaceGrouping Group) source,
        GroupedEnemies<T> pools, string room, TextWriter diagnostics, bool includeDefaults) where T : Enum
    {
        var selections = ImmutableArray.CreateBuilder<RoomEnemySelection>();
        foreach (var record in new EnemiesEditable<T>(source.Bytes).Enemies)
        {
            var id = record.Id;
            PalaceEnemyType? type = pools.SmallEnemies.Contains(id) ? PalaceEnemyType.Small :
                pools.LargeEnemies.Contains(id) ? PalaceEnemyType.Large :
                pools.FlyingEnemies.Contains(id) ? PalaceEnemyType.Flying :
                pools.Generators.Contains(id) ? PalaceEnemyType.Generator : null;
            string? enemyName = Enum.GetName(typeof(T), id);
            if (enemyName == null)
            {
                enemyName = $"0x{record.IdByte:X2}";
                diagnostics.WriteLine($"{room}: Unrecognized {source.Group} enemy {enemyName} at ({record.X}, {record.Y}).");
            }
            var enemyGroup = source.Group == PalaceGrouping.PalaceGp ? EnemyGroup.PalaceGp : EnemyGroup.PalaceRegular;
            var selection = new RoomEnemySelection(record.X, record.Y, type, type == null ? enemyName : null, [], null, enemyGroup,
                includeDefaults ? enemyName : null);
            selections.Add(UseSharedJarName(selection));
        }
        return selections.ToImmutable();
    }
}
