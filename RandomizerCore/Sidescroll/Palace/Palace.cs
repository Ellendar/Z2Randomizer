using NLog;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using System.Text;
using Z2Randomizer.RandomizerCore.Diagnostics;
using Z2Randomizer.RandomizerCore.Enemy;

namespace Z2Randomizer.RandomizerCore.Sidescroll.Palace;

using Z2Randomizer.RandomizerCore.Sidescroll.Room;

/// <summary>
/// Holds the rooms and connections for one palace and handles reachability,
/// key placement, and enemy and small-item randomization.
/// </summary>
public class Palace(int number, bool palaceItemsAreShufflable)
{
    private static readonly Logger logger = LogManager.GetCurrentClassLogger();
    private const double DROPS_CAN_LEAD_TO_BOSS_CHANCE = 0.4;

    //private const bool DROPS_ARE_BLOCKERS = false;
    private readonly SortedDictionary<int, List<Room>> rooms = [];
    internal bool IsValid { get; set; } = false;
    internal RoomExitType? UnfilledRoomShape { get; set; }
    /// <summary>True when key logic has been solved granted all requireables</summary>
    internal bool KeyLogicSolved { get; private set; } = false;

    public static readonly ReadOnlyCollection<Collectable> SHUFFLABLE_SMALL_ITEMS = [
        Collectable.KEY,
        Collectable.SMALL_BAG,
        Collectable.MEDIUM_BAG,
        Collectable.LARGE_BAG,
        Collectable.XL_BAG,
        Collectable.BLUE_JAR,
        Collectable.RED_JAR,
        Collectable.ONEUP
    ];

    private static readonly TableWeightedRandom<Collectable> SmallItemWeights = new([
        (Collectable.KEY, 7),
        (Collectable.BLUE_JAR, 2),
        (Collectable.RED_JAR, 2),
        (Collectable.SMALL_BAG, 2),
        (Collectable.MEDIUM_BAG, 3),
        (Collectable.LARGE_BAG, 2),
        (Collectable.XL_BAG, 1),
        (Collectable.ONEUP, 1),
    ]);

    private static readonly TableWeightedRandom<Collectable> SmallItemWeightsNoKey =
        (TableWeightedRandom<Collectable>)SmallItemWeights.Subtract(Collectable.KEY)!;

    public List<Room> AllRooms { get; private set; } = [];

    public Room? Entrance { get; set; }
    public List<Room> ItemRooms { get; set; } = [];
    public bool PalaceItemsAreShufflable { get; set; } = palaceItemsAreShufflable;
    public Room? BossRoom { get; set; }
    public int Number { get; set; } = number;
    internal Room? TbirdRoom { get; set; }

    //DEBUG
    public int Generations { get; set; }

    public PalaceGrouping PalaceGroup => PalaceGroupingExtension.FromNumber(Number) ?? throw new Exception("Palace number out of range");

    public bool RequiresThunderbird()
    {
        CheckSpecialPaths(Entrance!);
        return !BossRoom!.IsBeforeTbird;
    }

    private void CheckSpecialPaths(Room r)
    {
        if (r.IsBeforeTbird) return;
        if (Number == 7 && r.Boss == Boss.THUNDERBIRD)
        {
            r.IsBeforeTbird = true;
            return;
        }

        r.IsBeforeTbird = true;
        if (r.Left != null)
        {
            CheckSpecialPaths(r.Left);
        }

        if (r.Right != null)
        {
            CheckSpecialPaths(r.Right);
        }

        if (r.Up != null)
        {
            CheckSpecialPaths(r.Up);
        }

        if (r.Down != null)
        {
            CheckSpecialPaths(r.Down);
        }
    }

    /// A mini boss is a boss that is not the final boss of the palace:
    /// a boss in a passthrough or item room, or
    /// Thunderbird when Thunderbird is not required.
    public static bool IsMiniBoss(Room r, bool tBirdRequired)
    {
        if (r.IsBossRoom)
        {
            return false;
        }
        if (r.Boss == Boss.THUNDERBIRD && tBirdRequired)
        {
            return false;
        }
        return r.Boss != Boss.NONE;
    }

    private static bool AllowEnterGoingLeft(Room bossRoom, bool tBirdRequired, bool allowMiniBossEnterGoingLeft, bool allowFinalBossEnterGoingLeft)
        => IsMiniBoss(bossRoom, tBirdRequired) ? allowMiniBossEnterGoingLeft : allowFinalBossEnterGoingLeft;

    private static bool DropsMayBypass(Room bossRoom, bool dropsMayBypassMiniBosses, bool dropsMayBypassFinalBosses, bool tBirdRequired)
        => IsMiniBoss(bossRoom, tBirdRequired) ? dropsMayBypassMiniBosses : dropsMayBypassFinalBosses;

    public IEnumerable<Room> GetReachableRooms(
        bool allowBacktracking = false,
        bool allowMiniBossEnterGoingLeft = false,
        bool allowFinalBossEnterGoingLeft = false,
        bool dropsMayBypassMiniBosses = false,
        bool dropsMayBypassFinalBosses = false,
        bool tBirdRequired = false)
    {
        if (Entrance == null)
        {
            throw new Exception("Palace Entrance is missing");
        }
        foreach (Room room in AllRooms.Where(room => room.Boss != Boss.NONE))
        {
            if (AllowEnterGoingLeft(room, tBirdRequired, allowMiniBossEnterGoingLeft, allowFinalBossEnterGoingLeft))
            {
                continue;
            }

            if (AreThereAlternatePathsToTheRightOfRoom(room, DropsMayBypass(room, dropsMayBypassMiniBosses, dropsMayBypassFinalBosses, tBirdRequired)))
            {
                return [Entrance];
            }
        }
        if (!AllBossRoomsHaveValidEntry(dropsMayBypassMiniBosses, dropsMayBypassFinalBosses, tBirdRequired, allowMiniBossEnterGoingLeft, allowFinalBossEnterGoingLeft))
        {
            return [Entrance];
        }
        HashSet<Room> reachedRooms = [];
        Stack<(Room, Direction)> roomsToCheck = [];
        roomsToCheck.Push((Entrance, Direction.WEST));
        while (roomsToCheck.Count > 0)
        {
            var (room, originDirection) = roomsToCheck.Pop();

            // This will return false if the room is already added, so then we go to the next room to check
            if (!reachedRooms.Add(room))
            {
                continue;
            }

            if (room.Left != null && (originDirection != Direction.WEST || allowBacktracking))
            {
                roomsToCheck.Push((room.Left, Direction.EAST));
            }

            if (room.Right != null && (originDirection != Direction.EAST || allowBacktracking))
            {
                roomsToCheck.Push((room.Right, Direction.WEST));
            }

            if (room.Up != null && (originDirection != Direction.NORTH || allowBacktracking))
            {
                roomsToCheck.Push((room.Up, Direction.SOUTH));
            }

            if (room.Down != null && (originDirection != Direction.SOUTH || allowBacktracking))
            {
                roomsToCheck.Push((room.Down, Direction.NORTH));
            }
        }
        return reachedRooms;
    }

    public bool IsBossRoomAtLeastMinDistance(int minSteps)
    {
        if (Entrance == null) { throw new Exception("Palace Entrance is missing"); }
        HashSet<Room> reachedRooms = new(ReferenceEqualityComparer.Instance);
        Queue<(Room, int)> roomsToCheck = [];
        roomsToCheck.Enqueue((Entrance, 0));
        while (roomsToCheck.Count > 0)
        {
            var (room, stepsToRoom) = roomsToCheck.Dequeue();
            if (stepsToRoom >= minSteps)
            {
                return true;
            }
            if (room.IsBossRoom)
            {
                return false;
            }

            // This will return false if the room is already added
            if (!reachedRooms.Add(room)) { continue; }

            int stepsToNextRoom = stepsToRoom + 1;
            if (room.Left != null) { roomsToCheck.Enqueue((room.Left, stepsToNextRoom)); }
            if (room.Right != null) { roomsToCheck.Enqueue((room.Right, stepsToNextRoom)); }
            if (room.Up != null) { roomsToCheck.Enqueue((room.Up, stepsToNextRoom)); }
            if (room.Down != null) { roomsToCheck.Enqueue((room.Down, stepsToNextRoom)); }
        }
        return false; // Boss room not found??
    }

    /// <summary>
    /// Represents a region of the palace that is unlocked so far.
    /// The search computes this state for a given set of opened doors.
    /// </summary>
    /// <param name="AccessibleRooms">
    /// Rooms reachable from the entrance without opening any new locked doors.
    /// </param>
    /// <param name="UnopenedDoorRooms">
    /// Rooms containing unopened locked doors that border the accessible area.
    /// </param>
    /// <param name="KeysOnHand">
    /// Keys the player would currently have on hand (starting keys plus keys found
    /// in the accessible area, minus keys spent opening doors).
    /// </param>
    private readonly record struct AreaBetweenDoors(
        List<Room> AccessibleRooms,
        List<Room> UnopenedDoorRooms,
        int KeysOnHand
    );

