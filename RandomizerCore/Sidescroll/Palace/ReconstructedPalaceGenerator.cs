using NLog;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Z2Randomizer.RandomizerCore.Sidescroll.Palace;

using Z2Randomizer.RandomizerCore.Sidescroll.Room;

/// <summary>Builds a palace graph by matching room exits directly.</summary>
/// <remarks>
/// Selects the entrance, boss room, and any item or Thunderbird rooms first.
/// It adds rooms from the room pool by matching horizontal exits, elevators,
/// and drops to compatible openings. As it approaches the target room count,
/// it connects remaining open exits between rooms already in the graph.
/// Once the exits are connected, it shuffles their destinations and checks
/// reachability and other palace requirements.
/// </remarks>
public class ReconstructedPalaceGenerator(CancellationToken ct) : PalaceGenerator
{

    private const int MinimumReducedRoomCount = 40;
    private const int AttemptsPerRoomReduction = 500;

    internal static int GetCustomPoolAttemptLimit(int roomCount) =>
        Palaces.CustomPoolAttemptLimit + Math.Max(0, roomCount - MinimumReducedRoomCount) * AttemptsPerRoomReduction;

    static int debug = 0;
    private static readonly Logger logger = LogManager.GetCurrentClassLogger();

    internal override async Task<Palace> GeneratePalace(RandomizerProperties props, RoomPool rooms, Random r, int roomCount, int palaceNumber, int attempt)
    {
        if (roomCount > MinimumReducedRoomCount && attempt > AttemptsPerRoomReduction)
        {
            // eventually try smaller palaces to avoid deadlock when
            // room pool + room count together create unconsolidatable palaces
            // (this is not strictly because of too few rooms, but that the
            //  shapes of the rooms keep creating similar unsolvable graphs.)
            roomCount = Math.Max(MinimumReducedRoomCount, roomCount - attempt / AttemptsPerRoomReduction);
        }

        int tries = 0;

        debug++;
        bool duplicateProtection = (props.NoDuplicateRooms || props.NoDuplicateRoomsBySideview) && AllowDuplicatePrevention(props, palaceNumber);
        bool usesCustomPool = props.RoomPoolOption == RoomPoolOption.CUSTOM;
        if (usesCustomPool && attempt == 0)
        {
            ValidateCustomRoomPool(rooms, props, roomCount, palaceNumber, duplicateProtection);
        }
        // var palaceGroup = Util.AsPalaceGrouping(palaceNumber);
        Palace palace = new(palaceNumber, props.ShufflePalaceItems);
        do // while (tries >= PALACE_SHUFFLE_ATTEMPT_LIMIT);
        {
            await Task.Yield();
            RoomPool roomPool = new(rooms);
            if (ct.IsCancellationRequested)
            {
                palace.IsValid = false;
                return palace;
            }

            tries = 0;
            int roomPlacementFailures = 0;

            //No longer a loop since the room pool can't (and would need to be) regenerated after each attempt.
            //Now we just fail and restart if we can't place enough rooms
            palace = new(palaceNumber, props.ShufflePalaceItems);
            palace.Entrance = new(roomPool.Entrances.SampleByPriority(r)!)
            {
                IsRoot = true,
                // PalaceGroup = palaceGroup
            };
            palace.AllRooms.Add(palace.Entrance);

            palace.BossRoom = new(roomPool.BossRooms.SampleByPriority(r)!);
            // palace.BossRoom.PalaceGroup = palaceGroup;
            palace.AllRooms.Add(palace.BossRoom);
            palace.ItemRooms = [];

            if (palaceNumber < 7) //Not GP
            {
                ItemRoomSelectionStrategy itemRoomSelector = new ByEntranceDirectionItemRoomSelectionStrategy();
                //ItemRoomSelectionStrategy itemRoomSelector = new RandomItemRoomSelectionStrategy();
                Room[] itemRooms = itemRoomSelector.SelectItemRooms(palace, roomPool, props.PalaceItemRoomCounts[palaceNumber - 1], duplicateProtection, r);
                if (itemRooms == null || itemRooms.Length != props.PalaceItemRoomCounts[palaceNumber - 1])
                {
                    palace.IsValid = false;
                    return palace;
                }

                foreach (Room itemRoom in itemRooms)
                {
                    palace.ItemRooms.Add(itemRoom);
                    palace.AllRooms.Add(itemRoom);

                    if (itemRoom.LinkedRoomName != null)
                    {
                        Room segmentedItemRoom1, segmentedItemRoom2;
                        segmentedItemRoom1 = itemRoom;
                        segmentedItemRoom2 = new(roomPool.LinkedRooms[segmentedItemRoom1.LinkedRoomName]);
                        segmentedItemRoom2.LinkedRoom = segmentedItemRoom1;
                        segmentedItemRoom1.LinkedRoom = segmentedItemRoom2;
                        palace.AllRooms.Add(segmentedItemRoom2);
                    }
                }

                if (props.BossRoomsExitToPalace[palace.Number - 1])
                {
                    palace.BossRoom.HasRightExit = true;
                    palace.BossRoom.AdjustContinuingBossRoom();
                }

            }
            else //GP
            {
                //thunderbird?
                if (!props.RemoveTbird)
                {
                    palace.TbirdRoom = new(roomPool.TbirdRooms.SampleByPriority(r)!);
                    // palace.TbirdRoom.PalaceGroup = PalaceGrouping.PalaceGp;
                    palace.AllRooms.Add(palace.TbirdRoom);
                }
            }

            //add rooms
            HashSet<Room>? failedRooms = roomPool.NormalRooms.HasMixedPriorities() ? [] : null;
            roomPlacementFailures = 0;
            while (palace.AllRooms.Count < roomCount)
            {
                var candidate = roomPool.NormalRooms.SampleByPriority(r, failedRooms);
                if (candidate == null)
                {
                    //Room pool was exhausted. This is likely with this old structure. In theory we could refactor this
                    //to work better, but for now just restart.
                    palace.IsValid = false;
                    return palace;
                }
                failedRooms?.Add(candidate);
                Room roomToAdd = new(candidate);

                // roomToAdd.PalaceGroup = palaceGroup;
                bool added = !(roomToAdd.HasDrop && !roomPool.NormalRooms.Any(i => i.IsDropZone && i != roomToAdd));
                if (added)
                {
                    added = AddRoom(palace, roomToAdd, props.BlockersAnywhere);
                    if (added && roomToAdd.LinkedRoomName != null)
                    {
                        Room linkedRoom = new(roomPool.LinkedRooms[roomToAdd.LinkedRoomName]);
                        // Both segments must be placed before accepting a segmented room.
                        // The primary has already modified the graph, so retry the palace if its companion cannot fit.
                        if (!AddRoom(palace, linkedRoom, props.BlockersAnywhere))
                        {
                            palace.IsValid = false;
                            return palace;
                        }
                        linkedRoom.LinkedRoom = roomToAdd;
                        roomToAdd.LinkedRoom = linkedRoom;
                    }
                }
                if (added)
                {
                    failedRooms?.Clear();
                    if (duplicateProtection)
                    {
                        roomPool.RemoveDuplicates(props, roomToAdd);
                    }
                    if (roomToAdd.LinkedRoom?.HasDrop ?? false)
                    {
                        roomToAdd = roomToAdd.LinkedRoom;
                    }
                    if (roomToAdd.HasDrop)
                    {
                        int numDrops = r.Next(Math.Min(3, roomCount - palace.AllRooms.Count), Math.Min(6, roomCount - palace.AllRooms.Count));
                        numDrops = Math.Min(numDrops, roomPool.NormalRooms.Count(i => i.IsDropZone) + 1);
                        bool continueDropping = true;
                        int j = 0;
                        int dropPlacementFailures = 0;
                        HashSet<Room>? failedDropZones = failedRooms == null ? null : [];
                        while (j < numDrops && continueDropping)
                        {
                            List<Room> possibleDropZones = roomPool.NormalRooms.Where(i => i.IsDropZone)
                                .Union(palace.AllRooms.Where(i => i.IsDropZone && !palace.AllRooms.Any(j => j.Down == i))).ToList();
                            Room? originalDropZoneRoom = possibleDropZones.SampleByPriority(r, failedDropZones);
                            if (originalDropZoneRoom == null)
                            {
                                if (possibleDropZones.Count > 0) { break; }
                                logger.Debug("Exhausted all available drop zones");
                                palace.IsValid = false;
                                return palace;
                            }

                            if (palace.AllRooms.Contains(originalDropZoneRoom))
                            {
                                roomToAdd.Down = originalDropZoneRoom;
                                break;
                            }

                            failedDropZones?.Add(originalDropZoneRoom);
                            Room dropZoneRoom = new(originalDropZoneRoom);
                            bool added2 = AddRoom(palace, dropZoneRoom, props.BlockersAnywhere);
                            if (added2)
                            {
                                failedDropZones?.Clear();
                                if (duplicateProtection)
                                {
                                    roomPool.RemoveDuplicates(props, dropZoneRoom);
                                }
                                continueDropping = dropZoneRoom.HasDrop;
                                if (dropZoneRoom.LinkedRoomName != null)
                                {
                                    Room linkedRoom = new(roomPool.LinkedRooms[dropZoneRoom.LinkedRoomName]);
                                    if (!AddRoom(palace, linkedRoom, props.BlockersAnywhere))
                                    {
                                        palace.IsValid = false;
                                        return palace;
                                    }
                                    linkedRoom.LinkedRoom = dropZoneRoom;
                                    dropZoneRoom.LinkedRoom = linkedRoom;
                                    //If the drop zone isn't a drop, but is linked to a room that is a drop, keep dropping from the linked room
                                    if (!continueDropping && linkedRoom.HasDrop)
                                    {
                                        continueDropping = true;
                                    }
                                }
                                j++;
                            }
                            else if (failedDropZones == null && ++dropPlacementFailures > DROP_PLACEMENT_FAILURE_LIMIT)
                            {
                                logger.Trace("Drop placement failure limit exceeded.");
                                break;
                            }
                        }
                    }
                }
                else if (failedRooms == null && ++roomPlacementFailures >= ROOM_PLACEMENT_FAILURE_LIMIT)
                {
                    break;
                }

                List<Room> openRooms = palace.AllRooms.Where(i => i.IsOpen()).ToList();

                if (openRooms.Count >= roomCount - palace.AllRooms.Count) //consolidate
                {
                    int exitsBefore = failedRooms == null ? 0 : openRooms.Sum(room => room.CountOpenExits());
                    Consolidate(openRooms, props, palaceNumber);
                    if (failedRooms != null && palace.AllRooms.Sum(room => room.CountOpenExits()) != exitsBefore)
                    {
                        failedRooms.Clear();
                    }
                }
            }

            //We couldn't place enough rooms, so give up
            if (palace.AllRooms.Any(i => i.CountOpenExits() > 0))
            {
                /*
                if(palace.Number == 7 && palace.AllRooms.Count == roomCount && palace.AllRooms.Count(i => i.CountOpenExits() > 0) < 4)
                {
                    Debug.WriteLine("Unable to consolidate Reconstructed rooms:");
                    palace.AllRooms.Where(i => i.CountOpenExits() > 0).ToList().ForEach(i => Debug.WriteLine(i.OpenExitsDebug()));
                    Debug.WriteLine("");
                }
                */
                palace.IsValid = false;
                return palace;
            }

            int count = 0;
            bool reachable = false;
            do
            {
                palace.ResetRooms();
                count++;
                palace.ShuffleRooms(r);
                reachable = AllReachable(props, palace);
                tries++;
                logger.Debug("Palace room shuffle attempt #" + tries);
            }
            while (
                (!reachable
                 || (palaceNumber == 7 && props.RequireTbird && !palace.RequiresThunderbird())
                 || (palaceNumber == 7 && !palace.IsBossRoomAtLeastMinDistance(props.DarkLinkMinDistance))
                 || palace.HasDisallowedDrop(props.BossRoomsExitToPalace[palace.Number - 1], props.PalaceDropStyle, r)
                ) && (tries < ROOM_SHUFFLE_ATTEMPT_LIMIT)
            );
        } while (tries >= ROOM_SHUFFLE_ATTEMPT_LIMIT && !usesCustomPool);
        palace.Generations += tries;
        palace.IsValid = tries < ROOM_SHUFFLE_ATTEMPT_LIMIT;
        return palace;
    }

