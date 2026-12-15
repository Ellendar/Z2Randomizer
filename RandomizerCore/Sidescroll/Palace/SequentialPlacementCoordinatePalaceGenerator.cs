using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Contracts;
using System.Linq;
using System.Threading.Tasks;

namespace Z2Randomizer.RandomizerCore.Sidescroll.Palace;

using Z2Randomizer.RandomizerCore.Sidescroll.Room;

/// <summary>Chooses and connects rooms as it builds the palace graph.</summary>
/// <remarks>
/// Starts at the entrance and tracks the open coordinates created by placed
/// rooms. It picks a candidate from the room pool and tries it at the open
/// coordinate with the most compatible neighboring exits. Each placement
/// connects rooms and can open new coordinates for later placements.
///
/// Once the main layout is placed, the generator fills remaining open exits
/// with dead-end rooms. It then uses <see cref="CoordinatePalaceGenerator"/>
/// to place special rooms and check reachability.
/// </remarks>
public class SequentialPlacementCoordinatePalaceGenerator : CoordinatePalaceGenerator
{
    public static int[] dropFailureCounts = [0, 0, 0, 0, 0, 0, 0];
    public static int[] stallFailureCounts = [0, 0, 0, 0, 0, 0, 0];
    public static int[] specialRoomFailureCounts = [0, 0, 0, 0, 0, 0, 0];

    private static readonly RoomExitType[] ALLOWED_REFILL_TYPES = [RoomExitType.DEADEND_EXIT_LEFT, RoomExitType.DEADEND_EXIT_RIGHT];
    private const int REFILL_SIZE_THRESHOLD = 50;
    private static readonly ItemRoomSelectionStrategy itemRoomSelectionStrategy = new RandomItemRoomSelectionStrategy();

    private const int STALL_LIMIT = 5000;
    public static int debug = 0;

    private HashSet<Coord> openCoords = [];
    private Dictionary<Coord, Room> roomsByCoordinate = new();
    private int stallCount;
    private int openJunctionsCount;
    private int roomCount;
    private int palaceNumber;
    private RoomPool? roomPool;