    /// <summary>
    /// Checks the palace's key logic. The search expands the unlocked area from
    /// the entrance and makes sure the player can open all locked doors no
    /// matter which affordable door they choose next.
    /// <para>
    /// If a door order stalls and key creation is enabled, the solver attempts
    /// to add a key in a room the player can reach. It repeats this until the
    /// palace becomes solvable or the stalled order cannot be repaired.
    /// </para>
    /// </summary>
    /// <returns>True if the palace is solvable (or was made solvable by adding keys).</returns>
    public bool SolveKeyLogic(IReadOnlyCollection<RequirementType> initialRequireables, bool bossesDropKeys, int startingKeys, bool createKeys, Random? r)
    {
        if (createKeys)
        {
            // Generators already create distinct Room instances. Key placement only
            // writes SideView (transmutation/floor placement) and ItemPresenceBits,
            // so those are the buffers that need to be copied.
            foreach (Room room in AllRooms.Where(room => room.Enabled))
            {
                room.SideView = room.SideView.ToArray();
                room.ItemPresenceBits = room.ItemPresenceBits.ToArray();
            }
        }

        var entrance = AllRooms.First(room => room.IsEntrance);
        var doorCosts = new Dictionary<Room, int>(ReferenceEqualityComparer.Instance);
        foreach (Room room in AllRooms)
        {
            int lockedDoors = room.LockedDoors();
            if (lockedDoors > 0)
            {
                // The search opens a room's locked doors together and spends
                // one key per door.
                doorCosts.TryAdd(room, lockedDoors);
            }
        }
        if (doorCosts.Count == 0)
        {
            KeyLogicSolved = true;
            return true;
        }

        // Use the palace's small keys to pay for its locked doors. Grant KEY to
        // the room's requirements only after its doors have been paid for.
        HashSet<RequirementType> requireables = [.. initialRequireables.Where(req => req != RequirementType.KEY && req != RequirementType.MAGIC_KEY)];
        HashSet<RequirementType> requireablesIncludingKey = new(requireables) { RequirementType.KEY };

        // A new key can make previously unaffordable door choices possible.
        // FindStalledArea starts at the entrance with a fresh search each time.
        while (FindStalledArea() is { } stalledArea)
        {
            // If no unopened door borders this area, the remaining doors are
            // unreachable with these requireables. Another key cannot help.
            if (!createKeys || stalledArea.UnopenedDoorRooms.Count == 0)
            {
                return false;
            }

            Debug.Assert(r != null, "Random argument must be non-null when createKeys is set");
            if (!TryPlaceKey(stalledArea.AccessibleRooms, r!))
            {
                return false;
            }
        }

        // A later item reachability check can fail with fewer requireables.
        // Preserve a successful full-inventory check across those calls.
        KeyLogicSolved = true;
        return true;

        // Find the first door order that leaves unopened doors and no affordable
        // next choice. If every affordable order opens all doors, return null.
        AreaBetweenDoors? FindStalledArea()
        {
            // The same set of opened door rooms gives the same reachable area and
            // key balance, regardless of the order in which they were opened.
            var visited = new HashSet<HashSet<Room>>(HashSet<Room>.CreateSetComparer());
            var pending = new Stack<HashSet<Room>>();
            pending.Push(new HashSet<Room>(ReferenceEqualityComparer.Instance));

            while (pending.TryPop(out var openedDoorRooms))
            {
                if (openedDoorRooms.Count == doorCosts.Count || !visited.Add(openedDoorRooms))
                {
                    continue;
                }

                AreaBetweenDoors area = ComputeArea(openedDoorRooms);
                bool anyAffordableDoor = false;
                // Push in reverse so the first door found from the entrance is
                // checked first. Search order affects where a new key is placed.
                for (int i = area.UnopenedDoorRooms.Count - 1; i >= 0; i--)
                {
                    Room doorRoom = area.UnopenedDoorRooms[i];
                    if (doorCosts[doorRoom] > area.KeysOnHand)
                    {
                        continue;
                    }

                    // Keep existing sets intact so they remain valid in visited.
                    pending.Push(new HashSet<Room>(openedDoorRooms, ReferenceEqualityComparer.Instance) { doorRoom });
                    anyAffordableDoor = true;
                }

                if (!anyAffordableDoor)
                {
                    return area;
                }
            }

            return null;
        }

        // Compute the currently unlocked area from the entrance for this set of
        // opened doors. Room.PossibleDirections applies the room's requirements
        // to exits from each entry direction.
        AreaBetweenDoors ComputeArea(HashSet<Room> openedDoorRooms)
        {
            List<Room> accessibleRooms = [];
            List<Room> unopenedDoorRooms = [];
            var accessibleKeys = new Dictionary<Room, int>(ReferenceEqualityComparer.Instance);
            var visitedEntries = new HashSet<(Direction EnterFrom, Room Room)>(new RoomTupleComparer<Direction>());
            var discoveredDoorRooms = new HashSet<Room>(ReferenceEqualityComparer.Instance);
            var pending = new Queue<(Direction EnterFrom, Room Room)>();
            pending.Enqueue((Direction.WEST, entrance));

            while (pending.TryDequeue(out var entry))
            {
                if (!visitedEntries.Add(entry))
                {
                    continue;
                }

                var (enterFrom, room) = entry;
                bool doorOpened = openedDoorRooms.Contains(room);
                if (!doorOpened && doorCosts.ContainsKey(room))
                {
                    if (discoveredDoorRooms.Add(room))
                    {
                        unopenedDoorRooms.Add(room);
                    }

                    // A locked-door room may have free exits. When its complex
                    // requirements mention KEY, check each exit from the current
                    // entry direction to see whether it can be taken without a key.
                    foreach (var next in room.FreeExitsInLockedDoorRoom(enterFrom))
                    {
                        pending.Enqueue(next);
                    }
                    continue;
                }

                var roomRequireables = doorOpened ? requireablesIncludingKey : requireables;
                int keys = room.Keys(roomRequireables, bossesDropKeys, enterFrom);
                // A room may be reached from several sides. Count its keys only once,
                // provided at least one reachable entry gives access to them.
                if (accessibleKeys.TryAdd(room, keys))
                {
                    accessibleRooms.Add(room);
                }
                else
                {
                    accessibleKeys[room] = Math.Max(accessibleKeys[room], keys);
                }

                foreach (var next in room.PossibleDirections(roomRequireables, enterFrom))
                {
                    pending.Enqueue(next);
                }
            }

            int keysSpent = openedDoorRooms.Sum(room => doorCosts[room]);
            int keysOnHand = startingKeys + accessibleKeys.Values.Sum() - keysSpent;
            return new AreaBetweenDoors(accessibleRooms, unopenedDoorRooms, keysOnHand);
        }
    }

    private static bool TryPlaceKey(List<Room> accessibleRooms, Random r)
    {
        accessibleRooms.FisherYatesShuffle(r);
        // Preserve the placement order for the same RNG state.
        accessibleRooms.Reverse();

        // Exhaust transmutation across the accessible area before placing a key
        // on the floor. After each placement, recompute reachability and try
        // transmutation first again if another key is needed.
        foreach (Room room in accessibleRooms)
        {
            if (room.TryTransmuteMinorItemToKey(r))
            {
                return true;
            }
        }
        foreach (Room room in accessibleRooms)
        {
            if (room.TryAddKeyOnFloor())
            {
                return true;
            }
        }
        return false;
    }

    public static int RoomDistance(Room room1, Room room2)
    {
        HashSet<Room> reachedRooms = new(ReferenceEqualityComparer.Instance);
        Queue<(Room, int)> roomsToCheck = [];
        roomsToCheck.Enqueue((room1, 0));
        while (roomsToCheck.Count > 0)
        {
            var (room, stepsToRoom) = roomsToCheck.Dequeue();
            if (room == room2)
            {
                return stepsToRoom;
            }

            // This will return false if the room is already added
            if (!reachedRooms.Add(room)) { continue; }

            int stepsToNextRoom = stepsToRoom + 1;
            if (room.Left != null) { roomsToCheck.Enqueue((room.Left, stepsToNextRoom)); }
            if (room.Right != null) { roomsToCheck.Enqueue((room.Right, stepsToNextRoom)); }
            if (room.Up != null) { roomsToCheck.Enqueue((room.Up, stepsToNextRoom)); }
            if (room.Down != null) { roomsToCheck.Enqueue((room.Down, stepsToNextRoom)); }
        }
        return -1;
    }

