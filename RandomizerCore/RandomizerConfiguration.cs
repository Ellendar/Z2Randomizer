using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using NLog;
using Z2Randomizer.RandomizerCore.Diagnostics;
using Z2Randomizer.RandomizerCore.Flags;
using Z2Randomizer.RandomizerCore.Sidescroll.Palace;
using Z2Randomizer.RandomizerCore.Sidescroll.Room;
// ReSharper disable InconsistentNaming
// ReSharper disable RedundantDefaultMemberInitializer

namespace Z2Randomizer.RandomizerCore;

[AttributeUsage(AttributeTargets.Class)]
public class FlagSerializeAttribute : Attribute
{
}

/**
 * We don't need to bring in ReactiveUI to the base RandomizerCore if we just make our own source generator.
 * To keep the usage similar to the original ReactiveUI SourceGenerator, I kept the name `Reactive` for the attribute
 * in case we bail on this idea later.
 */
public class ReactiveAttribute : Attribute
{

}


[FlagSerialize]
public sealed partial class RandomizerConfiguration() : INotifyPropertyChanged
{
    [IgnoreInFlags]
    private static readonly Logger logger = LogManager.GetCurrentClassLogger();

    [IgnoreInFlags]
    private static readonly Collectable[] POSSIBLE_STARTING_ITEMS = [
        Collectable.CANDLE,
        Collectable.GLOVE,
        Collectable.RAFT,
        Collectable.BOOTS,
        Collectable.FLUTE,
        Collectable.CROSS,
        Collectable.HAMMER,
        Collectable.MAGIC_KEY
    ];

    [IgnoreInFlags]
    private static readonly Collectable[] POSSIBLE_SHARED_STARTING_ITEMS = [
        Collectable.GLOVE,
        Collectable.RAFT,
        Collectable.BOOTS,
        Collectable.FLUTE,
        Collectable.HAMMER,
        Collectable.MAGIC_KEY
    ];

    [IgnoreInFlags]
    private static readonly Collectable[] POSSIBLE_DIFFICULTY_STARTING_ITEMS = [
        Collectable.CANDLE,
        Collectable.CROSS
    ];

    [IgnoreInFlags]
    private static readonly Collectable[] POSSIBLE_STARTING_SPELLS = [
        Collectable.SHIELD_SPELL,
        Collectable.JUMP_SPELL,
        Collectable.LIFE_SPELL,
        Collectable.FAIRY_SPELL,
        Collectable.FIRE_SPELL,
        Collectable.REFLECT_SPELL,
        Collectable.SPELL_SPELL,
        Collectable.THUNDER_SPELL
    ];

    [IgnoreInFlags]
    private readonly static Collectable[] POSSIBLE_LINKED_FIRE_SPELLS = [
        Collectable.SHIELD_SPELL,
        Collectable.JUMP_SPELL,
        Collectable.LIFE_SPELL,
        Collectable.FAIRY_SPELL,
        Collectable.REFLECT_SPELL,
        Collectable.SPELL_SPELL,
        Collectable.THUNDER_SPELL
    ];

    //Start Configuration
    [Reactive]
    private bool shuffleStartingItems = false;

    [Reactive]
    [DifficultyOnly]
    private bool startWithCandle = false;

    [Reactive]
    private bool startWithGlove = false;

    [Reactive]
    private bool startWithRaft = false;

    [Reactive]
    private bool startWithBoots = false;

    [Reactive]
    private bool startWithFlute = false;

    [Reactive]
    [DifficultyOnly]
    private bool startWithCross = false;

    [Reactive]
    private bool startWithHammer = false;

    [Reactive]
    private bool startWithMagicKey = false;

    [Reactive]
    private bool shuffleStartingSpells = false;

    [Reactive]
    private StartingResourceLimit startItemsLimit = StartingResourceLimit.NO_LIMIT;

    [Reactive]
    private bool startWithShield = false;

    [Reactive]
    private bool startWithJump = false;

    [Reactive]
    private bool startWithLife = false;

    [Reactive]
    private bool startWithFairy = false;

    [Reactive]
    private bool startWithFire = false;

    [Reactive]
    private bool startWithReflect = false;

    [Reactive]
    private bool startWithSpellSpell = false;

    [Reactive]
    private bool startWithThunder = false;

    [Reactive]
    private StartingResourceLimit startSpellsLimit = StartingResourceLimit.NO_LIMIT;

    [Reactive]
    [Minimum(1)]
    [Maximum(8)]
    [UiNumericPair(nameof(startingHeartContainersMax))]
    private int startingHeartContainersMin = 4;

    [Reactive]
    [Minimum(1)]
    [Maximum(8)]
    [UiNumericPair(nameof(startingHeartContainersMin))]
    private int startingHeartContainersMax = 4;

    [Reactive]
    [Minimum(1)]
    [Maximum(8)]
    [UiNumericPair(nameof(startingMagicContainersMax))]
    private int startingMagicContainersMin = 4;

    [Reactive]
    [Minimum(1)]
    [Maximum(8)]
    [UiNumericPair(nameof(startingMagicContainersMin))]
    private int startingMagicContainersMax = 4;

    [Reactive]
    private MaxHeartsOption maxHeartContainers = MaxHeartsOption.EIGHT;

    [Reactive]
    [DifficultyOnly]
    private StartingTechs startingTechniques = StartingTechs.NONE;

    [Reactive]
    [DifficultyOnly]
    private StartingLives startingLives = StartingLives.Lives3;

    [Reactive]
    [DifficultyOnly]
    [Minimum(1)]
    [Maximum(8)]
    private int startingAttackLevel = 1;

    [Reactive]
    [DifficultyOnly]
    [Minimum(1)]
    [Maximum(8)]
    private int startingMagicLevel = 1;

    [Reactive]
    [DifficultyOnly]
    [Minimum(1)]
    [Maximum(8)]
    private int startingLifeLevel = 1;

    [Reactive]
    private StartingLocation startingLocation = StartingLocation.NORTH_PALACE;

    [Reactive]
    private IndeterminateOptionRate indeterminateOptionRate = IndeterminateOptionRate.HALF;

    //Overworld
    [Reactive]
    private bool? palacesCanSwapContinents = false;

    [Reactive]
    [ConditionallyIncludeInFlags]
    private bool? shuffleGP = false;
    public bool shuffleGPIncluded() => palacesCanSwapContinents != false;

    [Reactive]
    private EncounterRate encounterRate = EncounterRate.NORMAL;

    [Reactive]
    [ConditionallyIncludeInFlags]
    private bool? shuffleEncounters = false;
    public bool shuffleEncountersIncluded() => encounterRate != EncounterRate.NONE;

    [Reactive]
    [ConditionallyIncludeInFlags]
    private bool allowUnsafePathEncounters = false;
    public bool allowUnsafePathEncountersIncluded() => shuffleEncountersIncluded() && shuffleEncounters != false;

    [Reactive]
    [ConditionallyIncludeInFlags]
    private bool includeLavaInEncounterShuffle = false;
    public bool includeLavaInEncounterShuffleIncluded() => shuffleEncountersIncluded() && shuffleEncounters != false;

    [Reactive]
    private bool? hidePalace = true;

    [Reactive]
    private bool? hideKasuto = true;

    [Reactive]
    [ConditionallyIncludeInFlags]
    private bool? shuffleWhichLocationIsHidden = false;
    public bool shuffleWhichLocationIsHiddenIncluded() => hidePalace != false || hideKasuto != false;

    [Reactive]
    private LessImportantLocationsOption lessImportantLocationsOption = LessImportantLocationsOption.HIDE;

    [Reactive]
    private bool? restrictConnectionCaveShuffle = true;

    [Reactive]
    private bool allowConnectionCavesToBeBlocked = false;

    [Reactive]
    private bool? goodBoots = false;

    [Reactive]
    private bool? generateBaguWoods = true;

    [Reactive]
    private ContinentConnectionType continentConnectionType = ContinentConnectionType.NORMAL;

    [Reactive]
    [TooltipResource("OverworldSizeToolTip")]
    private OverworldSizeOption westSize = OverworldSizeOption.LARGE;

    [Reactive]
    [TooltipResource("OverworldSizeToolTip")]
    private OverworldSizeOption eastSize = OverworldSizeOption.LARGE;

    [Reactive]
    private DmSizeOption dmSize = DmSizeOption.LARGE;

    [Reactive]
    private MazeSizeOption mazeSize = MazeSizeOption.LARGE;

    [Reactive]
    private Biome westBiome = Biome.VANILLA;

    [Reactive]
    private Biome eastBiome = Biome.VANILLA;

    [Reactive]
    private Biome dmBiome = Biome.VANILLA;

    [Reactive]
    private Biome mazeBiome = Biome.VANILLA;

    [Reactive]
    [TooltipResource("ClimateToolTip")]
    private ClimateEnum westClimate = ClimateEnum.VANILLA_WEIGHTED;

    [Reactive]
    [TooltipResource("ClimateToolTip")]
    private ClimateEnum eastClimate = ClimateEnum.VANILLA_WEIGHTED;

    [Reactive]
    [TooltipResource("ClimateToolTip")]
    private ClimateEnum dmClimate = ClimateEnum.CLASSIC;

    [Reactive]
    [ConditionallyIncludeInFlags]
    private bool legacyVanillaShuffledLocations = false;
    public bool legacyVanillaShuffledLocationsIncluded()
    {
        foreach (var biome in (List<Biome>)[westBiome, eastBiome, dmBiome, mazeBiome])
        {
            switch (biome)
            {
                case Biome.VANILLA_SHUFFLE:
                case Biome.RANDOM:
                case Biome.RANDOM_NO_VANILLA:
                    return true;
            }
        }
        return false;
    }

    //Palaces
    [Reactive]
    private PalaceStyle normalPalaceStyle = PalaceStyle.VANILLA;

    [Reactive]
    private PalaceStyle gpStyle = PalaceStyle.VANILLA;

    private bool palaceStylesAreNotAllVanilla()
    {
        foreach (var style in (List<PalaceStyle>)[normalPalaceStyle, gpStyle])
        {
            switch (style)
            {
                case PalaceStyle.VANILLA:
                    break;
                default:
                    return true;
            }
        }
        return false;
    }

    private bool palaceStylesAreNotAllVanillaOrShuffled()
    {
        foreach (var style in (List<PalaceStyle>)[normalPalaceStyle, gpStyle])
        {
            switch (style)
            {
                case PalaceStyle.VANILLA:
                case PalaceStyle.SHUFFLED:
                    break;
                default:
                    return true;
            }
        }
        return false;
    }

    [Reactive]
    private RoomPoolOption roomPoolOption = RoomPoolOption.VANILLA;

    private bool roomSelectionEnabled()
        => roomPoolOption is RoomPoolOption.USE_CHECKBOXES && palaceStylesAreNotAllVanillaOrShuffled();

