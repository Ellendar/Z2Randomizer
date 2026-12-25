using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NLog;
using Z2Randomizer.RandomizerCore.Diagnostics;

namespace Z2Randomizer.RandomizerCore.Sidescroll.Palace;

using Z2Randomizer.RandomizerCore.Sidescroll.Room;

/// <summary>
/// Builds the room pool and selects a generator for each palace, then validates
/// the complete palace set.
/// </summary>
public class Palaces
{
    private static readonly Logger logger = LogManager.GetCurrentClassLogger();

    private static readonly RequirementType[] VANILLA_P1_ALLOWED_BLOCKERS = [
        RequirementType.KEY, ..RequirementTypeExtensions.UpToXContainers(5)];
    private static readonly RequirementType[] VANILLA_P2_ALLOWED_BLOCKERS = [
        RequirementType.KEY, RequirementType.JUMP, RequirementType.GLOVE, ..RequirementTypeExtensions.UpToXContainers(6) ];
    private static readonly RequirementType[] VANILLA_P3_ALLOWED_BLOCKERS = [
        RequirementType.KEY, RequirementType.DOWNSTAB, RequirementType.UPSTAB, RequirementType.GLOVE, ..RequirementTypeExtensions.UpToXContainers(6) ];
    private static readonly RequirementType[] VANILLA_P4_ALLOWED_BLOCKERS = [
        RequirementType.KEY, RequirementType.FAIRY, RequirementType.JUMP, ..RequirementTypeExtensions.UpToXContainers(7) ];
    private static readonly RequirementType[] VANILLA_P5_ALLOWED_BLOCKERS = [
        RequirementType.KEY, RequirementType.FAIRY, RequirementType.JUMP, ..RequirementTypeExtensions.UpToXContainers(7) ];
    private static readonly RequirementType[] VANILLA_P6_ALLOWED_BLOCKERS = [
        RequirementType.KEY, RequirementType.FAIRY, RequirementType.JUMP, RequirementType.GLOVE, ..RequirementTypeExtensions.UpToXContainers(8) ];
    private static readonly RequirementType[] VANILLA_P7_ALLOWED_BLOCKERS = [
        RequirementType.FAIRY, RequirementType.UPSTAB, RequirementType.DOWNSTAB, RequirementType.JUMP, RequirementType.GLOVE, ..RequirementTypeExtensions.UpToXContainers(8)];

    public static readonly RequirementType[] ALL_PALACE_ALLOWED_BLOCKERS = [
        RequirementType.JUMP, RequirementType.FAIRY, RequirementType.UPSTAB, RequirementType.DOWNSTAB, RequirementType.JUMP, RequirementType.KEY, RequirementType.DASH, RequirementType.GLOVE, ..RequirementTypeExtensions.UpToXContainers(8)];

    public static readonly RequirementType[][] ALLOWED_BLOCKERS_BY_PALACE = [
        VANILLA_P1_ALLOWED_BLOCKERS,
        VANILLA_P2_ALLOWED_BLOCKERS,
        VANILLA_P3_ALLOWED_BLOCKERS,
        VANILLA_P4_ALLOWED_BLOCKERS,
        VANILLA_P5_ALLOWED_BLOCKERS,
        VANILLA_P6_ALLOWED_BLOCKERS,
        VANILLA_P7_ALLOWED_BLOCKERS
    ];

    public static readonly ImmutableArray<int> VANILLA_LENGTHS = [14, 21, 15, 21, 28, 27, 55];
    public const int REGULAR_PALACE_MEAN_LENGTH = 21;
    public static readonly ImmutableArray<int> VANILLA_MIN_PALACE_LENGTHS = [11, 16, 10, 19, 23, 20, 31];

    public static Dictionary<RoomExitType, int> itemRoomCounts = [];

    internal const int CustomPoolAttemptLimit = 1000;

    internal static string PalaceName(int palaceNumber) => palaceNumber == 7 ? "Great Palace" : $"Palace {palaceNumber}";

    internal static UserFacingException CustomPoolFailure(string message, RandomizerProperties props)
    {
        string suggestion = props.NoDuplicateRooms || props.NoDuplicateRoomsBySideview
            ? "Try without No Duplicate Rooms."
            : "Add more compatible rooms to the custom room pool or try shorter palaces.";
        return new UserFacingException("Custom Room Pool Issue", $"{message}\n\n{suggestion}");
    }