    /// same algorithm as BossRoomMinDistance except for shapes instead of rooms
    public static bool BossRoomMinDistanceShape(Dictionary<Coord, RoomExitType> shape, Coord bossRoom, int minSteps)
    {
        // quick check on (non-diagonal) orthogonal distance alone
        if (Math.Abs(bossRoom.X) + Math.Abs(bossRoom.Y) >= minSteps)
        {
            return true;
        }
        HashSet<Coord> reachedRooms = [];
        Queue<(Coord, int)> roomsToCheck = [];
        roomsToCheck.Enqueue((new Coord(0, 0), 0));
        while (roomsToCheck.Count > 0)
        {
            var (coord, stepsToRoom) = roomsToCheck.Dequeue();
            if (stepsToRoom >= minSteps)
            {
                return true;
            }
            if (coord == bossRoom)
            {
                return false;
            }
            var exitType = shape[coord];

            if (!reachedRooms.Add(coord)) { continue; }

            int stepsToNextRoom = stepsToRoom + 1;
            if (exitType.ContainsLeft()) { roomsToCheck.Enqueue((coord with { X = coord.X - 1 }, stepsToNextRoom)); }
            if (exitType.ContainsRight()) { roomsToCheck.Enqueue((coord with { X = coord.X + 1 }, stepsToNextRoom)); }
            if (exitType.ContainsUp()) { roomsToCheck.Enqueue((coord with { Y = coord.Y + 1 }, stepsToNextRoom)); }
            if (exitType.ContainsDown()) { roomsToCheck.Enqueue((coord with { Y = coord.Y - 1 }, stepsToNextRoom)); }
        }
        return false; // Boss room not found?
    }

    public bool AllReachable(
        RandomizerProperties props,
        bool allowBacktracking = false,
        bool allowMiniBossEnterGoingLeft = false,
        bool allowFinalBossEnterGoingLeft = false)
    {
        if (!AllRoomsReachable(
            allowBacktracking: allowBacktracking,
            allowMiniBossEnterGoingLeft: allowMiniBossEnterGoingLeft,
            allowFinalBossEnterGoingLeft: allowFinalBossEnterGoingLeft,
            dropsMayBypassBosses: props.DropsMayBypassBosses,
            tBirdRequired: props.RequireTbird))
        {
            return false;
        }
        return true;
    }

    private bool AllRoomsReachable(
        bool allowBacktracking = false,
        bool allowMiniBossEnterGoingLeft = false,
        bool allowFinalBossEnterGoingLeft = false,
        bool dropsMayBypassBosses = false,
        bool tBirdRequired = false)
    {
        var reachableRooms = GetReachableRooms(allowBacktracking: allowBacktracking,
                                               allowMiniBossEnterGoingLeft: allowMiniBossEnterGoingLeft,
                                               allowFinalBossEnterGoingLeft: allowFinalBossEnterGoingLeft,
                                               dropsMayBypassMiniBosses: dropsMayBypassBosses,
                                               dropsMayBypassFinalBosses: dropsMayBypassBosses && Number < 7,
                                               tBirdRequired: tBirdRequired);
        return AllRooms.All(i => reachableRooms.Contains(i));
    }

    /// <summary>
    /// Determines whether the room to the right of <paramref name="bossRoom"/>
    /// can be reached without passing through <paramref name="bossRoom"/>.
    ///
    /// When <paramref name="excludingDrops"/> is set (drops may bypass bosses), routes
    /// that take a drop are ignored, so only a route that gets there without dropping
    /// counts as an alternate path.
    /// </summary>
    private bool AreThereAlternatePathsToTheRightOfRoom(Room bossRoom, bool excludingDrops)
    {
        HashSet<Room> reached = [];
        Stack<Room> roomsToCheck = [];

        roomsToCheck.Push(Entrance!);

        while (roomsToCheck.Count > 0)
        {
            Room room = roomsToCheck.Pop();
            if (room.Left is not null && room.Left == bossRoom)
            {
                return true;
            }
            foreach (Room? neighbor in room.GetNeighborsOutgoing())
            {
                if (neighbor is null || neighbor == bossRoom)
                {
                    continue;
                }
                if (excludingDrops && room.HasDrop && neighbor == room.Down)
                {
                    continue;
                }
                if (reached.Add(neighbor))
                {
                    roomsToCheck.Push(neighbor);
                }
            }
        }

        return false;
    }

    private bool AllBossRoomsHaveValidEntry(bool dropsMayBypassMiniBosses, bool dropsMayBypassFinalBosses, bool tBirdRequired, bool allowMiniBossEnterGoingLeft, bool allowFinalBossEnterGoingLeft)
    {
        HashSet<Room> enteredValid = [];
        HashSet<(Room room, Direction enteredFrom, bool hasDropped)> reached = [];
        Stack<(Room room, Direction enteredFrom, bool hasDropped)> roomsToCheck = [];

        roomsToCheck.Push((Entrance!, Direction.WEST, false));

        bool IsBoss(Room room) => room.Boss != Boss.NONE;

        bool IsLeftEntryAllowed(Room room)
        {
            return AllowEnterGoingLeft(room, tBirdRequired, allowMiniBossEnterGoingLeft, allowFinalBossEnterGoingLeft);
        }

        bool CanBypassWithDrop(Room room, bool hasDropped)
        {
            return hasDropped && DropsMayBypass(room, dropsMayBypassMiniBosses, dropsMayBypassFinalBosses, tBirdRequired);
        }

        void TryPush(Room room, Direction enteredFrom, bool hasDropped)
        {
            if (IsBoss(room))
            {
                if (enteredFrom == Direction.EAST)
                {
                    if (!IsLeftEntryAllowed(room) && !CanBypassWithDrop(room, hasDropped))
                    {
                        return;
                    }
                }
                else
                {
                    enteredValid.Add(room);
                }
            }

            roomsToCheck.Push((room, enteredFrom, hasDropped));
        }

        while (roomsToCheck.Count > 0)
        {
            var (room, enteredFrom, hasDropped) = roomsToCheck.Pop();

            if (!reached.Add((room, enteredFrom, hasDropped)))
            {
                continue;
            }

            if (room.Left != null && enteredFrom != Direction.WEST)
            {
                TryPush(room.Left, Direction.EAST, hasDropped);
            }

            if (room.Right != null && enteredFrom != Direction.EAST)
            {
                TryPush(room.Right, Direction.WEST, hasDropped);
            }

            if (room.Up != null && enteredFrom != Direction.NORTH)
            {
                TryPush(room.Up, Direction.SOUTH, hasDropped);
            }

            if (room.Down != null && enteredFrom != Direction.SOUTH)
            {
                bool neighborHasDropped = hasDropped || room.HasDrop;
                TryPush(room.Down, Direction.NORTH, neighborHasDropped);
            }
        }

        return AllRooms
            .Where(room => room.Boss != Boss.NONE)
            .Where(room => !IsLeftEntryAllowed(room))
            .All(enteredValid.Contains);
    }

    public void ShuffleRooms(Random r)
    {
        List<Room> roomsWithUpExits = AllRooms.Where(i => i.HasUpExit).ToList();
        List<Room> roomsWithDownExits = AllRooms.Where(i => i is { HasDownExit: true, HasDrop: false }).ToList();
        List<Room> roomsWithLeftExits = AllRooms.Where(i => i.HasLeftExit).ToList();
        List<Room> roomsWithRightExits = AllRooms.Where(i => i.HasRightExit).ToList();
        List<Room> roomsWithDropExits = AllRooms.Where(i => i.HasDrop).ToList();

        if (AllRooms.Any(i => !i.ValidateExits()))
        {
            throw new Exception("Invalid room connections while shuffling");
        }
        for (int i = 0; i < roomsWithUpExits.Count; i++)
        {
            Room selectedRoom = roomsWithUpExits[i];
            Room swapRoom = roomsWithUpExits.Sample(r)!;
            selectedRoom.Up!.Down = swapRoom;
            swapRoom.Up!.Down = selectedRoom;

            (selectedRoom.Up, swapRoom.Up) = (swapRoom.Up, selectedRoom.Up);
            if (AllRooms.Any(i => !i.ValidateExits()))
            {
                throw new Exception("Invalid room connections while shuffling");
            }
        }
        for (int i = 0; i < roomsWithDropExits.Count; i++)
        {
            int swap = r.Next(i, roomsWithDropExits.Count);

            Room temp = roomsWithDropExits[i].Down!;

            roomsWithDropExits[i].Down = roomsWithDropExits[swap].Down;
            roomsWithDropExits[swap].Down = temp;
            if (AllRooms.Any(i => !i.ValidateExits()))
            {
                throw new Exception("Invalid room connections while shuffling");
            }
        }

        for (int i = 0; i < roomsWithDownExits.Count; i++)
        {
            Room selectedRoom = roomsWithDownExits[i];
            Room swapRoom = roomsWithDownExits.Sample(r)!;

            selectedRoom.Down!.Up = swapRoom;
            swapRoom.Down!.Up = selectedRoom;

            (selectedRoom.Down, swapRoom.Down) = (swapRoom.Down, selectedRoom.Down);
            if (AllRooms.Any(i => !i.ValidateExits()))
            {
                throw new Exception("Invalid room connections while shuffling");
            }
        }

        for (int i = 0; i < roomsWithLeftExits.Count; i++)
        {

            Room selectedRoom = roomsWithLeftExits[i];
            Room swapRoom = roomsWithLeftExits.Sample(r)!;
            selectedRoom.Left!.Right = swapRoom;
            swapRoom.Left!.Right = selectedRoom;

            (selectedRoom.Left, swapRoom.Left) = (swapRoom.Left, selectedRoom.Left);
            if (AllRooms.Any(i => !i.ValidateExits()))
            {
                throw new Exception("Invalid room connections while shuffling");
            }
        }

        for (int i = 0; i < roomsWithRightExits.Count; i++)
        {
            Room selectedRoom = roomsWithRightExits[i];
            Room swapRoom = roomsWithRightExits.Sample(r)!;
            selectedRoom.Right!.Left = swapRoom;
            swapRoom.Right!.Left = selectedRoom;

            (selectedRoom.Right, swapRoom.Right) = (swapRoom.Right, selectedRoom.Right);
            if (AllRooms.Any(i => !i.ValidateExits()))
            {
                throw new Exception("Invalid room connections while shuffling");
            }
        }
    }