    private static void ValidateCustomRoomPool(RoomPool rooms, RandomizerProperties props, int roomCount,
        int palaceNumber, bool duplicateProtection)
    {
        string palaceName = Palaces.PalaceName(palaceNumber);
        bool hasThunderbird = palaceNumber == 7 && !props.RemoveTbird;
        if (rooms.Entrances.Count == 0 || rooms.BossRooms.Count == 0 || (hasThunderbird && rooms.TbirdRooms.Count == 0))
        {
            string missingRole = rooms.Entrances.Count == 0 ? "an entrance" :
                rooms.BossRooms.Count == 0 ? "a boss room" : "a Thunderbird room";
            throw new UserFacingException("Custom Room Pool Issue", $"The custom room pool does not have {missingRole} for {palaceName}.");
        }

        if (!duplicateProtection && rooms.NormalRooms.Count > 0) { return; }

        // Linked segments count towards palace size. Use an upper bound so a pool with
        // enough candidates can still try different combinations.
        int maxRooms = 2 + (hasThunderbird ? 1 : 0);
        if (palaceNumber < 7)
        {
            int itemSlots = props.PalaceItemRoomCounts[palaceNumber - 1];
            maxRooms += rooms.ItemRooms.Any(room => room.LinkedRoomName != null) ? itemSlots * 2 : itemSlots;
        }

        maxRooms += rooms.NormalRooms.GroupBy(room =>
                props.NoDuplicateRoomsBySideview && !string.IsNullOrWhiteSpace(room.DuplicateGroup)
                    ? (ByLayout: true, Key: room.DuplicateGroup)
                    : (ByLayout: false, Key: room.Name))
            .Sum(group => group.Any(room => room.LinkedRoomName != null) ? 2 : 1);

        // Reconstructed generation can reduce its target to 40 rooms after repeated failures.
        int minimumTarget = Math.Min(MinimumReducedRoomCount, roomCount);
        if (maxRooms < minimumTarget)
        {
            throw Palaces.CustomPoolFailure("The custom room pool does not have enough rooms to generate the palaces. " +
                $"{palaceName} needs at least {minimumTarget} rooms, and the pool can supply at most {maxRooms}.", props);
        }
    }

