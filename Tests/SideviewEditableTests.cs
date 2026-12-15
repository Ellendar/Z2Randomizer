using Z2Randomizer.RandomizerCore;
using Z2Randomizer.RandomizerCore.Sidescroll;

namespace Z2Randomizer.Tests;

[TestClass]
public class SideviewEditableTests
{
    [TestMethod]
    public void CanEditCollectablesWithoutKnowingTheObjectSet()
    {
        // 0x0F encodes floor settings at Y = 13 and a collectable at Y = 12.
        byte[] bytes = [11, 0, 0, 0, 0xD1, 0x0F, 0xC2, 0x0F, (byte)Collectable.BLUE_JAR, 0xF5, 0x52];
        var sideview = new SideviewEditable(bytes);
        var floor = sideview.Commands.Single(command => command.IsNewFloor());
        var item = sideview.Commands.Single(command => command.IsMinorItem());
        var elevator = sideview.Commands.Single(command => command.IsElevator());

        Assert.IsFalse(floor.HasExtra());
        Assert.AreEqual((byte)0x0F, floor.Bytes[1]);
        Assert.AreEqual(3, item.AbsX);
        Assert.AreEqual(8, elevator.AbsX);
        Assert.AreEqual((byte)0x50, elevator.IdByte);
        Assert.AreEqual(2, elevator.Param);

        item.Extra = Collectable.CANDLE;
        Assert.IsTrue(sideview.HasItem());
        Assert.AreEqual((byte)Collectable.BLUE_JAR, bytes[8]);
        var typed = new SideviewEditable<GreatPalaceObject>(sideview.Finalize());
        Assert.AreEqual(GreatPalaceObject.COLLECTABLE, typed.Commands.Single(c => c.IsItem(Collectable.CANDLE)).Id);
    }

    [TestMethod]
    public void BothEditorsRebuildXSkipsFromAbsolutePositions()
    {
        var sideview = new SideviewEditable([4, 0x60, 0, 0]);
        sideview.Add(SideviewMapCommand.CreateCollectable(38, 6, Collectable.KEY));
        sideview.Add(SideviewMapCommand.CreateNewFloor(2, 0x0F));

        var bytes = sideview.Finalize();
        CollectionAssert.AreEqual(new byte[] { 11, 0x60, 0, 0, 0xD2, 0x0F, 0xE2, 0, 0x66, 0x0F, 0x08 }, bytes);

        var typed = new SideviewEditable<CaveObject>(bytes);
        SideviewMapCommand key = typed.Commands.Single(command => command.IsItem(Collectable.KEY));
        Assert.AreEqual(38, key.AbsX);
        Assert.AreEqual(2, key.Page);
        key.AbsX = 10;

        CollectionAssert.AreEqual(new byte[] { 9, 0x60, 0, 0, 0xD2, 0x0F, 0x68, 0x0F, 0x08 }, typed.Finalize());
    }

    [TestMethod]
    public void OnlyTheRegularPalaceEditorExpandsBackgroundMaps()
    {
        // P4 maps 18 and 21 use background map 3 and repeat its elevator at X = 39.
        var bytes = Convert.FromHexString("10608013E1008205E20007F1B071F050");
        var stored = new SideviewEditable(bytes);
        var expanded = new SideviewEditable<PalaceObject>(bytes);

        Assert.AreEqual((byte)3, stored.BackgroundMap);
        Assert.AreEqual(39, stored.Commands.Single(command => command.IsElevator()).AbsX);
        Assert.AreEqual(bytes[3], stored.Finalize()[3]);
        Assert.AreEqual((byte)0, expanded.BackgroundMap);
        var elevatorPositions = expanded.Commands.Where(c => c.IsElevator()).Select(c => c.AbsX).ToArray();
        CollectionAssert.AreEqual(new[] { 39, 39 }, elevatorPositions);
        Assert.AreEqual((byte)3, new SideviewEditable<GreatPalaceObject>(bytes).BackgroundMap);
    }

    [TestMethod]
    [DataRow("0500000062")]
    [DataRow("06000000620F")]
    public void RejectsIncompleteCommands(string hex)
    {
        var bytes = Convert.FromHexString(hex);
        Assert.ThrowsExactly<ArgumentException>(() => new SideviewEditable(bytes));
        Assert.ThrowsExactly<ArgumentException>(() => new SideviewEditable<PalaceObject>(bytes));
    }