    internal void MergeLinkedRooms()
    {
        List<Room> roomsToRemove = [];
        //Unify the parts of segmented rooms back together
        foreach (Room room in AllRooms.ToList())
        {
            //If this is the primary room of a linked room pair
            if (room.LinkedRoomName != null && room.Enabled && room.LinkedRoom != null)
            {
                Room linkedRoom = room.LinkedRoom;
                //set each blank exit on the master room that has a counterpart in the linked room
                if (linkedRoom.HasLeftExit && room.Left == null && linkedRoom.Left != null)
                {
                    room.Left = linkedRoom.Left;
                }
                if (linkedRoom.HasRightExit && room.Right == null && linkedRoom.Right != null)
                {
                    room.Right = linkedRoom.Right;
                }
                if (linkedRoom.HasUpExit && room.Up == null && linkedRoom.Up != null)
                {
                    room.Up = linkedRoom.Up;
                }
                if (linkedRoom.HasDownExit && room.Down == null && linkedRoom.Down != null)
                {
                    room.Down = linkedRoom.Down;
                    room.HasDrop = linkedRoom.HasDrop;
                }

                //set each room that links to the secondary room to point to the master room instead
                AllRooms.Where(i => i.Left == linkedRoom).ToList().ForEach(i => i.Left = room);
                AllRooms.Where(i => i.Right == linkedRoom).ToList().ForEach(i => i.Right = room);
                AllRooms.Where(i => i.Up == linkedRoom).ToList().ForEach(i => i.Up = room);
                AllRooms.Where(i => i.Down == linkedRoom).ToList().ForEach(i => i.Down = room);

                //remove the linked room from the rooms pool
                roomsToRemove.Add(linkedRoom);
            }
        }
        AllRooms = AllRooms.Except(roomsToRemove).ToList();
    }

    public void CreateTree(bool removeTbird)
    {
        foreach (Room r in AllRooms)
        {
            if (rooms.ContainsKey(r.Map * 4))
            {
                rooms[r.Map * 4].Add(r);
            }
            else
            {
                List<Room> l = new List<Room> { r };
                rooms.Add(r.Map * 4, l);
            }
        }
        foreach (Room r in AllRooms)
        {
            if (r.Left == null && r.HasLeftExit)
            {
                List<Room> l = rooms[r.Connections[0] & 0xFC];
                foreach (Room r2 in l)
                {
                    if ((r2.Connections[3] & 0xFC) / 4 == r.Map)
                    {
                        r.Left = r2;
                    }
                }
            }

            if (r.Right == null && r.HasRightExit)
            {
                List<Room> l = rooms[r.Connections[3] & 0xFC];
                foreach (Room r2 in l)
                {
                    if ((r2.Connections[0] & 0xFC) / 4 == r.Map)
                    {
                        r.Right = r2;
                    }
                }
            }

            if (r.Up == null && r.HasUpExit)
            {
                List<Room> l = rooms[r.Connections[2] & 0xFC];
                foreach (Room r2 in l)
                {
                    if ((r2.Connections[1] & 0xFC) / 4 == r.Map)
                    {
                        r.Up = r2;
                    }
                    else if (r2.Map == (r.Connections[2] & 0xFC) / 4 && r2.IsDropZone)
                    {
                        r.Up = r2;
                    }
                }
            }

            if (r.Down == null && r.HasDownExit)
            {
                List<Room> l = rooms[r.Connections[1] & 0xFC];
                foreach (Room r2 in l)
                {
                    if ((r2.Connections[2] & 0xFC) / 4 == r.Map)
                    {
                        r.Down = r2;
                    }
                    else if (r2.Map == (r.Connections[1] & 0xFC) / 4 && r2.IsDropZone)
                    {
                        r.Down = r2;
                    }
                }
            }
            if ((r.Connections[2] & 0xFC) == 0
                && (Entrance!.Connections[1] & 0xFC) / 4 == r.Map)
            {
                r.Up = Entrance;
            }
        }
        if (removeTbird)
        {
            if (TbirdRoom!.Left == null || TbirdRoom.Right == null)
            {
                throw new Exception("Invalid vanilla tbird room");
            }
            TbirdRoom.Left.Connections[3] = TbirdRoom.Connections[3];
            TbirdRoom.Right.Connections[0] = TbirdRoom.Connections[0];
            TbirdRoom.Left.Right = TbirdRoom.Right;
            TbirdRoom.Right.Left = TbirdRoom.Left;
            //leftExits.Remove(Tbird);
            //rightExits.Remove(Tbird);
            AllRooms.Remove(TbirdRoom);
        }
    }