    internal override async Task<Palace> GeneratePalace(RandomizerProperties props, RoomPool rooms, Random r, int roomCount, int palaceNum, int attempt)
    {
        this.roomCount = roomCount;
        this.palaceNumber = palaceNum;

        debug++;
        bool duplicateProtection = (props.NoDuplicateRooms || props.NoDuplicateRoomsBySideview) && AllowDuplicatePrevention(props, palaceNumber);
        Palace palace = new(palaceNumber, props.ShufflePalaceItems);
        openCoords = [];
        Dictionary<RoomExitType, List<Room>> roomsByExitType;
        HashSet<RoomExitType> refilledTypes = [];
        roomPool = new(rooms);
        // var palaceGroup = Util.AsPalaceGrouping(palaceNumber);
        Room entrance = new(roomPool.Entrances.SampleByPriority(r)!)
        {
            IsRoot = true,
            // PalaceGroup = palaceGroup
        };
        openCoords.UnionWith(entrance.GetOpenExitCoords());

        roomsByCoordinate = new() { { Coord.Uninitialized, entrance } };
        palace.Entrance = entrance;
        palace.AllRooms.Add(entrance);

        HashSet<Room>? failedRooms = roomPool.NormalRooms.HasMixedPriorities() ? [] : null;
        stallCount = 0;
        openJunctionsCount = 0;
        // After placing the entrance, grow the layout until the placed rooms plus open
        // coordinates account for the target size. Fill any openings shared by multiple
        // neighbors before handing the remaining openings to the dead-end capping loop.
        while (roomsByCoordinate.Count + openCoords.Count < this.roomCount || openJunctionsCount > 0)
        {
            //Stalled out, try again from the start
            if (openCoords.Count == 0 || stallCount++ >= STALL_LIMIT)
            {
                await Task.Yield();
                palace.IsValid = false;
                if (stallCount++ >= STALL_LIMIT)
                {
                    //Debug.WriteLineIf(palaceNum == 7, palace.GetLayoutDebug(PalaceStyle.SEQUENTIAL, false));
                    stallFailureCounts[palaceNumber - 1]++;
                }
                return palace;
            }
            // At least one coordinate is still open.
            Room? originalRoom = roomPool.NormalRooms.SampleByPriority(r, failedRooms);
            if (originalRoom == null)
            {
                palace.IsValid = false;
                return palace;
            }

            failedRooms?.Add(originalRoom);
            Room baseRoom = new(originalRoom);
            Room mergedRoom = baseRoom;
            //Update: Now we're just handling linked rooms like random walk does. Merge the rooms and treat them as a single room
            //with the union of the 2 rooms' connections. They'll be unmerged when routability gets checked,
            //and if it fails it fails.
            if (baseRoom.LinkedRoomName != null)
            {
                Room linkedRoom = new(rooms.LinkedRooms[baseRoom.LinkedRoomName]);
                mergedRoom = baseRoom.Merge(linkedRoom);
            }

            var openCoordsIterator = openCoords.ToArray();
            r.Shuffle(openCoordsIterator);
            Coord bestFitCoordinate = Coord.Uninitialized;
            int bestFitExitCount = 0;
            foreach (Coord openCoord in openCoordsIterator)
            {
                var (x, y) = openCoord;
                int fitExitCount = mergedRoom.FitsWithLeft(roomsByCoordinate.GetValueOrDefault(new Coord(x - 1, y)))
                    + mergedRoom.FitsWithDown(roomsByCoordinate.GetValueOrDefault(new Coord(x, y - 1)))
                    + mergedRoom.FitsWithUp(roomsByCoordinate.GetValueOrDefault(new Coord(x, y + 1)))
                    + mergedRoom.FitsWithRight(roomsByCoordinate.GetValueOrDefault(new Coord(x + 1, y)));

                if (fitExitCount > bestFitExitCount)
                {
                    bestFitExitCount = fitExitCount;
                    bestFitCoordinate = openCoord;
                }
            }

            if (bestFitExitCount <= 0 || bestFitCoordinate == Coord.Uninitialized)
            {
                continue;
            }
            mergedRoom.coords = bestFitCoordinate;
            if (UpdateRoom(mergedRoom))
            {
                palace.AllRooms.Add(mergedRoom);
                failedRooms?.Clear();
                //Debug.WriteLineIf(debug == 78, palace.GetLayoutDebug(PalaceStyle.SEQUENTIAL, false));
                if (duplicateProtection)
                {
                    roomPool.RemoveDuplicates(props, originalRoom);
                }
            }
        }
        //Debug.WriteLine(palace.GetLayoutDebug(PalaceStyle.SEQUENTIAL, false));

        roomsByExitType = roomPool.CategorizeNormalRoomExits();

        List<Coord> orderedOpenCoords = openCoords.ToList().OrderBy(c => c.X).ThenBy(c => c.Y).ToList();
        // The layout is large enough and has no open junctions. Dead-ends that remain will be capped.
        foreach (Coord openCoord in orderedOpenCoords)
        {
            var (x, y) = openCoord;
            Room? left = roomsByCoordinate.GetValueOrDefault(new Coord(x - 1, y));
            Room? right = roomsByCoordinate.GetValueOrDefault(new Coord(x + 1, y));
            Room? up = roomsByCoordinate.GetValueOrDefault(new Coord(x, y + 1));
            Room? down = roomsByCoordinate.GetValueOrDefault(new Coord(x, y - 1));
            if ((left is { HasRightExit: true } ? 1 : 0)
                + (right is { HasLeftExit: true } ? 1 : 0)
                + (up != null && (up.HasDownExit || up.HasDrop) ? 1 : 0)
                + (down is { HasUpExit: true } ? 1 : 0) >= 2)
            {
                throw new Exception("Junction remains in stub closing that should have been cleaned up");
            }

            RoomExitType exitType;
            if (left is { HasRightExit: true })
            {
                exitType = RoomExitType.DEADEND_EXIT_LEFT;
            }
            else if (right is { HasLeftExit: true })
            {
                exitType = RoomExitType.DEADEND_EXIT_RIGHT;
            }
            else if (up is { HasDownExit: true })
            {
                // If there's a drop remaining that needs a dead-end landing room, that is not allowed.
                if (up.HasDrop)
                {
                    exitType = RoomExitType.NO_ESCAPE;
                    dropFailureCounts[palaceNumber - 1]++;
                    //logger.Debug("Drop stubs are currently unsupported. Ask discord how we feel about these");
                    palace.IsValid = false;
                    return palace;
                }
                else
                {
                    exitType = RoomExitType.DEADEND_EXIT_UP;
                }
            }
            else if (down is { HasUpExit: true })
            {
                exitType = RoomExitType.DEADEND_EXIT_DOWN;
            }
            else
            {
                throw new ImpossibleException("Open coordinate has no adjacent exits");
            }

            bool placed = false;
            do //while (placed == false)
            {
                roomsByExitType.TryGetValue(exitType, out var possibleRooms);
                Room? newRoom = possibleRooms?.SampleByPriority(r);
                if (newRoom == null)
                {
                    roomPool.DefaultStubsByDirection.TryGetValue(exitType, out newRoom);
                }
                //In sufficiently large palaces, you can run out of horizontal dead ends very easily on more limited palace room sets
                //so in very large palaces, some dead ends can be duplicated to fill stubs since they are less confusing than
                //duplicate passthroughs / junctions. limit 1 refill per generation attempt per room type
                if (newRoom == null
                    && ALLOWED_REFILL_TYPES.Contains(exitType)
                    && roomCount >= REFILL_SIZE_THRESHOLD
                    && !refilledTypes.Contains(exitType))
                {
                    refilledTypes.Add(exitType);
                    roomPool.RefillNormalRoomsForExitType(rooms, exitType);
                    roomsByExitType = roomPool.CategorizeNormalRoomExits();
                    continue;
                }
                //This should no longer be possible since default stubs aren't removable
                if (newRoom == null)
                {
                    palace.IsValid = false;
                    return palace;
                }

                newRoom = new(newRoom);
                //If the stub is a drop zone, pretend it isn't, otherwise junctions can appear
                //as a result of adding the stub.
                if (newRoom.IsDropZone)
                {
                    newRoom.IsDropZone = false;
                }
                newRoom.coords = openCoord;
                roomsByCoordinate.Add(newRoom.coords, newRoom);
                palace.AllRooms.Add(newRoom);
                openCoords.Remove(openCoord);
                placed = true;

                if (left != null && newRoom.HasLeftExit)
                {
                    newRoom.Left = left;
                    left.Right = newRoom;
                }
                if (down != null && newRoom.HasDownExit)
                {
                    newRoom.Down = down;
                    down.Up = newRoom;
                }
                if (up != null && newRoom.HasUpExit)
                {
                    newRoom.Up = up;
                    up.Down = newRoom;
                }
                if (right != null && newRoom.HasRightExit)
                {
                    newRoom.Right = right;
                    right.Left = newRoom;
                }

                if (newRoom.Group != RoomGroup.STUBS)
                {
                    if (duplicateProtection) { roomPool.RemoveDuplicates(props, newRoom); }
                }
            } while (placed == false);
        }

        //Debug.WriteLine(palace.GetLayoutDebug(PalaceStyle.SEQUENTIAL, false));
        if (roomsByCoordinate.Count > this.roomCount)
        {
            throw new ImpossibleException("Palace Room count exceeds maximum room count.");
        }
        if (openCoords.Count != 0)
        {
            throw new ImpossibleException("Stray open coordinate after palace is generated");
        }

        //Recategorize the remaining rooms after stubbing out.
        roomsByExitType = roomPool.CategorizeNormalRoomExits();

        if (palace.HasDisallowedDrop(props.BossRoomsExitToPalace[palace.Number - 1], props.PalaceDropStyle, r))
        {
            palace.IsValid = false;
            return palace;
        }

        if (!AddSpecialRoomsByReplacement(palace, roomPool, r, props, new RandomItemRoomSelectionStrategy()))
        {
            specialRoomFailureCounts[palaceNumber - 1]++;
            palace.IsValid = false;
            return palace;
        }

        if (roomsByCoordinate.Count - roomsByCoordinate.Count(i => i.Value.LinkedRoomName != null && !i.Value.Enabled) != this.roomCount)
        {
            throw new Exception("Generated palace has the incorrect number of rooms");
        }

        palace.IsValid = true;
        return palace;
    }

