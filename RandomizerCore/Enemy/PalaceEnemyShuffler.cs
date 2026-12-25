using System;
using System.Collections.Generic;
using System.Linq;
using Z2Randomizer.RandomizerCore.Sidescroll;
using Z2Randomizer.RandomizerCore.Sidescroll.Palace;
using Z2Randomizer.RandomizerCore.Sidescroll.Room;

namespace Z2Randomizer.RandomizerCore.Enemy;

/// <summary>
/// Selects enemies from a room's <see cref="Room.Enemies"/> bytes or its
/// <see cref="Room.EnemyShuffle"/> definition.
/// </summary>
/// <remarks>
/// Uses the destination palace and room geometry to determine eligible enemies for <see cref="Room.EnemyShuffle"/>.
/// Applies P346-specific adjustments to enemy data from <see cref="Room.Enemies"/>.
/// </remarks>
public class PalaceEnemyShuffler
{
    public static byte[] Shuffle(Room room, bool mixLargeAndSmallEnemies, bool generatorsAlwaysMatch, Random RNG)
    {
        var enemies = room.Enemies ?? throw new InvalidOperationException($"Room '{room.Name}' has no original enemy data.");
        //Because a 125 room could be shuffled into 346 or vice versa, we have to check if the enemy is that type in either
        //palace group, and if so, shuffle that enemy into a new enemy specifically appropriate to that palace
        switch (room.PalaceGroup)
        {
            case PalaceGrouping.Palace125:
                var g125 = Enemies.GroupedPalace125Enemies;
                var ee125 = new EnemiesEditable<EnemiesPalace125>(enemies);
                return RandomizeEnemiesInner(room, g125, ee125, mixLargeAndSmallEnemies, generatorsAlwaysMatch, RNG);
            case PalaceGrouping.Palace346:
                var g346 = Enemies.GroupedPalace346Enemies;
                var ee346 = new EnemiesEditable<EnemiesPalace346>(enemies);
                return RandomizeEnemiesInner(room, g346, ee346, mixLargeAndSmallEnemies, generatorsAlwaysMatch, RNG);
            case PalaceGrouping.PalaceGp:
                var gGp = Enemies.GroupedGreatPalaceEnemies;
                var eeGp = new EnemiesEditable<EnemiesGreatPalace>(enemies);
                return RandomizeEnemiesInner(room, gGp, eeGp, mixLargeAndSmallEnemies, generatorsAlwaysMatch, RNG);
            default:
                throw new ImpossibleException("Invalid Palace Group");
        }
    }

    internal static byte[] AdjustEnemiesForPalace346(byte[] enemies, Boss boss, bool hardCarock)
    {
        // Keep the original room data intact.
        enemies = enemies.ToArray();
        for (int i = 2; i < enemies.Length; i += 2)
        {
            // In P346, the P125 generator's ID is used by unhorsed Rebonack.
            int enemyId = enemies[i] & 0x3F;
            if (enemyId == 0x0A && boss == Boss.NONE)
            {
                enemies[i] = (byte)(0x0F + (enemies[i] & 0xC0));
            }

            if (hardCarock && enemyId == (int)EnemiesPalace346.CAROCK)
            {
                // Move Hard Carock one tile to the right.
                enemies[i - 1] = 0x6C;
            }
        }
        return enemies;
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
                            roomForBubble ??= SolidGridHelper.AreaIsOpen(GetSolidGrid<GreatPalaceObject>(), enemy.X, enemy.Y, 1, 1);
                            reroll = !roomForBubble.Value;
                            break;

                        case EnemiesGreatPalace.BIG_BUBBLE:
                            roomForBigBubble ??= SolidGridHelper.AreaIsOpen(GetSolidGrid<GreatPalaceObject>(), enemy.X, enemy.Y, 2, 2);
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

    internal static GeneratedEnemyData ShuffleEnemyLayout(Room room, PalaceGrouping group, bool mixSizes, bool matchGenerators, Random random) =>
        group switch
        {
            PalaceGrouping.Palace125 => ChooseEnemies(room, Enemies.GroupedPalace125Enemies, mixSizes, matchGenerators, random),
            PalaceGrouping.Palace346 => ChooseEnemies(room, Enemies.GroupedPalace346Enemies, mixSizes, matchGenerators, random),
            PalaceGrouping.PalaceGp => ChooseEnemies(room, Enemies.GroupedGreatPalaceEnemies, mixSizes, matchGenerators, random),
            _ => throw new ArgumentOutOfRangeException(nameof(group)),
        };

    private static GeneratedEnemyData ChooseEnemies<T>(Room room, GroupedEnemies<T> enemyGroup, bool mixSizes, bool matchGenerators, Random random)
        where T : struct, Enum
    {
        var slots = ResolveEnemyCandidates(room, enemyGroup, mixSizes, random);
        var stream = new EnemiesEditable<T>([1]);
        T? generator = null;
        foreach (var slot in slots)
        {
            var selection = slot.Selection;
            T id;
            if (matchGenerators && selection.Type == PalaceEnemyType.Generator)
            {
                generator ??= PickCommonGenerator();
                id = generator.Value;
            }
            else
            {
                id = slot.Candidates.Length == 1 ? slot.Candidates[0] : slot.Candidates[random.Next(slot.Candidates.Length)];
            }
            stream.Enemies.Add(new Enemy<T>([0, 0]) { X = selection.X, Y = selection.Y, Id = id });
        }
        return new GeneratedEnemyData(stream.Finalize(), usesComplexShuffle: true);

        T PickCommonGenerator()
        {
            var generatorSlots = slots.Where(slot => slot.Selection.Type == PalaceEnemyType.Generator).ToArray();
            var candidates = PalaceEnemyPlacement.CommonGenerators(enemyGroup.Generators, generatorSlots.Select(slot => slot.Candidates));
            return candidates[random.Next(candidates.Length)];
        }
    }

    /// <summary>An enemy selection and its eligible IDs in the destination palace.</summary>
    private sealed record Slot<T>(RoomEnemySelection Selection, T[] Candidates) where T : struct, Enum;

    private static List<Slot<T>> ResolveEnemyCandidates<T>(Room room, GroupedEnemies<T> enemyGroup, bool mixSizes, Random random)
        where T : struct, Enum
    {
        var entries = room.EnemyShuffle!.Entries;
        bool[,] grid = typeof(T) == typeof(EnemiesGreatPalace)
            ? new SideviewEditable<GreatPalaceObject>(room.SideView).CreateSolidGrid()
            : new SideviewEditable<PalaceObject>(room.SideView).CreateSolidGrid();
        var slots = new List<Slot<T>>();
        foreach (var entry in entries)
        {
            switch (entry)
            {
                case RoomEnemySelection selection:
                    AddSlot(selection);
                    break;
                case RoomEnemyChoice choice:
                    int index = choice.Alternatives.Length == 1 ? 0 : random.Next(choice.Alternatives.Length);
                    foreach (var alternativeSelection in choice.Alternatives[index])
                    {
                        AddSlot(alternativeSelection);
                    }
                    break;
                default:
                    throw new InvalidOperationException("Unknown room enemy entry.");
            }
        }
        return slots;

        void AddSlot(RoomEnemySelection selection) =>
            slots.Add(new Slot<T>(selection, PalaceEnemyPlacement.GetEligibleEnemies(room, grid, selection, enemyGroup, mixSizes).ToArray()));
    }
}
