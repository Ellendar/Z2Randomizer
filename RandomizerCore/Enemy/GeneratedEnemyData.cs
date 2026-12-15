namespace Z2Randomizer.RandomizerCore.Enemy;

/// <summary>
/// Stores the enemy bytes for a placed room and records whether they came from
/// <c>Room.EnemyShuffle</c>.
/// </summary>
internal sealed class GeneratedEnemyData(byte[] bytes, bool usesComplexShuffle = false)
{
    /// <summary>Whether <c>Room.EnemyShuffle</c> produced these bytes.</summary>
    internal bool UsesComplexShuffle { get; } = usesComplexShuffle;
    internal byte[] Bytes { get; } = bytes;
}