    private bool palaceStylesAnyMetastyleSelected()
    {
        foreach (var style in (List<PalaceStyle>)[normalPalaceStyle, gpStyle])
        {
            if (style.IsMetastyle())
            {
                return true;
            }
        }
        return false;
    }

    [Reactive]
    [ConditionallyIncludeInFlags]
    private bool randomStylesAllowVanilla = false;
    public bool randomStylesAllowVanillaIncluded() => palaceStylesAnyMetastyleSelected();

    [Reactive]
    [ConditionallyIncludeInFlags]
    private bool? includeVanillaRooms = true;
    public bool includeVanillaRoomsIncluded() => roomSelectionEnabled();

    [Reactive]
    [ConditionallyIncludeInFlags]
    private bool? includev4_0Rooms = false;
    public bool includev4_0RoomsIncluded() => roomSelectionEnabled();

    [Reactive]
    [ConditionallyIncludeInFlags]
    private bool? includev5_0Rooms = false;
    public bool includev5_0RoomsIncluded() => roomSelectionEnabled();

    [Reactive]
    [ConditionallyIncludeInFlags]
    private KeyLogicOption keyLogic = KeyLogicOption.KEYS_PER_PALACE_SOLVABLE;
    public bool keyLogicIncluded() => palaceStylesAreNotAllVanilla();

    [Reactive]
    private bool removeMagicKey = false;

    [Reactive]
    private bool? lockedDoorsBlockFairy = false;

    [Reactive]
    [ConditionallyIncludeInFlags]
    private bool blockingRoomsInAnyPalace = false;
    public bool blockingRoomsInAnyPalaceIncluded() => palaceStylesAreNotAllVanilla() && !(lockedDoorsBlockFairy != false && removeMagicKey);

    [Reactive]
    private PalaceDropStyle palaceDropStyle = PalaceDropStyle.ANY_EXIT;
    public bool palaceDropStyleIncluded() => palaceStylesAreNotAllVanilla();

    [Reactive]
    [ConditionallyIncludeInFlags]
    private bool dropsMayBypassBosses = false;
    public bool dropsMayBypassBossesIncluded() => palaceStylesAreNotAllVanilla();

    [Reactive]
    [ConditionallyIncludeInFlags]
    private bool removeLongDeadEnds = false;
    public bool removeLongDeadEndsIncluded() => includev5_0RoomsIncluded() && includev5_0Rooms is not false;

    [Reactive]
    [ConditionallyIncludeInFlags]
    private bool includeExpertRooms = false;
    public bool includeExpertRoomsIncluded() => roomSelectionEnabled();

    [Reactive]
    [ConditionallyIncludeInFlags]
    private BossRoomsExitType bossRoomsExitType = BossRoomsExitType.OVERWORLD;
    public bool bossRoomsExitTypeIncluded() => palaceStylesAreNotAllVanillaOrShuffled();

    [Reactive]
    [ConditionallyIncludeInFlags]
    private bool? tBirdRequired = true;
    public bool tBirdRequiredIncluded() => palaceStylesAreNotAllVanilla();

    [Reactive]
    [ConditionallyIncludeInFlags]
    private bool removeTBird = false;
    public bool removeTBirdIncluded() => tBirdRequiredIncluded() && tBirdRequired != true;

    [Reactive]
    private bool restartAtPalacesOnGameOver = false;

    [Reactive]
    private bool? global5050JarDrop = false;

    [Reactive]
    private bool reduceDripperVariance = false;

    [Reactive]
    private bool changePalacePallettes = false;

    [Reactive]
    private bool randomizeBossItemDrop = false;

    [Reactive]
    [ConditionallyIncludeInFlags]
    private BossRoomMinDistance darkLinkMinDistance = BossRoomMinDistance.NONE;
    public bool darkLinkMinDistanceIncluded() => palaceStylesAreNotAllVanilla();

    [Reactive]
    private PalaceItemRoomCount palaceItemRoomCount = PalaceItemRoomCount.ONE;

    [Reactive]
    [Minimum(0)]
    [Maximum(6)]
    [UiNumericPair(nameof(palacesToCompleteMax))]
    private int palacesToCompleteMin = 6;

    [Reactive]
    [Minimum(0)]
    [Maximum(6)]
    [ConditionallyIncludeInFlags]
    [UiNumericPair(nameof(palacesToCompleteMin))]
    private int palacesToCompleteMax = 6;
    public bool palacesToCompleteMaxIncluded() => palacesToCompleteMin != 6;

    [Reactive]
    [ConditionallyIncludeInFlags]
    private bool noDuplicateRoomsByLayout = false;
    public bool noDuplicateRoomsByLayoutIncluded() => palaceStylesAreNotAllVanillaOrShuffled();

    [Reactive]
    [ConditionallyIncludeInFlags]
    private bool noDuplicateRoomsByEnemies = false;
    public bool noDuplicateRoomsByEnemiesIncluded() => palaceStylesAreNotAllVanillaOrShuffled();

    [Reactive]
    private bool hardBosses = false;

    [Reactive]
    private bool aggressiveTbird = false;

    //Levels
    [Reactive]
    private bool shuffleAttackExperience = false;

    [Reactive]
    private bool shuffleMagicExperience = false;

    [Reactive]
    private bool shuffleLifeExperience = false;

    [Reactive]
    [DifficultyOnly]
    [Minimum(1)]
    [Maximum(8)]
    private int attackLevelCap = 8;

    [Reactive]
    [DifficultyOnly]
    [Minimum(1)]
    [Maximum(8)]
    private int magicLevelCap = 8;

    [Reactive]
    [DifficultyOnly]
    [Minimum(1)]
    [Maximum(8)]
    private int lifeLevelCap = 8;

    [Reactive]
    [DifficultyOnly]
    [ConditionallyIncludeInFlags]
    private bool scaleLevelRequirementsToCap = false;
    public bool scaleLevelRequirementsToCapIncluded() => attackLevelCap < 8 || magicLevelCap < 8 || lifeLevelCap < 8;

    [Reactive]
    [DifficultyOnly]
    private AttackEffectiveness attackEffectiveness = AttackEffectiveness.VANILLA;

    [Reactive]
    private MagicEffectiveness magicEffectiveness = MagicEffectiveness.VANILLA;

    [Reactive]
    [DifficultyOnly]
    private LifeEffectiveness lifeEffectiveness = LifeEffectiveness.VANILLA;

    //Spells
    [Reactive]
    private bool shuffleLifeRefillAmount = false;

    [Reactive]
    private bool? disableMagicContainerRequirements = false;

    [Reactive]
    private bool? randomizeSpellSpellEnemy = false;

    [Reactive]
    // Add [ConditionallyIncludeInFlags] for next minor release.
    private FireOption fireOption = FireOption.NORMAL;
    public bool fireOptionIncluded() => !marioMode;

    //Enemies
    [Reactive]
    private bool? shuffleOverworldEnemies = false;

    [Reactive]
    private bool? shufflePalaceEnemies = false;

    private bool anyEnemiesAreShuffled() => shuffleOverworldEnemies != false || shufflePalaceEnemies != false;

    [Reactive]
    [ConditionallyIncludeInFlags]
    private DripperEnemyOption dripperEnemyOption = DripperEnemyOption.ONLY_BOTS;
    public bool dripperEnemyOptionIncluded() => anyEnemiesAreShuffled();

    [Reactive]
    [ConditionallyIncludeInFlags]
    private bool? mixLargeAndSmallEnemies = false;
    public bool mixLargeAndSmallEnemiesIncluded() => anyEnemiesAreShuffled();

    [Reactive]
    [ConditionallyIncludeInFlags]
    private bool generatorsAlwaysMatch = true;
    public bool generatorsAlwaysMatchIncluded() => anyEnemiesAreShuffled();

    [Reactive]
    [DifficultyOnly]
    private EnemyLifeOption shuffleEnemyHP = EnemyLifeOption.VANILLA;

    [Reactive]
    [DifficultyOnly]
    private EnemyLifeOption shuffleBossHP = EnemyLifeOption.VANILLA;

    [Reactive]
    private bool shuffleXPStealers = false;

    [Reactive]
    private bool shuffleXPStolenAmount = false;

    [Reactive]
    private SwordImmunityOption swordImmunityOption = SwordImmunityOption.VANILLA;

    [Reactive]
    [DifficultyOnly]
    private XPEffectiveness enemyXPDrops = XPEffectiveness.VANILLA;

    //Items
    [Reactive]
    private bool? shufflePalaceItems = false;

    [Reactive]
    private bool? shuffleOverworldItems = false;

    [Reactive]
    [ConditionallyIncludeInFlags]
    private bool? mixOverworldAndPalaceItems = false;
    public bool mixOverworldAndPalaceItemsIncluded() => shufflePalaceItems != false && shuffleOverworldItems != false;

    [Reactive]
    [ConditionallyIncludeInFlags]
    private bool? includePBagCavesInItemShuffle = false;
    public bool includePBagCavesInItemShuffleIncluded() => shuffleOverworldItems != false;

    [Reactive]
    private bool shuffleSmallItems = false;

    [Reactive]
    private bool? palacesContainExtraKeys = false;

    [Reactive]
    private bool randomizeNewKasutoJarRequirements = false;

    [Reactive]
    private bool fastItemPickup = false;

    [Reactive]
    private bool allowImportantItemDuplicates = false;

    [Reactive]
    private bool? removeSpellItems = false;

    [Reactive]
    private bool? shufflePBagAmounts = false;

    [Reactive]
    [ConditionallyIncludeInFlags]
    private bool? includeSpellsInShuffle = false;
    public bool includeSpellsInShuffleIncluded() => shuffleOverworldItems != false;

    [Reactive]
    [ConditionallyIncludeInFlags]
    private bool? shuffleSpellLocations = false;
    public bool shuffleSpellLocationsIncluded() => !includeSpellsInShuffleIncluded() || includeSpellsInShuffle != true;

    [Reactive]
    [ConditionallyIncludeInFlags]
    private bool? includeSwordTechsInShuffle = false;
    public bool includeSwordTechsInShuffleIncluded() => shuffleOverworldItems != false;

    [Reactive]
    [ConditionallyIncludeInFlags]
    private bool? swapUpAndDownStab = false;
    public bool swapUpAndDownStabIncluded() => !includeSwordTechsInShuffleIncluded() || includeSwordTechsInShuffle != true;

    [Reactive]
    [ConditionallyIncludeInFlags]
    private bool? includeQuestItemsInShuffle = false;
    public bool includeQuestItemsInShuffleIncluded() => shuffleOverworldItems != false;

    [Reactive]
    private bool preventSpellItemChains;

    [Reactive]
    [ConditionallyIncludeInFlags]
    private bool? includeBagusNoteInShuffle = false;
    public bool includeBagusNoteInShuffleIncluded() => shuffleOverworldItems != false;

