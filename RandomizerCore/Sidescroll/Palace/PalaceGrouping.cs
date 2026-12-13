namespace Z2Randomizer.RandomizerCore.Sidescroll.Palace;

public enum PalaceGrouping
{
    Palace125 = 0,
    Palace346 = 1,
    PalaceGp = 2
}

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
