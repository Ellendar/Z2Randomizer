using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Z2Randomizer.RandomizerCore.Sidescroll.Palace;

namespace Z2Randomizer.RandomizerCore.Sidescroll.Room;

/// <summary>
/// Builds and maintains the room candidates for a palace, including linked rooms
/// and fallback (stub) rooms.
/// </summary>
public class RoomPool
{
    public List<Room> NormalRooms { get; protected set; } = [];
    public List<Room> Entrances { get; protected set; } = [];
    public List<Room> BossRooms { get; protected set; } = [];
    public List<Room> TbirdRooms { get; protected set; } = [];
    public List<Room> ItemRooms { get; protected set; } = [];
    public Room VanillaBossRoom { get; protected set; } = null!;
    public Dictionary<string, Room> LinkedRooms { get; } = [];
    public Dictionary<Direction, TableWeightedRandom<Room>> ItemRoomsByDirection { get; protected set; } = [];
    /// keeping this private so callers do not access the keys in non-deterministic ways
    private Dictionary<RoomExitType, List<Room>> ItemRoomsByShape { get; set; } = [];
    public Dictionary<RoomExitType, Room> DefaultStubsByDirection { get; protected set; } = [];
    public Room DefaultUpEntrance { get; protected set; } = null!;
    public Room DefaultDownBossRoom { get; protected set; } = null!;

    protected RoomPool() { }

    protected static readonly IEqualityComparer<byte[]> byteArrayEqualityComparer = new Util.StandardByteArrayEqualityComparer();

    public RoomPool(PalaceRooms palaceRooms, int palaceNumber, RandomizerProperties props, RoomPoolSpec roomPoolSpec)
    {
        var roomsForPalace = palaceRooms.CopyRoomsEligibleForPalace(palaceNumber);
        PalaceStyle palaceStyle = props.PalaceStyles[palaceNumber - 1];
        var allRooms = GatherRoomsFromSpec(palaceRooms, roomsForPalace, roomPoolSpec, palaceNumber, palaceStyle);
        ApplyRoomPoolExclusions(allRooms, roomPoolSpec, palaceNumber, palaceStyle);
        BuildPool(allRooms, roomsForPalace, palaceNumber, props);
    }

    public RoomPool(PalaceRooms palaceRooms, int palaceNumber, RandomizerProperties props)
    {
        var allRooms = GatherRoomsFromProps(palaceRooms, palaceNumber, props);
        ApplyPropertyExclusions(allRooms, props);
        BuildPool(allRooms, palaceRooms, palaceNumber, props);
    }

    private void BuildPool(List<Room> rooms, PalaceRooms palaceRooms, int palaceNumber, RandomizerProperties props)
    {
        // Incompatible entries cannot enter the pool or remove their override targets.
        rooms.RemoveAll(room => !palaceRooms.GetPrimaryRoom(room).InPoolForPalace(palaceNumber));
        // Remove the targets of all selected overrides before filtering out disabled rooms.
        var overriddenNames = rooms.Select(room => room.Overrides).OfType<string>().ToHashSet(StringComparer.Ordinal);
        rooms.RemoveAll(room => !room.Enabled || UsesOverriddenRoom(room));
        GatherLinkedRooms(rooms, palaceRooms);
        SplitRooms(rooms);
        FinalizePool(palaceRooms.BundledRooms, palaceNumber, GetBlockedRoomPredicate(palaceNumber, props), UsesOverriddenRoom);

        bool UsesOverriddenRoom(Room room) => overriddenNames.Contains(room.Name) ||
            (room.LinkedRoomName is { } name && overriddenNames.Contains(name));
    }