    /// Only used by Vanilla & Vanilla Shuffled generators
    public void Shorten(Random random, int roomCount)
    {
        ValidateRoomConnections();
        int numRooms = AllRooms.Count;

        int rooms = numRooms;
        int tries = 0;
        while (rooms > roomCount && tries < 1000)
        {
            //remove rooms without bias
            //don't remove important rooms
            Room remove = AllRooms.Where(i => !i.IsEntrance
                && !i.HasItem
                && !i.IsBossRoom
                && i.Boss != Boss.THUNDERBIRD
                && !i.HasDrop).ToArray().Sample(random)!;

            bool hasRight = remove.Right != null;
            bool hasLeft = remove.Left != null;
            bool hasUp = remove.Up != null;
            bool hasDown = remove.Down != null;

            if (remove.CountExits() != 2)
            {
                tries++;
                continue;
            }
            //Left + Right
            else if (hasLeft && hasRight)
            {
                if (AllRooms.Any(i => i.Down == remove))
                {
                    tries++;
                    continue;
                }
                remove.Left!.Right = remove.Right;
                remove.Right!.Left = remove.Left;
                rooms--;
                AllRooms.Remove(remove);
                tries = 0;
                //ValidateRoomConnections();
                continue;
            }
            //Up + Down
            else if (hasUp && hasDown)
            {
                if (remove.Up == null || remove.Up.HasDrop != remove.HasDrop)
                {
                    tries++;
                    continue;
                }
                remove.Up!.Down = remove.Down;
                remove.Down!.Up = remove.Up;
                rooms--;
                AllRooms.Remove(remove);
                tries = 0;
                //ValidateRoomConnections();
                continue;
            }

            //In angled pairs, we could remove the vertically or horizonally oriented room. In order to prevent 
            //a directional bias in shortening, only attempt a random direction each time
            bool removeVerticalRoom = random.Next(2) == 0;

            //If the room is an angled room, we can only remove it as a pair with one of its adjacent rooms.
            //example, if this is left + down, remove this, and the room on the left, and connect the room above the
            //left room to the room below this one (only if the room on the left has a room above it).
            //each such angle has 2 cases to remove the paired room at each end.
            if (hasDown)
            {
                //DOWN + LEFT
                if (hasLeft)
                {
                    //also remove the left room
                    if (!removeVerticalRoom
                        && remove.Left?.Up != null
                        && remove.Left.CountExits() == 2
                        && !AllRooms.Any(i => i.Up == remove)
                        && remove.Left.Up.HasDrop == remove.HasDrop)
                    {
                        remove.Left!.Up!.Down = remove.Down;
                        remove.Down!.Up = remove.Left.Up;

                        AllRooms.Remove(remove);
                        AllRooms.Remove(remove.Left);
                        rooms -= 2;
                        tries = 0;
                        //ValidateRoomConnections();
                    }
                    //also remove the down room
                    else if (removeVerticalRoom
                        && remove.Down?.Right != null
                        && !AllRooms.Any(i => i.Down == remove)
                        && remove.Down.CountExits() == 2)
                    {
                        remove.Down!.Right!.Left = remove.Left;
                        remove.Left!.Right = remove.Down.Right;

                        AllRooms.Remove(remove);
                        AllRooms.Remove(remove.Down);
                        rooms -= 2;
                        tries = 0;
                        //ValidateRoomConnections();
                    }
                    else
                    {
                        tries++;
                    }
                }
                //DOWN + RIGHT
                else
                {
                    //also remove the right room
                    if (!removeVerticalRoom
                        && remove.Right?.Up != null
                        && remove.Right.CountExits() == 2
                        && !AllRooms.Any(i => i.Up == remove)
                        && remove.Right.Up.HasDrop == remove.HasDrop)
                    {
                        remove.Right.Up.Down = remove.Down;
                        remove.Down!.Up = remove.Right.Up;

                        AllRooms.Remove(remove);
                        AllRooms.Remove(remove.Right);
                        rooms -= 2;
                        tries = 0;
                        //ValidateRoomConnections();
                    }
                    //also remove the down room
                    else if (removeVerticalRoom
                        && remove.Down?.Left != null
                        && !AllRooms.Any(i => i.Down == remove)
                        && remove.Down.CountExits() == 2)
                    {
                        remove.Down!.Left!.Right = remove.Right;
                        remove.Right!.Left = remove.Down.Left;

                        AllRooms.Remove(remove);
                        AllRooms.Remove(remove.Down);
                        rooms -= 2;
                        tries = 0;
                        //ValidateRoomConnections();
                    }
                    else
                    {
                        tries++;
                    }

                }
            }
            else
            {
                //UP + LEFT
                if (hasLeft)
                {
                    //Also remove left
                    if (!removeVerticalRoom
                        && remove.Left!.Down != null
                        && remove.Left.CountExits() == 2
                        && remove.Left.HasDrop == remove.Up!.HasDrop
                        && AllRooms.All(i => i.Up != remove.Left))
                    {
                        remove.Left!.Down!.Up = remove.Up;
                        remove.Up!.Down = remove.Left.Down;

                        AllRooms.Remove(remove);
                        AllRooms.Remove(remove.Left);

                        rooms -= 2;
                        tries = 0;
                        //ValidateRoomConnections();
                    }
                    //Also remove up
                    else if (removeVerticalRoom
                        && remove.Up!.Right != null
                        && AllRooms.All(i => i.Up != remove)
                        && remove.Up.CountExits() == 2)
                    {
                        remove.Up.Right.Left = remove.Left;
                        remove.Left!.Right = remove.Up.Right;

                        AllRooms.Remove(remove);
                        AllRooms.Remove(remove.Up);

                        rooms -= 2;
                        tries = 0;
                        //ValidateRoomConnections();
                    }
                    else
                    {
                        tries++;
                    }
                }
                //UP + RIGHT
                else
                {
                    //Also remove right
                    if (!removeVerticalRoom
                        && remove.Right!.Down != null
                        && remove.Right.CountExits() == 2
                        && remove.Right.HasDrop == remove.Up!.HasDrop
                        && AllRooms.All(i => i.Up != remove.Right))
                    {
                        remove.Right!.Down!.Up = remove.Up;
                        remove.Up!.Down = remove.Right.Down;

                        AllRooms.Remove(remove);
                        AllRooms.Remove(remove.Right);

                        rooms -= 2;
                        tries = 0;
                        //ValidateRoomConnections();
                    }
                    //Also remove up
                    else if (removeVerticalRoom
                        && remove.Up!.Left != null
                        && AllRooms.All(i => i.Up != remove)
                        && remove.Up.CountExits() == 2)
                    {
                        remove.Up.Left.Right = remove.Right;
                        remove.Right!.Left = remove.Up.Left;

                        AllRooms.Remove(remove);
                        AllRooms.Remove(remove.Up);

                        rooms -= 2;
                        tries = 0;
                        //ValidateRoomConnections();
                    }
                    else
                    {
                        tries++;
                    }

                }
            }
        }
        logger.Debug("Target: " + roomCount + " Rooms: " + rooms);
    }

    public void RandomizeSmallItems(Random r, bool extraKeys, bool excludeKeys)
    {
        var primaryRooms = AllRooms.Where(room => room.Enabled);
        foreach (Room room in primaryRooms)
        {
            try
            {
                int sideviewIndex = 4; //Header bytes
                while (sideviewIndex < room.SideView.Length)
                {
                    int firstByte = room.SideView[sideviewIndex++];
                    int secondByte = room.SideView[sideviewIndex++];
                    int ypos = (firstByte & 0xF0) >> 4;
                    if (secondByte == 15 && ypos < 13)
                    {
                        int thirdByte = room.SideView[sideviewIndex++];
                        var original = (Collectable)thirdByte;
                        if (!SHUFFLABLE_SMALL_ITEMS.Contains(original) ||
                            excludeKeys && original == Collectable.KEY)
                        {
                            continue;
                        }
                        Collectable newItem;
                        if (extraKeys)
                        {
                            newItem = Collectable.KEY;
                        }
                        else
                        {
                            var weights = excludeKeys ? SmallItemWeightsNoKey : SmallItemWeights;
                            newItem = weights.Next(r);
                        }
                        room.SideView[sideviewIndex - 1] = (byte)newItem;
                    }
                }
            }
            catch (IndexOutOfRangeException)
            {
                logger.Error("Failed to parse sideview: " + Util.ByteArrayToHexString(room.SideView));
            }
        }
    }
    public void ResetRooms()
    {
        foreach (Room r in AllRooms)
        {
            r.IsReachable = false;
            r.IsBeforeTbird = false;
        }
    }

    internal int EnemyBudget(bool shufflePalaceEnemies) =>
        AllRooms.Where(room => room.Enabled).Sum(room => room.EnemyBytesLength(shufflePalaceEnemies));

    public void RandomizeEnemies(RandomizerProperties props, Random r)
    {
        const int duplicateRerollLimit = 100;
        var primaryRooms = AllRooms.Where(room => room.Enabled).ToArray();

        PlaceInitialEnemies();
        if (props.NoDuplicateRooms)
        {
            RerollDuplicateEnemies();
        }

        // Finish duplicate checks before adjusting legacy bytes for the destination.
        // The layout from enemy_shuffle already has the destination's IDs and spawn positions.
        if (PalaceGroup == PalaceGrouping.Palace346)
        {
            AdjustEnemiesForPalace346();
        }

        void PlaceInitialEnemies()
        {
            foreach (Room room in primaryRooms)
            {
                if (room.UsesComplexEnemyShuffle(props.ShufflePalaceEnemies))
                {
                    room.GeneratedEnemies = ShuffleEnemyLayout(room);
                }
                else if (props.ShufflePalaceEnemies)
                {
                    room.GeneratedEnemies = new GeneratedEnemyData(ShuffleLegacyEnemies(room));
                }
                else
                {
                    var enemies = room.Enemies ?? throw new InvalidOperationException($"Room '{room.Name}' has no original enemy data.");
                    room.GeneratedEnemies = new GeneratedEnemyData(enemies);
                }
            }
        }

        GeneratedEnemyData ShuffleEnemyLayout(Room room)
        {
            Room roomForShuffle = room.LinkedRoom == null ? room : room.Merge(room.LinkedRoom);
            return PalaceEnemyShuffler.ShuffleEnemyLayout(
                roomForShuffle, PalaceGroup, props.MixLargeAndSmallEnemies, props.GeneratorsAlwaysMatch, r);
        }

        // Does NOT stop generation even if it fails to set only unique enemy sets for a sideview
        void RerollDuplicateEnemies()
        {
            foreach (Room room in primaryRooms)
            {
                var layout = room.GeneratedEnemies!;
                bool canReroll = layout.UsesComplexShuffle || props.ShufflePalaceEnemies;
                if (!canReroll) { continue; }

                for (int attempts = 0; layout.Bytes.Length > 1; attempts++)
                {
                    Room? duplicate = primaryRooms.FirstOrDefault(other => IsDuplicateRoom(room, other, layout.Bytes));
                    // Keep the result once no other room has the same sideview and enemy bytes.
                    if (duplicate == null) { break; }

                    if (attempts == duplicateRerollLimit)
                    {
                        Diag.Trace("palace.enemies", $"Palace {Number} map {room.Map} ({room.Name}) still matches " + $"map {duplicate.Map} ({duplicate.Name}) after {attempts} enemy rerolls.");
                        break;
                    }

                    if (layout.UsesComplexShuffle)
                    {
                        layout = ShuffleEnemyLayout(room);
                    }
                    else
                    {
                        layout = new GeneratedEnemyData(ShuffleLegacyEnemies(room));
                    }
                }

                room.GeneratedEnemies = layout;
            }
        }

        byte[] ShuffleLegacyEnemies(Room room) =>
            PalaceEnemyShuffler.Shuffle(room, props.MixLargeAndSmallEnemies, props.GeneratorsAlwaysMatch, r);

        void AdjustEnemiesForPalace346()
        {
            foreach (Room room in primaryRooms)
            {
                var placed = room.GeneratedEnemies!;
                int? sourcePalaceNumber = room.VanillaPalaceNumber ?? room.TargetPalaceNumber;
                if (placed.UsesComplexShuffle || sourcePalaceNumber == Number)
                {
                    continue;
                }

                room.GeneratedEnemies = new GeneratedEnemyData(
                    PalaceEnemyShuffler.AdjustEnemiesForPalace346(placed.Bytes, room.Boss, props.HardBosses));
            }
        }
    }