    public async Task<List<Palace>> CreatePalaces(Random r, RandomizerProperties props, PalaceRooms palaceRooms, RoomPoolSpec? roomPoolConfig, bool raftIsRequired, CancellationToken ct)
    {
        if (props.UseCustomRooms && !File.Exists("CustomRooms.json"))
        {
            throw new Exception("Couldn't find CustomRooms.json. Please create the file or disable custom rooms on the misc tab.");
        }
        List<Palace> palaces = [];

        int[] sizes = props.PalaceLengths;

        byte group1MapIndex = 0, group2MapIndex = 0, group3MapIndex = 0;
        for (int currentPalace = 1; currentPalace < 8; currentPalace++)
        {
            PalaceStyle palaceStyle = props.PalaceStyles[currentPalace - 1];
            int palaceSize = sizes[currentPalace - 1];

            PalaceGenerator palaceGenerator = palaceStyle switch
            {
                PalaceStyle.VANILLA => new VanillaPalaceGenerator(),
                PalaceStyle.SHUFFLED => new VanillaShufflePalaceGenerator(),
                PalaceStyle.SEQUENTIAL => new SequentialPlacementCoordinatePalaceGenerator(),
                PalaceStyle.RANDOM_WALK => new RandomWalkCoordinatePalaceGenerator(),
                PalaceStyle.VANILLA_WEIGHTED => new VanillaWeightedPalaceGenerator(),
                PalaceStyle.TOWER => new TowerCoordinatePalaceGenerator(),
                PalaceStyle.MIRROR => new MirrorPalaceGenerator(),
                PalaceStyle.RECONSTRUCTED => new ReconstructedPalaceGenerator(ct),
                PalaceStyle.RECONSTRUCTED_LOOPY => new ReconstructedLoopyPalaceGenerator(ct),
                PalaceStyle.CHAOS => new ChaosPalaceGenerator(),
                _ => throw new Exception("Unrecognized palace style while generating palaces")
            };

            bool usesCustomPool = !palaceStyle.UsesVanillaRoomPool() && props.RoomPoolOption == RoomPoolOption.CUSTOM;
            RoomPool roomPool;
            if (palaceStyle.UsesVanillaRoomPool())
            {
                roomPool = new VanillaRoomPool(palaceRooms.BundledRooms, currentPalace, props);
            }
            else
            {
                switch (props.RoomPoolOption)
                {
                    case RoomPoolOption.CUSTOM:
                        if (roomPoolConfig == null)
                        {
                            throw new UserFacingException("Custom Room Pool Issue", "Property enabled but CustomRoomPool.yaml file is not provided.");
                        }
                        roomPool = new(palaceRooms, currentPalace, props, roomPoolConfig);
                        break;
                    case RoomPoolOption.USE_CHECKBOXES:
                        roomPool = new(palaceRooms, currentPalace, props);
                        break;
                    default:
                        roomPool = new(palaceRooms, currentPalace, props, RoomPoolConfigs.Get(props.RoomPoolOption));
                        break;
                }
            }
            Palace palace;
            int attempts = 0;
            int attemptLimit = palaceGenerator is ReconstructedPalaceGenerator
                ? ReconstructedPalaceGenerator.GetCustomPoolAttemptLimit(palaceSize)
                : CustomPoolAttemptLimit;
            RoomExitType? unfilledRoomShape = null;
            do
            {
                ct.ThrowIfCancellationRequested();
                Diag.Retry("palace.generate", attempts + 1, $"event=begin palace={currentPalace} style={palaceStyle} size={palaceSize}");
                palace = await palaceGenerator.GeneratePalace(props, roomPool, r, sizes[currentPalace - 1], currentPalace, attempts++);
                if (palace.IsValid)
                {
                    Room bossRoom = palace.BossRoom!;
                    // Generic elevator layouts copy the destination palace's vanilla boss enemies
                    if (bossRoom.TargetPalaceNumber != currentPalace)
                    {
                        var vanillaEnemies = roomPool.VanillaBossRoom.Enemies ?? throw new UserFacingException("Missing boss enemy data", $"{PalaceName(currentPalace)} needs original enemy data for its generic boss room.");
                        bossRoom.Enemies = vanillaEnemies.ToArray();
                    }
                    palace.IsValid = palaceGenerator.AddKeysForKeyLogic(props, palace, true, r);
                }
                Diag.Retry("palace.generate", attempts, $"event=end palace={currentPalace} valid={palace.IsValid} rooms={palace.AllRooms.Count}");
                unfilledRoomShape = palace.UnfilledRoomShape ?? unfilledRoomShape;
                if (usesCustomPool && !palace.IsValid && attempts >= attemptLimit)
                {
                    var message = $"Could not generate {PalaceName(currentPalace)} with the custom room pool after {attempts} attempts.";
                    if (unfilledRoomShape is { } shape)
                    {
                        message += $" One attempted layout needed a {shape.ToString().Replace('_', ' ')} room that the pool could not fill.";
                    }
                    throw CustomPoolFailure(message, props);
                }
            } while (!palace.IsValid);
            palace.AllRooms.ForEach(room => room.FinalPalaceNumber = currentPalace);
            PalaceGenerator.DebugCheckDuplicates(props, palace);
            if (props.UsePalaceItemRoomCountIndicator && currentPalace != 7)
            {
                palace.Entrance!.AdjustEntrance(props.PalaceItemRoomCounts[palace.Number - 1], r);
            }

            if (palace.PalaceGroup == PalaceGrouping.Palace125)
            {
                group1MapIndex = palace.AssignMapNumbers(group1MapIndex, currentPalace == 7, palaceStyle.UsesVanillaRoomPool(), palaceSize, props.RemoveTbird);
            }

            if (palace.PalaceGroup == PalaceGrouping.Palace346)
            {
                group2MapIndex = palace.AssignMapNumbers(group2MapIndex, currentPalace == 7, palaceStyle.UsesVanillaRoomPool(), palaceSize, props.RemoveTbird);
            }

            if (palace.PalaceGroup == PalaceGrouping.PalaceGp)
            {
                group3MapIndex = palace.AssignMapNumbers(group3MapIndex, currentPalace == 7, palaceStyle.UsesVanillaRoomPool(), palaceSize, props.RemoveTbird);
            }
            palace.ValidateRoomConnections();
            palaces.Add(palace);
        }

        //Add boss room requirements
        Requirements effectiveRequirements = palaces[3].BossRoom!.GetEffectiveRequirements(props.MarioMode);
        palaces[3].BossRoom!.SetEffectiveRequirements(effectiveRequirements.WithHardRequirement(RequirementType.REFLECT), props.MarioMode);
        if (props.MarioMode)
        {
            //Mario carock also requires the shield spell so you actually have a shield to reflect with
            palaces[3].BossRoom!.SetEffectiveRequirements(
                palaces[3].BossRoom!.GetEffectiveRequirements(true).WithHardRequirement(RequirementType.SHIELD), true);
            //Also shield+reflect is kind of expensive so up the container requirement slightly to avoid excess grinding requirement
            palaces[3].BossRoom!.SetEffectiveRequirements(
                palaces[3].BossRoom!.GetEffectiveRequirements(true).WithHardRequirement(RequirementType.FIVE_CONTAINERS), true);
            //Gooma is technically beatable with nothing by stomping into his hitbox but it is very hard
            //technically this implementation breaks if we ever add a boss room with additional requirements
            //but there's no way at present to easily logically add an OR requirement into existing requirements
            palaces[4].BossRoom!.SetEffectiveRequirements(new Requirements([RequirementType.HAMMER, RequirementType.TANOOKI]), true);
            //For now stomp-only barba is in logic. Maybe we change that later.

            //Mario Tbird requires hammer (in addition to thunder)
            if (palaces[6].TbirdRoom != null)
            {
                palaces[6].TbirdRoom?.SetEffectiveRequirements(
                    palaces[6].TbirdRoom!.GetEffectiveRequirements(true).WithHardRequirement(RequirementType.HAMMER), true);
            }
        }

        foreach (Room room in palaces.SelectMany(i => i.ItemRooms).Where(i => i.Collectable == null))
        {
            room.Collectable = Collectable.LARGE_BAG;
        }

        if (!ValidatePalaces(props, raftIsRequired, palaces))
        {
            return [];
        }

        List<Room> validDrops = palaces[0].AllRooms.Where(i => i.HasDrop)
            .Union(palaces[1].AllRooms.Where(i => i.HasDrop))
            .Union(palaces[2].AllRooms.Where(i => i.HasDrop))
            .Union(palaces[3].AllRooms.Where(i => i.HasDrop))
            .Union(palaces[4].AllRooms.Where(i => i.HasDrop))
            .Union(palaces[5].AllRooms.Where(i => i.HasDrop))
            .Union(palaces[6].AllRooms.Where(i => i.HasDrop))
            .ToList();

        foreach (Palace palace in palaces)
        {
            foreach (Room itemRoom in palace.ItemRooms)
            {
                RoomExitType exitType = itemRoom.CategorizeExits();
                if (itemRoomCounts.TryGetValue(exitType, out int count))
                {
                    itemRoomCounts[exitType] = count + 1;
                }
                else
                {
                    itemRoomCounts.Add(exitType, 1);
                }
            }
        }

        return palaces;
    }

