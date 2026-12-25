using FluentAssertions;
using Z2Randomizer.RandomizerCore;
using Z2Randomizer.RandomizerCore.Overworld;
using Z2Randomizer.RandomizerCore.Sidescroll.Palace;
using Z2Randomizer.RandomizerCore.Sidescroll.Town;

namespace Z2Randomizer.Tests;

[TestClass]
public class LocationEncodingTests
{
    [TestMethod]
    public void LogicalAndRomCoordinatesRemainSynchronizedThroughEverySetter()
    {
        var location = new Location(LocationID.EAST_TOWN_NABOORU, 30, 7, 12, Continent.EAST);
        location.Pos.Should().Be(new IntVector2(7, 0));
        location.VanillaCoords.Should().Be((0, 7));
        location.CoordsY30Offset.Should().Be((30, 7));
        location.IsEnabled().Should().BeTrue("the first logical row is not the disabled sentinel");

        location.Pos = new(25, 16);
        location.CoordsY30Offset.Should().Be((46, 25));
        location.YRaw = 0;
        location.Pos.Should().Be(new IntVector2(25, -30));
        location.IsEnabled().Should().BeFalse();
        location.Y = 5;
        location.YRaw.Should().Be(35);
        location.Xpos = 12;
        location.Pos.Should().Be(new IntVector2(12, 5));
        location.CoordsY30Offset = (127, 63);
        location.Pos.Should().Be(new IntVector2(63, 97));
        location.GetLocationBytes().Should().Equal(0x7F, 0x3F, 12, 0);

        location.ResetCoords(isVanilla: true);
        location.Pos.Should().Be(new IntVector2(7, 0));
        location.CoordsY30Offset.Should().Be((30, 7));
    }

    [TestMethod]
    [DataRow(0, 0x00)]
    [DataRow(1, 0x40)]
    [DataRow(2, 0x80)]
    [DataRow(3, 0xC0)]
    public void PackedEntranceIndexAndPagePreserveTheirSeparateSixBitFields(int index, int packedIndex)
    {
        var packedPage = 0xC0 - packedIndex;
        var location = new Location(LocationID.WEST_GRASS, 60, 63, 63, Continent.WEST)
        {
            EntranceNumber = index,
            MapPage = 3 - index,
        };
        location.MapPageRaw.Should().Be(packedPage);
        location.MapPage.Should().Be(3 - index);
        location.GetLocationBytes().Should().Equal(60, (byte)(packedIndex | 0x3F), (byte)(packedPage | 0x3F), 0);

        location.Xpos = 0;
        location.Map = 0;
        location.GetLocationBytes().Should().Equal(60, (byte)packedIndex, (byte)packedPage, 0);
        location.MapPageRaw = packedIndex;
        location.MapPage.Should().Be(index);
        location.EntranceNumber.Should().Be(index);
    }

    [TestMethod]
    [DataRow(false, false, false, 0x00)]
    [DataRow(false, false, true, 0x20)]
    [DataRow(false, true, false, 0x40)]
    [DataRow(false, true, true, 0x60)]
    [DataRow(true, false, false, 0x80)]
    [DataRow(true, false, true, 0xA0)]
    [DataRow(true, true, false, 0xC0)]
    [DataRow(true, true, true, 0xE0)]
    public void EntranceFlagsDoNotOverwriteConnectorDestination(bool fallInHole, bool passthrough, bool forceRight, int flags)
    {
        var location = new Location(LocationID.WEST_DM_ENTRANCE, 30, 2, 3, Continent.WEST)
        {
            ConnectedContinent = Continent.DM,
            IsFallInHole = fallInHole,
            IsPassthrough = passthrough,
            ForceEnterRight = forceRight,
        };
        location.GetLocationBytes().Should().Equal(30, 2, 3, (byte)(flags | 1));
        location.IsExternalWorld = true;
        location.GetLocationBytes().Should().Equal(0x9E, 2, 3, (byte)(flags | 1));
    }

