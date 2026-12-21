using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Z2Randomizer.RandomizerCore.Enemy;

namespace Z2Randomizer.RandomizerCore.Sidescroll.Room;

/// <summary>The palace enemy pool to use for a random enemy selection.</summary>
public enum PalaceEnemyType { Small, Large, Ground, Flying, Generator }

/// <summary>One abstract entry in the room enemy set.</summary>
public abstract record RoomEnemyEntry;

/// <summary>Specifies an enemy position and either a fixed enemy ID or an enemy type.</summary>
/// <remarks><c>DefaultEnemy</c> is the original enemy name when enemies aren't shuffled. Currently informational only.</remarks>
public sealed record RoomEnemySelection(int X, int Y, PalaceEnemyType? Type, string? Enemy, ImmutableArray<string> Exclude,
    bool? MixSizes, EnemyGroup EnemyGroup = EnemyGroup.PalaceRegular, string? DefaultEnemy = null) : RoomEnemyEntry
{
    // Keep the name for serialization
    public string? Enemy { get; } = Enemy;
    public EnemyGroup EnemyGroup { get; } = EnemyGroup;
    public byte? EnemyId { get; } = EnemyIdStringParser.FromString(EnemyGroup, Enemy);

    internal bool Matches(RoomEnemySelection other) =>
        X == other.X && Y == other.Y && Type == other.Type && Enemy == other.Enemy &&
        (MixSizes == false) == (other.MixSizes == false) && Exclude.SequenceEqual(other.Exclude);
}

/// <summary>Holds a list of enemy selection options. When picked, the entire list will be used as a unit.</summary>
public sealed record RoomEnemyChoice(ImmutableArray<ImmutableArray<RoomEnemySelection>> Alternatives) : RoomEnemyEntry;

/// <summary>Defines the room enemy set used by <c>Room.EnemyShuffle</c>.</summary>
/// <remarks>
/// Provides mirroring, the maximum enemy count, enumeration of enemy selections
/// across all options, and deterministic hashing of the definition.
/// </remarks>
[JsonConverter(typeof(RoomEnemyLayoutConverter))]
public sealed record RoomEnemyLayout(ImmutableArray<RoomEnemyEntry> Entries) : IDeterministicHash
{
    public int MaximumCount => Entries.Sum(entry => entry is RoomEnemyChoice choice
        ? choice.Alternatives.Max(branch => branch.Length) : 1);

    internal RoomEnemyLayout Mirror(int width)
    {
        RoomEnemySelection MirrorSelection(RoomEnemySelection selection) => new(
            width - selection.X - 1, selection.Y, selection.Type,
            EnemiesRegularPalaceShared.MirrorName(selection.Enemy),
            selection.Exclude, selection.MixSizes, selection.EnemyGroup,
            EnemiesRegularPalaceShared.MirrorName(selection.DefaultEnemy));
        RoomEnemyEntry MirrorEntry(RoomEnemyEntry entry) => entry switch
        {
            RoomEnemySelection selection => MirrorSelection(selection),
            RoomEnemyChoice choice => new RoomEnemyChoice(choice.Alternatives.Select(branch =>
                branch.Select(MirrorSelection).ToImmutableArray()).ToImmutableArray()),
            _ => throw new InvalidOperationException("Unknown room enemy entry."),
        };
        return new RoomEnemyLayout(Entries.Select(MirrorEntry).ToImmutableArray());
    }

    internal bool Matches(RoomEnemyLayout? other)
    {
        if (ReferenceEquals(this, other)) { return true; }
        if (other == null || Entries.Length != other.Entries.Length) { return false; }
        foreach (var (left, right) in Entries.Zip(other.Entries))
        {
            if (left is RoomEnemySelection a && right is RoomEnemySelection b && a.Matches(b)) { continue; }
            if (left is not RoomEnemyChoice first || right is not RoomEnemyChoice second ||
                first.Alternatives.Length != second.Alternatives.Length) { return false; }
            foreach (var (one, two) in first.Alternatives.Zip(second.Alternatives))
            {
                if (one.Length != two.Length || !one.Zip(two).All(pair => pair.First.Matches(pair.Second))) { return false; }
            }
        }
        return true;
    }

    public IEnumerable<RoomEnemySelection> AllEnemySelections() => Entries.SelectMany(entry => entry switch
    {
        RoomEnemySelection selection => Enumerable.Repeat(selection, 1),
        RoomEnemyChoice choice => choice.Alternatives.SelectMany(alternative => alternative),
        _ => throw new InvalidOperationException("Unknown room enemy entry."),
    });

    public int GetDeterministicHash() => HashEntries(DeterministicHash.Seed, Entries);