    public static int[] RollPalaceLengths(RandomizerConfiguration conf, RandomizerProperties props, IRandom r)
    {
        int[] sizes = [.. VANILLA_LENGTHS];
        double[] rollBase = [.. VANILLA_LENGTHS];

        // Full + Vanilla (Shuffled) palaces should not change length
        bool ShouldRollForNormalPalace(int i) => conf.NormalPalaceLength != PalaceLengthOption.FULL || !props.PalaceStyles[i].UsesVanillaRoomPool();
        bool ShouldRollForGP() => conf.GpLength != PalaceLengthOption.FULL || !props.PalaceStyles[6].UsesVanillaRoomPool();
        // Helper functions that makes sure that Vanilla palace lengths are
        // within the range that `Shorten()` can deliver.
        int LowerLimit(int i) => props.PalaceStyles[i].UsesVanillaRoomPool() ? VANILLA_MIN_PALACE_LENGTHS[i] : 8;
        int UpperLimit(int i, int limit = 63) => props.PalaceStyles[i].UsesVanillaRoomPool() ? VANILLA_LENGTHS[i] : limit;

        // when shortening, remove proportionally more rooms from longer palaces
        // I do this be equalizing the lengths before rolling (the factor should
        // be low enough that it could never roll up beyond its vanilla length).
        var equalizationFactor = conf.NormalPalaceLength switch
        {
            PalaceLengthOption.SHORT => 0.45,
            PalaceLengthOption.MEDIUM => 0.3,
            _ => 0.0,
        };
        if (equalizationFactor > 0.0)
        {
            for (int i = 0; i < 6; i++)
            {
                int vanillaLength = sizes[i];
                int lengthDiff = REGULAR_PALACE_MEAN_LENGTH - vanillaLength;
                double baseLength = vanillaLength + equalizationFactor * lengthDiff;
                rollBase[i] = baseLength;
            }
        }

        //1-4 first, then 5-6 because they're dependant
        for (int i = 0; i < 4; i++)
        {
            if (ShouldRollForNormalPalace(i))
            {
                sizes[i] = RollPalaceLength(r, rollBase[i], conf.NormalPalaceLength, LowerLimit(i), UpperLimit(i));
            }
        }
        if (ShouldRollForNormalPalace(4))
        {
            int upperLimitP5 = Math.Min(63 - sizes[0] - sizes[1], UpperLimit(4));
            sizes[4] = RollPalaceLength(r, rollBase[4], conf.NormalPalaceLength, LowerLimit(4), upperLimitP5);
        }
        if (ShouldRollForNormalPalace(5))
        {
            int upperLimitP6 = Math.Min(63 - sizes[2] - sizes[3], UpperLimit(5));
            sizes[5] = RollPalaceLength(r, rollBase[5], conf.NormalPalaceLength, LowerLimit(5), upperLimitP6);
        }
        if (ShouldRollForGP())
        {
            sizes[6] = RollPalaceLength(r, rollBase[6], conf.GpLength, LowerLimit(6), UpperLimit(6, 61));
        }

        //If P5/6 is vanilla, it's possible the previous palace(s) rolled up and the vanilla palace took us beyond the limit
        //if so, subtract the difference in rooms between the number and max proportionally between the non-vanilla palaces
        //There is almost certainly a more elegant solution for this but I don't care.
        int groupPalaceRoomCount = sizes[0] + sizes[1] + sizes[4];
        if (groupPalaceRoomCount > 63)
        {
            if (props.PalaceStyles[0].UsesVanillaRoomPool())
            {
                if (props.PalaceStyles[1].UsesVanillaRoomPool())
                {
                    throw new ImpossibleException("Palace room pool count was impossibly high");
                }
                else
                {
                    sizes[1] -= groupPalaceRoomCount - 63;
                }
            }
            else
            {
                if (props.PalaceStyles[1].UsesVanillaRoomPool())
                {
                    sizes[0] -= groupPalaceRoomCount - 63;
                }
                else
                {
                    //If neither palace is vanilla, divide the excess reduction between the palaces prioritizing P2
                    sizes[0] -= (groupPalaceRoomCount - 63) / 2;
                    sizes[1] = 63 - sizes[0] - sizes[4];
                }
            }
        }
        groupPalaceRoomCount = sizes[2] + sizes[3] + sizes[5];
        if (groupPalaceRoomCount > 63)
        {
            if (props.PalaceStyles[2].UsesVanillaRoomPool())
            {
                if (props.PalaceStyles[3].UsesVanillaRoomPool())
                {
                    throw new ImpossibleException("Palace room pool count was impossibly high");
                }
                else
                {
                    sizes[3] -= groupPalaceRoomCount - 63;
                }
            }
            else
            {
                if (props.PalaceStyles[3].UsesVanillaRoomPool())
                {
                    sizes[2] -= groupPalaceRoomCount - 63;
                }
                else
                {
                    //If neither palace is vanilla, divide the excess reduction between the palaces prioritizing P4
                    sizes[2] -= (groupPalaceRoomCount - 63) / 2;
                    sizes[3] = 63 - sizes[2] - sizes[5];
                }
            }
        }

        return sizes;
    }

