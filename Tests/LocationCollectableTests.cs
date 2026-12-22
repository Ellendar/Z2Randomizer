using FluentAssertions;
using Z2Randomizer.RandomizerCore;
using Z2Randomizer.RandomizerCore.Overworld;
using Z2Randomizer.RandomizerCore.Sidescroll.Palace;
using Z2Randomizer.RandomizerCore.Sidescroll.Room;
using Z2Randomizer.RandomizerCore.Sidescroll.Town;
using Random = Z2Randomizer.RandomizerCore.Primitives.Random;

namespace Z2Randomizer.Tests;

[TestClass]
public class LocationCollectableTests
{
    public enum LocationKind { Overworld, Town, Palace }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void OverworldCollectableQueriesRespectRequirementsAndShuffleEligibility(bool shufflable)
    {
        var location = OverworldLocation();
        location.AccessRequirements = new Requirements([RequirementType.HAMMER]);
        location.CollectablesAreShufflable = shufflable;
        location.CanShuffle = false; // Terrain placement is independent of item shuffle eligibility.
        Collectable[] items = [Collectable.HEART_CONTAINER, Collectable.MAGIC_CONTAINER, Collectable.HEART_CONTAINER];
        location.SetCollectables(items);

        location.GetAllCollectables().Should().Equal(items);
        location.GetCollectableCount().Should().Be(3);
        location.GetShufflableCollectables().Should().Equal(shufflable ? items : []);
        location.GetCollectableCount(shufflableOnly: true).Should().Be(shufflable ? 3 : 0);
        location.GetGettableItems(new HashSet<RequirementType>()).Should().BeEmpty();
        location.GetGettableItems(new HashSet<RequirementType> { RequirementType.HAMMER }).Should().Equal(items);
        location.GetGettableItems(new HashSet<RequirementType> { RequirementType.HAMMER }, Direction.WEST,
            shufflableItemsOnly: true).Should().Equal(shufflable ? items : []);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void OverworldSetCollectablesCopiesItsInputAndCanRespectShuffleEligibility(bool shufflable)
    {
        var location = OverworldLocation();
        location.CollectablesAreShufflable = shufflable;
        List<Collectable> items = [Collectable.HAMMER];
        location.SetCollectables(items);
        items[0] = Collectable.BOOTS;
        location.GetAllCollectables().Should().Equal(Collectable.HAMMER);

        if (shufflable)
        {
            location.SetCollectables([Collectable.ONEUP], shufflableOnly: true);
            location.GetAllCollectables().Should().Equal(Collectable.ONEUP);
        }
        else
        {
            var write = () => location.SetCollectables([Collectable.ONEUP], shufflableOnly: true);
            write.Should().Throw<ArgumentException>().WithParameterName("collectables");
            location.GetAllCollectables().Should().Equal(Collectable.HAMMER);
        }
        location.SetCollectables([]);
        location.GetAllCollectables().Should().BeEmpty();
        location.GetCollectableCount().Should().Be(0);
    }

    [TestMethod]
    [DataRow(LocationKind.Overworld)]
    [DataRow(LocationKind.Town)]
    [DataRow(LocationKind.Palace)]
    public void ShufflableCollectableOperationsPreserveMultiplicityAndSlotCount(LocationKind kind)
    {
        var location = LocationWithItems(kind, Collectable.KEY, Collectable.GLOVE, Collectable.KEY);
        location.GetAllCollectables().Should().Equal(Collectable.KEY, Collectable.GLOVE, Collectable.KEY);
        location.GetShufflableCollectables().Should().Equal(Collectable.KEY, Collectable.GLOVE, Collectable.KEY);
        location.GetCollectableCount().Should().Be(3);
        location.GetCollectableCount(shufflableOnly: true).Should().Be(3);

        location.SetCollectables([Collectable.MAGIC_CONTAINER, Collectable.MAGIC_CONTAINER, Collectable.HEART_CONTAINER],
            shufflableOnly: true);
        location.GetAllCollectables().Should().Equal(Collectable.MAGIC_CONTAINER, Collectable.MAGIC_CONTAINER, Collectable.HEART_CONTAINER);
        location.GetShufflableCollectables().Should().Equal(location.GetAllCollectables());
        location.GetCollectableCount(shufflableOnly: true).Should().Be(3);
    }

