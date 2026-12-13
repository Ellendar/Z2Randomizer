using System;
using Z2Randomizer.RandomizerCore.Sidescroll;
using Z2Randomizer.RandomizerCore.Sidescroll.Room;

namespace Z2Randomizer.RandomizerCore.Enemy;

/// <summary>Validates spawn positions and finds suitable Y positions for some palace enemies.</summary>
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

    internal static bool HasBubbleSpace(bool[,] solidGrid, int x, int y, bool isBig)
    {
        int size = isBig ? 2 : 1;
        return SolidGridHelper.AreaIsOpen(solidGrid, x, y, size, size);
    }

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
}