    [Reactive]
    [ConditionallyIncludeInFlags]
    private bool townQuestLocationsAreMinorItems = false;
    public bool townQuestLocationsAreMinorItemsIncluded() => shuffleOverworldItems != false && (includeSwordTechsInShuffle != false || includeQuestItemsInShuffle != false);

    //Drops
    [Reactive]
    private bool shuffleItemDropFrequency = false;

    [Reactive]
    private bool randomizeDrops = false;

    [Reactive]
    private bool standardizeDrops = false;

    [Reactive]
    private bool smallEnemiesCanDropBlueJar = false;

    [Reactive]
    private bool smallEnemiesCanDropRedJar = false;

    [Reactive]
    private bool smallEnemiesCanDropSmallBag = false;

    [Reactive]
    private bool smallEnemiesCanDropMediumBag = false;

    [Reactive]
    private bool smallEnemiesCanDropLargeBag = false;

    [Reactive]
    private bool smallEnemiesCanDropXLBag = false;

    [Reactive]
    private bool smallEnemiesCanDrop1up = false;

    [Reactive]
    private bool smallEnemiesCanDropKey = false;

    [Reactive]
    private bool largeEnemiesCanDropBlueJar = false;

    [Reactive]
    private bool largeEnemiesCanDropRedJar = false;

    [Reactive]
    private bool largeEnemiesCanDropSmallBag = false;

    [Reactive]
    private bool largeEnemiesCanDropMediumBag = false;

    [Reactive]
    private bool largeEnemiesCanDropLargeBag = false;

    [Reactive]
    private bool largeEnemiesCanDropXLBag = false;

    [Reactive]
    private bool largeEnemiesCanDrop1up = false;

    [Reactive]
    private bool largeEnemiesCanDropKey = false;

    //Misc
    [Reactive]
    private HelpfulHintOption helpfulHints;

    [Reactive]
    private bool? enableSpellItemHints = false;

    [Reactive]
    private bool? enableTownNameHints = false;

    [Reactive]
    private bool jumpAlwaysOn = false;

    [Reactive]
    private bool dashAlwaysOn = false;

    [Reactive]
    [ConditionallyIncludeInFlags]
    private bool fasterDashFairy = false;
    public bool fasterDashFairyIncluded() => fireOption.CanBeDash() || dashAlwaysOn != false;

    [Reactive]
    private bool permanentBeamSword = false;

    [Reactive]
    private bool marioMode = false;

    [Reactive]
    private FluteWarpMode fluteWarpMode;

    //Custom
    [Reactive]
    [IgnoreInFlags]
    private bool useCommunityText = false;

    [Reactive]
    [IgnoreInFlags]
    private BeepFrequency beepFrequency = BeepFrequency.Normal;

    [Reactive]
    [IgnoreInFlags]
    private BeepThreshold beepThreshold = BeepThreshold.Normal;

    [Reactive]
    [IgnoreInFlags]
    private bool disableMusic = false;

    [Reactive]
    [IgnoreInFlags]
    private bool randomizeMusic = false;
    public bool randomizeMusicIncluded() => !disableMusic;

    [Reactive]
    [IgnoreInFlags]
    private bool mixCustomAndOriginalMusic = false;
    public bool mixCustomAndOriginalMusicIncluded() => !disableMusic && randomizeMusic;

    [Reactive]
    [IgnoreInFlags]
    private bool includeDiverseMusic = false;
    public bool includeDiverseMusicIncluded() => !disableMusic && randomizeMusic;

    [Reactive]
    [IgnoreInFlags]
    private bool disableUnsafeMusic = false;
    public bool disableUnsafeMusicIncluded() => !disableMusic && randomizeMusic;

    [Reactive]
    [IgnoreInFlags]
    private bool updatedHud = true;

    [Reactive]
    [IgnoreInFlags]
    private bool fastSpellCasting = false;

    [Reactive]
    [IgnoreInFlags]
    private bool upAOnController1 = false;

    [Reactive]
    [IgnoreInFlags]
    private bool removeFlashing = true;

    [Reactive]
    [IgnoreInFlags]
    private bool darkenThunderbird = true;

    [Reactive]
    [IgnoreInFlags]
    private bool horizontalBossBarsGP = false;

    [Reactive]
    [IgnoreInFlags]
    private CharacterSprite sprite = CharacterSprite.LINK;

    [Reactive]
    [IgnoreInFlags]
    private string spriteName = CharacterSprite.LINK.DisplayName;

    [Reactive]
    [IgnoreInFlags]
    private string outputFilenameTemplate = OutputFilenameFormatter.DefaultTemplate;


    [Reactive]
    [IgnoreInFlags]
    private bool changeItemSprites = false;

    [Reactive]
    [IgnoreInFlags]
    private bool changeEnemySprites = true;

    [Reactive]
    [IgnoreInFlags]
    [IgnoreInFlagControls]
    private NesColor tunic = NesColor.Default;

    [Reactive]
    [IgnoreInFlags]
    [IgnoreInFlagControls]
    private NesColor skinTone = NesColor.Default;

    [Reactive]
    [IgnoreInFlags]
    [IgnoreInFlagControls]
    private NesColor tunicOutline = NesColor.Default;

    [Reactive]
    [IgnoreInFlags]
    [IgnoreInFlagControls]
    private NesColor shieldTunic = NesColor.Default;

    [Reactive]
    [IgnoreInFlags]
    private bool shuffleSpritePalettes = false;

    [Reactive]
    [IgnoreInFlags]
    private BeamSprites beamSprite = BeamSprites.DEFAULT;

    [Reactive]
    [IgnoreInFlags]
    private bool useCustomRooms = false;

    [Reactive]
    [IgnoreInFlags]
    private bool disableHUDLag = false;

    [Reactive]
    private bool randomizeKnockback = false;

    [Reactive]
    private PalaceLengthOption gpLength = PalaceLengthOption.FULL;

    [Reactive]
    private PalaceLengthOption normalPalaceLength = PalaceLengthOption.FULL;


    [Reactive]
    private RiverDevilBlockerOption riverDevilBlockerOption = RiverDevilBlockerOption.PATH;

    [Reactive]
    private bool? eastRocks = true;

    [Reactive]
    private bool generateSpoiler = false;

    [Reactive]
    [DifficultyOnly]
    private bool revealWalkthroughWalls = false;

    [Reactive]
    [DifficultyOnly]
    private bool revealHiddenJars = false;

    [Reactive]
    private bool shareSeedAcrossDifficulty = false;

    //Meta
    [Reactive]
    [Required]
    [IgnoreInFlags]
    private string? seed;
    // public string Seed { get => seed ?? ""; set => SetField(ref seed, value); }

    [IgnoreInFlags]
    private bool _inDeserializeFlags = false;

    public void DeserializeFlags(string flags)
    {
        // avoid emitting property changed for Flags during deserialization
        _inDeserializeFlags = true;
        Deserialize(flags?.Trim() ?? "");
        _inDeserializeFlags = false;
        OnPropertyChanged("Flags");
    }
    public String SerializeFlags()
    {
        return Serialize();
    }

    public string SerializeSharedSeedFlags()
    {
        return SerializeSharedSeed();
    }

    public RandomizerConfiguration(string flagstring) : this()
    {
        Deserialize(flagstring);
    }

    public static bool DeserializeBool(FlagReader flags, string name)
    {
        return flags.ReadBool();
    }

    public static bool? DeserializeNullableBool(FlagReader flags, string name)
    {
        return flags.ReadNullableBool();
    }

    public static int DeserializeInt(FlagReader flags, string name, int minimum, int maximum)
    {
        var extent = maximum - minimum + 1;
        return flags.ReadInt(extent) + minimum;
    }

    public static T DeserializeEnum<T>(FlagReader flags, string name) where T : Enum
    {
        var extent = GetEnumCount<T>();
        var index = flags.ReadInt(extent);
        return GetEnumFromIndex<T>(index)!;
    }

    public static void SerializeBool(FlagBuilder flags, string name, bool val)
    {
        flags.Append(val);
    }

    public static void SerializeNullableBool(FlagBuilder flags, string name, bool? val)
    {
        flags.Append(val);
    }
    public static void SerializeInt(FlagBuilder flags, string name, int val, int minimum, int maximum)
    {
        int extent = maximum - minimum + 1;
        int value = val - minimum;
        if (value < 0 || value >= extent)
        {
            logger.Warn($"Property ({name}={val}) is out of range.");
        }
        flags.Append(value, extent);
    }

    public static void SerializeEnum<T>(FlagBuilder flags, string name, T? val) where T : Enum
    {
        var index = GetEnumIndex<T>(val);
        var extent = GetEnumCount<T>();
        flags.Append(index, extent);
    }