    [TestMethod]
    [DataRow(LocationKind.Overworld)]
    [DataRow(LocationKind.Town)]
    [DataRow(LocationKind.Palace)]
    public void ReplaceCollectableReplacesOnlyTheFirstMatchWithoutAnRng(LocationKind kind)
    {
        var location = LocationWithItems(kind, Collectable.KEY, Collectable.GLOVE, Collectable.KEY);

        location.ReplaceCollectable(Collectable.HAMMER, Collectable.ONEUP).Should().BeFalse();
        location.GetAllCollectables().Should().Equal(Collectable.KEY, Collectable.GLOVE, Collectable.KEY);
        location.ReplaceCollectable(Collectable.KEY, Collectable.ONEUP).Should().BeTrue();
        location.GetAllCollectables().Should().Equal(Collectable.ONEUP, Collectable.GLOVE, Collectable.KEY);
        location.ReplaceCollectable(Collectable.KEY, Collectable.RED_JAR).Should().BeTrue();
        location.GetAllCollectables().Should().Equal(Collectable.ONEUP, Collectable.GLOVE, Collectable.RED_JAR);
        location.ReplaceCollectable(Collectable.KEY, Collectable.BLUE_JAR).Should().BeFalse();
        location.GetCollectableCount().Should().Be(3);
    }

    [TestMethod]
    [DataRow(LocationKind.Overworld)]
    [DataRow(LocationKind.Town)]
    [DataRow(LocationKind.Palace)]
    public void ReplaceCollectableWithAnRngCanChooseEitherMatchingSlot(LocationKind kind)
    {
        HashSet<int> replacedSlots = [];
        for (int seed = 0; seed < 32; seed++)
        {
            var location = LocationWithItems(kind, Collectable.KEY, Collectable.GLOVE, Collectable.KEY);
            var copy = LocationWithItems(kind, Collectable.KEY, Collectable.GLOVE, Collectable.KEY);
            location.ReplaceCollectable(Collectable.KEY, Collectable.ONEUP, new Random(seed)).Should().BeTrue();
            copy.ReplaceCollectable(Collectable.KEY, Collectable.ONEUP, new Random(seed)).Should().BeTrue();

            var items = location.GetAllCollectables();
            items.Should().Equal(copy.GetAllCollectables());
            items.Should().BeEquivalentTo([Collectable.KEY, Collectable.GLOVE, Collectable.ONEUP]);
            items[1].Should().Be(Collectable.GLOVE);
            replacedSlots.Add(items.IndexOf(Collectable.ONEUP));
        }
        replacedSlots.Should().BeEquivalentTo([0, 2]);
    }

    [TestMethod]
    public void TownShuffleWritesOnlyEligibleCollectablesAndIgnoresEmptyMaps()
    {
        var table = Map(0, Collectable.MIRROR, shufflable: false);
        var empty = Map(1, null, shufflable: false);
        var fountain = Map(2, Collectable.WATER);
        var wizard = Map(3, Collectable.LIFE_SPELL);
        var location = TownLocation(table, empty, fountain, wizard);

        location.GetCollectableCount().Should().Be(3);
        location.GetCollectableCount(shufflableOnly: true).Should().Be(2);
        location.GetShufflableCollectables().Should().Equal(Collectable.WATER, Collectable.LIFE_SPELL);
        var tooMany = () => location.SetCollectables([Collectable.HEART_CONTAINER, Collectable.BLUE_JAR, Collectable.ONEUP], shufflableOnly: true);
        tooMany.Should().Throw<ArgumentException>().WithParameterName("collectables");
        location.GetAllCollectables().Should().Equal(Collectable.MIRROR, Collectable.WATER, Collectable.LIFE_SPELL);
        location.SetCollectables([Collectable.HEART_CONTAINER, Collectable.BLUE_JAR], shufflableOnly: true);

        table.Collectable.Should().Be(Collectable.MIRROR);
        empty.Collectable.Should().BeNull();
        fountain.Collectable.Should().Be(Collectable.HEART_CONTAINER);
        wizard.Collectable.Should().Be(Collectable.BLUE_JAR);
        location.GetAllCollectables().Should().Equal(Collectable.MIRROR, Collectable.HEART_CONTAINER, Collectable.BLUE_JAR);
        location.ReplaceCollectable(Collectable.MIRROR, Collectable.ONEUP).Should().BeTrue("explicit replacement may target a fixed item");
        table.Collectable.Should().Be(Collectable.ONEUP);
        table.CollectableIsShufflable.Should().BeFalse();
    }