    static List<Room> GatherRoomsFromSpec(PalaceRooms sourceRooms, PalaceRooms roomsForPalace, RoomPoolSpec roomPoolSpec, int palaceNumber, PalaceStyle palaceStyle)
    {
        var roomList = new List<Room>();

        // When several rules specify an override, the last one wins in this order: group → author → tag → room-by-name.
        ApplySelectorRules(roomPoolSpec.GroupsInclude, roomPoolSpec.Groups, FindRoomsByGroup);
        ApplySelectorRules(null, roomPoolSpec.Authors?.Where(rule => rule.Enabled), roomsForPalace.PoolEntriesByAuthor);
        ApplySelectorRules(roomPoolSpec.TagsInclude, roomPoolSpec.Tags, roomsForPalace.PoolEntriesByTag);

        foreach (var name in roomPoolSpec.RoomsInclude ?? [])
        {
            if (roomsForPalace.GetRoomByName(name) is { } room) { AddRoomIfEnabledOrOverride(room); }
        }

        foreach (var roomOverride in roomPoolSpec.Rooms ?? [])
        {
            var name = roomOverride.Name;
            Room? room = roomsForPalace.GetRoomByName(name);
            if (room == null)
            {
                if (sourceRooms.GetRoomByName(name) == null)
                {
                    throw new UserFacingException("Custom Room Pool Issue", $"Room with name {name} not found.");
                }
                continue;
            }

            roomOverride.ApplyTo(room);
            AddRoomIfEnabledOrOverride(room);
        }

        return roomList;

        void ApplySelectorRules(IEnumerable<string>? includedNames, IEnumerable<GroupOverride>? rules,
            Func<string, IEnumerable<Room>> findRooms)
        {
            var matchingRules = (rules ?? []).Where(rule => rule.ConditionMatches(palaceNumber, palaceStyle)).ToList();
            var disabledNames = matchingRules.Where(rule => !rule.Enabled).Select(rule => rule.Name);
            foreach (var name in (includedNames ?? []).Except(disabledNames))
            {
                foreach (var room in findRooms(name))
                {
                    AddRoomIfEnabledOrOverride(room);
                }
            }

            foreach (var rule in matchingRules)
            {
                foreach (var room in findRooms(rule.Name))
                {
                    if (rule.Priority is int priority) { room.Priority = priority; }
                    if (rule.Enabled) { AddRoomIfEnabledOrOverride(room); }
                }
            }
        }

        IEnumerable<Room> FindRoomsByGroup(string name)
        {
            if (!Enum.TryParse(name, out RoomGroup group))
            {
                throw new UserFacingException("Custom Room Pool Issue", $"RoomPool spec has unrecognized group: {name}");
            }
            return roomsForPalace.PoolEntriesByGroup(group);
        }

        void AddRoomIfEnabledOrOverride(Room room)
        {
            // Multiple selectors can contribute the same room.
            if ((room.Enabled || room.Overrides != null) && !roomList.Contains(room, ReferenceEqualityComparer.Instance))
            {
                roomList.Add(room);
            }
        }
    }

    static List<Room> GatherRoomsFromProps(PalaceRooms palaceRooms, int palaceNumber, RandomizerProperties props)
    {
        var roomSet = new List<Room>();

        //4.4 GP room pool is too shallow to create proper palaces from right now, so if you pick 4.4 only,
        //GP also has vanilla rooms added.
        bool allowVanilla = props.AllowVanillaRooms
            || (palaceNumber == 7 && !props.AllowVanillaRooms && !props.AllowV4Rooms && props.AllowV5_0Rooms);

        if (allowVanilla)
        {
            AddGroup(roomSet, palaceRooms, RoomGroup.VANILLA);
        }

        if (props.AllowV4Rooms)
        {
            AddGroup(roomSet, palaceRooms, RoomGroup.V4_0);
        }

        if (props.AllowV5_0Rooms)
        {
            AddGroup(roomSet, palaceRooms, RoomGroup.V5_0);
        }

        return roomSet.ToList();
    }

    private static void AddGroup(List<Room> roomList, PalaceRooms palaceRooms, RoomGroup group)
    {
        // a room can only belong to one group and groups are added first, so we don't need to check contains
        foreach (var room in palaceRooms.PoolEntriesByGroup(group))
        {
            roomList.Add(room);
        }
    }