    public RandomizerProperties Export(Random r, bool includeDifficulty = true)
    {
        ValidateRemovalOptions();

        RandomizerProperties properties = new()
        {
            Flags = SerializeFlags(),

            WestIsHorizontal = r.Next(2) == 1,
            EastIsHorizontal = r.Next(2) == 1,
            DmIsHorizontal = r.Next(2) == 1,
            EastRockIsPath = r.Next(2) == 1,

            //ROM Info
            Seed = seed
        };

        if (removeMagicKey) { properties.RemoveItems.Add(Collectable.MAGIC_KEY); }

        ExportBiomes(properties, r);
        ResolveStartingTechniques(properties, r, includeDifficulty);

        //Properties that can affect available minor item replacements
        bool retryItemAllocation = false;
#if Z2R_DIAGNOSTICS
        long initialAllocationFailures = 0;
#endif
        while (true)
        {
            using var rewrites = retryItemAllocation ? properties.AllowRewrites() : null;
            //Start Configuration
            ShuffleStartingCollectables(includeDifficulty ? POSSIBLE_STARTING_ITEMS : POSSIBLE_SHARED_STARTING_ITEMS,
                startItemsLimit, shuffleStartingItems, properties, r);
            ShuffleStartingCollectables(POSSIBLE_STARTING_SPELLS, startSpellsLimit, shuffleStartingSpells, properties, r);

            // Give North Palace its chance to roll now. Other Random cases are rolled later.
            if (startingLocation.IsMetastyle() && r.Next(9) == 0)
            {
                properties.StartingLocation = StartingLocation.NORTH_PALACE;
            }
            else
            {
                properties.StartingLocation = startingLocation;
            }

            PalaceStyle[] palaceStyles = new PalaceStyle[7];
            List<PalaceStyle> allowedPalaceStyles;
            if (GpStyle.IsMetastyle())
            {
                Debug.Assert(GpStyle == PalaceStyle.RANDOM);
                allowedPalaceStyles = [.. Enums.GetShufflableList<PalaceStyle>().Where(i => i.IsGpStyle())];
                if (!randomStylesAllowVanilla)
                {
                    allowedPalaceStyles.RemoveAll(i => i.UsesVanillaRoomPool());
                }
            }
            else
            {
                allowedPalaceStyles = [GpStyle];
            }
            palaceStyles[6] = allowedPalaceStyles.Sample(r);
            Debug.Assert(!palaceStyles[6].IsMetastyle());

            if (NormalPalaceStyle.IsMetastyle())
            {
                if (NormalPalaceStyle == PalaceStyle.RANDOM_EUCLIDEAN_PER_PALACE)
                {
                    allowedPalaceStyles = [
                        PalaceStyle.SEQUENTIAL,
                        PalaceStyle.RANDOM_WALK,
                        PalaceStyle.VANILLA_WEIGHTED,
                        PalaceStyle.TOWER,
                        PalaceStyle.MIRROR,
                    ];
                }
                else
                {
                    allowedPalaceStyles = [.. Enums.GetShufflableList<PalaceStyle>().Where(i => i.NormalPalaceStyle())];
                }
                if (!randomStylesAllowVanilla)
                {
                    allowedPalaceStyles.RemoveAll(i => i.UsesVanillaRoomPool());
                }
            }
            else
            {
                allowedPalaceStyles = [NormalPalaceStyle];
            }
            PalaceStyle singlePalaceStyle = allowedPalaceStyles.Sample(r);
            for (int i = 0; i < 6; i++)
            {
                if (normalPalaceStyle == PalaceStyle.RANDOM_PER_PALACE ||
                    normalPalaceStyle == PalaceStyle.RANDOM_EUCLIDEAN_PER_PALACE)
                {
                    palaceStyles[i] = allowedPalaceStyles.Sample(r);
                }
                else if (normalPalaceStyle == PalaceStyle.RANDOM_UNIQUE)
                {
                    var roll = allowedPalaceStyles.Sample(r);
                    palaceStyles[i] = roll;
                    allowedPalaceStyles.RemoveAll(style => style.IsSimilar(roll));
                }
                else if (normalPalaceStyle == PalaceStyle.RANDOM_ALL)
                {
                    palaceStyles[i] = singlePalaceStyle;
                }
                else
                {
                    palaceStyles[i] = normalPalaceStyle;
                }
                Debug.Assert(!palaceStyles[i].IsMetastyle());
            }


            properties.PalaceStyles = palaceStyles;
            properties.PalaceLengths = Palaces.RollPalaceLengths(this, properties, r);

            properties.DarkLinkMinDistance = GetDarkLinkMinDistance();

            //Properties that may affect item pool/location count are set together so
            //HasEnoughSpaceToAllocateItems() can evaluate each bucket independently.
            AssignItemPoolProps(properties, r);
            AssignPalaceItemCounts(properties, r);

            //Other starting attributes
            (properties.StartHearts, properties.MaxHearts) = ResolveHeartSettings(r);

            properties.StartMagicContainers = r.Next(startingMagicContainersMin, startingMagicContainersMax + 1);

            //Not settable yet
            properties.MaxMagicContainers = 8;

            if (properties.HasEnoughSpaceToAllocateItems())
                break;
            retryItemAllocation = true;
#if Z2R_DIAGNOSTICS
            TraceItemAllocationRetry(++initialAllocationFailures, "initial-roll", properties);
#endif
        }

        //Handle Fire
        Collectable RollLinkedFireSpell()
        {
            return POSSIBLE_LINKED_FIRE_SPELLS[r.Next(POSSIBLE_LINKED_FIRE_SPELLS.Length)];
        }
        switch (fireOption)
        {
            case FireOption.NORMAL:
                properties.LinkedFireSpell = null;
                properties.ReplaceFireWithDash = false;
                break;
            case FireOption.PAIR_WITH_RANDOM:
                properties.LinkedFireSpell = RollLinkedFireSpell();
                properties.ReplaceFireWithDash = false;
                break;
            case FireOption.REPLACE_WITH_DASH:
                properties.LinkedFireSpell = null;
                properties.ReplaceFireWithDash = true;
                break;
            case FireOption.RANDOM:
                switch (r.Next(3))
                {
                    case 0:
                        properties.LinkedFireSpell = null;
                        properties.ReplaceFireWithDash = false;
                        break;
                    case 1:
                        properties.LinkedFireSpell = RollLinkedFireSpell();
                        properties.ReplaceFireWithDash = false;
                        break;
                    case 2:
                        properties.LinkedFireSpell = null;
                        properties.ReplaceFireWithDash = true;
                        break;
                }
                break;
            default:
                throw new Exception("Illegal Fire option");
        }
        if (marioMode)
        {
            using (properties.AllowRewrites())
            {
                properties.LinkedFireSpell = null;
                properties.ReplaceFireWithDash = false;
            }
        }

        //Sword techs in the pool mean swapping stabs is meaningless.
        properties.SwapUpAndDownStab = swapUpAndDownStabIncluded() && !properties.IncludeSwordTechsInShuffle
            && (swapUpAndDownStab ?? GetIndeterminateFlagValue(r));

        properties.StartLives = ResolveStartingLives(r, includeDifficulty);
        properties.PermanentBeam = permanentBeamSword;
        properties.MarioMode = marioMode;
        properties.UseCommunityText = useCommunityText;

        // If shared difficulty is enabled and we're setting up the shared
        // part of the properties, just set the attributes to basic values
        // for the sake of keeping everything happy.  ApplyDifficultyOnlySettings
        // will take care of these settings later.
        properties.StartAtk = includeDifficulty ? startingAttackLevel : 1;
        properties.StartingMagicLevel = includeDifficulty ? startingMagicLevel : 1;
        properties.StartLifeLvl = includeDifficulty ? startingLifeLevel : 1;

        //Overworld
        properties.ShuffleEncounters = shuffleEncounters ?? GetIndeterminateFlagValue(r);
        properties.AllowPathEnemies = allowUnsafePathEncounters;
        properties.IncludeLavaInEncounterShuffle = includeLavaInEncounterShuffle;
        properties.PalacesCanSwapContinent = palacesCanSwapContinents ?? GetIndeterminateFlagValue(r);
        properties.P7shuffle = shuffleGP ?? GetIndeterminateFlagValue(r);
        properties.HiddenPalace = hidePalace ?? GetIndeterminateFlagValue(r);
        properties.HiddenKasuto = hideKasuto ?? GetIndeterminateFlagValue(r);

        properties.EncounterRates = encounterRate;
        properties.ContinentConnections = continentConnectionType;
        properties.WestSize = westSize;
        properties.EastSize = eastSize;
        properties.DmSize = dmSize;
        properties.MazeSize = mazeSize;
        properties.BoulderBlockConnections = allowConnectionCavesToBeBlocked;

        //climates
        if (westClimate == ClimateEnum.RANDOM)
        {
            List<ClimateEnum> westClimates = Enums.GetShufflableList<ClimateEnum>().Where(i => i.IsWestClimate()).ToList();
            properties.WestClimate = westClimates.Sample(r);
        }
        else
        {
            properties.WestClimate = westClimate;
        }

        if (eastClimate == ClimateEnum.RANDOM)
        {
            List<ClimateEnum> eastClimates = Enums.GetShufflableList<ClimateEnum>().Where(i => i.IsEastClimate()).ToList();
            properties.EastClimate = eastClimates.Sample(r);
        }
        else
        {
            properties.EastClimate = eastClimate;
        }

        if (dmClimate == ClimateEnum.RANDOM)
        {
            List<ClimateEnum> dmClimates = Enums.GetShufflableList<ClimateEnum>().Where(i => i.IsDmClimate()).ToList();
            properties.DmClimate = dmClimates.Sample(r);
        }
        else
        {
            properties.DmClimate = dmClimate;
        }

        properties.LegacyVanillaShuffledLocations = legacyVanillaShuffledLocations;
        properties.ShuffleHidden = shuffleWhichLocationIsHidden ?? GetIndeterminateFlagValue(r);
        properties.CanWalkOnWaterWithBoots = goodBoots ?? GetIndeterminateFlagValue(r);
        properties.BagusWoods = generateBaguWoods ?? GetIndeterminateFlagValue(r);
        if (lessImportantLocationsOption == LessImportantLocationsOption.RANDOM)
        {
            properties.LessImportantLocationsOption = r.Next(3) switch
            {
                0 => LessImportantLocationsOption.HIDE,
                1 => LessImportantLocationsOption.ISOLATE,
                2 => LessImportantLocationsOption.REMOVE,
                _ => throw new ImpossibleException("Invalid LessImportantLocationsOption random option in Export")
            };
        }
        else
        {
            properties.LessImportantLocationsOption = LessImportantLocationsOption;
        }
        if (riverDevilBlockerOption == RiverDevilBlockerOption.RANDOM)
        {
            properties.RiverDevilBlockerOption = r.Next(3) switch
            {
                0 => RiverDevilBlockerOption.PATH,
                1 => RiverDevilBlockerOption.CAVE,
                2 => RiverDevilBlockerOption.SIEGE,
                _ => throw new ImpossibleException("Invalid RiverDevilBlockerOption random option in Export")
            };
        }
        else
        {
            properties.RiverDevilBlockerOption = riverDevilBlockerOption;
        }
        properties.EastRocks = eastRocks ?? GetIndeterminateFlagValue(r);
        properties.SaneCaves = RestrictConnectionCaveShuffle ?? GetIndeterminateFlagValue(r);

        properties.StartGems = r.Next(palacesToCompleteMin, palacesToCompleteMax + 1);
        properties.RequireTbird = tBirdRequired ?? GetIndeterminateFlagValue(r);
        properties.ShufflePalacePalettes = changePalacePallettes;
        properties.UpARestartsAtPalaces = restartAtPalacesOnGameOver;
        properties.Global5050JarDrop = global5050JarDrop ?? GetIndeterminateFlagValue(r);
        properties.ReduceDripperVariance = reduceDripperVariance;
        properties.RemoveTbird = removeTBird;
        // give BossItem rolling vanilla its chance here
        properties.BossItem = randomizeBossItemDrop
            ? (r.Next(8) == 0 ? false : randomizeBossItemDrop)
            : false;

        //if all 3 room options are hard false, the seed can't generate. The UI tries to prevent this, but as a safety
        //if we get to this point, use vanilla rooms
        if (!((includeVanillaRooms ?? true) || (includev4_0Rooms ?? true) || (includev5_0Rooms ?? true)))
        {
            properties.AllowVanillaRooms = true;
            properties.AllowV4Rooms = false;
            properties.AllowV5_0Rooms = false;
        }
        else
        {
            bool retryRoomPool = false;
            do
            {
                using var rewrites = retryRoomPool ? properties.AllowRewrites() : null;
                properties.AllowVanillaRooms = includeVanillaRooms ?? GetIndeterminateFlagValue(r);
                properties.AllowV4Rooms = includev4_0Rooms ?? GetIndeterminateFlagValue(r);
                properties.AllowV5_0Rooms = includev5_0Rooms ?? GetIndeterminateFlagValue(r);
                retryRoomPool = true;
            } while (!(properties.AllowVanillaRooms || properties.AllowV4Rooms || properties.AllowV5_0Rooms));
        }
        properties.RoomPoolOption = roomPoolOption;
        properties.KeyLogic = keyLogicIncluded() ? keyLogic : KeyLogicOption.FAIRY_OR_MAGICKEY;
        properties.LockedDoorsBlockFairy = lockedDoorsBlockFairy ?? GetIndeterminateFlagValue(r);
        properties.BlockersAnywhere = blockingRoomsInAnyPalaceIncluded() && blockingRoomsInAnyPalace;
        properties.RemoveLongDeadEnds = removeLongDeadEndsIncluded() && removeLongDeadEnds;
        properties.IncludeExpertRooms = includeExpertRoomsIncluded() && includeExpertRooms;

        bool[] bossRoomsExitToPalace = new bool[7];
        if (bossRoomsExitType == BossRoomsExitType.RANDOM_ALL)
        {
            BossRoomsExitType option = r.Next(2) switch
            {
                0 => BossRoomsExitType.OVERWORLD,
                1 => BossRoomsExitType.PALACE,
                _ => throw new Exception("Invalid BossRoomsExit")
            };
            for (int i = 0; i < 6; i++)
            {
                bossRoomsExitToPalace[i] = option == BossRoomsExitType.PALACE;
            }
        }
        else if (bossRoomsExitType == BossRoomsExitType.RANDOM_PER_PALACE)
        {
            for (int i = 0; i < 6; i++)
            {
                BossRoomsExitType option = r.Next(2) switch
                {
                    0 => BossRoomsExitType.OVERWORLD,
                    1 => BossRoomsExitType.PALACE,
                    _ => throw new Exception("Invalid BossRoomsExit")
                };
                bossRoomsExitToPalace[i] = option == BossRoomsExitType.PALACE;
            }
        }
        else
        {
            for (int i = 0; i < 6; i++)
            {
                bossRoomsExitToPalace[i] = bossRoomsExitType == BossRoomsExitType.PALACE;
            }
        }
        // override BossRoomsExitToPalace when not supported
        for (int i = 0; i < 6; i++)
        {
            switch (properties.PalaceStyles[i])
            {
                case PalaceStyle.VANILLA:
                case PalaceStyle.TOWER:
                    bossRoomsExitToPalace[i] = false;
                    break;
                case PalaceStyle.MIRROR:
                    if (!properties.AllowV4Rooms && !properties.AllowV5_0Rooms)
                    {
                        // Vanilla has no passthrough item rooms to match a passthrough boss room
                        bossRoomsExitToPalace[i] = false;
                    }
                    break;
            }
        }
        bossRoomsExitToPalace[6] = false;
        properties.BossRoomsExitToPalace = bossRoomsExitToPalace;
        properties.PalaceDropStyle = palaceDropStyle;
        properties.DropsMayBypassBosses = dropsMayBypassBosses;

        properties.NoDuplicateRooms = noDuplicateRoomsByEnemies;
        properties.NoDuplicateRoomsBySideview = noDuplicateRoomsByLayout;
        properties.GeneratorsAlwaysMatch = generatorsAlwaysMatch;
        properties.HardBosses = hardBosses;
        properties.AggressiveTbird = aggressiveTbird;
        properties.RevealWalkthroughWalls = revealWalkthroughWalls;
        properties.RevealHiddenJars = revealHiddenJars;

        //Enemies
        properties.ShuffleEnemyHP = includeDifficulty ? shuffleEnemyHP : EnemyLifeOption.VANILLA;
        properties.ShuffleBossHP = includeDifficulty ? shuffleBossHP : EnemyLifeOption.VANILLA;
        properties.ShuffleEnemyStealExp = shuffleXPStealers;
        properties.ShuffleStealExpAmt = shuffleXPStolenAmount;
        properties.SwordImmunityOption = swordImmunityOption;
        properties.ShuffleOverworldEnemies = shuffleOverworldEnemies ?? GetIndeterminateFlagValue(r);
        properties.ShufflePalaceEnemies = shufflePalaceEnemies ?? GetIndeterminateFlagValue(r);
        properties.MixLargeAndSmallEnemies = mixLargeAndSmallEnemies ?? GetIndeterminateFlagValue(r);
        properties.DripperEnemyOption = dripperEnemyOption;
        properties.SpellEnemy = randomizeSpellSpellEnemy ?? GetIndeterminateFlagValue(r);
        properties.ShuffleEnemyPalettes = shuffleSpritePalettes;
        properties.EnemyXPDrops = includeDifficulty ? enemyXPDrops : XPEffectiveness.VANILLA;

        //Levels
        properties.ShuffleAtkExp = shuffleAttackExperience;
        properties.ShuffleMagicExp = shuffleMagicExperience;
        properties.ShuffleLifeExp = shuffleLifeExperience;
        properties.AttackEffectiveness = includeDifficulty ? attackEffectiveness : AttackEffectiveness.VANILLA;
        properties.MagicEffectiveness = magicEffectiveness;
        properties.LifeEffectiveness = includeDifficulty ? lifeEffectiveness : LifeEffectiveness.VANILLA;
        properties.ShuffleLifeRefill = shuffleLifeRefillAmount;
        //If spells are in the shuffle pool, shuffle spells means nothing, so disable it
        properties.ShuffleSpellLocations = shuffleSpellLocationsIncluded() && !properties.IncludeSpellsInShuffle
            && (shuffleSpellLocations ?? GetIndeterminateFlagValue(r));
        properties.DisableMagicRecs = disableMagicContainerRequirements ?? GetIndeterminateFlagValue(r);
        properties.AttackCap = includeDifficulty ? attackLevelCap : 8;
        properties.MagicCap = includeDifficulty ? magicLevelCap : 8;
        properties.LifeCap = includeDifficulty ? lifeLevelCap : 8;
        properties.ScaleLevels = includeDifficulty && scaleLevelRequirementsToCap;

        //Items
        //Also see fields set in AssignItemPoolProps()
        properties.RandomizeSmallItems = shuffleSmallItems;
        properties.ExtraKeys = palacesContainExtraKeys ?? GetIndeterminateFlagValue(r);
        properties.NewKasutoBasementRequirement = randomizeNewKasutoJarRequirements ? r.Next(5, 8) : 7;
        properties.FastItemPickup = fastItemPickup;
        properties.AllowImportantItemDuplicates = allowImportantItemDuplicates;
        properties.ShufflePbagXp = shufflePBagAmounts ?? GetIndeterminateFlagValue(r);
        properties.IncludeBagusNoteInShuffle = includeBagusNoteInShuffleIncluded() && properties.ShuffleOverworldItems
            && (includeBagusNoteInShuffle ?? GetIndeterminateFlagValue(r));
        properties.PreventSpellItemChains = preventSpellItemChains;

        //Drops
        properties.ShuffleItemDropFrequency = shuffleItemDropFrequency;
        if (randomizeDrops)
        {
            bool retrySmallDrops = false;
            do
            {
                using var rewrites = retrySmallDrops ? properties.AllowRewrites() : null;
                properties.Smallbluejar = !smallEnemiesCanDropBlueJar && randomizeDrops ? r.Next(2) == 1 : smallEnemiesCanDropBlueJar;
                properties.Smallredjar = !smallEnemiesCanDropRedJar && randomizeDrops ? r.Next(2) == 1 : smallEnemiesCanDropRedJar;
                properties.Small50 = !smallEnemiesCanDropSmallBag && randomizeDrops ? r.Next(2) == 1 : smallEnemiesCanDropSmallBag;
                properties.Small100 = !smallEnemiesCanDropMediumBag && randomizeDrops ? r.Next(2) == 1 : smallEnemiesCanDropMediumBag;
                properties.Small200 = !smallEnemiesCanDropLargeBag && randomizeDrops ? r.Next(2) == 1 : smallEnemiesCanDropLargeBag;
                properties.Small500 = !smallEnemiesCanDropXLBag && randomizeDrops ? r.Next(2) == 1 : smallEnemiesCanDropXLBag;
                properties.Small1up = !smallEnemiesCanDrop1up && randomizeDrops ? r.Next(2) == 1 : smallEnemiesCanDrop1up;
                properties.Smallkey = !smallEnemiesCanDropKey && randomizeDrops ? r.Next(2) == 1 : smallEnemiesCanDropKey;
                retrySmallDrops = true;
            } while (properties is { Smallbluejar: false, Smallredjar: false, Small50: false, Small100: false, Small200: false, Small500: false, Small1up: false, Smallkey: false });
        }
        else
        {
            properties.Smallbluejar = smallEnemiesCanDropBlueJar;
            properties.Smallredjar = smallEnemiesCanDropRedJar;
            properties.Small50 = smallEnemiesCanDropSmallBag;
            properties.Small100 = smallEnemiesCanDropMediumBag;
            properties.Small200 = smallEnemiesCanDropLargeBag;
            properties.Small500 = smallEnemiesCanDropXLBag;
            properties.Small1up = smallEnemiesCanDrop1up;
            properties.Smallkey = smallEnemiesCanDropKey;
        }
        if (randomizeDrops)
        {
            bool retryLargeDrops = false;
            do
            {
                using var rewrites = retryLargeDrops ? properties.AllowRewrites() : null;
                properties.Largebluejar = !largeEnemiesCanDropBlueJar && randomizeDrops ? r.Next(2) == 1 : largeEnemiesCanDropBlueJar;
                properties.Largeredjar = !largeEnemiesCanDropRedJar && randomizeDrops ? r.Next(2) == 1 : largeEnemiesCanDropRedJar;
                properties.Large50 = !largeEnemiesCanDropSmallBag && randomizeDrops ? r.Next(2) == 1 : largeEnemiesCanDropSmallBag;
                properties.Large100 = !largeEnemiesCanDropMediumBag && randomizeDrops ? r.Next(2) == 1 : largeEnemiesCanDropMediumBag;
                properties.Large200 = !largeEnemiesCanDropLargeBag && randomizeDrops ? r.Next(2) == 1 : largeEnemiesCanDropLargeBag;
                properties.Large500 = !largeEnemiesCanDropXLBag && randomizeDrops ? r.Next(2) == 1 : largeEnemiesCanDropXLBag;
                properties.Large1up = !largeEnemiesCanDrop1up && randomizeDrops ? r.Next(2) == 1 : largeEnemiesCanDrop1up;
                properties.Largekey = !largeEnemiesCanDropKey && randomizeDrops ? r.Next(2) == 1 : largeEnemiesCanDropKey;
                retryLargeDrops = true;
            } while (properties is { Largebluejar: false, Largeredjar: false, Large50: false, Large100: false, Large200: false, Large500: false, Large1up: false, Largekey: false });
        }
        else
        {
            properties.Largebluejar = largeEnemiesCanDropBlueJar;
            properties.Largeredjar = largeEnemiesCanDropRedJar;
            properties.Large50 = largeEnemiesCanDropSmallBag;
            properties.Large100 = largeEnemiesCanDropMediumBag;
            properties.Large200 = largeEnemiesCanDropLargeBag;
            properties.Large500 = largeEnemiesCanDropXLBag;
            properties.Large1up = largeEnemiesCanDrop1up;
            properties.Largekey = largeEnemiesCanDropKey;
        }
        properties.StandardizeDrops = standardizeDrops;
        properties.RandomizeDrops = randomizeDrops;

        //Hints
        properties.SpellItemHints = enableSpellItemHints ?? GetIndeterminateFlagValue(r);
        properties.HelpfulHints = helpfulHints;
        properties.TownNameHints = enableTownNameHints ?? GetIndeterminateFlagValue(r);

        //Misc.
        properties.BeepThreshold = beepThreshold switch
        {
            //Normal
            BeepThreshold.Normal => 0x20,
            //Half Speed
            BeepThreshold.HalfBar => 0x10,
            //Quarter Speed
            BeepThreshold.QuarterBar => 0x08,
            //Off
            BeepThreshold.TwoBars => 0x40,
            _ => 0x20
        };
        properties.BeepFrequency = beepFrequency switch
        {
            //Normal
            BeepFrequency.Normal => 0x30,
            //Half Speed
            BeepFrequency.HalfSpeed => 0x60,
            //Quarter Speed
            BeepFrequency.QuarterSpeed => 0xC0,
            //Off
            BeepFrequency.Off => 0,
            _ => 0x30
        };
        properties.JumpAlwaysOn = jumpAlwaysOn;
        properties.DashAlwaysOn = dashAlwaysOn;
        properties.FasterDashFairy = fasterDashFairy;
        properties.FluteWarpMode = fluteWarpMode;
        properties.FastCast = fastSpellCasting;
        properties.BeamSprite = beamSprite;
        properties.DisableMusic = disableMusic;
        properties.RandomizeMusic = randomizeMusic;
        properties.MixCustomAndOriginalMusic = mixCustomAndOriginalMusic;
        properties.IncludeDiverseMusic = includeDiverseMusic;
        properties.DisableUnsafeMusic = disableUnsafeMusic;
        properties.CharSprite = sprite;
        properties.ChangeItemSprites = changeItemSprites;
        properties.ChangeEnemySprites = changeEnemySprites;
        properties.TunicColor = tunic;
        properties.SkinTone = skinTone;
        properties.OutlineColor = tunicOutline;
        properties.ShieldColor = shieldTunic;
        properties.UpAC1 = upAOnController1;
        properties.DarkenThunderbird = darkenThunderbird;
        properties.HorizontalBossBarsGP = horizontalBossBarsGP;
        properties.RemoveFlashing = removeFlashing;
        //Removed the option to select this for now.
        properties.UseCustomRooms = false;
        properties.UpdatedHud = updatedHud;
        properties.DisableHUDLag = disableHUDLag;
        properties.RandomizeKnockback = randomizeKnockback;

        NormalizeProperties(properties);
        return properties;
    }