    [TestMethod]
    public void TownCollectableQueriesFollowEntranceDirectionAndRoomRequirements()
    {
        var left = Map(0, Collectable.MIRROR, shufflable: false);
        var middle = Map(1, null, shufflable: false);
        middle.AccessRequirements = new Requirements([RequirementType.HAMMER]);
        var right = Map(2, Collectable.WATER);
        var wizard = Map(3, Collectable.LIFE_SPELL, isInternal: true);
        wizard.AccessRequirements = new Requirements([RequirementType.MIRROR]);
        var location = TownLocation(left, middle, right);
        location.Town!.TownMaps.Add(wizard);
        middle.Door0 = wizard;

        location.GetGettableItems(new HashSet<RequirementType>()).Should().Equal(Collectable.MIRROR);
        location.GetGettableItems(new HashSet<RequirementType> { RequirementType.HAMMER }).Should().Equal(Collectable.MIRROR, Collectable.WATER);
        location.GetAllCollectables().Should().Equal(Collectable.MIRROR, Collectable.LIFE_SPELL, Collectable.WATER);

        location.ForceEnterRight = true;
        location.GetGettableItems(new HashSet<RequirementType>()).Should().Equal(Collectable.WATER);
        location.GetAllCollectables().Should().Equal(Collectable.WATER, Collectable.LIFE_SPELL, Collectable.MIRROR);
        location.GetShufflableCollectables().Should().Equal(Collectable.WATER, Collectable.LIFE_SPELL);
        location.GetGettableItems(RequirementTypeExtensions.ALL, Direction.WEST, shufflableItemsOnly: true)
            .Should().Equal(Collectable.LIFE_SPELL, Collectable.WATER);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void PalaceInventoryIncludesUnreachableItemRoomsButReachabilityDoesNot(bool shufflable)
    {
        var entrance = new Room { IsEntrance = true };
        var accessible = new Room { Collectable = Collectable.HEART_CONTAINER };
        var gated = new Room
        {
            Collectable = Collectable.HEART_CONTAINER,
            LinkRequirements = new Requirements([RequirementType.HAMMER])
        };
        var disconnected = new Room { Collectable = Collectable.MAGIC_CONTAINER };
        entrance.Right = accessible;
        accessible.Left = entrance;
        accessible.Right = gated;
        gated.Left = accessible;
        var palace = new Palace(1, shufflable) { Entrance = entrance, ItemRooms = [accessible, gated, disconnected] };
        palace.AllRooms.AddRange([entrance, accessible, gated, disconnected]);
        var location = OverworldLocation();
        location.Palace = palace;
        var props = new RandomizerProperties { KeyLogic = KeyLogicOption.FAIRY_OR_MAGICKEY };

        Collectable[] all = [Collectable.HEART_CONTAINER, Collectable.HEART_CONTAINER, Collectable.MAGIC_CONTAINER];
        location.GetAllCollectables().Should().Equal(all);
        location.GetCollectableCount().Should().Be(3);
        location.GetShufflableCollectables().Should().Equal(shufflable ? all : []);
        var act = () => location.GetGettableItems(RequirementTypeExtensions.ALL);
        act.Should().Throw<ArgumentNullException>();
        location.GetGettableItems(new HashSet<RequirementType>(), props).Should().Equal(Collectable.HEART_CONTAINER);
        location.GetGettableItems(new HashSet<RequirementType> { RequirementType.HAMMER }, props)
            .Should().Equal(Collectable.HEART_CONTAINER, Collectable.HEART_CONTAINER);
        location.GetGettableItems(RequirementTypeExtensions.ALL, Direction.WEST, shufflableItemsOnly: true, props)
            .Should().Equal(shufflable ? [Collectable.HEART_CONTAINER, Collectable.HEART_CONTAINER] : []);
    }

    [TestMethod]
    [DataRow(LocationKind.Overworld)]
    [DataRow(LocationKind.Town)]
    [DataRow(LocationKind.Palace)]
    public void ShuffleOnlyMutationsCannotReplaceFixedCollectables(LocationKind kind)
    {
        var location = LocationWithItems(kind, Collectable.KEY);
        switch (kind)
        {
            case LocationKind.Overworld:
                location.CollectablesAreShufflable = false;
                break;
            case LocationKind.Town:
                location.Town!.TownMaps[0].CollectableIsShufflable = false;
                break;
            case LocationKind.Palace:
                location.Palace!.PalaceItemsAreShufflable = false;
                break;
        }

        location.GetShufflableCollectables().Should().BeEmpty();
        location.GetCollectableCount(shufflableOnly: true).Should().Be(0);
        location.SetCollectables([], shufflableOnly: true);
        location.GetAllCollectables().Should().Equal(Collectable.KEY);
        var write = () => location.SetCollectables([Collectable.HAMMER], shufflableOnly: true);
        write.Should().Throw<ArgumentException>().WithParameterName("collectables");
        location.GetAllCollectables().Should().Equal(Collectable.KEY);
        location.ReplaceCollectable(Collectable.KEY, Collectable.HAMMER, shufflableOnly: true).Should().BeFalse();
        location.GetAllCollectables().Should().Equal(Collectable.KEY);

        // Explicit mutations, such as container adjustments and overworld key removal,
        // are not restricted to the shuffle pool.
        location.ReplaceCollectable(Collectable.KEY, Collectable.ONEUP).Should().BeTrue();
        location.SetCollectables([Collectable.HEART_CONTAINER]);
        location.GetAllCollectables().Should().Equal(Collectable.HEART_CONTAINER);
        location.GetShufflableCollectables().Should().BeEmpty();
    }

    [TestMethod]
    [DataRow(LocationKind.Overworld)]
    [DataRow(LocationKind.Town)]
    [DataRow(LocationKind.Palace)]
    public void CollectableQueriesReturnIndependentLists(LocationKind kind)
    {
        var location = LocationWithItems(kind, Collectable.KEY, Collectable.GLOVE);
        location.GetAllCollectables().Clear();
        location.GetShufflableCollectables()[0] = Collectable.HAMMER;
        location.GetAllCollectables().Should().Equal(Collectable.KEY, Collectable.GLOVE);

        if (kind != LocationKind.Palace)
        {
            location.GetGettableItems(RequirementTypeExtensions.ALL).Clear();
            location.GetAllCollectables().Should().Equal(Collectable.KEY, Collectable.GLOVE);
        }
    }

    [TestMethod]
    [DataRow(LocationKind.Town, false)]
    [DataRow(LocationKind.Town, true)]
    [DataRow(LocationKind.Palace, false)]
    [DataRow(LocationKind.Palace, true)]
    public void InvalidSlotCountDoesNotPartiallyWriteCollectables(LocationKind kind, bool shufflableOnly)
    {
        var location = LocationWithItems(kind, Collectable.KEY, Collectable.GLOVE);
        var empty = () => location.SetCollectables([], shufflableOnly);
        var tooFew = () => location.SetCollectables([Collectable.HAMMER], shufflableOnly);
        var tooMany = () => location.SetCollectables([Collectable.HAMMER, Collectable.ONEUP, Collectable.BLUE_JAR], shufflableOnly);
        empty.Should().Throw<ArgumentException>().WithParameterName("collectables");
        tooFew.Should().Throw<ArgumentException>().WithParameterName("collectables");
        location.GetAllCollectables().Should().Equal(Collectable.KEY, Collectable.GLOVE);
        tooMany.Should().Throw<ArgumentException>().WithParameterName("collectables");
        location.GetAllCollectables().Should().Equal(Collectable.KEY, Collectable.GLOVE);
    }

    [TestMethod]
    [DataRow(LocationKind.Overworld)]
    [DataRow(LocationKind.Town)]
    [DataRow(LocationKind.Palace)]
    public void SetCollectablesDoesNotPartiallyWriteWhenEnumerationFails(LocationKind kind)
    {
        var location = LocationWithItems(kind, Collectable.KEY, Collectable.GLOVE);
        static IEnumerable<Collectable> FailingInput()
        {
            yield return Collectable.HAMMER;
            throw new InvalidOperationException("Input enumeration failed.");
        }
        var write = () => location.SetCollectables(FailingInput(), shufflableOnly: true);
        write.Should().Throw<InvalidOperationException>().WithMessage("Input enumeration failed.");
        location.GetAllCollectables().Should().Equal(Collectable.KEY, Collectable.GLOVE);
    }

    [TestMethod]
    [DataRow(LocationKind.Town)]
    [DataRow(LocationKind.Palace)]
    public void EmptyTownOrPalaceAcceptsOnlyAnEmptyInventory(LocationKind kind)
    {
        var location = LocationWithItems(kind);
        foreach (bool shufflableOnly in new[] { false, true })
        {
            location.GetCollectableCount(shufflableOnly).Should().Be(0);
            location.SetCollectables([], shufflableOnly);
            var write = () => location.SetCollectables([Collectable.HAMMER], shufflableOnly);
            write.Should().Throw<ArgumentException>().WithParameterName("collectables");
        }
        location.GetAllCollectables().Should().BeEmpty();
    }

    [TestMethod]
    [DataRow(LocationKind.Overworld)]
    [DataRow(LocationKind.Town)]
    [DataRow(LocationKind.Palace)]
    public void SetCollectablesRejectsNullInput(LocationKind kind)
    {
        var location = LocationWithItems(kind, Collectable.KEY);
        var write = () => location.SetCollectables(null!);
        write.Should().Throw<ArgumentNullException>().WithParameterName("collectables");
        if (location.Town is { } town)
        {
            var townWrite = () => town.SetCollectables(Direction.WEST, null!);
            townWrite.Should().Throw<ArgumentNullException>().WithParameterName("collectables");
        }
        if (location.Palace is { } palace)
        {
            var palaceWrite = () => palace.SetCollectables(null!);
            palaceWrite.Should().Throw<ArgumentNullException>().WithParameterName("collectables");
        }
        location.GetAllCollectables().Should().Equal(Collectable.KEY);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void OutOfLogicOverworldAccessDoesNotChangeInventoryCounts(bool shufflable)
    {
        var location = OverworldLocation();
        location.CollectablesAreShufflable = shufflable;
        location.AccessRequirements = new Requirements([RequirementType.OUT_OF_LOGIC]);
        location.SetCollectables([Collectable.KEY]);
        location.GetGettableItems(RequirementTypeExtensions.ALL).Should().BeEmpty();
        location.GetAllCollectables().Should().Equal(Collectable.KEY);
        location.GetCollectableCount().Should().Be(location.GetAllCollectables().Count);
        location.GetShufflableCollectables().Should().Equal(shufflable ? [Collectable.KEY] : []);
        location.GetCollectableCount(shufflableOnly: true).Should().Be(location.GetShufflableCollectables().Count);
        location.ReplaceCollectable(Collectable.KEY, Collectable.HAMMER).Should().BeTrue();
        location.GetAllCollectables().Should().Equal(Collectable.HAMMER);
    }

    [TestMethod]
    public void TownHasShufflableItemsRequiresAnEligibleCollectable()
    {
        var fixedItem = Map(0, Collectable.KEY, shufflable: false);
        var empty = Map(1, null, shufflable: false);
        var town = TownLocation(fixedItem, empty).Town!;
        town.HasShufflableItems().Should().BeFalse();

        empty.Collectable = Collectable.HAMMER;
        town.HasShufflableItems().Should().BeFalse();
        empty.CollectableIsShufflable = true;
        town.HasShufflableItems().Should().BeTrue();

        empty.CollectableIsShufflable = false;
        town.HasShufflableItems().Should().BeFalse();
    }

    [TestMethod]
    public void TownMapCannotEnableShuffleEligibilityWithoutACollectable()
    {
        var map = Map(0, null, shufflable: false);
        var enableShuffle = () => map.CollectableIsShufflable = true;
        enableShuffle.Should().Throw<InvalidOperationException>();
        map.Collectable.Should().BeNull();
        map.CollectableIsShufflable.Should().BeFalse();

        map.Collectable = Collectable.KEY;
        map.CollectableIsShufflable = true;
        map.CollectableIsShufflable.Should().BeTrue();
    }

    [TestMethod]
    public void TownMapCannotRemoveAShufflableCollectableWithoutDisablingShuffleEligibility()
    {
        var map = Map(0, Collectable.KEY);
        var removeCollectable = () => map.Collectable = null;
        removeCollectable.Should().Throw<InvalidOperationException>();
        map.Collectable.Should().Be(Collectable.KEY);
        map.CollectableIsShufflable.Should().BeTrue();

        map.Collectable = Collectable.HAMMER;
        map.Collectable.Should().Be(Collectable.HAMMER);
        map.CollectableIsShufflable.Should().BeTrue();

        map.CollectableIsShufflable = false;
        map.Collectable = null;
        map.Collectable.Should().BeNull();
        map.CollectableIsShufflable.Should().BeFalse();
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public void TownReadModifyWritePreservesOtherSlotsInEitherEntranceDirection(bool forceEnterRight, bool internalMapFirst)
    {
        var left = Map(0, Collectable.MIRROR, shufflable: false);
        var middle = Map(1, null, shufflable: false);
        var right = Map(2, Collectable.WATER);
        var wizard = Map(3, Collectable.MAGIC_CONTAINER, isInternal: true);
        var location = TownLocation(left, middle, right);
        if (internalMapFirst)
        {
            location.Town!.TownMaps.Insert(0, wizard);
        }
        else
        {
            location.Town!.TownMaps.Add(wizard);
        }
        middle.Door0 = wizard;
        location.ForceEnterRight = forceEnterRight;

        location.SetCollectables(location.GetAllCollectables());
        left.Collectable.Should().Be(Collectable.MIRROR);
        right.Collectable.Should().Be(Collectable.WATER);
        wizard.Collectable.Should().Be(Collectable.MAGIC_CONTAINER);

        var shufflable = location.GetShufflableCollectables();
        shufflable[shufflable.IndexOf(Collectable.MAGIC_CONTAINER)] = Collectable.ONEUP;
        location.SetCollectables(shufflable, shufflableOnly: true);
        left.Collectable.Should().Be(Collectable.MIRROR);
        right.Collectable.Should().Be(Collectable.WATER);
        wizard.Collectable.Should().Be(Collectable.ONEUP);
    }

    [TestMethod]
    public void TownInventoryMutationsDoNotCrossAnUnreachableEntrance()
    {
        var left = Map(0, Collectable.KEY);
        var blocked = Map(1, null, shufflable: false);
        blocked.AccessRequirements = new Requirements([RequirementType.OUT_OF_LOGIC]);
        var right = Map(2, Collectable.KEY);
        var west = TownLocation(left, blocked, right);
        var east = new Location(LocationID.WEST_TOWN_SARIA_SOUTH, 41, 7, 0, Continent.WEST)
        {
            Town = west.Town,
            ForceEnterRight = true,
        };
        var disconnected = Map(3, Collectable.HEART_CONTAINER, isInternal: true);
        west.Town!.TownMaps.Add(disconnected);

        west.GetAllCollectables().Should().Equal(Collectable.KEY);
        west.GetCollectableCount().Should().Be(1);
        west.GetCollectableCount(shufflableOnly: true).Should().Be(1);
        west.ReplaceCollectable(Collectable.HEART_CONTAINER, Collectable.ONEUP).Should().BeFalse();
        west.SetCollectables([Collectable.HAMMER], shufflableOnly: true);
        left.Collectable.Should().Be(Collectable.HAMMER);
        right.Collectable.Should().Be(Collectable.KEY);
        disconnected.Collectable.Should().Be(Collectable.HEART_CONTAINER);

        east.GetAllCollectables().Should().Equal(Collectable.KEY);
        east.GetCollectableCount(shufflableOnly: true).Should().Be(1);
        east.ReplaceCollectable(Collectable.KEY, Collectable.ONEUP, shufflableOnly: true).Should().BeTrue();
        right.Collectable.Should().Be(Collectable.ONEUP);
        left.Collectable.Should().Be(Collectable.HAMMER);
    }

    [TestMethod]
    public void TownShuffleReplacementCannotChooseAnIdenticalFixedCollectable()
    {
        for (int seed = 0; seed < 32; seed++)
        {
            var fixedSlot = Map(0, Collectable.KEY, shufflable: false);
            var shufflableSlot = Map(1, Collectable.KEY);
            var location = TownLocation(fixedSlot, shufflableSlot);

            location.ReplaceCollectable(Collectable.KEY, Collectable.HAMMER, new Random(seed), shufflableOnly: true)
                .Should().BeTrue();
            fixedSlot.Collectable.Should().Be(Collectable.KEY);
            shufflableSlot.Collectable.Should().Be(Collectable.HAMMER);
            location.ReplaceCollectable(Collectable.KEY, Collectable.ONEUP, shufflableOnly: true).Should().BeFalse();
        }
    }

    private static Location OverworldLocation() => new(LocationID.WEST_GRASS, 40, 7, 0, Continent.WEST);

    private static TownMap Map(int map, Collectable? collectable, bool shufflable = true, bool isInternal = false)
        => new(map, [4, 0, 0, 0], [1], isInternal) { Collectable = collectable, CollectableIsShufflable = shufflable };

    private static Location TownLocation(params TownMap[] maps)
    {
        var town = new Town([.. maps], [], []) { Type = TownType.SARIA };
        for (int i = 1; i < maps.Length; i++)
        {
            maps[i - 1].Right = maps[i];
            maps[i].Left = maps[i - 1];
        }
        return new Location(LocationID.WEST_TOWN_SARIA_NORTH, 40, 7, 6, Continent.WEST) { Town = town };
    }

    private static Location LocationWithItems(LocationKind kind, params Collectable[] collectables)
    {
        switch (kind)
        {
            case LocationKind.Overworld:
                var location = OverworldLocation();
                location.CollectablesAreShufflable = true;
                location.SetCollectables(collectables);
                return location;
            case LocationKind.Town:
                return TownLocation(collectables.Select((item, index) => Map(index, item)).ToArray());
            case LocationKind.Palace:
                return new Location(LocationID.WEST_PALACE1, 40, 7, 0, Continent.WEST)
                {
                    Palace = new Palace(1, true) { ItemRooms = collectables.Select(item => new Room { Collectable = item }).ToList() }
                };
            default:
                throw new ArgumentOutOfRangeException(nameof(kind), kind, null);
        }
    }
}