    // Duplicate rooms have both matching sideview data and matching enemy bytes.
    private static bool IsDuplicateRoom(Room room, Room other, byte[] enemies) =>
        other != room
        && room.SideView.SequenceEqual(other.SideView)
        && enemies.AsSpan().SequenceEqual(other.GeneratedEnemies!.Bytes);

    public bool CanClearAllRooms(IReadOnlySet<RequirementType> requireables, Collectable palaceItem, bool isMario)
    {
        //If the palace's item can be reached with the current items, it can be used to clear the rest of the palace.
        RequirementType? palaceItemRequirement = palaceItem.AsRequirement();
        if (palaceItemRequirement != null)
        {
            //We only care if we can reach _an_ item room because if we have more than one but vanilla items
            //the shuffle will eventually put the item into the reachable place.
            if (CanReachAnItemRoom(requireables))
            {
                HashSet<RequirementType> palaceRequireables = [.. requireables, palaceItemRequirement.Value];
                requireables = palaceRequireables;
            }
            else
            {
                Diag.Trace("palace.validation", $"palace={Number} failed check=item-unreachable item={palaceItem}");
                return false;
            }
        }

        IEnumerable<Room> unclearableRooms = AllRooms.Where(i => !i.GetEffectiveRequirements(isMario).AreSatisfiedBy(requireables, RequirementTarget.EXIT));
        Diag.Trace("palace.validation.rooms", $"palace={Number} item={palaceItem} unclearable=[{string.Join(",", unclearableRooms.Select(room => room.Map))}]");
        return !unclearableRooms.Any();
    }

    public bool HasDisallowedDrop(bool palacesContinueAfterBoss, PalaceDropStyle dropStyle, Random r)
    {
        if (dropStyle == PalaceDropStyle.ANYTHING_GOES)
        {
            return false;
        }

        PalaceDropStyle effectiveDropStyle;
        if (dropStyle == PalaceDropStyle.RANDOM)
        {
            effectiveDropStyle = r.NextDouble() < DROPS_CAN_LEAD_TO_BOSS_CHANCE ? PalaceDropStyle.ANY_EXIT : PalaceDropStyle.ENTRANCE;
        }
        else
        {
            effectiveDropStyle = dropStyle;
        }
        //get a list of effective drop zones in the palace
        List<Room> dropZonesToCheck = [];
        foreach (Room room in AllRooms.Where(i => i.HasDrop))
        {
            if (room.Down == null) { return true; }
            if (!room.Down.HasDrop)
            {
                dropZonesToCheck.Add(room.Down);
            }
        }

        foreach (Room initialDropZone in dropZonesToCheck)
        {
            Stack<Room> pendingRooms = [];
            pendingRooms.Push(initialDropZone);
            HashSet<Room> coveredRooms = [];
            bool found = false;

            while (pendingRooms.Count > 0)
            {
                Room room = pendingRooms.Pop();
                //if you find the entrance, or a boss room that does't continue, and boss drops are allowed, remove and continue
                if (room == Entrance || (room.IsBossRoom && !palacesContinueAfterBoss && effectiveDropStyle == PalaceDropStyle.ANY_EXIT))
                {
                    found = true;
                    break;
                }

                if (!coveredRooms.Add(room))
                {
                    continue;
                }

                //explore rooms
                if (room.Left != null && !coveredRooms.Contains(room.Left))
                {
                    pendingRooms.Push(room.Left);
                }
                if (room.Right != null && !coveredRooms.Contains(room.Right))
                {
                    pendingRooms.Push(room.Right);
                }
                if (room.Up != null && !coveredRooms.Contains(room.Up))
                {
                    pendingRooms.Push(room.Up);
                }
                if (room.Down != null && !coveredRooms.Contains(room.Down))
                {
                    pendingRooms.Push(room.Down);
                }
            }
            //if the exploration list runs out, we couldn't find the exit, so the drop is isolated.
            if (!found)
            {
                return true;
            }
        }
        return false;
    }

    public bool CanReachAnItemRoom(IReadOnlySet<RequirementType> requireables)
    {
        var entrance = AllRooms.First(i => i.IsEntrance);
        Queue<(Direction, Room)> pendingRooms = new([(Direction.WEST, entrance)]);
        HashSet<(Direction, Room)> coveredRooms = new(new RoomTupleComparer<Direction>());

        while (pendingRooms.Count > 0)
        {
            var t = pendingRooms.Dequeue();
            (Direction enterFrom, Room room) = t;
            if (coveredRooms.Contains(t))
            {
                continue;
            }
            if (ItemRooms.Contains(room) && room.LinkRequirements.AreSatisfiedBy(requireables, RequirementTarget.ITEM, enterFrom: enterFrom))
            {
                Diag.Trace("palace.validation.bfs", $"palace={Number} event=item-room map={room.Map} covered={coveredRooms.Count} requireables=[{string.Join(",", requireables.Order())}]");
                return true;
            }
            coveredRooms.Add(t);
            foreach (var (exitTo, neighborEnterFrom, neighbor) in room.Exits())
            {
                if (room.LinkRequirements.AreSatisfiedBy(requireables, RequirementTarget.EXIT, enterFrom: enterFrom, exitTo: exitTo))
                {
                    pendingRooms.Enqueue((neighborEnterFrom, neighbor));
                }
            }
        }

        Diag.Trace("palace.validation.bfs", $"palace={Number} failed check=item-room covered={coveredRooms.Select(state => state.Item2).Distinct(ReferenceEqualityComparer.Instance).Count()}/{AllRooms.Count} states={coveredRooms.Count} itemRooms=[{string.Join(",", ItemRooms.Select(room => room.Map))}] requireables=[{string.Join(",", requireables.Order())}]");
        return false;
    }

#if Z2R_DIAGNOSTICS
    private long itemBfsCalls;
    private long itemBfsDequeues;
#endif

    /// <summary>
    /// Returns a new list of collectables obtainable inside the palace from its entrance,
    /// given the initial requirements and key logic. Includes one entry per reachable item room
    /// in discovery order, preserving duplicate collectables.
    /// </summary>
    /// <param name="props">Resolved randomizer properties used for palace key logic.</param>
    /// <param name="initialRequireables">The requirements satisfied on entry to the palace.</param>
    /// <param name="shufflableItemsOnly">Whether to return an empty list for a palace with fixed items.</param>
    public List<Collectable> GetGettableItems(RandomizerProperties props, IReadOnlyCollection<RequirementType> initialRequireables, bool shufflableItemsOnly)
    {
#if Z2R_DIAGNOSTICS
        long call = ++itemBfsCalls;
        long dequeues = 0;
        if (Diag.IsSample(call))
            Diag.Trace("palace.bfs", $"attempt={call} event=begin palace={Number} shufflableOnly={shufflableItemsOnly} requireables=[{string.Join(",", initialRequireables.Order())}]");
#endif
        if (shufflableItemsOnly && !PalaceItemsAreShufflable)
        {
#if Z2R_DIAGNOSTICS
            Diag.Retry("palace.bfs", call, $"event=skip palace={Number} reason=fixed-items");
#endif
            return [];
        }
        HashSet<RequirementType> requireables = [.. initialRequireables];
        if (props.KeyLogic == KeyLogicOption.KEYS_PER_PALACE_SOLVABLE)
        {
            if (props.RequiresSmallKeyValidation(Number))
            {
                if (!KeyLogicSolved)
                {
                    throw new Exception("Key logic granted all requireables should have been solved at this point");
                }
                if (!SolveKeyLogic(initialRequireables, !props.BossItem, 0, false, null))
                {
                    return [];
                }
            }
            // Palace is key-solvable; add KEY to requireables.
            // If BlockersAnywhere is off, P6 location has MAGIC_KEY in AccessRequirements.
            // GP is not covered by key logic. (Rooms with required locked doors are removed from the pool.)
            requireables.Add(RequirementType.KEY);
        }
        var entrance = AllRooms.First(i => i.IsEntrance);
        Queue<(Direction, Room)> pendingRooms = new([(Direction.WEST, entrance)]);
        HashSet<(Direction, Room)> coveredRooms = new(new RoomTupleComparer<Direction>());
        HashSet<Collectable> previousGettableItems = [];
        HashSet<Collectable> gettableItems = [];

        HashSet<Room> reachedItemRooms = [];
        List<Collectable> gettableItemList = [];

        do
        {
            previousGettableItems = gettableItems;
            while (pendingRooms.Count > 0)
            {
#if Z2R_DIAGNOSTICS
                dequeues++;
                itemBfsDequeues++;
                if ((Diag.IsSample(call) || dequeues >= 1000) && Diag.IsSample(dequeues))
                    Diag.Trace("palace.bfs.loop", $"palace={Number} call={call} dequeues={dequeues} pending={pendingRooms.Count} covered={coveredRooms.Count}");
#endif
                var t = pendingRooms.Dequeue();
                (Direction enterFrom, Room room) = t;
                if (coveredRooms.Contains(t))
                {
                    continue;
                }
                if (ItemRooms.Contains(room) && room.LinkRequirements.AreSatisfiedBy(requireables, RequirementTarget.ITEM, enterFrom: enterFrom))
                {
                    if (room.Collectable == null)
                    {
                        throw new Exception("Unable to assess gettability of item room with no item");
                    }
                    Collectable roomCollectable = room.Collectable ?? Collectable.DO_NOT_USE;
                    if (reachedItemRooms.Add(room))
                    {
                        gettableItemList.Add(roomCollectable);
                    }
                    if (!gettableItems.Contains(roomCollectable))
                    {
                        gettableItems.Add(roomCollectable);
                        if (roomCollectable.AsRequirement() is { } collectableReq)
                        {
                            requireables.Add(collectableReq);
                        }
                    }
                }
                coveredRooms.Add(t);
                foreach (var pair in room.PossibleDirections(requireables, enterFrom))
                {
                    pendingRooms.Enqueue(pair);
                }
            }
        } while (gettableItems.Count != previousGettableItems.Count);

#if Z2R_DIAGNOSTICS
        if (Diag.IsSample(call))
            Diag.Trace("palace.bfs", $"event=end palace={Number} call={call} dequeues={dequeues} totalDequeues={itemBfsDequeues} "
                + $"covered={coveredRooms.Select(state => state.Item2).Distinct(ReferenceEqualityComparer.Instance).Count()}/{AllRooms.Count} states={coveredRooms.Count} items=[{string.Join(",", gettableItemList)}] "
                + $"itemRooms=[{string.Join(",", ItemRooms.Select(room => $"{room.Map}:{room.Collectable}:{reachedItemRooms.Contains(room)}"))}]");
#endif
        return gettableItemList;
    }