    public static int RollPalaceLength(IRandom random, double baseLength, PalaceLengthOption length, int hardMin = 2, int hardMax = 61)
    {
        var rr = length.GetRandomRangeDouble()!;
        int intMin = (int)Math.Round(rr.Low * baseLength);
        int intMax = (int)(Math.Round(rr.High * baseLength) + 1);
        return Math.Min(Math.Max(random.Next(intMin, intMax), hardMin), hardMax);
    }

    public static int MaxLengthRoll(int vanillaLength, PalaceLengthOption length)
    {
        var rr = length.GetRandomRangeDouble()!;
        int intMax = (int)(Math.Round(rr.High * vanillaLength) + 1);
        return intMax;
    }

    internal static string? CheckEnemyBudget(List<Palace> palaces, bool shufflePalaceEnemies)
    {
        int regularBytes = palaces.Where(p => p.Number != 7).Sum(p => p.EnemyBudget(shufflePalaceEnemies));
        int gpBytes = palaces.Where(p => p.Number == 7).Sum(p => p.EnemyBudget(shufflePalaceEnemies));
        if (regularBytes <= Enemy.Enemies.MAXIMUM_ENEMY_BYTES && gpBytes <= Enemy.Enemies.MAXIMUM_ENEMY_BYTES_GP) { return null; }
        return $"Regular palaces need {regularBytes} of {Enemy.Enemies.MAXIMUM_ENEMY_BYTES} enemy bytes. " +
            $"Great Palace needs {gpBytes} of {Enemy.Enemies.MAXIMUM_ENEMY_BYTES_GP}.";
    }

