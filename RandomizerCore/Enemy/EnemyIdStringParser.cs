using System;
using Z2Randomizer.RandomizerCore.Sidescroll.Palace;

namespace Z2Randomizer.RandomizerCore.Enemy;

/// <summary>Resolves string palace enemy names to IDs.</summary>
public static class EnemyIdStringParser
{
    /// <summary>Looks up a named enemy's ID in the destination palace group.</summary>
    public static byte? FromString(PalaceGrouping group, string? name) => group switch
    {
        PalaceGrouping.Palace125 => (byte?)FromString<EnemiesPalace125>(name),
        PalaceGrouping.Palace346 => (byte?)FromString<EnemiesPalace346>(name) ?? PalaceSharedId(name),
        PalaceGrouping.PalaceGp => (byte?)FromString<EnemiesGreatPalace>(name) ?? PalaceSharedId(name),
        _ => throw new ArgumentOutOfRangeException(nameof(group)),
    };

    /// <summary>Looks up a named enemy's ID in the specified enemy group.</summary>
    public static byte? FromString(EnemyGroup enemyGroup, string? name) => enemyGroup switch
    {
        // Names shared by the two regular palace groups have the same ID.
        EnemyGroup.PalaceRegular => FromString(PalaceGrouping.Palace125, name) ?? FromString(PalaceGrouping.Palace346, name),
        EnemyGroup.Palace125 => FromString(PalaceGrouping.Palace125, name),
        EnemyGroup.Palace346 => FromString(PalaceGrouping.Palace346, name),
        EnemyGroup.PalaceGp => FromString(PalaceGrouping.PalaceGp, name),
        _ => throw new ArgumentOutOfRangeException(nameof(enemyGroup)),
    };

    // P346 and Great Palace give the shared jar ID longer, palace-specific names.
    private static byte? PalaceSharedId(string? name)
    {
        if (string.Equals(name, nameof(EnemiesPalaceShared.STRIKE_FOR_RED_JAR), StringComparison.OrdinalIgnoreCase))
        {
            return EnemiesPalaceShared.STRIKE_FOR_RED_JAR;
        }
        else
        {
            return null;
        }
    }

    internal static T? FromString<T>(string? name) where T : struct, Enum
    {
        // Require a single name. Enum.TryParse also accepts numbers and comma-separated names.
        return Enum.TryParse<T>(name, ignoreCase: true, out var enemy) &&
            string.Equals(name, Enum.GetName(enemy), StringComparison.OrdinalIgnoreCase) ? enemy : null;
    }

    public static bool IsStrikeForJar(string? name) => name != null && (
        string.Equals(name, nameof(EnemiesPalace125.STRIKE_FOR_RED_JAR), StringComparison.OrdinalIgnoreCase) ||
        string.Equals(name, nameof(EnemiesPalace346.STRIKE_FOR_RED_JAR_OR_IRON_KNUCKLE), StringComparison.OrdinalIgnoreCase) ||
        string.Equals(name, nameof(EnemiesGreatPalace.STRIKE_FOR_RED_JAR_OR_FOKKA), StringComparison.OrdinalIgnoreCase));
}