    private void ApplyRoomPoolExclusions(List<Room> allRooms, RoomPoolSpec roomPoolSpec, int palaceNumber, PalaceStyle palaceStyle)
    {
        var tagsExclude = (roomPoolSpec.TagsExclude ?? [])
            .Except((roomPoolSpec.Tags ?? []).Where(t => t.Enabled && t.ConditionMatches(palaceNumber, palaceStyle)).Select(t => t.Name))
            .Concat((roomPoolSpec.Tags ?? []).Where(t => !t.Enabled && t.ConditionMatches(palaceNumber, palaceStyle)).Select(t => t.Name))
            .Distinct().ToList();

        foreach (var tag in tagsExclude)
        {
            allRooms.RemoveAll(r => r.HasTag(tag));
        }

        foreach (var name in roomPoolSpec.RoomsExclude ?? [])
        {
            allRooms.RemoveAll(r => r.Name == name);
        }
    }

    private void ApplyPropertyExclusions(List<Room> allRooms, RandomizerProperties props)
    {
        if (props.RemoveLongDeadEnds)
        {
            allRooms.RemoveAll(r => r.HasTag("LongDeadEnd"));
        }

        if (!props.IncludeExpertRooms)
        {
            allRooms.RemoveAll(r => r.HasTag("Expert"));
        }
    }

    private void SplitRooms(List<Room> allRooms)
    {
        foreach (var room in allRooms)
        {
            if (room.IsEntrance)
            {
                Entrances.Add(room);
            }
            else if (room.HasItem)
            {
                ItemRooms.Add(room);
            }
            else if (room.IsBossRoom)
            {
                BossRooms.Add(room);
            }
            else if (room.Boss == Boss.THUNDERBIRD)
            {
                TbirdRooms.Add(room);
            }
            else
            {
                NormalRooms.Add(room);
            }
        }
    }

    private void GatherLinkedRooms(List<Room> allRooms, PalaceRooms palaceRooms)
    {
        foreach (var room in allRooms)
        {
            if (room.Enabled && palaceRooms.GetLinkedRoom(room) is { } linkedRoom)
            {
                LinkedRooms[linkedRoom.Name] = linkedRoom;
                LinkedRooms[room.Name] = room;
            }
        }
    }

    /// Initializes a new <see cref="RoomPool"/> by copying an existing instance.
    /// Collections are shallow-cloned. Contained <see cref="Room"/> objects are
    /// shared between instances.
    public RoomPool(RoomPool target)
    {
        NormalRooms.AddRange(target.NormalRooms);
        Entrances.AddRange(target.Entrances);
        BossRooms.AddRange(target.BossRooms);
        TbirdRooms.AddRange(target.TbirdRooms);
        ItemRooms.AddRange(target.ItemRooms);

        VanillaBossRoom = target.VanillaBossRoom;
        DefaultUpEntrance = target.DefaultUpEntrance;
        DefaultDownBossRoom = target.DefaultDownBossRoom;

        foreach (var pair in target.LinkedRooms)
        {
            LinkedRooms.Add(pair.Key, pair.Value);
        }
        foreach (var pair in target.ItemRoomsByDirection)
        {
            ItemRoomsByDirection[pair.Key] = (TableWeightedRandom<Room>)pair.Value.Clone();
        }
        foreach (var pair in target.ItemRoomsByShape)
        {
            ItemRoomsByShape[pair.Key] = [.. pair.Value];
        }
        foreach (var pair in target.DefaultStubsByDirection)
        {
            DefaultStubsByDirection.Add(pair.Key, pair.Value);
        }
    }