    private static void NormalizeProperties(RandomizerProperties properties)
    {
        using var rewrites = properties.AllowRewrites();

        //"Server" side validation
        //This is a replication of a bunch of logic from the UI so that configurations from sources other than the UI (YAML?)
        //or indeterminately generated properties still correspond to sanity. Without this you get randomly ungeneratable seeds.

        if (!properties.ShuffleEncounters)
        {
            properties.AllowPathEnemies = false;
            properties.IncludeLavaInEncounterShuffle = false;
        }

        if (properties is { ShuffleOverworldEnemies: false, ShufflePalaceEnemies: false })
        {
            properties.MixLargeAndSmallEnemies = false;
        }

        if (properties.RequireTbird)
        {
            properties.RemoveTbird = false;
        }

        //#180 Remove tbird doesn't currently work with vanilla, so make sure even if it comes up on random it works properly.
        if (properties.PalaceStyles[6] == PalaceStyle.VANILLA)
        {
            properties.RemoveTbird = false;
        }

        if (!properties.PalacesCanSwapContinent)
        {
            properties.P7shuffle = false;
        }

        if (properties.StartWithSpellItems)
        {
            properties.SpellItemHints = false;
        }

        //if (eastBiome.SelectedIndex == 0 || (hiddenPalaceList.SelectedIndex == 0 && hideKasutoList.SelectedIndex == 0))
        if (properties.EastBiome == Biome.VANILLA || properties is { HiddenPalace: false, HiddenKasuto: false })
        {
            properties.ShuffleHidden = false;
        }

        if (properties.WestBiome.UsesVanillaMap())
        {
            properties.BagusWoods = false;
        }

        if (properties.ReplaceFireWithDash)
        {
            Debug.Assert(properties.LinkedFireSpell == null);
        }
    }

#if Z2R_DIAGNOSTICS
    private static void TraceItemAllocationRetry(long attempt, string phase, RandomizerProperties properties)
    {
        if (!Diag.IsSample(attempt)) return;

        Diag.Trace("config.item-allocation", $"attempt={attempt} phase={phase} reason=insufficient-item-space "
            + $"hearts={properties.StartHearts}/{properties.MaxHearts} "
            + $"magic={properties.StartMagicContainers}/{properties.MaxMagicContainers} "
            + $"mixItems={properties.MixOverworldPalaceItems} shuffleOverworld={properties.ShuffleOverworldItems} "
            + $"shufflePalaces={properties.ShufflePalaceItems} pbagCaves={properties.PbagItemShuffle} "
            + $"palaceItemRooms=[{string.Join(",", properties.PalaceItemRoomCounts)}]");
    }
#endif

