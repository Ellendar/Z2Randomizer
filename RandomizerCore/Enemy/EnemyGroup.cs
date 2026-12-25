using Z2Randomizer.RandomizerCore.Sidescroll.Palace;
using Z2Randomizer.RandomizerCore.Sidescroll.Room;

namespace Z2Randomizer.RandomizerCore.Enemy;

/// <summary>Identifies an enemy set used by <see cref="RoomEnemySelection"/> to resolve names to IDs.</summary>
/// <remarks>
/// Room definitions can be read before their destination palace is assigned.
/// <see cref="PalaceRegular"/> combines P125 and P346 names for this parsing stage.
/// <see cref="Palace125"/> and <see cref="Palace346"/> identify the individual enemy sets.
///
/// <see cref="PalaceGrouping"/> identifies the concrete group used to select palace ROM data.
/// An enemy group can also describe a combined name set before that choice is made.
/// Its scope includes other kinds of rooms, such as caves in the future, with their own enemy
/// sets and ROM tables.
/// </remarks>
public enum EnemyGroup
{
    /// <summary>The combined P125 and P346 enemy names used before a destination is assigned.</summary>
    PalaceRegular,
    Palace125,
    Palace346,
    PalaceGp,
}