    private bool UpdateRoom(Room mergedRoom)
    {
        Coord bestFit = mergedRoom.coords;

        HashSet<Coord> newOpenCoords = mergedRoom.GetOpenExitCoords();
        foreach (Coord coord in newOpenCoords)
        {
            if (openCoords.Contains(coord) || roomsByCoordinate.Keys.Any(c => c == coord))
            {
                newOpenCoords.Remove(coord);
            }
        }
        //If adding this room would cause the number of open coordinates to be too large,
        //keep searching for a room that more precisely fits the available space.
        if (newOpenCoords.Count + openCoords.Count + roomsByCoordinate.Count > roomCount)
        {
            return false;
        }
        var (x, y) = bestFit;
        Room left = roomsByCoordinate.GetValueOrDefault(new Coord(x - 1, y))!;
        Room down = roomsByCoordinate.GetValueOrDefault(new Coord(x, y - 1))!;
        Room up = roomsByCoordinate.GetValueOrDefault(new Coord(x, y + 1))!;
        Room right = roomsByCoordinate.GetValueOrDefault(new Coord(x + 1, y))!;

        if (mergedRoom.FitsWithLeft(left) > 0)
        {
            mergedRoom.Left = left;
            left.Right = mergedRoom;
        }
        if (mergedRoom.FitsWithDown(down) > 0)
        {
            mergedRoom.Down = down;
            if (!mergedRoom.HasDrop)
            {
                down.Up = mergedRoom;
            }
        }
        if (mergedRoom.FitsWithUp(up) > 0)
        {
            if (!up.HasDrop)
            {
                mergedRoom.Up = up;
            }
            up.Down = mergedRoom;
        }
        if (mergedRoom.FitsWithRight(right) > 0)
        {
            mergedRoom.Right = right;
            right.Left = mergedRoom;
        }

        openCoords.UnionWith(newOpenCoords);
        openCoords.Remove(bestFit);

        roomsByCoordinate.Add(mergedRoom.coords, mergedRoom);
        stallCount = 0;

        //Count the number of open coordinates that are junction coordinates, i.e. they have
        //more than 1 room they need to connect to. We want to fill all of these in before capping paths
        //to prevent the capping logic from getting dumb.
        //I considered just categorizing all the rooms by type and doing logic to determine the appropriate cap,
        //but that logic tree to find what shape the hole is to fill with the appropriate peg got messy.
        openJunctionsCount = 0;
        foreach (var coord in openCoords)
        {
            //debug++;
            (x, y) = coord;
            Room? coordLeft = roomsByCoordinate.GetValueOrDefault(new Coord(x - 1, y));
            Room? coordRight = roomsByCoordinate.GetValueOrDefault(new Coord(x + 1, y));
            Room? coordUp = roomsByCoordinate.GetValueOrDefault(new Coord(x, y + 1));
            Room? coordDown = roomsByCoordinate.GetValueOrDefault(new Coord(x, y - 1));

            if ((coordLeft is { HasRightExit: true } ? 1 : 0)
               + (coordRight is { HasLeftExit: true } ? 1 : 0)
               + (coordUp != null && (coordUp.HasDownExit || coordUp.HasDrop) ? 1 : 0)
               + (coordDown is { HasUpExit: true } ? 1 : 0) >= 2)
            {
                openJunctionsCount++;
            }
        }
        return true;
        //Debug.WriteLine("Added Room at (" + newRoom.coords.Item1 + ", " + newRoom.coords.Item2 + ")");
    }

    protected override ItemRoomSelectionStrategy GetItemRoomSelectionStrategy()
    {
        return itemRoomSelectionStrategy;
    }
}
