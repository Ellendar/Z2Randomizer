using System;

namespace Z2Randomizer.RandomizerCore.Sidescroll.Palace;

public record struct Coord(int X, int Y) : IComparable<Coord>
{
    public Coord((int, int) coords) : this(coords.Item1, coords.Item2) { }
    public static Coord Uninitialized = new(0, 0);
    //A separate constant for this in case implementation changes the value of Uninitialized, but origin should always be 0,0
    public static Coord Origin = new(0, 0);

    public int CompareTo(Coord other)
    {
        int yComparison = Y.CompareTo(other.Y);
        if (yComparison != 0)
        {
            return yComparison;
        }
        return X.CompareTo(other.X);
    }

    public IntVector2 ToIntVector2()
    {
        return new IntVector2(X, Y);
    }
}
