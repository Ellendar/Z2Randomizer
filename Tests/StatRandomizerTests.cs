using Z2Randomizer.RandomizerCore;
using Z2Randomizer.RandomizerCore.Enemy;
using Random = Z2Randomizer.RandomizerCore.Primitives.Random;

namespace Z2Randomizer.Tests;

[TestClass]
public class StatRandomizerTests
{
    [TestMethod]
    [DataRow(AttackEffectiveness.AVERAGE_LOW, 3, 2, 4)]
    [DataRow(AttackEffectiveness.AVERAGE, 2, 2, 4)]
    [DataRow(AttackEffectiveness.AVERAGE, 3, 3, 6)]
    [DataRow(AttackEffectiveness.AVERAGE_HIGH, 1, 2, 3)]
    public void RandomizedAttackCanRollEveryDamageInRange(
        AttackEffectiveness option, int attackLevel, int minimumDamage, int maximumDamage)
    {
        var rom = CreateRom();
        var properties = CreateProperties(props => props.AttackEffectiveness = option);

        HashSet<int> observedDamage = [];
        for (int seed = 0; seed < 100; seed++)
        {
            var randomizer = new StatRandomizer(rom, properties);
            randomizer.Randomize(new Random(seed));
            observedDamage.Add(randomizer.AttackEffectivenessTable[attackLevel - 1]);
        }

        int[] expectedDamage = Enumerable.Range(minimumDamage, maximumDamage - minimumDamage + 1).ToArray();
        CollectionAssert.AreEquivalent(expectedDamage, observedDamage.ToArray());
    }

    [TestMethod]
    [DataRow(false, new[] { 70, 150, 300, 600, 1200, 2400, 4800 }, 6410)]
    [DataRow(true, new[] { 120, 240, 490, 990, 1990, 3990, 7990 }, 9990)]
    public void ShuffledLevelUpExperienceRoundsAttackCostsAndSharesOneUpCost(
        bool rollMaximum, int[] expectedAttackCosts, int expectedOneUpCost)
    {
        IRandom random = rollMaximum
            ? new MockRandomMaxRoll()
            : new MockRandomMinRoll();
        int[] baseExperience = CreateExperienceTable();

        int[] experience = StatRandomizer.RandomizeExperienceToLevel(
            baseExperience, random, [true, false, false], [8, 8, 8], scaleLevels: false);

        CollectionAssert.AreEqual(expectedAttackCosts, experience[..7]);
        CollectionAssert.AreEqual(baseExperience[8..15], experience[8..15]);
        CollectionAssert.AreEqual(baseExperience[16..23], experience[16..23]);
        Assert.AreEqual(expectedOneUpCost, experience[7]);
        Assert.AreEqual(expectedOneUpCost, experience[15]);
        Assert.AreEqual(expectedOneUpCost, experience[23]);
    }

