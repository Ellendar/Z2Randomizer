
using System;
using Z2Randomizer.RandomizerCore.Enemy;
using Z2Randomizer.RandomizerCore.Sidescroll.Palace;

namespace Z2Randomizer.RandomizerCore.Sidescroll.Room;

/// <summary>The boss contained in a room, independently of its final-boss role.</summary>
public enum Boss
{
    NONE = 0,
    HORSEHEAD = 1,
    HELMETHEAD = 2,
    REBONACK = 3,
    CAROCK = 4,
    GOOMA = 5,
    BARBA = 6,
    THUNDERBIRD = 7,
    DARK_LINK = 8,
    /// <summary>Use the destination palace's final boss and enemy setup.</summary>
    PALACE_DEFAULT,
}

public static class BossExtensions
{
    /// <summary>Whether the boss uses page 0's item-presence bit for a pending drop.</summary>
    /// <param name="boss">The boss to check.</param>
    /// <param name="palaceNumber">Required for <see cref="Boss.PALACE_DEFAULT"/>.</param>
    internal static bool UsesDefeatFlag(this Boss boss, int? palaceNumber = null) => boss switch
    {
        Boss.NONE => false,
        Boss.HORSEHEAD => false,
        Boss.HELMETHEAD => false,
        Boss.REBONACK => false,
        Boss.CAROCK => true,
        Boss.GOOMA => false,
        Boss.BARBA => true,
        Boss.THUNDERBIRD => true,
        Boss.DARK_LINK => false,
        Boss.PALACE_DEFAULT => GetPalaceBoss(palaceNumber).UsesDefeatFlag(),
        _ => throw new ArgumentOutOfRangeException(nameof(boss), boss, "Unknown boss."),
    };

    /// <summary>Whether an enemy ID represents this boss.</summary>
    /// <param name="boss">The boss to check.</param>
    /// <param name="enemyId">The enemy ID without its page bits.</param>
    /// <param name="palaceNumber">Required for <see cref="Boss.PALACE_DEFAULT"/>.</param>
    public static bool IsBossEnemy(this Boss boss, byte enemyId, int? palaceNumber = null) => boss switch
    {
        Boss.NONE => false,
        Boss.HORSEHEAD => enemyId == (byte)EnemiesPalace125.HORSEHEAD,
        Boss.HELMETHEAD => enemyId == (byte)EnemiesPalace125.HELMETHEAD_OR_GOOMA,
        Boss.REBONACK => enemyId is (byte)EnemiesPalace346.REBONAK,
        Boss.CAROCK => enemyId == (byte)EnemiesPalace346.CAROCK,
        Boss.GOOMA => enemyId == (byte)EnemiesPalace125.HELMETHEAD_OR_GOOMA,
        Boss.BARBA => enemyId == (byte)EnemiesPalace346.BARBA,
        Boss.THUNDERBIRD => enemyId == (byte)EnemiesGreatPalace.THUNDERBIRD,
        Boss.DARK_LINK => enemyId == (byte)EnemiesGreatPalace.DARK_LINK,
        Boss.PALACE_DEFAULT => GetPalaceBoss(palaceNumber).IsBossEnemy(enemyId),
        _ => throw new ArgumentOutOfRangeException(nameof(boss), boss, "Unknown boss."),
    };

    private static Boss GetPalaceBoss(int? palaceNumber) => palaceNumber switch
    {
        1 => Boss.HORSEHEAD,
        2 => Boss.HELMETHEAD,
        3 => Boss.REBONACK,
        4 => Boss.CAROCK,
        5 => Boss.GOOMA,
        6 => Boss.BARBA,
        7 => Boss.DARK_LINK,
        null => throw new ArgumentNullException(nameof(palaceNumber), "A palace number is required for PALACE_DEFAULT."),
        _ => throw new ArgumentOutOfRangeException(nameof(palaceNumber), palaceNumber, "Palace number must be between 1 and 7."),
    };

    /// <summary>The boss's enemy group, or null when no specific boss is declared.</summary>
    /// <remarks>Room eligibility can be stricter: Barba is restricted to palace 6.</remarks>
    public static PalaceGrouping? GetPalaceGroup(this Boss boss) => boss switch
    {
        Boss.NONE or Boss.PALACE_DEFAULT => null,
        Boss.HORSEHEAD or Boss.HELMETHEAD or Boss.GOOMA => PalaceGrouping.Palace125,
        Boss.REBONACK or Boss.CAROCK or Boss.BARBA => PalaceGrouping.Palace346,
        Boss.THUNDERBIRD or Boss.DARK_LINK => PalaceGrouping.PalaceGp,
        _ => throw new ArgumentOutOfRangeException(nameof(boss), boss, "Unknown boss."),
    };
}
