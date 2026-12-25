using System.Reflection;
using Z2Randomizer.RandomizerCore;
using Random = Z2Randomizer.RandomizerCore.Primitives.Random;

namespace Z2Randomizer.Tests;

[TestClass]
public class ResolvedPropertyNormalizationTests
{
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void NormalizationKeepsTheValidatedPalaceAllocation(bool shufflePalaces, bool shuffleOverworld)
    {
        var config = new RandomizerConfiguration
        {
            NormalPalaceStyle = PalaceStyle.SEQUENTIAL,
            ShufflePalaceItems = shufflePalaces,
            ShuffleOverworldItems = shuffleOverworld,
            PalaceItemRoomCount = PalaceItemRoomCount.RANDOM_INCLUDE_ZERO,
        };
        var normalize = typeof(RandomizerConfiguration).GetMethod("NormalizeProperties", BindingFlags.NonPublic | BindingFlags.Static)!;

        for (int seed = 0; seed < 16; seed++)
        {
            var props = config.Export(new Random(seed));
            var validatedAllocation = props.PalaceItemRoomCounts;
            Assert.IsTrue(props.HasEnoughSpaceToAllocateItems());

            normalize.Invoke(null, [props]);

            Assert.AreSame(validatedAllocation, props.PalaceItemRoomCounts,
                "Normalization must retain the allocation that already passed capacity validation");
            Assert.IsTrue(props.HasEnoughSpaceToAllocateItems());
        }
    }

    [TestMethod]
    public void RandomParentDependenciesStillUseTheirResolvedValues()
    {
        var config = new RandomizerConfiguration
        {
            ShuffleEncounters = null,
            AllowUnsafePathEncounters = true,
            IncludeLavaInEncounterShuffle = true,
            ShuffleOverworldEnemies = null,
            ShufflePalaceEnemies = null,
            MixLargeAndSmallEnemies = true,
            PalacesCanSwapContinents = null,
            ShuffleGP = true,
            NormalPalaceStyle = PalaceStyle.SEQUENTIAL,
            GpStyle = PalaceStyle.RECONSTRUCTED,
            TBirdRequired = null,
            RemoveTBird = true,
            EastBiome = Biome.VANILLA_SHUFFLE,
            HidePalace = null,
            HideKasuto = null,
            ShuffleWhichLocationIsHidden = true,
        };
        var encounterOutcomes = new HashSet<bool>();
        var enemyOutcomes = new HashSet<bool>();
        var palaceSwapOutcomes = new HashSet<bool>();
        var thunderbirdOutcomes = new HashSet<bool>();
        var hiddenLocationOutcomes = new HashSet<bool>();

        for (int seed = 0; seed < 64; seed++)
        {
            var props = config.Export(new Random(seed));
            bool anyEnemiesShuffled = props.ShuffleOverworldEnemies || props.ShufflePalaceEnemies;
            bool anyHiddenLocation = props.HiddenPalace || props.HiddenKasuto;
            Assert.AreEqual(props.ShuffleEncounters, props.AllowPathEnemies);
            Assert.AreEqual(props.ShuffleEncounters, props.IncludeLavaInEncounterShuffle);
            Assert.AreEqual(anyEnemiesShuffled, props.MixLargeAndSmallEnemies);
            Assert.AreEqual(props.PalacesCanSwapContinent, props.P7shuffle);
            Assert.AreEqual(!props.RequireTbird, props.RemoveTbird);
            Assert.AreEqual(anyHiddenLocation, props.ShuffleHidden);
            encounterOutcomes.Add(props.ShuffleEncounters);
            enemyOutcomes.Add(anyEnemiesShuffled);
            palaceSwapOutcomes.Add(props.PalacesCanSwapContinent);
            thunderbirdOutcomes.Add(props.RequireTbird);
            hiddenLocationOutcomes.Add(anyHiddenLocation);
        }

        Assert.HasCount(2, encounterOutcomes);
        Assert.HasCount(2, enemyOutcomes);
        Assert.HasCount(2, palaceSwapOutcomes);
        Assert.HasCount(2, thunderbirdOutcomes);
        Assert.HasCount(2, hiddenLocationOutcomes);
    }

    [TestMethod]
    public void VanillaWorldAndStartingItemRestrictionsStillApply()
    {
        var config = new RandomizerConfiguration
        {
            NormalPalaceStyle = PalaceStyle.SEQUENTIAL,
            GpStyle = PalaceStyle.VANILLA,
            TBirdRequired = false,
            RemoveTBird = true,
            EastBiome = Biome.VANILLA,
            HidePalace = true,
            HideKasuto = true,
            ShuffleWhichLocationIsHidden = true,
            WestBiome = Biome.VANILLA,
            GenerateBaguWoods = true,
            RemoveSpellItems = true,
            EnableSpellItemHints = true,
        };

        var props = config.Export(new Random(42));

        Assert.IsFalse(props.RemoveTbird);
        Assert.IsFalse(props.ShuffleHidden);
        Assert.IsFalse(props.BagusWoods);
        Assert.IsTrue(props.StartWithSpellItems);
        Assert.IsFalse(props.SpellItemHints);
    }
}