    [TestMethod]
    public void VanillaExperiencePreservesSeparateOneUpCostsAndWritesMenuDigits()
    {
        int[] baseExperience = CreateExperienceTable();
        baseExperience[1] = 1230;
        var rom = CreateRom(baseExperience);
        var randomizer = new StatRandomizer(rom, CreateProperties());

        randomizer.Randomize(new Random(0));
        var output = CreateRom();
        randomizer.Write(output);

        CollectionAssert.AreEqual(baseExperience, new StatRandomizer(output, CreateProperties()).ExperienceToLevelTable);
        const int textTable = RomMap.EXPERIENCE_TO_LEVEL_TEXT_TABLE;
        // The second Attack cost is 1,230. The menu stores the first three digits in separate rows.
        Assert.AreEqual(ROM.DigitToZ2TextByte(1), output.GetByte(textTable + 48 + 1));
        Assert.AreEqual(ROM.DigitToZ2TextByte(2), output.GetByte(textTable + 24 + 1));
        Assert.AreEqual(ROM.DigitToZ2TextByte(3), output.GetByte(textTable + 1));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SharedSeedDefersCappedLevelUpExperienceUntilDifficultyPass(bool scaleLevels)
    {
        int[] baseExperience = CreateExperienceTable();
        var properties = CreateProperties(props =>
        {
            props.AttackCap = 3;
            props.ScaleLevels = scaleLevels;
        });
        var randomizer = new StatRandomizer(CreateRom(baseExperience), properties);

        randomizer.Randomize(new Random(0), skipDifficultyOnly: true);
        CollectionAssert.AreEqual(baseExperience, randomizer.ExperienceToLevelTable);

        randomizer.RandomizeDifficultyOnly(new Random(1));
        int[] experience = randomizer.ExperienceToLevelTable;
        if (scaleLevels)
        {
            Assert.IsGreaterThan(baseExperience[1], experience[1]);
        }
        else
        {
            CollectionAssert.AreEqual(baseExperience[..2], experience[..2]);
        }

        CollectionAssert.AreEqual(baseExperience[8..15], experience[8..15]);
        CollectionAssert.AreEqual(baseExperience[16..23], experience[16..23]);
        int oneUpCost = experience[23];
        Assert.IsGreaterThan(Math.Max(experience[1], Math.Max(experience[14], experience[22])), oneUpCost);
        CollectionAssert.AreEqual(Enumerable.Repeat(oneUpCost, 6).ToArray(), experience[2..8]);
        Assert.AreEqual(oneUpCost, experience[15]);
    }

    [TestMethod]
    [DataRow(LifeEffectiveness.OHKO, 255)]
    [DataRow(LifeEffectiveness.INVINCIBLE, 0)]
    public void LifeModesReplaceScalingDamageButPreserveTheAlwaysLethalRow(LifeEffectiveness option, int expectedDamage)
    {
        const int table = RomMap.LIFE_EFFECTIVENESS_TABLE;
        byte[] scalingDamage = Enumerable.Repeat((byte)16, 56).ToArray();
        byte[] lethalDamage = Enumerable.Repeat((byte)0xFE, 8).ToArray();
        var rom = CreateRom();
        rom.Put(table, [.. scalingDamage, .. lethalDamage]);
        var randomizer = new StatRandomizer(rom, CreateProperties(props => props.LifeEffectiveness = option));

        randomizer.Randomize(new Random(0));
        randomizer.Write(rom);

        CollectionAssert.AreEqual(Enumerable.Repeat((byte)expectedDamage, 56).ToArray(), rom.GetBytes(table, 56));
        CollectionAssert.AreEqual(lethalDamage, rom.GetBytes(table + 56, 8));
    }

    [TestMethod]
    public void RandomizedLifeDamageIsCappedAndNeverIncreasesWithLevel()
    {
        var rom = CreateRom();
        rom.Put(RomMap.LIFE_EFFECTIVENESS_TABLE, Enumerable.Repeat((byte)200, 56).ToArray());
        var properties = CreateProperties(props => props.LifeEffectiveness = LifeEffectiveness.AVERAGE);
        var randomizer = new StatRandomizer(rom, properties);

        randomizer.Randomize(new Random(0));

        foreach (byte[] damageRow in randomizer.LifeEffectivenessTable.Chunk(8))
        {
            Assert.IsTrue(damageRow.All(damage => damage <= 240 && damage % 2 == 0));
            CollectionAssert.AreEqual(damageRow.OrderDescending().ToArray(), damageRow);
        }
        CollectionAssert.Contains(randomizer.LifeEffectivenessTable, (byte)240);
    }

    [TestMethod]
    public void ControlledMagicWithDashCapsJumpAndDashCosts()
    {
        var rom = CreateRom();
        rom.Put(RomMap.MAGIC_EFFECTIVENESS_TABLE, Enumerable.Repeat((byte)200, 64).ToArray());
        var properties = CreateProperties(props =>
        {
            props.MagicEffectiveness = MagicEffectiveness.AVERAGE_CONTROLLED;
            props.ReplaceFireWithDash = true;
        });
        var randomizer = new StatRandomizer(rom, properties);

        randomizer.Randomize(new Random(0));

        for (int level = 1; level <= 8; level++)
        {
            Assert.AreEqual(2 * 32, randomizer.GetSpellCost(Collectable.JUMP_SPELL, level));
            Assert.AreEqual(2 * (level < 3 ? 48 : 32), randomizer.GetSpellCost(Collectable.DASH_SPELL, level));
        }
    }

    [TestMethod]
    public void ControlledMagicAppliesThunderLimitsToLinkedFire()
    {
        var rom = CreateRom();
        rom.Put(RomMap.MAGIC_EFFECTIVENESS_TABLE + 4 * 8, Enumerable.Repeat((byte)16, 8).ToArray());
        var properties = CreateProperties(props =>
        {
            props.MagicEffectiveness = MagicEffectiveness.AVERAGE_CONTROLLED;
            props.LinkedFireSpell = Collectable.THUNDER_SPELL;
        });
        var randomizer = new StatRandomizer(rom, properties);

        randomizer.Randomize(new Random(0));

        Assert.AreEqual(2 * 72, randomizer.GetSpellCost(Collectable.FIRE_SPELL, 7));
        Assert.AreEqual(2 * 64, randomizer.GetSpellCost(Collectable.FIRE_SPELL, 8));
        Assert.IsLessThanOrEqualTo(2 * 96, randomizer.GetSpellCost(Collectable.FIRE_SPELL, 5));
        Assert.IsLessThanOrEqualTo(2 * 80, randomizer.GetSpellCost(Collectable.FIRE_SPELL, 6));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void RegularEnemyAndBossHpCanBeShuffledIndependently(bool shuffleBoss)
    {
        const int myuHp = RomMap.WEST_ENEMY_HP_TABLE + (int)EnemiesWest.MYU;
        const int jarHp = RomMap.WEST_ENEMY_HP_TABLE + (int)EnemiesWest.RED_JAR;
        int horseheadHp = RomMap.bossHpAddresses[0];
        var rom = CreateRom();
        rom.Put(myuHp, (byte)200);
        rom.Put(horseheadHp, (byte)200);
        rom.Put(jarHp, (byte)200);
        var properties = CreateProperties(props =>
        {
            props.ShuffleEnemyHP = shuffleBoss ? EnemyLifeOption.VANILLA : EnemyLifeOption.VERY_HIGH;
            props.ShuffleBossHP = shuffleBoss ? EnemyLifeOption.VERY_HIGH : EnemyLifeOption.VANILLA;
        });
        var output = CreateRom();
        HashSet<byte> hpRolls = [];
        for (int seed = 0; seed < 16; seed++)
        {
            var randomizer = new StatRandomizer(rom, properties);
            randomizer.Randomize(new Random(seed));
            randomizer.Write(output);

            hpRolls.Add(output.GetByte(shuffleBoss ? horseheadHp : myuHp));
            Assert.AreEqual((byte)200, output.GetByte(shuffleBoss ? myuHp : horseheadHp));
            Assert.AreEqual((byte)200, output.GetByte(jarHp));
        }

        Assert.IsTrue(hpRolls.All(hp => hp >= 200));
        CollectionAssert.Contains(hpRolls.ToArray(), byte.MaxValue);
    }

    [TestMethod]
    [DataRow(3, 5)]
    [DataRow(8, 10)]
    [DataRow(11, 11)]
    public void RebonackHpAvoidsSwordDamageAndTwiceSwordDamage(int originalHp, int safeHp)
    {
        int rebonackHp = RomMap.bossHpAddresses[2];
        var rom = CreateRom();
        rom.Put(rebonackHp, (byte)originalHp);
        var randomizer = new StatRandomizer(rom, CreateProperties());

        randomizer.Randomize(new Random(0));
        randomizer.Write(rom);

        Assert.AreEqual((byte)safeHp, rom.GetByte(rebonackHp));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void NoEnemyXpClearsOnlyTheXpBitsForRegularEnemiesAndBosses(bool sharedSeed)
    {
        const int myuStats = RomMap.WEST_ENEMY_STATS_TABLE + (int)EnemiesWest.MYU;
        const int jarStats = RomMap.WEST_ENEMY_STATS_TABLE + (int)EnemiesWest.RED_JAR;
        int horseheadStats = RomMap.bossExpAddresses[0];
        var rom = CreateRom();
        rom.Put(myuStats, (byte)0xB7);
        rom.Put(horseheadStats, (byte)0xCF);
        rom.Put(jarStats, (byte)0x15);
        var properties = CreateProperties(props => props.EnemyXPDrops = sharedSeed ? XPEffectiveness.VANILLA : XPEffectiveness.NONE);
        var randomizer = new StatRandomizer(rom, properties);

        randomizer.Randomize(new Random(0), skipDifficultyOnly: sharedSeed);
        if (sharedSeed)
        {
            using (properties.AllowRewrites())
            {
                properties.EnemyXPDrops = XPEffectiveness.NONE;
            }
            randomizer.RandomizeDifficultyOnly(new Random(1));
        }
        randomizer.Write(rom);

        Assert.AreEqual((byte)0xB0, rom.GetByte(myuStats));
        Assert.AreEqual((byte)0xC0, rom.GetByte(horseheadStats));
        Assert.AreEqual((byte)0x15, rom.GetByte(jarStats));
    }

    private static ROM CreateRom(int[]? experience = null)
    {
        var rom = new ROM(new byte[VanillaRom.Size]);
        rom.Put(RomMap.ATTACK_EFFECTIVENESS_TABLE, 2, 3, 4, 6, 9, 12, 18, 24);
        if (experience != null)
        {
            const int table = RomMap.EXPERIENCE_TO_LEVEL_TABLE;
            for (int i = 0; i < experience.Length; i++)
            {
                rom.PutShort(table + i, table + 24 + i, experience[i]);
            }
        }
        return rom;
    }

    private static int[] CreateExperienceTable() =>
    [
        100, 200, 400, 800, 1600, 3200, 6400, 7000,
        100, 200, 400, 800, 1600, 3200, 6400, 8000,
        100, 200, 400, 800, 1600, 3200, 6400, 9000
    ];

    private static RandomizerProperties CreateProperties(Action<RandomizerProperties>? configure = null)
    {
        var properties = new RandomizerProperties
        {
            AttackEffectiveness = AttackEffectiveness.VANILLA,
            LifeEffectiveness = LifeEffectiveness.VANILLA,
            MagicEffectiveness = MagicEffectiveness.VANILLA,
            ShuffleEnemyHP = EnemyLifeOption.VANILLA,
            ShuffleBossHP = EnemyLifeOption.VANILLA,
            EnemyXPDrops = XPEffectiveness.VANILLA,
            ShuffleEnemyStealExp = false,
            ReplaceFireWithDash = false,
            LinkedFireSpell = null,
            ShuffleAtkExp = false,
            ShuffleMagicExp = false,
            ShuffleLifeExp = false,
            AttackCap = 8,
            MagicCap = 8,
            LifeCap = 8,
            ScaleLevels = false
        };
        using (properties.AllowRewrites())
        {
            configure?.Invoke(properties);
        }
        return properties;
    }
}
