using CrossPlatformUI.Presets;
using Z2Randomizer.RandomizerCore;
using Random = Z2Randomizer.RandomizerCore.Primitives.Random;

namespace Z2Randomizer.Tests;

[TestClass]
public class LockedDoorsBlockFairyTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void OptionSurvivesFlagsAndExport(bool enabled)
    {
        var config = new RandomizerConfiguration(StandardPreset.Preset.SerializeFlags())
        {
            LockedDoorsBlockFairy = enabled,
            ShareSeedAcrossDifficulty = true,
        };
        var roundTrip = new RandomizerConfiguration(config.SerializeFlags());
        Assert.AreEqual(enabled, roundTrip.LockedDoorsBlockFairy);
        Assert.AreEqual(enabled, roundTrip.Export(new Random(42)).LockedDoorsBlockFairy);
    }

    [TestMethod]
    [DataRow(PalaceStyle.VANILLA, true)]
    [DataRow(PalaceStyle.RANDOM_WALK, true)]
    [DataRow(PalaceStyle.VANILLA, null)]
    [DataRow(PalaceStyle.RANDOM_WALK, null)]
    public void NoMagicKeyAndNoFairyBypassRejectsLegacyKeyLogic(PalaceStyle style, bool? blocksFairy)
    {
        var config = new RandomizerConfiguration(StandardPreset.Preset.SerializeFlags())
        {
            LockedDoorsBlockFairy = blocksFairy,
            RemoveMagicKey = true,
            NormalPalaceStyle = style,
            GpStyle = style,
            KeyLogic = KeyLogicOption.FAIRY_OR_MAGICKEY,
        };
        Assert.Throws<UserFacingException>(config.CheckForFlagConflicts);
        Assert.Throws<UserFacingException>(() => config.Export(new Random(42)));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(null)]
    public void SmallKeyLogicSupportsNoMagicKeyWithoutRemovingFairy(bool? blocksFairy)
    {
        var config = new RandomizerConfiguration(StandardPreset.Preset.SerializeFlags())
        {
            LockedDoorsBlockFairy = blocksFairy,
            RemoveMagicKey = true,
            KeyLogic = KeyLogicOption.KEYS_PER_PALACE_SOLVABLE,
            BlockingRoomsInAnyPalace = true,
        };
        var roundTrip = new RandomizerConfiguration(config.SerializeFlags());
        Assert.IsFalse(roundTrip.blockingRoomsInAnyPalaceIncluded());
        var props = roundTrip.Export(new Random(42));
        Assert.IsFalse(props.BlockersAnywhere);
        Assert.IsFalse(props.RemoveItems.Contains(Collectable.FAIRY_SPELL));
        Assert.IsTrue(props.RequiresSmallKeyValidation(6));
    }
}
