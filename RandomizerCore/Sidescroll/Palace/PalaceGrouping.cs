namespace Z2Randomizer.RandomizerCore.Sidescroll.Palace;

/// <summary>Identifies the group that shares palace enemy IDs and ROM tables.</summary>
public enum PalaceGrouping
{
    Palace125 = 0,
    Palace346 = 1,
    PalaceGp = 2
}

/// <summary>Maps a palace number to its <see cref="PalaceGrouping"/>.</summary>
public static class PalaceGroupingExtension
{
    public static PalaceGrouping? FromNumber(int? palaceNumber) => palaceNumber switch
    {
        1 or 2 or 5 => PalaceGrouping.Palace125,
        3 or 4 or 6 => PalaceGrouping.Palace346,
        7 => PalaceGrouping.PalaceGp,
        _ => null,
    };
}