    private void ExportBiomes(RandomizerProperties properties, Random r)
    {
        if (westBiome.IsMetastyle())
        {
            List<Biome> allowedBiomes = Enums.GetShufflableList<Biome>().Where(i => i.IsWestBiome()).ToList();
            if (!westBiome.IncludesVanilla()) { allowedBiomes.RemoveAll(biome => biome is Biome.VANILLA); }
            if (!westBiome.IncludesVanillaShuffle()) { allowedBiomes.RemoveAll(biome => biome is Biome.VANILLA_SHUFFLE); }
            if (eastBiome is Biome.RANDOM_UNIQUE)
            {
                allowedBiomes.RemoveAll(b => eastBiome.IsSimilar(b)); // must not use properties.EastBiome here since that is not yet rolled
                allowedBiomes.RemoveAll(b => dmBiome.IsSimilar(b)); // these might be meta styles - that's fine to (not) remove
            }
            properties.WestBiome = allowedBiomes.Sample(r);
        }
        else if (westBiome == Biome.CANYON)
        {
            properties.WestBiome = r.Next(2) == 0 ? Biome.CANYON : Biome.DRY_CANYON;
        }
        else
        {
            properties.WestBiome = westBiome;
        }

        if (eastBiome.IsMetastyle())
        {
            List<Biome> allowedBiomes = Enums.GetShufflableList<Biome>().Where(i => i.IsEastBiome()).ToList();
            if (!eastBiome.IncludesVanilla()) { allowedBiomes.RemoveAll(biome => biome is Biome.VANILLA); }
            if (!eastBiome.IncludesVanillaShuffle()) { allowedBiomes.RemoveAll(biome => biome is Biome.VANILLA_SHUFFLE); }
            if (eastBiome is Biome.RANDOM_UNIQUE)
            {
                allowedBiomes.RemoveAll(b => properties.WestBiome.IsSimilar(b)); // must be properties.WestBiome as this is post-roll for meta styles
                allowedBiomes.RemoveAll(b => dmBiome.IsSimilar(b));
            }
            properties.EastBiome = allowedBiomes.Sample(r);
        }
        else if (eastBiome == Biome.CANYON)
        {
            properties.EastBiome = r.Next(2) == 0 ? Biome.CANYON : Biome.DRY_CANYON;
        }
        else
        {
            properties.EastBiome = eastBiome;
        }
        if (dmBiome.IsMetastyle())
        {
            List<Biome> allowedBiomes = Enums.GetShufflableList<Biome>().Where(i => i.IsDMBiome()).ToList();
            if (!dmBiome.IncludesVanilla()) { allowedBiomes.RemoveAll(biome => biome is Biome.VANILLA); }
            if (!dmBiome.IncludesVanillaShuffle()) { allowedBiomes.RemoveAll(biome => biome is Biome.VANILLA_SHUFFLE); }
            if (eastBiome is Biome.RANDOM_UNIQUE)
            {
                allowedBiomes.RemoveAll(b => properties.WestBiome.IsSimilar(b) || properties.EastBiome.IsSimilar(b));
            }
            properties.DmBiome = allowedBiomes.Sample(r);
        }
        else if (dmBiome == Biome.CANYON)
        {
            properties.DmBiome = r.Next(2) == 0 ? Biome.CANYON : Biome.DRY_CANYON;
        }
        else
        {
            properties.DmBiome = dmBiome;
        }
        if (mazeBiome == Biome.RANDOM)
        {
            List<Biome> allowedBiomes = Enums.GetShufflableList<Biome>().Where(i => i.IsMazeBiome()).ToList();
            properties.MazeBiome = allowedBiomes.Sample(r);
        }
        else
        {
            properties.MazeBiome = mazeBiome;
        }
    }

    public void ApplyDifficultyOnlySettings(RandomizerProperties properties, Random r)
    {
        using var rewrites = properties.AllowRewrites();
        ShuffleStartingCollectables(POSSIBLE_DIFFICULTY_STARTING_ITEMS, startItemsLimit, shuffleStartingItems, properties, r);
        ResolveStartingTechniques(properties, r, includeDifficulty: true);
        properties.StartLives = ResolveStartingLives(r, includeDifficulty: true);
        properties.StartAtk = startingAttackLevel;
        properties.StartingMagicLevel = startingMagicLevel;
        properties.StartLifeLvl = startingLifeLevel;
        properties.AttackCap = attackLevelCap;
        properties.MagicCap = magicLevelCap;
        properties.LifeCap = lifeLevelCap;
        properties.ScaleLevels = scaleLevelRequirementsToCap;
        properties.AttackEffectiveness = attackEffectiveness;
        properties.LifeEffectiveness = lifeEffectiveness;
        properties.ShuffleEnemyHP = shuffleEnemyHP;
        properties.ShuffleBossHP = shuffleBossHP;
        properties.EnemyXPDrops = enemyXPDrops;
    }