    /// <summary>
    /// Returns a new list of the collectables present in this palace's item rooms, in
    /// <see cref="ItemRooms"/> order, independent of reachability and preserving duplicates.
    /// Requires every item room to have been assigned a collectable.
    /// </summary>
    /// <exception cref="InvalidOperationException">An item room has no assigned collectable.</exception>
    public List<Collectable> GetAllCollectables()
    {
        return [.. ItemRooms.Select(room => room.Collectable!.Value)];
    }

    /// <summary>
    /// Returns a new list in <see cref="ItemRooms"/> order if palace items are shufflable;
    /// otherwise returns an empty list. All item rooms share the palace's shuffle eligibility.
    /// </summary>
    /// <exception cref="InvalidOperationException">A shufflable item room has no assigned collectable.</exception>
    public List<Collectable> GetShufflableCollectables()
    {
        return PalaceItemsAreShufflable ? GetAllCollectables() : [];
    }

    /// <summary>
    /// Counts allocated item rooms regardless of reachability or whether a collectable has been assigned.
    /// Returns zero for fixed palaces when counting shufflable slots only.
    /// </summary>
    /// <param name="shufflableOnly">Whether to count only shufflable item rooms.</param>
    public int GetCollectableCount(bool shufflableOnly = false)
    {
        return shufflableOnly && !PalaceItemsAreShufflable ? 0 : ItemRooms.Count;
    }

    /// <summary>
    /// Assigns one collectable to each eligible item room, in <see cref="ItemRooms"/> order.
    /// All input is enumerated and the count validated before any rooms are modified.
    /// Palace item shuffle eligibility applies to every item room, so an input must be empty
    /// for a shuffle-only write to a fixed palace.
    /// </summary>
    /// <param name="collectables">Exactly one collectable per eligible item room, in room order.</param>
    /// <param name="shufflableOnly">Whether to restrict the write to shufflable rooms.</param>
    /// <exception cref="ArgumentNullException"><paramref name="collectables"/> is null.</exception>
    /// <exception cref="ArgumentException">The input count does not match the eligible item rooms.</exception>
    public void SetCollectables(IEnumerable<Collectable> collectables, bool shufflableOnly = false)
    {
        ArgumentNullException.ThrowIfNull(collectables);
        List<Collectable> items = [.. collectables];
        int expectedCount = GetCollectableCount(shufflableOnly);
        if (items.Count != expectedCount)
        {
            throw new ArgumentException($"Expected {expectedCount} palace collectables, but received {items.Count}.", nameof(collectables));
        }

        for (int i = 0; i < items.Count; i++)
        {
            ItemRooms[i].Collectable = items[i];
        }
    }

    /// <summary>
    /// Replaces exactly one matching collectable in an eligible item room, regardless of reachability.
    /// Chooses the first matching room in <see cref="ItemRooms"/> order, or a random match if an RNG is supplied.
    /// </summary>
    /// <param name="toReplace">The collectable to find.</param>
    /// <param name="replacement">The collectable to assign.</param>
    /// <param name="r">An optional RNG for choosing among matching rooms.</param>
    /// <param name="shufflableOnly">Whether to exclude palaces with fixed item rooms.</param>
    /// <returns>True if a matching room was found and assigned; false if none matched, without modifying any collectables.</returns>
    public bool ReplaceCollectable(Collectable toReplace, Collectable replacement, Random? r = null, bool shufflableOnly = false)
    {
        if (shufflableOnly && !PalaceItemsAreShufflable)
        {
            return false;
        }

        List<int> replacementIndexCandidates =
            Enumerable.Range(0, ItemRooms.Count)
            .Where(i => ItemRooms[i].Collectable == toReplace).ToList();
        if (replacementIndexCandidates.Count == 0)
        {
            return false;
        }
        if (r != null)
        {
            replacementIndexCandidates.FisherYatesShuffle(r);
        }
        ItemRooms[replacementIndexCandidates[0]].Collectable = replacement;
        return true;
    }

    public void ValidateRoomConnections()
    {
        foreach (Room room in AllRooms)
        {
            //If this room connects to any rooms that aren't in the same palace,
            //or that it knows are invalid, it's probably a bug
            //since we purged all the extraneous vanilla connection data.
            //Remove it. (But also probably freak out)
            if (room.Left != null && (!AllRooms.Contains(room.Left) || !room.HasLeftExit))
            {
                room.Left = null;
                logger.Warn("Invalid Room connection removed");
            }
            if (room.Right != null && (!AllRooms.Contains(room.Right) || !room.HasRightExit))
            {
                room.Right = null;
                logger.Warn("Invalid Room connection removed");
            }
            if (room.Up != null && (!AllRooms.Contains(room.Up) || !room.HasUpExit))
            {
                //This should have been fixed by the palace generation, but it's not going to break anything
                //so don't bother warning
                if (!(room.Up.HasDrop && room.IsDropZone))
                {
                    logger.Warn("Invalid Room connection removed");
                }
                room.Up = null;
            }
            if (room.Down != null && (!AllRooms.Contains(room.Down) || !room.HasDownExit))
            {
                room.Down = null;
                logger.Warn("Invalid Room connection removed");
            }
        }
    }

    public byte AssignMapNumbers(byte currentMap, bool isGP, bool isVanilla, int roomCount, bool removeTbird)
    {
        int startingCurrentMap = currentMap;
        if (!AllRooms.Contains(Entrance!))
        {
            throw new Exception("Palace lost its entrance");
        }
        if (AllRooms.Any(i => i.IsEntrance && i != Entrance))
        {
            throw new Exception("Palace has an extra entrance");
        }
        Entrance!.Map = currentMap++;
        if (BossRoom == null || !AllRooms.Contains(BossRoom))
        {
            throw new Exception("Palace lost its boss room");
        }
        if (AllRooms.Count(i => i.IsBossRoom) > 1)
        {
            throw new Exception("Palace has an extra boss room");
        }
        BossRoom.Map = currentMap++;
        if (isGP && !removeTbird)
        {
            if (TbirdRoom == null || !AllRooms.Contains(TbirdRoom))
            {
                throw new Exception("Palace lost its tbird room");
            }
            if (AllRooms.Count(i => i.Boss == Boss.THUNDERBIRD) > 1)
            {
                throw new Exception("Palace has an extra tbird room");
            }
            TbirdRoom.Map = currentMap++;
        }
        else
        {
            foreach (Room itemRoom in ItemRooms)
            {
                if (!AllRooms.Contains(itemRoom))
                {
                    throw new Exception("Palace lost its item room");
                }
                if (AllRooms.Count(i => i.HasItem) != ItemRooms.Count)
                {
                    throw new Exception("Palace has the wrong number of item rooms");
                }
                itemRoom.Map = currentMap++;
            }
        }
        List<Room> normalRooms = AllRooms.Where(i => i.IsNormalRoom()).ToList();
        foreach (Room room in normalRooms)
        {
            //Only set the room number on the primary room of a linked room pair
            if (room.LinkedRoom == null || room.Enabled)
            {
                room.Map = currentMap++;
            }
        }
        //Linked room secondaries share a map number with their primary
        foreach (Room room in AllRooms.Where(i => i.LinkedRoom != null && !i.Enabled))
        {
            room.Map = room.LinkedRoom!.Map;
        }
        Debug.Assert(currentMap - Entrance!.Map <= roomCount);
        //Debug.Assert(currentMap - startingCurrentMap == roomCount);
        if (currentMap > 63)
        {
            throw new Exception("Map number has exceeded maximum");
        }
        return currentMap;
    }

