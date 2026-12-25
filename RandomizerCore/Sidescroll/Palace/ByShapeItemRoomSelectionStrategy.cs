using System;
using System.Collections.Generic;
using System.Linq;

namespace Z2Randomizer.RandomizerCore.Sidescroll.Palace;

using Z2Randomizer.RandomizerCore.Sidescroll.Room;

internal class ByShapeItemRoomSelectionStrategy : ItemRoomSelectionStrategy, IItemRoomInShapeSelectionStrategy
{
    private static readonly RoomExitType[] PRIORITY_ROOM_SHAPES = [];// [RoomExitType.DROP_STUB, RoomExitType.DROP_T];
    private const int MAX_ATTEMPTS = 200;

    public override Room[] SelectItemRooms(Palace palace, RoomPool roomPool, int itemRoomCount, bool avoidDuplicates, Random r)
    {
        var shapesInPool = roomPool.GetItemRoomShapes();
        List<RoomExitType> possibleItemRoomExitTypes = ShuffleItemRoomShapes(shapesInPool, PRIORITY_ROOM_SHAPES, r);
        var failedShapes = new HashSet<(RoomExitType Shape, int Priority)>();
        bool usePriority = roomPool.ItemRooms.HasMixedPriorities();
        List<Room> itemRooms = [], originalItemRooms = [];
        List<Coord> replacedCoords = [];
        int itemRoomNumber = 0, attemptNumber = 0;

        while (itemRoomNumber < itemRoomCount && attemptNumber++ < MAX_ATTEMPTS)
        {
            if (!TryGetCandidates(roomPool, possibleItemRoomExitTypes, failedShapes, originalItemRooms, avoidDuplicates,
                usePriority, out var itemRoomExitType, out var itemRoomCandidates, out int priority))
            {
                break;
            }
            itemRoomCandidates.FisherYatesShuffle(r);

            bool itemRoomPlaced = false;

            foreach (Room itemRoomCandidate in itemRoomCandidates)
            {
                if (avoidDuplicates && originalItemRooms.Contains(itemRoomCandidate)) { continue; }
                List<Room> itemRoomReplacementCandidates =
                    palace.AllRooms.Where(i => i.IsNormalRoom() && i.CategorizeExits() == itemRoomExitType && !replacedCoords.Contains(i.coords)).ToList();

                itemRoomReplacementCandidates = itemRoomReplacementCandidates.ShuffleReplacementTargets(r);
                foreach (Room itemRoomReplacementRoom in itemRoomReplacementCandidates)
                {
                    var coord = itemRoomReplacementRoom.coords;
                    Room? upRoom = palace.AllRooms.FirstOrDefault(i => i.coords == coord with { Y = coord.Y + 1 });
                    bool mustBeDropZone = upRoom != null && upRoom.HasDownExit && upRoom.HasDrop;
                    if (mustBeDropZone && !itemRoomCandidate.IsDropZone) { continue; }

                    Room itemRoom = CreateItemRoom(itemRoomCandidate, coord, roomPool);
                    replacedCoords.Add(coord);
                    itemRoomNumber++;
                    itemRoomPlaced = true;
                    originalItemRooms.Add(itemRoomCandidate);
                    itemRooms.Add(itemRoom);
                    break;
                }
                if (itemRoomPlaced) { break; }
            }
            if (!itemRoomPlaced)
            {
                if (usePriority) { failedShapes.Add((itemRoomExitType, priority)); }
                else { possibleItemRoomExitTypes.Remove(itemRoomExitType); }
                if (possibleItemRoomExitTypes.Count == 0)
                {
                    break;
                }
            }
            else
            {
                possibleItemRoomExitTypes.FisherYatesShuffle(r);
            }
        }
        if (itemRoomCount == itemRooms.Count)
        {
            return itemRooms.ToArray();
        }
        return [];
    }