    //Set properties that may affect item pool/location count. These must be set within the
    //allocation loop so HasEnoughSpaceToAllocateItems() can validate the overworld and palace
    //buckets independently before the item locations are finalized.
    private void AssignItemPoolProps(RandomizerProperties properties, Random r)
    {
        properties.ShuffleOverworldItems = shuffleOverworldItems ?? GetIndeterminateFlagValue(r);
        properties.ShufflePalaceItems = shufflePalaceItems ?? GetIndeterminateFlagValue(r);
        // Gate children on resolved parents before validating item capacity. An indeterminate
        // configuration parent can be available in the UI but roll off for this seed.
        properties.MixOverworldPalaceItems = mixOverworldAndPalaceItemsIncluded() && properties.ShufflePalaceItems && properties.ShuffleOverworldItems
            && (mixOverworldAndPalaceItems ?? GetIndeterminateFlagValue(r));
        properties.IncludeSpellsInShuffle = includeSpellsInShuffleIncluded() && properties.ShuffleOverworldItems
            && (includeSpellsInShuffle ?? GetIndeterminateFlagValue(r));
        properties.IncludeSwordTechsInShuffle = includeSwordTechsInShuffleIncluded() && properties.ShuffleOverworldItems
            && (includeSwordTechsInShuffle ?? GetIndeterminateFlagValue(r));
        properties.IncludeQuestItemsInShuffle = includeQuestItemsInShuffleIncluded() && properties.ShuffleOverworldItems
            && (includeQuestItemsInShuffle ?? GetIndeterminateFlagValue(r));
        properties.StartWithSpellItems = removeSpellItems ?? GetIndeterminateFlagValue(r);
        properties.PbagItemShuffle = includePBagCavesInItemShuffleIncluded() && properties.ShuffleOverworldItems
            && (includePBagCavesInItemShuffle ?? GetIndeterminateFlagValue(r));
        properties.TownQuestLocationsAreMinorItems = townQuestLocationsAreMinorItemsIncluded() && properties.ShuffleOverworldItems
            && (properties.IncludeSwordTechsInShuffle || properties.IncludeQuestItemsInShuffle) && townQuestLocationsAreMinorItems;
    }

    public void AssignPalaceItemCounts(RandomizerProperties properties, Random r)
    {
        //I'm not sure whether I like the bias introduced in generating random values and then capping them
        //vs just determining min/max ranges and fair rolling between them. Keeping it for now.
        int[] palaceItemRoomsMin = palaceItemRoomCount == PalaceItemRoomCount.RANDOM_INCLUDE_ZERO ? [0, 0, 0, 0, 0, 0] : [1, 1, 1, 1, 1, 1];
        int[] palaceItemRoomsMax = GetPalaceItemRoomMaxCounts(palaceItemRoomCount, properties.PalaceLengths);
        int[] palaceItemRoomsLimit = GetPalaceItemRoomLimits(properties.PalaceStyles);

        int[] palaceItemRoomCounts = new int[7];
        switch (palaceItemRoomCount)
        {
            case PalaceItemRoomCount.RANDOM_INCLUDE_ZERO:
            case PalaceItemRoomCount.RANDOM_NOT_ZERO:
                for (int i = 0; i < 6; i++)
                {
                    var roll = r.Next(palaceItemRoomsMin[i], palaceItemRoomsMax[i] + 1);
                    var capped = Math.Min(roll, palaceItemRoomsLimit[i]);
                    palaceItemRoomCounts[i] = capped;
                }
                properties.UsePalaceItemRoomCountIndicator = true;
                break;
            default:
                palaceItemRoomCounts = Enumerable.Repeat((int)palaceItemRoomCount, 7).ToArray();
                properties.UsePalaceItemRoomCountIndicator = false;
                break;
        }

        //If shuffle palace items is off, the minimum number of palace rooms for a palace must be 1
        //otherwise it is impossible to place the palace items.
        if (!properties.ShufflePalaceItems)
        {
            for (int i = 0; i < 6; i++)
            {
                palaceItemRoomCounts[i] = int.Max(palaceItemRoomCounts[i], 1);
            }
        }

        //If mixed palace/overworld items is off, places must contain at least 6 items total so there is a place to put the items
        if (!properties.MixOverworldPalaceItems)
        {
            while (palaceItemRoomCounts.Sum() < 6)
            {
                int i = r.Next(6);
                if (palaceItemRoomCounts[i] < palaceItemRoomsLimit[i])
                {
                    palaceItemRoomCounts[i]++;
                }
            }
        }
        //for ease of some calculations, add a count in for GP that is always 0
        palaceItemRoomCounts[6] = 0;
        properties.PalaceItemRoomCounts = palaceItemRoomCounts;
    }

    /// Note: this value can be limited by other things, like the style being Vanilla
    public static int[] GetPalaceItemRoomMaxCounts(PalaceItemRoomCount palaceItemRoomCount, int[] palaceLengths)
    {
        // To keep weighting consistent between 0-item and 1-item rooms across
        // Standard, Max Rando, etc., we roll the room count the same way
        // regardless of palace type. This also reduces how much (imperfect)
        // information the item count reveals about the palace style.
        return palaceItemRoomCount switch
        {
            PalaceItemRoomCount.ZERO => [0, 0, 0, 0, 0, 0],
            PalaceItemRoomCount.ONE => [1, 1, 1, 1, 1, 1],
            PalaceItemRoomCount.TWO => [2, 2, 2, 2, 2, 2],
            PalaceItemRoomCount.RANDOM_NOT_ZERO or
            PalaceItemRoomCount.RANDOM_INCLUDE_ZERO =>
                palaceLengths.Select(len => len switch
                {
                    < 16 => 1,
                    < 26 => 2,
                    _ => 3,
                }).ToArray(),
            _ => throw new NotImplementedException(),
        };
    }

    public static int[] GetPalaceItemRoomLimits(PalaceStyle[] palaceStyles)
    {
        // We have to cap the number of item rooms for some styles.
        // Vanilla, because it doesn't make sense to change any rooms,
        // and Vanilla Shuffled, because it crashes with more than two.
        return palaceStyles.Select(style => style switch
        {
            PalaceStyle.VANILLA => 1,
            PalaceStyle.SHUFFLED => 2,
            _ => int.MaxValue,
        }).ToArray();
    }

    private void ValidateRemovalOptions()
    {
        if (lockedDoorsBlockFairy != false && removeMagicKey && (!keyLogicIncluded() || keyLogic != KeyLogicOption.KEYS_PER_PALACE_SOLVABLE))
        {
            throw new UserFacingException("Incompatible Removal Flags", "Removing Magic Key while Fairy is blocked by locked doors requires Keys Per Palace Solvable key logic.");
        }
    }

    /// Let the user know when their combination of flags will not be
    /// possible to achieve.
    /// 
    /// For indeterminate options, we will only check that the best case
    /// scenario should work.
    public void CheckForFlagConflicts()
    {
        ValidateRemovalOptions();

        (int overworldMinorItemCount, int palaceMinorItemCount) = CountPossibleMinorItems();
        if (mixOverworldAndPalaceItemsIncluded() && mixOverworldAndPalaceItems == true)
        {
            if (overworldMinorItemCount + palaceMinorItemCount < 0)
            {
                throw new UserFacingException("Impossible Item Flags", "Not enough possible item locations for removed palace items.\n\nAdd more starting items or more palace items.");
            }
        }
        else
        {
            if (overworldMinorItemCount < 0)
            {
                throw new UserFacingException("Impossible Item Flags", "Not enough possible item locations for overworld items.\n\nAdd more starting Heart/Magic containers.");
            }
            if (palaceMinorItemCount < 0)
            {
                throw new UserFacingException("Impossible Item Flags", "Not enough possible item locations for removed palace items.\n\nAdd more starting items or more palace items.");
            }
        }

        if (noDuplicateRoomsByLayoutIncluded() && (noDuplicateRoomsByLayout || noDuplicateRoomsByEnemies))
        {
            // if current palace generation logic changes, this should be updated
            int potentialRoomPools = 0;
            switch (roomPoolOption)
            {
                case RoomPoolOption.USE_CHECKBOXES:
                    if (includeVanillaRooms != false) { potentialRoomPools++; }
                    if (includev4_0Rooms != false) { potentialRoomPools++; }
                    if (includev5_0Rooms != false) { potentialRoomPools++; }
                    break;
                default:
                    potentialRoomPools = RoomPoolConfigs.PotentialRoomPools(roomPoolOption);
                    break;
            }
            if (potentialRoomPools < 2)
            {
                throw new UserFacingException("Incompatible Palace Flags", "Not enough palace rooms in the pool.\n\nUnder the Palaces tab, include more room groups or disable No Duplicate Rooms.");
            }
        }
    }

    public static bool IsIntegerType(Type type)
    {
        return Type.GetTypeCode(type) switch
        {
            TypeCode.Byte => true,
            TypeCode.Int16 => true,
            TypeCode.Int32 => true,
            TypeCode.Int64 => true,
            TypeCode.SByte => true,
            TypeCode.UInt16 => true,
            TypeCode.UInt32 => true,
            TypeCode.UInt64 => true,
            _ => false
        };
    }

    public string GetRoomsFile()
    {
        return useCustomRooms ? "CustomRooms.json" : "PalaceRooms.json";
    }

    private bool GetIndeterminateFlagValue(Random r)
    {
        return r.NextDouble() < indeterminateOptionRate switch
        {
            IndeterminateOptionRate.QUARTER => .25,
            IndeterminateOptionRate.HALF => .50,
            IndeterminateOptionRate.THREE_QUARTERS => .75,
            IndeterminateOptionRate.NINETY_PERCENT => .90,
            _ => throw new Exception("Unrecognized IndeterminateOptionRate")
        };
    }

    public bool StartsWithCollectable(Collectable collectable)
    {
        return collectable switch
        {
            Collectable.SHIELD_SPELL => startWithShield,
            Collectable.JUMP_SPELL => startWithJump,
            Collectable.LIFE_SPELL => startWithLife,
            Collectable.FAIRY_SPELL => startWithFairy,
            Collectable.FIRE_SPELL => startWithFire,
            Collectable.DASH_SPELL => startWithFire,
            Collectable.REFLECT_SPELL => startWithReflect,
            Collectable.SPELL_SPELL => startWithSpellSpell,
            Collectable.THUNDER_SPELL => startWithThunder,
            Collectable.CANDLE => startWithCandle,
            Collectable.GLOVE => startWithGlove,
            Collectable.RAFT => startWithRaft,
            Collectable.BOOTS => startWithBoots,
            Collectable.FLUTE => startWithFlute,
            Collectable.CROSS => startWithCross,
            Collectable.HAMMER => startWithHammer,
            Collectable.MAGIC_KEY => startWithMagicKey,
            _ => throw new ImpossibleException("Unrecognized collectable")
        };
    }