    public void ReplaceRoom(Room roomToReplace, Room newRoom)
    {
        newRoom.coords = roomToReplace.coords;
        // newRoom.PalaceGroup = roomToReplace.PalaceGroup;

        foreach (Room room in AllRooms.Where(i => i.Left == roomToReplace))
        {
            room.Left = newRoom;
        }
        foreach (Room room in AllRooms.Where(i => i.Down == roomToReplace))
        {
            room.Down = newRoom;
        }
        foreach (Room room in AllRooms.Where(i => i.Up == roomToReplace))
        {
            room.Up = newRoom;
        }
        foreach (Room room in AllRooms.Where(i => i.Right == roomToReplace))
        {
            room.Right = newRoom;
        }

        newRoom.Left = roomToReplace.Left;
        newRoom.Down = roomToReplace.Down;
        newRoom.Up = roomToReplace.Up;
        newRoom.Right = roomToReplace.Right;

        AllRooms.Remove(roomToReplace);
        AllRooms.Add(newRoom);
    }

    /// <summary>
    /// Returns a new list of the default collectables for this palace, with its vanilla item
    /// in the first slot and large bags in additional slots for palaces 1 through 6.
    /// Great Palace has no vanilla collectable and is expected to request zero item rooms.
    /// Does not inspect or modify the currently assigned item rooms.
    /// </summary>
    /// <param name="itemCount">The requested number of item rooms.</param>
    public List<Collectable> GetVanillaCollectables(int itemCount)
    {
        if (itemCount == 0)
        {
            return [];
        }
        List<Collectable>[] vanillaCollectables = [
            [Collectable.CANDLE],
            [Collectable.GLOVE],
            [Collectable.RAFT],
            [Collectable.BOOTS],
            [Collectable.FLUTE],
            [Collectable.CROSS],
            []
        ];
        if (Number > 7 || Number < 1)
        {
            throw new Exception("Invalid palace number");
        }
        List<Collectable> collectables = vanillaCollectables[Number - 1];
        for (int i = 1; i < itemCount; i++)
        {
            collectables.Add(Collectable.LARGE_BAG);
        }
        return collectables;
    }

    public RoomExitType GetCoordinateRoomShape(int x, int y)
    {
        return GetMergedCoordinteRoom(x, y)?.CategorizeExits() ?? RoomExitType.NO_ESCAPE;
    }

    public Room? GetMergedCoordinteRoom(int x, int y)
    {
        List<Room> coordinateRooms = AllRooms.Where(i => i.coords == new Coord(x, y)).ToList();
        if (coordinateRooms.Count == 0)
        {
            return null;
        }
        Room room = coordinateRooms[0];
        if (room.LinkedRoom != null)
        {
            room = room.Merge(room.LinkedRoom);
        }
        for (int i = 1; i < coordinateRooms.Count; i++)
        {
            room = room.Merge(coordinateRooms[i]);
            if (room.LinkedRoom != null)
            {
                room = room.Merge(room.LinkedRoom);
            }
        }
        return room;
    }

    public string GetLayoutDebug(PalaceStyle style = PalaceStyle.VANILLA, bool includeCoordinateGrid = true)
    {
        const int minCoordinate = -20;
        const int maxCoordinate = 20;

        StringBuilder sb = new();
        sb.AppendLine(style.ToString());
        if (!style.IsCoordinateBased())
        {
            return sb.ToString();
        }

        if (includeCoordinateGrid)
        {
            sb.Append("   ");
            for (int x = minCoordinate; x <= maxCoordinate; x++)
            {
                sb.Append(x.ToString().PadLeft(3, ' '));
            }
            sb.Append('\n');
        }

        for (int y = maxCoordinate; y >= minCoordinate; y--)
        {
            List<LayoutCell> row = [];
            for (int x = minCoordinate; x <= maxCoordinate; x++)
            {
                row.Add(GetLayoutCell(GetMergedCoordinteRoom(x, y)));
            }

            sb.Append("   ");
            foreach (LayoutCell cell in row)
            {
                sb.Append(' ').Append(cell.Up).Append(' ');
            }
            sb.Append('\n');

            sb.Append(includeCoordinateGrid ? y.ToString().PadLeft(3, ' ') : "   ");
            foreach (LayoutCell cell in row)
            {
                sb.Append(cell.Left).Append(cell.Symbol).Append(cell.Right);
            }
            sb.Append('\n');

            // A locked drop needs space for both the lock beside the room and
            // the arrow below it. Keep the other connectors aligned in that row.
            bool needsDropRow = row.Any(cell => cell.HasDrop && cell.Down == '#');
            sb.Append("   ");
            foreach (LayoutCell cell in row)
            {
                sb.Append(' ').Append(needsDropRow && cell.Down == 'v' ? '|' : cell.Down).Append(' ');
            }
            sb.Append('\n');
            if (needsDropRow)
            {
                sb.Append("   ");
                foreach (LayoutCell cell in row)
                {
                    char connector = cell.HasDrop ? 'v' : cell.Down == ' ' ? ' ' : '|';
                    sb.Append(' ').Append(connector).Append(' ');
                }
                sb.Append('\n');
            }
        }

        if (includeCoordinateGrid)
        {
            return sb.ToString();
        }

        StringBuilder condensed = new();
        foreach (string line in sb.ToString().Split('\n'))
        {
            if (line.Length == 0 || !string.IsNullOrWhiteSpace(line))
            {
                condensed.AppendLine(line);
            }
        }
        return condensed.ToString();
    }

    /// <summary>The symbols and drop indicator for one cell in the debug layout.</summary>
    private readonly record struct LayoutCell(char Symbol, char Left, char Right, char Up, char Down, bool HasDrop);

    private static LayoutCell GetLayoutCell(Room? room)
    {
        if (room == null)
        {
            return new LayoutCell(' ', ' ', ' ', ' ', ' ', false);
        }

        // A cell can represent several linked rooms. Use each room's own key
        // data and requirements for the exits that belong to it.
        Room[] rooms = GetLayoutRooms(room).ToArray();
        HashSet<Room> lockedRooms = new(rooms.Where(part => part.LockedDoors() > 0), ReferenceEqualityComparer.Instance);

        char ExitSymbol(Direction exitTo, char openSymbol)
        {
            if (!room.HasExitInDirection(exitTo))
            {
                return ' ';
            }

            // A single symbol describes the exit from every entry direction.
            // An entry-specific gate can still leave this exit free from another side.
            bool requiresKey = rooms.Where(part => part.HasExitInDirection(exitTo))
                .All(part => lockedRooms.Contains(part)
                    && DirectionExtensions.CARDINAL_DIRECTIONS.All(enterFrom =>
                        part.LinkRequirements.ExitRequiresKey(enterFrom, exitTo)));
            return requiresKey ? '#' : openSymbol;
        }

        bool hasDrop = room.HasDownExit && room.HasDrop;
        char symbol = room switch
        {
            { IsEntrance: true } => 'E',
            { HasItem: true } => room.LinkedRoomName == null ? 'I' : 'i',
            { IsBossRoom: true } => 'B',
            { Boss: Boss.THUNDERBIRD } => 'T',
            { Boss: not Boss.NONE } => 'b',
            _ when rooms.Any(part => part.CountSmallKeys() > 0) => 'K',
            _ => room.LinkedRoomName == null ? 'X' : 'x'
        };

        return new LayoutCell(symbol,
            ExitSymbol(Direction.WEST, '-'),
            ExitSymbol(Direction.EAST, '-'),
            ExitSymbol(Direction.NORTH, '|'),
            ExitSymbol(Direction.SOUTH, hasDrop ? 'v' : '|'),
            hasDrop);
    }

    private static IEnumerable<Room> GetLayoutRooms(Room room)
    {
        if (room.MergedPrimary is { } primary && room.MergedSecondary is { } secondary)
        {
            foreach (Room part in GetLayoutRooms(primary))
            {
                yield return part;
            }
            foreach (Room part in GetLayoutRooms(secondary))
            {
                yield return part;
            }
        }
        else
        {
            yield return room;
        }
    }
}
