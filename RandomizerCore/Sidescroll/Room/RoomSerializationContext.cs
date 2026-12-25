using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Z2Randomizer.RandomizerCore.Enemy;
using Z2Randomizer.RandomizerCore.Sidescroll.Palace;

namespace Z2Randomizer.RandomizerCore.Sidescroll.Room;

/// <summary>Provides source-generated JSON serialization for room definitions and their requirements.</summary>
[JsonSourceGenerationOptions(
    UseStringEnumConverter = true,
    WriteIndented = false,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    Converters = [typeof(RequirementsJsonConverter)]
)]
[JsonSerializable(typeof(List<Room>))]
[JsonSerializable(typeof(Room))]
[JsonSerializable(typeof(Requirements))]
[JsonSerializable(typeof(ComplexRequirement))]
[JsonSerializable(typeof(RequirementRoute))]
[JsonSerializable(typeof(Coord))]
public partial class RoomSerializationContext : JsonSerializerContext
{
    // Defer creation until the source-generated Default context has initialized.
    private static readonly Lazy<RoomSerializationContext> greatPalaceContext = new(CreateGreatPalaceContext);

    internal static JsonTypeInfo<Room> GetRoomTypeInfo(EnemyGroup enemyGroup) => enemyGroup switch
    {
        EnemyGroup.PalaceRegular => Default.Room,
        EnemyGroup.PalaceGp => greatPalaceContext.Value.Room,
        _ => throw new ArgumentOutOfRangeException(nameof(enemyGroup)),
    };

    private static RoomSerializationContext CreateGreatPalaceContext()
    {
        var options = new JsonSerializerOptions(Default.Options);
        options.Converters.Add(new RoomEnemyLayoutConverter(EnemyGroup.PalaceGp));
        return new RoomSerializationContext(options);
    }
}

public class HexStringConverter : JsonConverter<byte[]?>
{
    public override byte[]? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var val = reader.GetString();
        return val == null ? null : Convert.FromHexString(val);
    }

    public override void Write(Utf8JsonWriter writer, byte[]? value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(Convert.ToHexString(value?.ToArray() ?? []));
    }
}

internal sealed class RoomConnectionConverter : JsonConverter<byte[]>
{
    public RoomConnectionConverter() { }

    public override byte[] Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        RoomDefinitionFields.ReadConnections(reader.GetString());

    public override void Write(Utf8JsonWriter writer, byte[] value, JsonSerializerOptions options) =>
        writer.WriteStringValue(RoomDefinitionFields.FormatConnections(value));
}

/// <summary>Converts between <see cref="Room.ItemPresenceBits"/> and its room-file bit string.</summary>
internal sealed class ItemPresenceBitsConverter : JsonConverter<byte[]>
{
    public ItemPresenceBitsConverter() { }

    public override bool HandleNull => true;

    public override byte[] Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        [RoomDefinitionFields.ReadMask(reader.TokenType == JsonTokenType.String ? reader.GetString() : null, "itemPresenceBits")];

    public override void Write(Utf8JsonWriter writer, byte[] value, JsonSerializerOptions options)
    {
        if (value is not { Length: > 0 }) { writer.WriteNullValue(); }
        else { writer.WriteStringValue(RoomDefinitionFields.FormatMask(value[0])); }
    }
}