    private void ShuffleStartingCollectables(Collectable[] possibleCollectables, StartingResourceLimit limit, bool shuffleRandom,
        RandomizerProperties properties, Random r)
    {
        int itemLimit = limit.AsInt();

        List<Collectable> startingItems = [];

        Collectable[] randomPossibleCollectables = new Collectable[possibleCollectables.Length];
        Array.Copy(possibleCollectables, randomPossibleCollectables, possibleCollectables.Length);
        r.Shuffle(randomPossibleCollectables);
        foreach (Collectable collectable in randomPossibleCollectables)
        {
            if (startingItems.Count >= itemLimit)
            {
                break;
            }
            if (StartsWithCollectable(collectable) && !properties.RemoveItems.Contains(collectable))
            {
                startingItems.Add(collectable);
            }
        }

        if (shuffleRandom)
        {
            foreach (Collectable collectable in randomPossibleCollectables)
            {
                if (startingItems.Count >= itemLimit)
                {
                    break;
                }
                if (!StartsWithCollectable(collectable) && !properties.RemoveItems.Contains(collectable))
                {
                    if (r.Next(4) == 0)
                    {
                        startingItems.Add(collectable);
                    }
                }
            }
        }

        foreach (Collectable collectable in randomPossibleCollectables)
        {
            properties.SetStartingCollectable(collectable, startingItems.Contains(collectable));
        }
    }

    private (int StartHearts, int MaxHearts) ResolveHeartSettings(Random r)
    {
        int startHearts = r.Next(startingHeartContainersMin, startingHeartContainersMax + 1);
        int maxHearts = ResolveMaxHearts(r, startHearts);
        maxHearts = Math.Max(maxHearts, startHearts);
        return (startHearts, maxHearts);
    }

    private int ResolveMaxHearts(Random r, int startHearts)
    {
        if (maxHeartContainers == MaxHeartsOption.RANDOM)
        {
            return r.Next(startHearts, 9);
        }
        if ((int)maxHeartContainers <= 8)
        {
            return (int)maxHeartContainers;
        }

        int additionalHearts = maxHeartContainers switch
        {
            MaxHeartsOption.PLUS_ONE => 1,
            MaxHeartsOption.PLUS_TWO => 2,
            MaxHeartsOption.PLUS_THREE => 3,
            MaxHeartsOption.PLUS_FOUR => 4,
            _ => throw new ImpossibleException("Invalid heart container max configuration")
        };
        return Math.Min(startHearts + additionalHearts, 8);
    }

    private void ResolveStartingTechniques(RandomizerProperties properties, Random r, bool includeDifficulty)
    {
        if (!includeDifficulty)
        {
            // For "shared difficulty" seeds these are all considered OFF and
            // will be placed into the item logic regardless of personal settings
            properties.StartCandle = false;
            properties.StartCross = false;
            properties.StartWithDownstab = false;
            properties.StartWithUpstab = false;
            return;
        }

        if (startingTechniques == StartingTechs.RANDOM)
        {
            switch (r.Next(7))
            {
                case 0:
                case 1:
                case 2:
                case 3:
                    properties.StartWithDownstab = false;
                    properties.StartWithUpstab = false;
                    break;
                case 4:
                    properties.StartWithDownstab = true;
                    properties.StartWithUpstab = false;
                    break;
                case 5:
                    properties.StartWithDownstab = false;
                    properties.StartWithUpstab = true;
                    break;
                case 6:
                    properties.StartWithDownstab = true;
                    properties.StartWithUpstab = true;
                    break;
            }
        }
        else
        {
            properties.StartWithDownstab = startingTechniques.StartWithDownstab();
            properties.StartWithUpstab = startingTechniques.StartWithUpstab();
        }
    }

    private int ResolveStartingLives(Random r, bool includeDifficulty)
    {
        if (!includeDifficulty)
        {
            return 3;
        }

        return startingLives switch
        {
            StartingLives.Lives1 => 1,
            StartingLives.Lives2 => 2,
            StartingLives.Lives3 => 3,
            StartingLives.Lives4 => 4,
            StartingLives.Lives5 => 5,
            StartingLives.Lives8 => 8,
            StartingLives.Lives16 => 16,
            _ => r.Next(2, 6)
        };
    }

    public (int OverworldMinorItemCount, int PalaceMinorItemCount) CountPossibleMinorItems()
    {
        int overworldMinorItemCount = 0;
        int palaceMinorItemCount = 0;
        int mustExistContainers = 0;

        // The pbag caves are available only if they are included in the item shuffle.
        // When excluded, items may no longer overflow into them like in the old versions.
        if (shuffleOverworldItems != false && includePBagCavesInItemShuffle != false && westBiome.InItemShuffle())
        {
            overworldMinorItemCount += 1;
        }
        if (shuffleOverworldItems != false && includePBagCavesInItemShuffle != false && eastBiome.InItemShuffle())
        {
            overworldMinorItemCount += 2;
        }
        // Continents excluded from the item shuffle by their biome must retain their vanilla containers.
        // Disabling overworld item shuffling alone still allows surplus containers to be replaced.
        if (!westBiome.InItemShuffle())
        {
            mustExistContainers += 2;
        }
        if (!eastBiome.InItemShuffle())
        {
            mustExistContainers += 2;
        }

        int overworldStartMinorItemCount = 0;
        int palaceStartMinorItemCount = 0;
        if (shufflePalaceItems != false && westBiome.InItemShuffle())
        {
            palaceStartMinorItemCount += !shareSeedAcrossDifficulty && (shuffleStartingItems || startWithCandle) ? 1 : 0;
            palaceStartMinorItemCount += shuffleStartingItems || startWithGlove ? 1 : 0;
            palaceStartMinorItemCount += shuffleStartingItems || startWithRaft ? 1 : 0;
        }
        if (shuffleOverworldItems != false && dmBiome.InItemShuffle())
        {
            overworldStartMinorItemCount += shuffleStartingItems || startWithHammer ? 1 : 0;
        }
        if (shufflePalaceItems != false && mazeBiome.InItemShuffle())
        {
            palaceStartMinorItemCount += shuffleStartingItems || startWithBoots ? 1 : 0;
        }
        if (shufflePalaceItems != false && eastBiome.InItemShuffle())
        {
            palaceStartMinorItemCount += shuffleStartingItems || startWithFlute ? 1 : 0;
            palaceStartMinorItemCount += !shareSeedAcrossDifficulty && (shuffleStartingItems || startWithCross) ? 1 : 0;
        }
        if (shuffleOverworldItems != false && eastBiome.InItemShuffle())
        {
            overworldStartMinorItemCount += shuffleStartingItems || startWithMagicKey || removeMagicKey ? 1 : 0;
        }

        int startItemsOverflow = Math.Min(0, palaceStartMinorItemCount + overworldStartMinorItemCount - (shuffleStartingItems ? startItemsLimit.AsInt() : 0));
        // overflow distribution between overworld items and palace items could be improved here (but needed for when the pools are not mixed)
        overworldMinorItemCount += Math.Max(0, overworldStartMinorItemCount - startItemsOverflow);
        palaceMinorItemCount += Math.Max(0, palaceStartMinorItemCount - startItemsOverflow);

        if (includeSpellsInShuffleIncluded() && includeSpellsInShuffle != false)
        {
            int spellStartMinorItemCount = 0;
            spellStartMinorItemCount += shuffleStartingSpells || startWithShield ? 1 : 0;
            spellStartMinorItemCount += shuffleStartingSpells || startWithJump ? 1 : 0;
            spellStartMinorItemCount += shuffleStartingSpells || startWithLife ? 1 : 0;
            spellStartMinorItemCount += shuffleStartingSpells || startWithFairy ? 1 : 0;
            spellStartMinorItemCount += shuffleStartingSpells || startWithFire ? 1 : 0;
            spellStartMinorItemCount += shuffleStartingSpells || startWithReflect ? 1 : 0;
            spellStartMinorItemCount += shuffleStartingSpells || startWithSpellSpell ? 1 : 0;
            spellStartMinorItemCount += shuffleStartingSpells || startWithThunder ? 1 : 0;

            overworldMinorItemCount += Math.Min(shuffleStartingItems ? 8 : spellStartMinorItemCount, startSpellsLimit.AsInt());
        }

        if (townQuestLocationsAreMinorItemsIncluded() && townQuestLocationsAreMinorItems)
        {
            if (includeQuestItemsInShuffle != false)
            {
                if (westBiome.InItemShuffle()) { overworldMinorItemCount -= 1; }
                if (eastBiome.InItemShuffle()) { overworldMinorItemCount -= 1; }
            }
            if (includeSwordTechsInShuffle != false)
            {
                if (westBiome.InItemShuffle()) { overworldMinorItemCount -= 1; }
                if (eastBiome.InItemShuffle()) { overworldMinorItemCount -= 1; }
            }
        }

        var minMaxHearts = maxHeartContainers == MaxHeartsOption.RANDOM ? MaxHeartsOption.ONE : maxHeartContainers;
        var minHeartsInPool = minMaxHearts.HeartsInPool(startingHeartContainersMax);
        var minMagicContainersInPool = 8 - startingMagicContainersMax;
        // A random heart maximum may still resolve to eight; check whether fixed pickups can fit.
        var maxHeartsForFixedContainers = maxHeartContainers == MaxHeartsOption.RANDOM ? MaxHeartsOption.EIGHT : maxHeartContainers;
        if (maxHeartsForFixedContainers.HeartsInPool(startingHeartContainersMax) < mustExistContainers)
        {
            throw new UserFacingException("Heart Container Mismatch", "Unshuffled West and East must each contain their two vanilla Heart Containers. Your starting and maximum container configuration does not allow this.");
        }
        if (minMagicContainersInPool < mustExistContainers)
        {
            throw new UserFacingException("Magic Container Mismatch", "Unshuffled West and East must each contain their two vanilla Magic Containers. Your starting container configuration does not allow this.");
        }

        int heartContainerAdjustment = 4 - minHeartsInPool;
        int magicContainerAdjustment = 4 - minMagicContainersInPool;
        if (shuffleOverworldItems == false)
        {
            // Surplus containers can be removed, but their unshuffled locations cannot hold excess items.
            overworldMinorItemCount = Math.Min(0, heartContainerAdjustment) + Math.Min(0, magicContainerAdjustment);
        }
        else
        {
            overworldMinorItemCount += heartContainerAdjustment + magicContainerAdjustment;
        }

        var palaceLengthsMax = Palaces.VANILLA_LENGTHS[..6].Select(n => Palaces.MaxLengthRoll(n, normalPalaceLength)).ToArray();
        var itemCountMaxRoll = GetPalaceItemRoomMaxCounts(palaceItemRoomCount, palaceLengthsMax);
        var itemCountLimit = GetPalaceItemRoomLimits(Enumerable.Repeat(normalPalaceStyle, 6).ToArray());
        var palaceItemsMaxDiff = itemCountMaxRoll.Zip(itemCountLimit, Math.Min).Sum(n => n - 1);
        palaceMinorItemCount += palaceItemsMaxDiff;

        return (overworldMinorItemCount, palaceMinorItemCount);
    }

    private int GetDarkLinkMinDistance()
    {
        if (darkLinkMinDistance == BossRoomMinDistance.MAX)
        {
            // limiting here based on how long it takes to generate the seeds
            if (gpStyle == PalaceStyle.RECONSTRUCTED) { return 16; }
            return 20;
        }
        else
        {
            return (int)darkLinkMinDistance;
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