    [TestMethod]
    [DataRow(1, 13, 7)]
    [DataRow(2, 29, 23)]
    [DataRow(3, 45, 39)]
    [DataRow(4, 61, 55)]
    public void MirrorUsesTheEncodedRoomWidth(int pages, int doorX, int brickRowX)
    {
        var sideview = new SideviewEditable<PalaceObject>([4, 0, 0, 0])
        {
            PageCount = (byte)pages
        };
        sideview.Add(new SideviewMapCommand<PalaceObject>(2, 3, PalaceObject.LOCKED_DOOR));
        sideview.Add(new SideviewMapCommand<PalaceObject>(6, 8, PalaceObject.BRICK_1_ROW)
        {
            Param = 2 // Three tiles wide.
        });

        byte[] original = sideview.Finalize();
        var mirrored = new SideviewEditable<PalaceObject>(original);
        mirrored.Mirror();
        mirrored = new SideviewEditable<PalaceObject>(mirrored.Finalize());

        Assert.AreEqual(pages, (int)mirrored.PageCount);
        Assert.AreEqual(doorX, mirrored.Commands.Single(command => command.IsLockedDoor()).AbsX);
        Assert.AreEqual(brickRowX, mirrored.Commands.Single(command => command.Id == PalaceObject.BRICK_1_ROW).AbsX);

        mirrored.Mirror();
        CollectionAssert.AreEqual(original, mirrored.Finalize());
    }

    [TestMethod]
    [DataRow(2, 2, true)]
    [DataRow(3, 2, false)]
    [DataRow(2, 3, false)]
    public void AreaIsOpenRequiresTheEntireAreaToFit(int x, int y, bool fits)
    {
        var grid = new bool[4, 4];
        Assert.AreEqual(fits, SolidGridHelper.AreaIsOpen(grid, x, y, 2, 2));
    }

    [TestMethod]
    [DataRow(-1, 2, 2, 2)]
    [DataRow(2, -1, 2, 2)]
    [DataRow(2, 2, -1, 2)]
    [DataRow(2, 2, 2, -1)]
    public void AreaIsOpenRejectsNegativeCoordinatesOrDimensions(int x, int y, int width, int height)
    {
        var grid = new bool[4, 4];
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SolidGridHelper.AreaIsOpen(grid, x, y, width, height));
    }

    [TestMethod]
    [DataRow(10, 1, 8)]
    [DataRow(10, 2, 7)]
    [DataRow(5, 1, 8)]
    public void FindFloorUsesTheBridgeAboveLavaInDmInPalacesM15(int startY, int height, int expectedY)
    {
        var bytes = Convert.FromHexString("32600308D400F01F806FD60AD40CD40AF21F806FD20CD40AD200D809F01F806FD20CD809D200D409F0178067D20CD409D203");
        var sideview = new SideviewEditable<PalaceObject>(bytes);
        var grid = sideview.CreateSolidGrid();

        Assert.AreEqual(expectedY, SolidGridHelper.FindFloor(grid, 5, startY, 1, height));
    }

    [TestMethod]
    public void FindFloorReturnsZeroInDmInPalacesM15WithoutBridges()
    {
        var bytes = Convert.FromHexString("2A600308D400F01FD60AD40CD40AF21FD20CD40AD200D809F01FD20CD809D200D409F017D20CD409D203");
        var sideview = new SideviewEditable<PalaceObject>(bytes);
        var grid = sideview.CreateSolidGrid();

        Assert.AreEqual(0, SolidGridHelper.FindFloor(grid, 5, 10, 1, 1));
    }

    [TestMethod]
    public void FindFloorReturnsZeroOverUnbridgedLava()
    {
        // The lava covers columns 4 through 19, replacing the floor in those columns.
        var sideview = new SideviewEditable<PalaceObject>(Convert.FromHexString("08600308D400F01F"));
        var grid = sideview.CreateSolidGrid();

        Assert.AreEqual(0, SolidGridHelper.FindFloor(grid, 5, 10, 1, 1));
        Assert.AreEqual(10, SolidGridHelper.FindFloor(grid, 20, 10, 1, 1));
    }

    [TestMethod]
    [DataRow(5)]
    [DataRow(58)]
    public void FindFloorUsesBrickPlatformsOverPitsInWinterSolsticeM10(int x)
    {
        var bytes = Convert.FromHexString("2960030804FF802F96C3240706FF802F94C3730F0C09FE1007802E94C3A40707F83007802892C3D703");
        var sideview = new SideviewEditable<PalaceObject>(bytes);
        var grid = sideview.CreateSolidGrid();

        Assert.IsFalse(grid[x, 12]);
        Assert.AreEqual(7, SolidGridHelper.FindFloor(grid, x, 10, 1, 1));
    }

    [TestMethod]
    public void FindFloorRequiresSupportInsideTheGrid()
    {
        var grid = new bool[1, 13];

        Assert.AreEqual(0, SolidGridHelper.FindFloor(grid, 0, 10, 1, 1));
    }
}