    public bool AddRoom(Palace palace, Room room, bool blockersAnywhere)
    {
        bool placed;
        // room.PalaceGroup = palace.PalaceGroup;
        int netDeadEnds = palace.AllRooms.Count(i => i.IsDeadEnd);

        if (netDeadEnds > 3 && room.IsDeadEnd)
        {
            return false;
        }

        if (netDeadEnds < -3 && room.CountOpenExits() > 2)
        {
            return false;
        }

        List<Room> openRooms = palace.AllRooms.Where(i => i.IsOpen()).ToList();

        if (openRooms.Count == 0)
        {
            openRooms.Add(room);
            ProcessRoom(palace, room, openRooms);
            return true;
        }
        foreach (Room open in openRooms)
        {
            placed = AttachToOpen(room, open, openRooms);

            if (placed)
            {
                ProcessRoom(palace, room, openRooms);
                return true;
            }

        }
        return false;
    }

    private void ProcessRoom(Palace palace, Room room, List<Room> openRooms)
    {
        palace.AllRooms.Add(room);

        if (palace.Number != 7 && openRooms.Count > 1 && palace.ItemRooms.Any(i => i.CountOpenExits() > 0))
        {
            foreach (Room openRoom in openRooms)
            {
                bool item = AttachToOpen(openRoom, palace.ItemRooms.First(i => i.CountOpenExits() > 0), openRooms);
                if (item)
                {
                    break;
                }
            }
        }
        if (openRooms.Count > 1 && palace.BossRoom!.CountOpenExits() > 0)
        {
            foreach (Room openRoom in openRooms)
            {
                bool boss = AttachToOpen(openRoom, palace.BossRoom, openRooms);
                if (boss)
                {
                    break;
                }
            }
        }
        if (palace.Number == 7 && openRooms.Count > 1 && palace.TbirdRoom != null && palace.TbirdRoom.CountOpenExits() > 1)
        {
            foreach (Room open2 in openRooms)
            {
                bool boss = AttachToOpen(open2, palace.TbirdRoom, openRooms);
                if (boss)
                {
                    break;
                }
            }
        }
    }