    private static bool ValidatePalaces(RandomizerProperties props, bool raftIsRequired, List<Palace> palaces)
    {
        if (CheckEnemyBudget(palaces, props.ShufflePalaceEnemies) is { } enemyBudgetFailure)
        {
            Diag.Trace("palace.validation", $"failed check=enemy-data {enemyBudgetFailure}");
            return false;
        }

        foreach (Palace palace in palaces)
        {
            //If the palace doesn't have the right number of item rooms
            //or an item room is null
            //or it doesn't have a boss room when it should
            if (palace.Number < 7 && (palace.ItemRooms.Count() != props.PalaceItemRoomCounts[palace.Number - 1]
                    || palace.ItemRooms.Any(i => i == null))
                || palace.BossRoom == null)
            {
                Diag.Trace("palace.validation", $"failed check=rooms palace={palace.Number} itemRooms={palace.ItemRooms.Count} expected={(palace.Number < 7 ? props.PalaceItemRoomCounts[palace.Number - 1] : 0)} boss={palace.BossRoom != null}");
                return false;
            }
        }
        if (!CanGetGlove(props, palaces))
        {
            Diag.Trace("palace.validation", "failed check=can-get-glove");
            return false;
        }
        if (!CanGetRaft(props, raftIsRequired, palaces[1], palaces[2]))
        {
            Diag.Trace("palace.validation", $"failed check=can-get-raft raftRequired={raftIsRequired}");
            return false;
        }
        if (!AtLeastOnePalaceCanHaveGlove(props, palaces))
        {
            Diag.Trace("palace.validation", "failed check=glove-candidate");
            return false;
        }
        Diag.Trace("palace.validation", "event=success");
        return true;
    }
    private static bool AtLeastOnePalaceCanHaveGlove(RandomizerProperties props, List<Palace> palaces)
    {
        //If overworld and palace items are mixed, we don't need glove to be in a palace
        if (props.MixOverworldPalaceItems)
        {
            return true;
        }
        HashSet<RequirementType> requireables =
        [
            RequirementType.KEY,
            RequirementType.UPSTAB,
            RequirementType.DOWNSTAB,
            RequirementType.JUMP,
            RequirementType.FAIRY,
            ..RequirementTypeExtensions.UpToXContainers(4)
        ];
        for (int i = 0; i < 6; i++)
        {
            //If there is at least one palace that would be clearable with everything but the glove
            //that palace could contain the glove, so we're not deadlocked.
            if (palaces[i].CanClearAllRooms(requireables, Collectable.GLOVE, props.MarioMode))
            {
                return true;
            }
        }
        return false;
    }