    [TestMethod]
    [DataRow(LocationID.WEST_TOWN_RAURU, 0)]
    [DataRow(LocationID.WEST_TOWN_RUTO, 1)]
    [DataRow(LocationID.WEST_TOWN_SARIA_NORTH, 2)]
    [DataRow(LocationID.WEST_TOWN_MIDO, 3)]
    [DataRow(LocationID.EAST_TOWN_NABOORU, 4)]
    [DataRow(LocationID.EAST_TOWN_DARUNIA, 5)]
    [DataRow(LocationID.EAST_TOWN_NEW_KASUTO, 6)]
    [DataRow(LocationID.EAST_TOWN_OLD_KASUTO, 7)]
    public void TownNumberUsesLocationIdentity(LocationID id, int expected)
    {
        var location = new Location(id, 40, 7, 0, id.GetContinent());
        location.GetTownNumber().Should().Be(expected);
        location.VanillaContinent.Should().Be(id.GetContinent());
        location.MemAddress.Should().Be(id.GetRomOffset());
    }

    [TestMethod]
    public void NonTownLocationHasNoWizardTownNumber()
    {
        var location = new Location(LocationID.WEST_GRASS, 40, 7, 0, Continent.WEST);
        var act = () => location.GetTownNumber();
        act.Should().Throw<Exception>().WithMessage("Not a town location");
    }

    [TestMethod]
    [DataRow(Continent.WEST, 0)]
    [DataRow(Continent.DM, 1)]
    [DataRow(Continent.EAST, 2)]
    [DataRow(Continent.MAZE, 3)]
    public void ConnectorWorldUsesDestinationRatherThanSource(Continent destination, int world)
    {
        var location = new Location(LocationID.WEST_DM_ENTRANCE, 40, 7, 0, Continent.WEST)
        {
            ConnectedContinent = destination,
            ForceEnterRight = true,
        };
        location.GetWorld().Should().Be(world);
        location.GetLocationBytes()[3].Should().Be((byte)(0x20 | world));
    }

    [TestMethod]
    [DataRow(Continent.WEST, 4)]
    [DataRow(Continent.EAST, 10)]
    public void TownWorldUsesItsContinentBank(Continent continent, int world)
    {
        var location = new Location(LocationID.WEST_TOWN_RAURU, 40, 7, 0, continent)
        {
            Town = new Town([], [], []) { Type = TownType.RAURU },
        };
        location.GetWorld().Should().Be(world);
        location.GetLocationBytes()[3].Should().Be((byte)world);
    }

    [TestMethod]
    [DataRow(LocationID.WEST_GRASS, 0)]
    [DataRow(LocationID.WEST_CAVE_TROPHY, 0)]
    [DataRow(LocationID.WEST_KINGS_TOMB, 4)]
    public void NonPalaceLocationsUseTheirExpectedWorld(LocationID id, int world)
    {
        var location = new Location(id, 40, 7, 0, Continent.WEST);
        location.GetWorld().Should().Be(world);
        location.GetLocationBytes()[3].Should().Be((byte)world);
    }

    [TestMethod]
    [DataRow(1, 12)]
    [DataRow(2, 12)]
    [DataRow(3, 16)]
    [DataRow(4, 16)]
    [DataRow(5, 12)]
    [DataRow(6, 16)]
    [DataRow(7, 20)]
    public void PalaceWorldUsesLogicalPalaceNumberAndCurrentContinent(int number, int worldBase)
    {
        foreach (var continent in Enum.GetValues<Continent>())
        {
            var location = new Location(LocationID.WEST_PALACE1, 40, 7, 0, continent)
            {
                Palace = new Palace(number, false),
                IsPassthrough = true,
            };
            var world = worldBase + (int)continent;
            location.GetWorld().Should().Be(world, $"palace {number} in {continent}");
            location.GetLocationBytes()[3].Should().Be((byte)(0x40 | world));
        }
    }

    [TestMethod]
    public void InvalidWorldRoutingDoesNotSilentlyEncodeAnUnrelatedWorld()
    {
        var location = new Location(LocationID.WEST_DM_ENTRANCE, 40, 7, 0, Continent.WEST)
        {
            ConnectedContinent = (Continent)4,
        };
        var invalidConnector = () => location.GetWorld();
        invalidConnector.Should().Throw<ImpossibleException>();

        location.ConnectedContinent = null;
        location.Palace = new Palace(8, false);
        var invalidPalace = () => location.GetWorld();
        invalidPalace.Should().Throw<Exception>().WithMessage("Invalid palace number in Location.GetWorld()");
    }
}