    private static int HashEntries<T>(int hash, ImmutableArray<T> entries) where T : RoomEnemyEntry
    {
        hash = DeterministicHash.Combine(hash, entries.Length);
        foreach (var entry in entries)
        {
            switch (entry)
            {
                case RoomEnemySelection selection:
                    hash = DeterministicHash.Combine(hash, 0);
                    hash = DeterministicHash.Combine(hash, selection.X);
                    hash = DeterministicHash.Combine(hash, selection.Y);
                    hash = DeterministicHash.Combine(hash, (int?)selection.Type);
                    hash = DeterministicHash.Combine(hash, selection.Enemy);
                    hash = DeterministicHash.Combine(hash, selection.Exclude.Length);
                    hash = DeterministicHash.Combine(hash, selection.Exclude);
                    hash = DeterministicHash.Combine(hash, selection.MixSizes == false);
                    break;
                case RoomEnemyChoice choice:
                    hash = DeterministicHash.Combine(hash, choice.Alternatives.Length);
                    foreach (var alternative in choice.Alternatives) { hash = HashEntries(hash, alternative); }
                    break;
                default:
                    throw new InvalidOperationException("Unknown room enemy entry.");
            }
        }
        return hash;
    }
}

/// <summary>Reads and writes <c>Room.EnemyShuffle</c> and checks the structure of its entries.</summary>
internal sealed class RoomEnemyLayoutConverter : JsonConverter<RoomEnemyLayout>
{
    private readonly EnemyGroup enemyGroup = EnemyGroup.PalaceRegular;

    public RoomEnemyLayoutConverter() { }

    internal RoomEnemyLayoutConverter(EnemyGroup enemyGroup)
    {
        this.enemyGroup = enemyGroup;
    }