    private static bool CanGetGlove(RandomizerProperties props, IEnumerable<Palace> palaces)
    {
        HashSet<RequirementType> requireables = [.. RequirementTypeExtensions.UpToXContainers(props.StartMagicContainers)];
        //If shuffle overworld items is on, we assume you can get all the items / spells
        //as all progression items will eventually shuffle into spots that work
        if (props.ShuffleOverworldItems)
        {
            requireables = [.. RequirementTypeExtensions.UpToXContainers(8)];
        }
        requireables.Add(RequirementType.KEY); // some vanilla rooms have key door requirements now
        //Otherwise if it's vanilla items we can't get the magic key, because we could need glove for boots for flute to get to new kasuto
        requireables.Add(props.SwapUpAndDownStab ? RequirementType.UPSTAB : RequirementType.DOWNSTAB);
        requireables.Add(RequirementType.JUMP);
        requireables.Add(RequirementType.FAIRY);


        if (!props.ShufflePalaceItems)
        {
            Palace palace2 = palaces.FirstOrDefault(i => i.Number == 2)!;
            //If we can't clear 2 without the items available, we can never get the glove, so the palace is unbeatable
            if (!palace2.CanReachAnItemRoom(requireables))
            {
                return false;
            }
        }
        else if (!props.MixOverworldPalaceItems)
        {
            //If palace items are shuffled, but not mixed, we have to be able to get to at least one item room without the glove
            return palaces.Any(palace => palace.CanReachAnItemRoom(requireables));
        }
        return true;
    }


    private static bool CanGetRaft(RandomizerProperties props, bool raftIsRequired, Palace palace2, Palace palace3)
    {
        //if the flagset has vanilla connections and vanilla palace items, you have to be able to get the raft
        //or it will send the logic into an uinrecoverable nosedive since the palaces can't re-generate
        if (!props.ShufflePalaceItems && raftIsRequired)
        {
            HashSet<RequirementType> requireables;
            //If shuffle overworld items is on, we assume you can get all the items / spells
            //as all progression items will eventually shuffle into spots that work
            if (props.ShuffleOverworldItems)
            {
                requireables = [
                    RequirementType.KEY,
                    RequirementType.GLOVE,
                    props.SwapUpAndDownStab ? RequirementType.UPSTAB : RequirementType.DOWNSTAB,
                    RequirementType.JUMP,
                    RequirementType.FAIRY,
                    .. RequirementTypeExtensions.UpToXContainers(8)
                ];
            }
            //Otherwise we can only get the things you can get on the west normally
            else
            {
                //KEY is a palace's own small key, not an overworld item: see CanGetGlove
                requireables = [
                    RequirementType.KEY,
                    props.SwapUpAndDownStab ? RequirementType.UPSTAB : RequirementType.DOWNSTAB,
                    RequirementType.JUMP,
                    RequirementType.FAIRY,
                    .. RequirementTypeExtensions.UpToXContainers(6)
                ];
            }
            //If we can clear P2 with this stuff, we can also get the glove
            if (palace2.CanClearAllRooms(requireables, Collectable.GLOVE, props.MarioMode))
            {
                requireables.Add(RequirementType.GLOVE);
            }
            //If we can't clear 3 with all the items available on west/DM, we can never raft out, and so we're stuck forever
            //so start over
            if (!palace3.CanClearAllRooms(requireables, Collectable.RAFT, props.MarioMode))
            {
                return false;
            }
        }
        return true;
    }
}
