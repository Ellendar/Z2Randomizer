using System.Reflection;
using FluentAssertions;
using Z2Randomizer.RandomizerCore;
using Z2Randomizer.RandomizerCore.Overworld;
using Z2Randomizer.RandomizerCore.Sidescroll.Palace;
using Z2Randomizer.RandomizerCore.Sidescroll.Room;
using Random = Z2Randomizer.RandomizerCore.Primitives.Random;

namespace Z2Randomizer.Tests;

/// <summary>Requires a vanilla Zelda II ROM; see README.md for automatic discovery and overrides.</summary>
[TestClass]
[TestCategory("RequiresVanillaRom")]
public class StartingSpellItemTests
{
    private static readonly Collectable[] questItems =
        [Collectable.TROPHY, Collectable.MEDICINE, Collectable.CHILD, Collectable.MIRROR, Collectable.WATER];

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public void StartingFairyDoesNotGrantMedicineWhenSpellsAreInTheItemPool(bool mixedPools, bool startWithSpellItems)
    {
        Hyrule hyrule = ShuffleItems(42, true, mixedPools, startWithSpellItems);

        foreach (Collectable item in questItems)
        {
            hyrule.GettableItems[item].Should().Be(startWithSpellItems, $"starting Fairy must not grant {item}");
            hyrule.ItemLocations().SelectMany(location => location.GetAllCollectables())
                .Count(collectable => collectable == item).Should().Be(startWithSpellItems ? 0 : 1);
        }
    }

    [TestMethod]
    public void StartingFairyGrantsQuestItemForItsShuffledWizardNotItsVanillaWizard()
    {
        bool movedToDifferentQuestTown = false;
        for (int seed = 0; seed < 16; seed++)
        {
            Hyrule hyrule = ShuffleItems(seed, false, false, false);
            (Location Town, Collectable QuestItem)[] questTowns =
            [
                (hyrule.westHyrule.ruto, Collectable.TROPHY),
                (hyrule.westHyrule.mido, Collectable.MEDICINE),
                (hyrule.eastHyrule.darunia, Collectable.CHILD),
                (hyrule.westHyrule.sariaNorth, Collectable.MIRROR),
                (hyrule.eastHyrule.nabooru, Collectable.WATER)
            ];
            foreach (var (town, questItem) in questTowns)
            {
                bool startsWithReward = town.Town!.GetWizard()!.Collectable == Collectable.FAIRY_SPELL;
                hyrule.GettableItems[questItem].Should().Be(startsWithReward, $"seed {seed}");
                if (startsWithReward && questItem != Collectable.MEDICINE)
                    movedToDifferentQuestTown = true;
            }
        }
        movedToDifferentQuestTown.Should().BeTrue("the test must exercise a non-vanilla quest town");
    }

    // Exercise one real item shuffle before the reachability simulation can
    // acquire anything. Town maps and location data come from the vanilla ROM.
    // No terrain generation or ROM linking is needed.
    private static Hyrule ShuffleItems(int seed, bool includeSpells, bool mixedPools, bool startWithSpellItems)
    {
        var rng = new Random(seed);
        var props = VanillaRomTestInputs.ClonePreset("StandardPreset").Export(rng);
        using (props.AllowRewrites())
        {
            props.ShuffleOverworldItems = true;
            props.ShufflePalaceItems = true;
            props.MixOverworldPalaceItems = mixedPools;
            props.IncludeSpellsInShuffle = includeSpells;
            props.IncludeQuestItemsInShuffle = true;
            props.IncludeBagusNoteInShuffle = true;
            props.ShuffleSpellLocations = !includeSpells;
            props.StartFairy = true;
            props.StartWithSpellItems = startWithSpellItems;
            props.PreventSpellItemChains = false;
            props.TownQuestLocationsAreMinorItems = false;
            props.AllowImportantItemDuplicates = false;
            props.PalaceItemRoomCounts = [1, 1, 1, 1, 1, 1, 0];
            props.StartHearts = 4;
            props.MaxHearts = 8;
            props.StartMagicContainers = 4;
            props.MaxMagicContainers = 8;
        }
        var rom = VanillaRomTestInputs.PrepareRom(props, VanillaRomTestInputs.ReadBaseRom());
        var west = new WestHyrule(props, rng, rom);
        var east = new EastHyrule(props, rng, rom);
        var dm = new DeathMountain(props, rng, rom);
        var maze = new MazeIsland(props, rng, rom);
        Location[] palaces = [west.locationAtPalace1, west.locationAtPalace2, west.locationAtPalace3,
            maze.locationAtPalace4, east.locationAtPalace5, east.locationAtPalace6, east.locationAtGP];
        for (int i = 0; i < palaces.Length; i++)
        {
            palaces[i].Palace = new Palace(i + 1, false)
            {
                ItemRooms = i == 6 ? [] : [new Room { Collectable = Collectable.KEY }]
            };
        }
        foreach (World world in new World[] { west, east, dm, maze })
            world.ResetCollectables(props);

        var hyrule = new Hyrule((_, _) => throw new NotSupportedException(), null!, null)
        {
            Props = props, ROMData = rom, r = rng, westHyrule = west, eastHyrule = east,
        };
        const BindingFlags privateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
        typeof(Hyrule).GetField("deathMountain", privateInstance)!.SetValue(hyrule, dm);
        typeof(Hyrule).GetField("mazeIsland", privateInstance)!.SetValue(hyrule, maze);
        typeof(Hyrule).GetProperty(nameof(Hyrule.GettableItems))!.SetValue(hyrule,
            new GettableItemSet.Builder().StartingWith(Enum.GetValues<Collectable>().Where(item => props.StartsWithCollectable(item))).Build());
        typeof(Hyrule).GetMethod("ShuffleItems", privateInstance)!.Invoke(hyrule, null);
        return hyrule;
    }
}
