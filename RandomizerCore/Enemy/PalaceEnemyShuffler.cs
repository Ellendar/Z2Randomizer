using System;
using System.Linq;
using Z2Randomizer.RandomizerCore.Sidescroll;
using Z2Randomizer.RandomizerCore.Sidescroll.Palace;
using Z2Randomizer.RandomizerCore.Sidescroll.Room;

namespace Z2Randomizer.RandomizerCore.Enemy;

public class PalaceEnemyShuffler
{
    public static byte[] Shuffle(Room room, bool mixLargeAndSmallEnemies, bool generatorsAlwaysMatch, Random RNG)
    {
        //Because a 125 room could be shuffled into 346 or vice versa, we have to check if the enemy is that type in either
        //palace group, and if so, shuffle that enemy into a new enemy specifically appropriate to that palace
        switch (room.PalaceGroup)
        {
            case PalaceGrouping.Palace125:
                var g125 = Enemies.GroupedPalace125Enemies;
                var ee125 = new EnemiesEditable<EnemiesPalace125>(room.Enemies);
                return RandomizeEnemiesInner(room, g125, ee125, mixLargeAndSmallEnemies, generatorsAlwaysMatch, RNG);
            case PalaceGrouping.Palace346:
                var g346 = Enemies.GroupedPalace346Enemies;
                var ee346 = new EnemiesEditable<EnemiesPalace346>(room.Enemies);
                return RandomizeEnemiesInner(room, g346, ee346, mixLargeAndSmallEnemies, generatorsAlwaysMatch, RNG);
            case PalaceGrouping.PalaceGp:
                var gGp = Enemies.GroupedGreatPalaceEnemies;
                var eeGp = new EnemiesEditable<EnemiesGreatPalace>(room.Enemies);
                return RandomizeEnemiesInner(room, gGp, eeGp, mixLargeAndSmallEnemies, generatorsAlwaysMatch, RNG);
            default:
                throw new ImpossibleException("Invalid Palace Group");
        }
    }