    private static Predicate<Room> GetBlockedRoomPredicate(int palaceNumber, RandomizerProperties props)
    {
        var palaceBlockers = !props.BlockersAnywhere ? Palaces.ALLOWED_BLOCKERS_BY_PALACE[palaceNumber - 1] : Palaces.ALL_PALACE_ALLOWED_BLOCKERS;
        HashSet<RequirementType> allowedBlockers = [.. palaceBlockers];
        foreach (Collectable removed in props.RemoveItems)
        {
            if (removed.AsRequirement() is RequirementType requirement)
            {
                Debug.Assert(requirement is not RequirementType.KEY); // Magic Key should be its own RequirementType
                allowedBlockers.Remove(requirement);
            }
        }
        if (!props.ReplaceFireWithDash)
        {
            allowedBlockers.Remove(RequirementType.DASH);
        }
        if (props.KeyLogic is KeyLogicOption.KEYS_PER_PALACE_SOLVABLE && palaceNumber == 7)
        {
            allowedBlockers.Remove(RequirementType.KEY);
        }
        return room => !room.GetEffectiveRequirements(props.MarioMode).AreSatisfiedBy(allowedBlockers);
    }

    private void FinalizePool(PalaceRooms roomsForDefaults, int palaceNumber, Predicate<Room> isBlocked, Predicate<Room> isOverridden)
    {
        var stubs = roomsForDefaults.RoomsByGroup(RoomGroup.STUBS)
            .Where(stub => CanUseFallback(stub) && stub.IsNormalRoom());
        foreach (Room stub in stubs)
        {
            stub.IsStub = true;
            // The room data determines the exit shape and whether it is available for this palace.
            var exitType = stub.CategorizeExits();
            if (RoomExitTypeExtensions.DEADENDS.Contains(exitType))
            {
                DefaultStubsByDirection.TryAdd(exitType, stub);
            }
        }

        foreach (var direction in DirectionExtensions.ITEM_ROOM_ORIENTATIONS)
        {
            var weightedRooms = ItemRooms
                .Where(room => room.HasExitInDirection(direction))
                .Select(room => (room, 5 - RoomExitCount(room))) // (room, weight) pair where weight is higher with less exits
                .ToList();

            if (weightedRooms.Count > 0)
            {
                ItemRoomsByDirection[direction] = new TableWeightedRandom<Room>(weightedRooms);
            }
        }

        var exitTypes = ItemRooms.Select(r => r.CategorizeExits()).Distinct();
        if (palaceNumber != 7 && exitTypes.Count() < 1)
        {
            throw new UserFacingException("Incomplete Room Pool", "Room pool has no item rooms.");
        }
        foreach (var shape in exitTypes)
        {
            var shapeRooms = ItemRooms.Where(r => r.CategorizeExits() == shape).ToList();
            var ls = ItemRoomsByShape.GetValueOrDefault(shape, []);
            ls.AddRange(shapeRooms);
            ItemRoomsByShape[shape] = ls;
        }

        // this should probably be done per-room before creating the collections above instead of rebuilding the lists after
        var linkedRoomShapes = ItemRoomsByShape
            .SelectMany(pair => pair.Value, (shape, room) => (shape, room))
            .Where(r => r.room.LinkedRoomName != null)
            .Select(r => (GetMergedExitType(r.room), r.room))
            .ToList();

        foreach ((RoomExitType newShape, Room room) in linkedRoomShapes)
        {
            var originalShape = room.CategorizeExits();
            ItemRoomsByShape[originalShape].Remove(room);
            var ls = ItemRoomsByShape.GetValueOrDefault(newShape, []);
            ls.Add(room);
            ItemRoomsByShape[newShape] = ls;
        }

        if (Entrances.Count == 0)
        {
            Entrances.AddRange(roomsForDefaults.Entrances(RoomGroup.VANILLA)
                .Where(room => CanUseFallback(room) && room.TargetPalaceNumber == palaceNumber));
            if (Entrances.Count == 0)
            {
                throw new UserFacingException("Incomplete Room Pool", "Room pool has no entrance rooms.");
            }
        }

        VanillaBossRoom = roomsForDefaults.VanillaBossRoom(palaceNumber);
        if (BossRooms.Count == 0)
        {
            if (VanillaBossRoom == null || !CanUseFallback(VanillaBossRoom))
            {
                throw new UserFacingException("Incomplete Room Pool", "Room pool has no boss rooms.");
            }
            BossRooms.Add(VanillaBossRoom);
        }

        DefaultUpEntrance = roomsForDefaults.Entrances(RoomGroup.V5_0)
            .FirstOrDefault(i => CanUseFallback(i) && i.IsEntrance && i.CategorizeExits() == RoomExitType.DEADEND_EXIT_UP && i.TargetPalaceNumber == palaceNumber)!;

        DefaultDownBossRoom = roomsForDefaults.BossRooms(RoomGroup.V4_0)
            .FirstOrDefault(i => CanUseFallback(i) && i.CategorizeExits() == RoomExitType.DEADEND_EXIT_DOWN
                      && (palaceNumber >= 6 ? i.TargetPalaceNumber == palaceNumber : i.TargetPalaceNumber == null))!;

        RemoveRooms(isBlocked);

        bool CanUseFallback(Room room) => room.Enabled && !isOverridden(room) &&
            room.InPoolForPalace(palaceNumber);
    }