    public virtual void Consolidate(List<Room> openRooms, RandomizerProperties props, int palaceNumber)
    {
        Room[] openCopy = new Room[openRooms.Count];
        openRooms.CopyTo(openCopy);
        foreach (Room r2 in openCopy)
        {
            foreach (Room r3 in openCopy)
            {
                if (r2 != r3 && openRooms.Contains(r2) && openRooms.Contains(r3))
                {
                    AttachToOpen(r2, r3, openRooms);
                }
            }
        }
    }

    /// <summary>
    /// Attach the provided room to the open room if there is a compatable pair of exits between the two rooms.
    /// Rooms attempt to use the exits in the following order (from the perspective of open):  
    /// </summary>
    /// <param name="room"></param> The room to be attached
    /// <param name="open"></param> The room onto which R is attached
    /// <returns>Whether or not the room was actually able to be attached.</returns>
    protected bool AttachToOpen(Room room, Room open, List<Room> openRooms)
    {
        bool placed = false;
        //Right from open into r
        if (!placed && open.HasRightExit && open.Right == null && room.HasLeftExit && room.Left == null)
        {
            open.Right = room;
            room.Left = open;

            placed = true;
        }
        //Left open into r
        if (!placed && open.HasLeftExit && open.Left == null && room.HasRightExit && room.Right == null)
        {
            open.Left = room;

            room.Right = open;

            placed = true;
        }
        //Elevator Up from open
        if (!placed && open.HasUpExit && open.Up == null && room.HasDownExit && room.Down == null && !room.HasDrop)
        {
            open.Up = room;
            room.Down = open;

            placed = true;
        }
        //Down Elevator from open
        if (!placed && open.HasDownExit && !open.HasDrop && open.Down == null && room.HasUpExit && room.Up == null)
        {
            open.Down = room;
            room.Up = open;

            placed = true;
        }
        //Drop from open into r
        if (!placed && open.HasDownExit && open.HasDrop && open.Down == null && room.IsDropZone)
        {

            open.Down = room;
            room.IsDropZone = false;
            placed = true;
        }
        //Drop from r into open 
        if (!placed && open.IsDropZone && room.HasDrop && room.Down == null && room.HasDownExit)
        {

            room.Down = open;

            open.IsDropZone = false;
            placed = true;
        }
        //If the room doesn't have any open exits anymore, remove it from the list
        //#13: If the room doesn't have any open exits, how did it get into the 
        if (open.CountOpenExits() == 0)
        {
            openRooms.Remove(open);
        }
        //Otherwise, if the open room isn't in the open rooms list (What? How?) and the pending openings hasn't been met,
        //put the open room in openRooms where it belongs, and then for some reason mark that we successfully placed the room even though we didn't.
        else if (!openRooms.Contains(open) && (openRooms.Count < 3 || placed))
        {
            openRooms.Add(open);
            placed = true;
        }
        //If the room itself is already in the open rooms list (How?), but we filled the last exit, remove it from the open rooms list.
        if (room.CountOpenExits() == 0)
        {
            openRooms.Remove(room);
        }
        //Otherwise, if the room being added still has unmatched openings, and the maximum pending openings hasn't been met, add this room to the open rooms list
        else if (!openRooms.Contains(room) && (openRooms.Count < 3 || placed))
        {
            openRooms.Add(room);
            placed = true;
        }

        return placed;
    }
}