    private static byte[] RandomizeEnemiesInner<T>(Room room, GroupedEnemies<T> groupedEnemies, EnemiesEditable<T> ee, bool mixLargeAndSmallEnemies, bool generatorsAlwaysMatch, Random RNG) where T : Enum
    {
        bool[,]? solidGridLazy = null; // lazily instanced if needed
        bool[,] GetSolidGrid<P>() where P : struct, Enum
        {
            if (solidGridLazy == null)
            {
                var sv = new SideviewEditable<P>(room.SideView);
                solidGridLazy = sv.CreateSolidGrid();
            }
            return solidGridLazy;
        }

        T RerollLargeEnemyIfNeeded(Enemy<T> enemy, T swapToId)
        {
            if (room.PalaceGroup != PalaceGrouping.PalaceGp)
            {
                bool? roomForStalfos = null;
                bool? roomForDoomknocker = null;
                while (true)
                {
                    bool reroll = false;
                    switch (swapToId)
                    {
                        case EnemiesPalace125.MAGO:
                        case EnemiesPalace346.WIZARD:
                            reroll = !PalaceEnemyPlacement.CanPlaceMagoOrWizard(enemy.Y);
                            break;

                        // Re-roll Stalfos if they don't have room to dive from the ceiling to their position
                        case EnemiesPalace125.RED_STALFOS:
                        case EnemiesPalace125.BLUE_STALFOS:
                        case EnemiesPalace346.RED_STALFOS:
                        case EnemiesPalace346.BLUE_STALFOS:
                            if (enemy.IdByte == EnemiesRegularPalaceShared.RED_STALFOS || enemy.IdByte == EnemiesRegularPalaceShared.BLUE_STALFOS)
                            {
                                reroll = false; // allowed if original enemy was a Stalfos
                                break;
                            }
                            if (PalaceEnemyPlacement.CanPlaceStalfosOnEntryPage(room, enemy.Page))
                            {
                                reroll = false;
                                break;
                            }
                            roomForStalfos ??= PalaceEnemyPlacement.HasStalfosCeilingSpace(GetSolidGrid<PalaceObject>(), enemy.X, enemy.Y);
                            reroll = !roomForStalfos.Value;
                            break;

                        // Re-roll Doomknockers in hallways with low ceiling
                        case EnemiesPalace346.DOOMKNOCKER:
                            // Not caring about vanilla enemy positioning here because
                            // those rooms were not made to be entered from both directions
                            reroll = !PositionDoomknocker(ref roomForDoomknocker, ref enemy, GetSolidGrid<PalaceObject>());
                            break;
                    }

                    if (reroll)
                    {
                        swapToId = groupedEnemies.LargeEnemies[RNG.Next(0, groupedEnemies.LargeEnemies.Length)];
                    }
                    else
                    {
                        break;
                    }
                }
            }
            return swapToId;
        }

        T RerollFlyingEnemyIfNeeded(Enemy<T> enemy, T swapToId)
        {
            if (room.PalaceGroup != PalaceGrouping.PalaceGp)
            {
                // The rando does not re-roll Moas in regular palaces (I just simplified the legacy behavior)
                if (enemy.IdByte == EnemiesRegularPalaceShared.ORANGE_MOA)
                {
                    swapToId = enemy.Id; // swap it back to Moa
                }
            }
            else // GP
            {
                bool? roomForBubble = null;
                bool? roomForBigBubble = null;
                bool? roomForKingBot = null;
                while (true)
                {
                    // Re-roll enemies that do not fit (get stuck in walls)
                    bool reroll = false;
                    switch (swapToId)
                    {
                        case EnemiesGreatPalace.SLOW_BUBBLE:
                        case EnemiesGreatPalace.FAST_BUBBLE:
                            roomForBubble ??= PalaceEnemyPlacement.HasBubbleSpace(GetSolidGrid<GreatPalaceObject>(), enemy.X, enemy.Y, isBig: false);
                            reroll = !roomForBubble.Value;
                            break;

                        case EnemiesGreatPalace.BIG_BUBBLE:
                            roomForBigBubble ??= PalaceEnemyPlacement.HasBubbleSpace(GetSolidGrid<GreatPalaceObject>(), enemy.X, enemy.Y, isBig: true);
                            reroll = !roomForBigBubble.Value;
                            break;

                        case EnemiesGreatPalace.KING_BOT:
                            reroll = !PositionKingBot(ref roomForKingBot, ref enemy, room, GetSolidGrid<GreatPalaceObject>()); // updates enemy position on success
                            break;
                    }

                    if (reroll)
                    {
                        swapToId = groupedEnemies.FlyingEnemies[RNG.Next(0, groupedEnemies.FlyingEnemies.Length)];
                    }
                    else
                    {
                        break;
                    }
                }
            }
            return swapToId;
        }

        int? firstGenerator = null;
        for (int i = 0; i < ee.Enemies.Count; i++)
        {
            Enemy<T> enemy = ee.Enemies[i];

            if (mixLargeAndSmallEnemies)
            {
                if (enemy.IsShufflableSmallOrLarge())
                {
                    T swapToId = groupedEnemies.GroundEnemies[RNG.Next(0, groupedEnemies.GroundEnemies.Length)];
                    if (enemy.IsShufflableSmall() && groupedEnemies.LargeEnemies.Contains(swapToId))
                    {
                        enemy.Y--; // subtract Y by 1 when switching a small enemy to a large enemy
                        swapToId = RerollLargeEnemyIfNeeded(enemy, swapToId);
                    }
                    else
                    {
                        swapToId = RerollLargeEnemyIfNeeded(enemy, swapToId);
                    }
                    enemy.Id = swapToId;
                    continue;
                }
            }
            else
            {
                if (enemy.IsShufflableLarge())
                {
                    T swapToId = groupedEnemies.LargeEnemies[RNG.Next(0, groupedEnemies.LargeEnemies.Length)];
                    swapToId = RerollLargeEnemyIfNeeded(enemy, swapToId);
                    enemy.Id = swapToId;
                    continue;
                }
                else if (enemy.IsShufflableSmall())
                {
                    T swapEnemy = groupedEnemies.SmallEnemies[RNG.Next(0, groupedEnemies.SmallEnemies.Length)];
                    enemy.Id = swapEnemy;
                    continue;
                }
            }

            if (enemy.IsShufflableFlying())
            {
                T swapToId = groupedEnemies.FlyingEnemies[RNG.Next(0, groupedEnemies.FlyingEnemies.Length)];
                swapToId = RerollFlyingEnemyIfNeeded(enemy, swapToId);
                enemy.Id = swapToId;
                continue;
            }

            if (enemy.IsShufflableGenerator())
            {
                T swapToId = groupedEnemies.Generators[RNG.Next(0, groupedEnemies.Generators.Length)];
                firstGenerator ??= (int)(object)swapToId;
                if (generatorsAlwaysMatch)
                {
                    enemy.Id = (T)(object)firstGenerator;
                }
                else
                {
                    enemy.Id = swapToId;
                }
                continue;
            }
        }
        return ee.Finalize();
    }

    private static bool PositionDoomknocker<T>(ref bool? cachedResult, ref Enemy<T> enemy, bool[,] solidGrid) where T : Enum
    {
        if (cachedResult == null)
        {
            cachedResult = PositionDoomknocker(ref enemy, solidGrid);
        }
        return cachedResult.Value;
    }

    public static bool PositionDoomknocker<T>(ref Enemy<T> enemy, bool[,] solidGrid) where T : Enum
    {
        if (PalaceEnemyPlacement.FindDoomknockerY(solidGrid, enemy.X, enemy.Y) is not int y) { return false; }
        enemy.Y = y;
        return true;
    }

    private static bool PositionKingBot<T>(ref bool? cachedResult, ref Enemy<T> enemy, Room room, bool[,] solidGrid) where T : Enum
    {
        if (cachedResult == null)
        {
            cachedResult = PositionKingBot(ref enemy, room, solidGrid);
        }
        return cachedResult.Value;
    }

    public static bool PositionKingBot<T>(ref Enemy<T> enemy, Room room, bool[,] solidGrid) where T : Enum
    {
        if (PalaceEnemyPlacement.FindKingBotY(room, solidGrid, enemy.X) is not int y) { return false; }
        enemy.Y = y;
        return true;
    }
}