    static int RoomExitCount(Room room)
    {
        bool[] exits = [room.HasUpExit, room.HasDownExit, room.HasLeftExit, room.HasRightExit, room.IsDropZone];
        return exits.Count(i => i);
    }

    public IEnumerable<RoomExitType> GetItemRoomShapes()
    {
        var keys = ItemRoomsByShape.Keys;
        // workaround for our map type not having a deterministic order
        return RoomExitTypeExtensions.ALL.Where(keys.Contains);
    }

    public List<Room> GetItemRoomsForShape(RoomExitType itemRoomExitType)
    {
        return ItemRoomsByShape.GetValueOrDefault(itemRoomExitType, []);
    }

    public void RemoveDuplicates(RandomizerProperties props, Room roomThatWasUsed)
    {
        //Default stubs are used when no deadend rooms of that direction exist. They are always allowed to
        //be duplicates and should never be removed from the pool.
        if (DefaultStubsByDirection.TryGetValue(roomThatWasUsed.CategorizeExits(), out Room? directionStub))
        {
            if (directionStub == roomThatWasUsed)
            {
                return;
            }
        }

        if (props.NoDuplicateRoomsBySideview)
        {
            var dupeGroup = roomThatWasUsed.DuplicateGroup;
            if (!string.IsNullOrWhiteSpace(dupeGroup))
            {
                RemoveRooms(room => room.DuplicateGroup == dupeGroup);
            }
            else
            {
                var name = roomThatWasUsed.Name;
                RemoveRooms(room => room.Name == name);
            }
            //this logic gets messy with mirrored sideviews (using above solution instead)
            //var sideviewBytes = roomThatWasUsed.SideView;
            //RemoveRooms(room => byteArrayEqualityComparer.Equals(room.SideView, sideviewBytes));
        }
        else if (props.NoDuplicateRooms)
        {
            var name = roomThatWasUsed.Name;
            RemoveRooms(room => room.Name == name);
            //RemoveRoom(roomThatWasUsed);
        }
    }

    public void RemoveRoom(Room room)
    {
        NormalRooms.Remove(room);
        Entrances.Remove(room);
        BossRooms.Remove(room);
        TbirdRooms.Remove(room);
        RemoveFromItemRooms(room);
    }

    public void RemoveRooms(Predicate<Room> removalCondition)
    {
        NormalRooms.RemoveAll(room => RoomMatchesIncludingLinked(room, removalCondition));
        Entrances.RemoveAll(room => RoomMatchesIncludingLinked(room, removalCondition));
        BossRooms.RemoveAll(room => RoomMatchesIncludingLinked(room, removalCondition));
        TbirdRooms.RemoveAll(room => RoomMatchesIncludingLinked(room, removalCondition));
        RemoveFromItemRooms(removalCondition);
    }