    public Room[] SelectItemRoomsInShape(RoomPool roomPool, int itemRoomCount, bool avoidDuplicates, Random r, Dictionary<Coord, RoomExitType> shape, IEnumerable<RoomExitType> itemRoomShapes, Coord entrance, List<Coord> preplacedCoords)
    {
        var priorityItemRooms = roomPool.ItemRooms.Where(room => room.Priority > 0).ToList();
        var priorityShapes = priorityItemRooms.Select(room => roomPool.GetMergedExitType(room)).ToList();
        List<RoomExitType> possibleItemRoomExitTypes = ShuffleItemRoomShapes(itemRoomShapes, priorityShapes, r);
        var failedShapes = new HashSet<(RoomExitType Shape, int Priority)>();
        bool usePriority = roomPool.ItemRooms.HasMixedPriorities();
        List<Room> itemRooms = [], originalItemRooms = [];
        List<Coord> replacedCoords = [.. preplacedCoords];
        int itemRoomNumber = 0, attemptNumber = 0;

        while (itemRoomNumber < itemRoomCount && attemptNumber++ < MAX_ATTEMPTS)
        {
            if (!TryGetCandidates(roomPool, possibleItemRoomExitTypes, failedShapes, originalItemRooms, avoidDuplicates,
                usePriority, out var itemRoomExitType, out var itemRoomCandidates, out int priority))
            {
                break;
            }
            itemRoomCandidates.FisherYatesShuffle(r);

            bool itemRoomPlaced = false;

            foreach (Room itemRoomCandidate in itemRoomCandidates)
            {
                if (avoidDuplicates && originalItemRooms.Contains(itemRoomCandidate)) { continue; }
                var itemRoomCoordCandidates = shape.Where(pair => pair.Value == itemRoomExitType && !replacedCoords.Contains(pair.Key)).ToList();

                itemRoomCoordCandidates.FisherYatesShuffle(r);
                foreach (var pair in itemRoomCoordCandidates)
                {
                    var coord = pair.Key;
                    var upCoord = coord with { Y = coord.Y + 1 };
                    RoomExitType candidate = pair.Value;
                    bool mustBeDropZone = shape.TryGetValue(upCoord, out var exit) && exit.ContainsDrop();
                    if (mustBeDropZone && !itemRoomCandidate.IsDropZone) { continue; }

                    if (!string.IsNullOrWhiteSpace(itemRoomCandidate.LinkedRoomName))
                    {
                        if (!ShapeFirstCoordinatePalaceGenerator.LinkedRoomFitInShape(roomPool, shape, entrance, coord, itemRoomCandidate))
                        {
                            continue;
                        }
                    }

                    Room itemRoom = CreateItemRoom(itemRoomCandidate, coord, roomPool);
                    replacedCoords.Add(coord);
                    itemRoomNumber++;
                    itemRoomPlaced = true;
                    originalItemRooms.Add(itemRoomCandidate);
                    itemRooms.Add(itemRoom);
                    break;
                }
                if (itemRoomPlaced) { break; }
            }
            if (!itemRoomPlaced)
            {
                if (usePriority) { failedShapes.Add((itemRoomExitType, priority)); }
                else { possibleItemRoomExitTypes.Remove(itemRoomExitType); }
                if (possibleItemRoomExitTypes.Count == 0)
                {
                    break;
                }
            }
            else
            {
                possibleItemRoomExitTypes.FisherYatesShuffle(r);
            }
        }
        if (itemRoomCount == itemRooms.Count)
        {
            return itemRooms.ToArray();
        }
        return [];
    }

    private static bool TryGetCandidates(RoomPool pool, List<RoomExitType> shapes,
        HashSet<(RoomExitType Shape, int Priority)> failedShapes, List<Room> usedRooms,
        bool avoidDuplicates, bool usePriority, out RoomExitType shape, out List<Room> candidates, out int priority)
    {
        shape = shapes.FirstOrDefault();
        priority = int.MinValue;
        candidates = [];
        if (shapes.Count == 0) { return false; }
        if (!usePriority)
        {
            candidates = pool.GetItemRoomsForShape(shape).ToList();
            return true;
        }

        foreach (var possibleShape in shapes)
        {
            foreach (var room in pool.GetItemRoomsForShape(possibleShape))
            {
                if (room.Priority < priority || failedShapes.Contains((possibleShape, room.Priority)) ||
                    (avoidDuplicates && usedRooms.Contains(room))) { continue; }
                if (room.Priority > priority)
                {
                    priority = room.Priority;
                    shape = possibleShape;
                    candidates.Clear();
                }
                if (candidates.Count == 0) { shape = possibleShape; }
                if (shape == possibleShape) { candidates.Add(room); }
            }
        }
        return candidates.Count != 0;
    }

    private static Room CreateItemRoom(Room candidate, Coord coord, RoomPool pool)
    {
        Room itemRoom = new(candidate);
        itemRoom.coords = coord;
        if (candidate.LinkedRoomName != null)
        {
            Room linkedRoom = pool.LinkedRooms[candidate.LinkedRoomName];
            itemRoom = itemRoom.Merge(new Room(linkedRoom));
        }
        return itemRoom;
    }

    private static List<RoomExitType> ShuffleItemRoomShapes(IEnumerable<RoomExitType> possibleRoomExitTypes, IEnumerable<RoomExitType> priorityRoomExitTypes, Random r)
    {
        List<RoomExitType> priorityShapes = [.. possibleRoomExitTypes.Where(i => priorityRoomExitTypes.Contains(i))];
        List<RoomExitType> nonPriorityShapes = [.. possibleRoomExitTypes.Where(i => !priorityRoomExitTypes.Contains(i))];
        priorityShapes.FisherYatesShuffle(r);
        nonPriorityShapes.FisherYatesShuffle(r);
        return [.. priorityShapes, .. nonPriorityShapes];
    }
}
