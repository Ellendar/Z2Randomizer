using System;
using System.Collections.Generic;
using System.Linq;
using Z2Randomizer.RandomizerCore.Sidescroll;
using Z2Randomizer.RandomizerCore.Sidescroll.Room;

namespace Z2Randomizer.RandomizerCore.Enemy;

/// <summary>Determines eligible palace enemies for room positions and finds suitable Y positions.</summary>
internal static class PalaceEnemyPlacement
{
    // Re-roll Magos and Wizards unless their y pos is 9.
    internal static bool CanPlaceMagoOrWizard(int y) => y == 9;

    // Stalfos can spawn on entry pages. Treat page 3 as the right entry page, even in shortened rooms.
    internal static bool CanPlaceStalfosOnEntryPage(Room room, int page) =>
        (page == 0 && room.HasLeftExit) || (page == 3 && room.HasRightExit);

    // A ceiling solid through y=4 traps a Stalfos. It can slide down if only y=2 or y=3 is solid.
    internal static bool HasStalfosCeilingSpace(bool[,] solidGrid, int x, int y) =>
        SolidGridHelper.AreaIsOpen(solidGrid, x, 4, 1, Math.Max(y - 4, 2));

    internal static int? FindDoomknockerY(bool[,] solidGrid, int x, int y)
    {
        // Link needs four tiles of height to jump over the maces. Check for a
        // 4-by-4 opening on each side. The two openings can be at different
        // heights, for example on a staircase.
        int floorY = SolidGridHelper.FindFloor(solidGrid, x, y, 1, 2);
        int upperY = Math.Max(0, floorY - 4);
        int height = Math.Min(4, floorY + 1); // require less space at the top of the screen

        return HasJumpSpace(Math.Max(0, x - 4)) && HasJumpSpace(x + 1) ? floorY : null;

        bool HasJumpSpace(int startX)
        {
            for (int testY = upperY; testY <= upperY + 4; testY++)
            {
                if (SolidGridHelper.AreaIsOpen(solidGrid, startX, testY, 4, height))
                {
                    return true;
                }
            }
            return false;
        }
    }

    // Keep Link from taking an elevator or drop straight into a King Bot.
    internal static bool CanPlaceKingBotAtX(Room room, int x)
    {
        if (room.ElevatorScreen != -1)
        {
            int elevatorX = room.ElevatorScreen * 16 + 7;
            if (elevatorX - 3 <= x && x <= elevatorX + 2)
            {
                return false;
            }
        }
        return !room.IsDropZone || x < 14 || x > 48;
    }

    internal static bool HasKingBotSpace(bool[,] solidGrid, int x, int y) =>
        SolidGridHelper.AreaIsOpen(solidGrid, x, y, 3, 6);

    internal static int? FindKingBotY(Room room, bool[,] solidGrid, int x)
    {
        if (!CanPlaceKingBotAtX(room, x)) { return null; }

        // Vanilla King Bot positions for reference:
        // GP map 37 has y=1 and a floor at y=8.
        // GP map 48 has y=3 and a floor at y=11.
        // Keep King Bots high so they are unlikely to spawn on Link. Prefer
        // y=3, since a higher spawn can hit Link while flying over the room
        // as a fairy. Enemies cannot be positioned at y=0 or y=2.
        foreach (int y in new[] { 3, 4, 1, 5 })
        {
            if (HasKingBotSpace(solidGrid, x, y))
            {
                return y;
            }
        }
        return null;
    }

    internal static bool IsInRoom(bool[,] solidGrid, RoomEnemySelection selection) =>
        selection.X >= 0 && selection.X < solidGrid.GetLength(0) &&
        selection.Y >= 0 && selection.Y < solidGrid.GetLength(1);

    /// <summary>Returns the enemies allowed by the selection that fit at its position.</summary>
    internal static IEnumerable<T> GetEligibleEnemies<T>(Room room, bool[,] grid, RoomEnemySelection selection,
        GroupedEnemies<T> enemyGroup, bool mixSizes) where T : struct, Enum
    {
        bool mix = mixSizes && selection.MixSizes != false;
        T[] pool = selection.Type switch
        {
            PalaceEnemyType.Small => mix ? enemyGroup.GroundEnemies : enemyGroup.SmallEnemies,
            PalaceEnemyType.Large => mix ? enemyGroup.GroundEnemies : enemyGroup.LargeEnemies,
            PalaceEnemyType.Ground => enemyGroup.GroundEnemies,
            PalaceEnemyType.Flying => enemyGroup.FlyingEnemies,
            PalaceEnemyType.Generator => enemyGroup.Generators,
            null when selection.EnemyId is { } id => [(T)Enum.ToObject(typeof(T), id)],
            _ => [],
        };

        return pool.Where(id =>
            !selection.Exclude.Contains(id.ToString(), StringComparer.OrdinalIgnoreCase)
            && Fits(room, grid, selection, id, enemyGroup));
    }

    /// <summary>Returns the generators that are eligible for every selection.</summary>
    internal static T[] CommonGenerators<T>(T[] generators, IEnumerable<IEnumerable<T>> candidates) =>
        candidates.Aggregate(generators, (common, pool) => common.Intersect(pool).ToArray());

    private static bool Fits<T>(Room room, bool[,] grid, RoomEnemySelection selection, T id, GroupedEnemies<T> pools)
        where T : struct, Enum
    {
        int x = selection.X;
        int y = selection.Y;
        bool Open(int width, int height) =>
            SolidGridHelper.AreaIsOpen(grid, x, y, width, height);

        if (pools.LargeEnemies.Contains(id) && !Open(1, 2)) { return false; }
        if (pools.SmallEnemies.Contains(id) && !Open(1, 1)) { return false; }
        switch (id)
        {
            case EnemiesPalace125.MAGO:
            case EnemiesPalace346.WIZARD:
                return CanPlaceMagoOrWizard(y);
            case EnemiesPalace125.RED_STALFOS or EnemiesPalace125.BLUE_STALFOS:
            case EnemiesPalace346.RED_STALFOS or EnemiesPalace346.BLUE_STALFOS:
                return CanPlaceStalfosOnEntryPage(room, x / 16)
                    || HasStalfosCeilingSpace(grid, x, y);
            case EnemiesPalace346.DOOMKNOCKER:
                // The enemy data encodes rows below 3 as row 1.
                return FindDoomknockerY(grid, x, y) is int floorY && (floorY < 3 ? 1 : floorY) == y;
            case EnemiesGreatPalace.KING_BOT:
                return CanPlaceKingBotAtX(room, x)
                    && HasKingBotSpace(grid, x, y);
            case EnemiesGreatPalace.SLOW_BUBBLE:
            case EnemiesGreatPalace.FAST_BUBBLE:
                return Open(1, 1);
            case EnemiesGreatPalace.BIG_BUBBLE:
                return Open(2, 2);
            default:
                return !pools.FlyingEnemies.Contains(id) || Open(1, 1);
        }
    }
}