    void RemoveFromItemRooms(Room room)
    {
        ItemRooms.Remove(room);

        var directionsToRemove = new List<Direction>();
        foreach (Direction direction in ItemRoomsByDirection.Keys)
        {
            var originalTable = ItemRoomsByDirection[direction];
            var newTable = (TableWeightedRandom<Room>?)originalTable.Subtract(room);
            if (newTable != originalTable)
            {
                if (newTable == null)
                {
                    directionsToRemove.Add(direction);
                }
                else
                {
                    ItemRoomsByDirection[direction] = newTable;
                }
            }
        }

        foreach (var dir in directionsToRemove)
        {
            ItemRoomsByDirection.Remove(dir);
        }

        foreach (var key in ItemRoomsByShape.Keys)
        {
            ItemRoomsByShape[key].Remove(room);
        }
    }

    void RemoveFromItemRooms(Predicate<Room> removalCondition)
    {
        ItemRooms.RemoveAll(room => RoomMatchesIncludingLinked(room, removalCondition));

        var directionsToRemove = new List<Direction>();
        foreach (Direction direction in ItemRoomsByDirection.Keys)
        {
            var originalTable = ItemRoomsByDirection[direction];
            var newTable = originalTable;
            foreach (Room room in originalTable.Keys().ToList())
            {
                if (RoomMatchesIncludingLinked(room, removalCondition))
                {
                    newTable = (TableWeightedRandom<Room>?)newTable?.Subtract(room);
                }
            }
            if (newTable != originalTable)
            {
                if (newTable == null)
                {
                    directionsToRemove.Add(direction);
                }
                else
                {
                    ItemRoomsByDirection[direction] = newTable;
                }
            }
        }

        foreach (var dir in directionsToRemove)
        {
            ItemRoomsByDirection.Remove(dir);
        }

        foreach (var key in ItemRoomsByShape.Keys)
        {
            ItemRoomsByShape[key].RemoveAll(room => RoomMatchesIncludingLinked(room, removalCondition));
        }
    }

    private bool RoomMatchesIncludingLinked(Room room, Predicate<Room> match)
    {
        if (match(room)) { return true; }

        if (room.LinkedRoomName != null)
        {
            if (LinkedRooms.TryGetValue(room.LinkedRoomName, out var linked))
            {
                return match(linked);
            }
            else
            {
                throw new Exception($"Linked room \"{room.LinkedRoomName}\" is referenced but is not in LinkedRooms collection.");
            }
        }

        return false;
    }

    public Dictionary<RoomExitType, List<Room>> CategorizeNormalRoomExits(bool linkRooms = false)
    {
        Dictionary<RoomExitType, List<Room>> categorizedRooms = new Dictionary<RoomExitType, List<Room>>(NormalRooms.Count);
        foreach (Room room in NormalRooms)
        {
            var type = GetMergedExitType(room);
            if (!categorizedRooms.TryGetValue(type, out List<Room>? value))
            {
                value = new List<Room>(NormalRooms.Count);
                categorizedRooms[type] = value;
            }
            value.Add(room);
        }
        return categorizedRooms;
    }

    public RoomExitType GetMergedExitType(Room room)
    {
        var type = room.CategorizeExits();
        if (room.LinkedRoomName != null && LinkedRooms.TryGetValue(room.LinkedRoomName, out var linked))
        {
            type = type.Merge(linked.CategorizeExits());
        }
        return type;
    }

    public List<Room> GetNormalRoomsForExitType(RoomExitType exitType, bool linkRooms = false)
    {
        return NormalRooms.Where(room => GetMergedExitType(room) == exitType).ToList();
    }

    public void RefillNormalRoomsForExitType(RoomPool rooms, RoomExitType exitType)
    {
        var originalRooms = rooms.GetNormalRoomsForExitType(exitType);
        NormalRooms.AddRange(originalRooms);
    }
}