    public override RoomEnemyLayout Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var document = JsonDocument.ParseValue(ref reader);
        return ReadLayout(document.RootElement, enemyGroup);
    }

    internal static RoomEnemyLayout ReadLayout(JsonElement layout, EnemyGroup enemyGroup = EnemyGroup.PalaceRegular)
    {
        var entries = ImmutableArray.CreateBuilder<RoomEnemyEntry>();
        foreach (var entry in ReadArray(layout, "enemy_shuffle"))
        {
            try
            {
                var fields = ReadFields(entry);
                if (!fields.TryGetValue("oneOf", out var choices))
                {
                    entries.Add(ReadSelection(fields, enemyGroup));
                    continue;
                }
                if (fields.Count != 1) { throw new FormatException("one_of must be the only field in a choice."); }
                var alternatives = ReadArray(choices, "one_of").Select(alternative => ReadAlternative(alternative, enemyGroup)).ToImmutableArray();
                if (alternatives.IsEmpty) { throw new FormatException("one_of needs at least one alternative."); }
                entries.Add(new RoomEnemyChoice(alternatives));
            }
            catch (FormatException exception)
            {
                throw new FormatException($"enemy_shuffle entry {entries.Count + 1}. {exception.Message}", exception);
            }
        }
        return new RoomEnemyLayout(entries.ToImmutable());
    }

    private static ImmutableArray<RoomEnemySelection> ReadAlternative(JsonElement alternative, EnemyGroup enemyGroup) => alternative.ValueKind switch
    {
        JsonValueKind.Object => [ReadSelection(ReadFields(alternative), enemyGroup)],
        JsonValueKind.Array => alternative.EnumerateArray().Select(selection => ReadSelection(ReadFields(selection), enemyGroup)).ToImmutableArray(),
        _ => throw new FormatException("Each one_of alternative must be a spawn or a list of spawns. Use [] for no spawns."),
    };

    private static Dictionary<string, JsonElement> ReadFields(JsonElement entry)
    {
        if (entry.ValueKind != JsonValueKind.Object) { throw new FormatException("Expected an enemy entry mapping."); }
        var fields = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        foreach (var property in entry.EnumerateObject())
        {
            string key = property.Name.ToLowerInvariant() switch
            {
                "one_of" => "oneOf",
                "mix_sizes" => "mixSizes",
                _ => property.Name,
            };
            if (!fields.TryAdd(key, property.Value)) { throw new FormatException($"Specify {key} only once."); }
        }
        return fields;
    }

    private static RoomEnemySelection ReadSelection(Dictionary<string, JsonElement> fields, EnemyGroup enemyGroup)
    {
        PalaceEnemyType? type = null;
        string? enemy = null;
        string? defaultEnemy = null;
        var exclude = ImmutableArray<string>.Empty;
        bool? mixSizes = null;
        foreach (var (key, value) in fields)
        {
            switch (key.ToLowerInvariant())
            {
                case "x":
                case "y":
                    break;
                case "type":
                    string name = ReadName(value, "type");
                    if (!Enum.TryParse<PalaceEnemyType>(name, true, out var parsed) || !Enum.IsDefined(parsed) ||
                        !name.Equals(parsed.ToString(), StringComparison.OrdinalIgnoreCase))
                    {
                        throw new FormatException($"Unknown enemy pool '{name}'.");
                    }
                    type = parsed;
                    break;
                case "enemy":
                    enemy = ReadName(value, "enemy");
                    break;
                case "default":
                    defaultEnemy = ReadName(value, "default");
                    break;
                case "exclude":
                    exclude = value.ValueKind == JsonValueKind.Array
                        ? value.EnumerateArray().Select(name => ReadName(name, "exclude")).ToImmutableArray()
                        : [ReadName(value, "exclude")];
                    break;
                case "mixsizes":
                    mixSizes = value.ValueKind switch
                    {
                        JsonValueKind.True => true,
                        JsonValueKind.False => false,
                        _ => throw new FormatException("mix_sizes must be true or false."),
                    };
                    break;
                default:
                    throw new FormatException($"Unexpected enemy spawn field '{key}'.");
            }
        }
        if (type.HasValue == (enemy != null)) { throw new FormatException("Specify exactly one of type and enemy."); }
        if (enemy != null && fields.ContainsKey("exclude")) { throw new FormatException("exclude needs a random enemy type."); }
        if (mixSizes.HasValue && type is not (PalaceEnemyType.Small or PalaceEnemyType.Large))
        {
            throw new FormatException("mix_sizes applies to Small and Large pools.");
        }
        int x = ReadCoordinate(fields, "x");
        int y = ReadCoordinate(fields, "y");
        if (x is < 0 or > 63 || y is < 1 or 2 or > 17)
        {
            throw new FormatException($"Enemy coordinates ({x}, {y}) cannot be encoded. x must be 0–63 and y must be 1 or 3–17.");
        }
        return new RoomEnemySelection(x, y, type, enemy, exclude, mixSizes, enemyGroup, defaultEnemy);
    }

    private static JsonElement.ArrayEnumerator ReadArray(JsonElement value, string field) => value.ValueKind == JsonValueKind.Array
        ? value.EnumerateArray() : throw new FormatException($"{field} must be a list.");

    private static string ReadName(JsonElement value, string field) =>
        value.ValueKind == JsonValueKind.String && value.GetString() is { } name && !string.IsNullOrWhiteSpace(name)
            ? name.ToUpperInvariant() : throw new FormatException($"{field} needs a name.");

    private static int ReadCoordinate(Dictionary<string, JsonElement> fields, string key) =>
        fields.GetValueOrDefault(key) is { ValueKind: JsonValueKind.Number } value && value.TryGetInt32(out int coordinate)
            ? coordinate : throw new FormatException($"{key} needs an integer coordinate.");

    public override void Write(Utf8JsonWriter writer, RoomEnemyLayout value, JsonSerializerOptions options) => WriteLayout(writer, value);

    internal static void WriteLayout(Utf8JsonWriter writer, RoomEnemyLayout layout)
    {
        writer.WriteStartArray();
        foreach (var entry in layout.Entries)
        {
            if (entry is RoomEnemySelection selection) { WriteSelection(writer, selection); }
            else if (entry is RoomEnemyChoice choice)
            {
                writer.WriteStartObject();
                writer.WriteStartArray("oneOf");
                foreach (var branch in choice.Alternatives)
                {
                    writer.WriteStartArray();
                    foreach (var member in branch) { WriteSelection(writer, member); }
                    writer.WriteEndArray();
                }
                writer.WriteEndArray();
                writer.WriteEndObject();
            }
            else { throw new InvalidOperationException("Unknown room enemy entry."); }
        }
        writer.WriteEndArray();
    }

    private static void WriteSelection(Utf8JsonWriter writer, RoomEnemySelection selection)
    {
        writer.WriteStartObject();
        if (selection.Type is { } type) { writer.WriteString("type", type.ToString()); }
        else { writer.WriteString("enemy", selection.Enemy); }
        writer.WriteNumber("x", selection.X);
        writer.WriteNumber("y", selection.Y);
        if (selection.DefaultEnemy is { } defaultEnemy) { writer.WriteString("default", defaultEnemy); }
        if (selection.Exclude.Length == 1) { writer.WriteString("exclude", selection.Exclude[0]); }
        else if (!selection.Exclude.IsEmpty)
        {
            writer.WriteStartArray("exclude");
            foreach (var excluded in selection.Exclude) { writer.WriteStringValue(excluded); }
            writer.WriteEndArray();
        }
        if (selection.MixSizes is bool mixSizes) { writer.WriteBoolean("mixSizes", mixSizes); }
        writer.WriteEndObject();
    }
}
