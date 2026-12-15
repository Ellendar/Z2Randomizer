using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using NLog;
using Z2Randomizer.RandomizerCore.Enemy;
using Z2Randomizer.RandomizerCore.Sidescroll.Palace;

namespace Z2Randomizer.RandomizerCore.Sidescroll.Room;

/// <summary>
/// Stores a palace room definition and its state during generation, including
/// its connections, assigned map, and generated enemies.
/// </summary>
[DebuggerDisplay("{" + nameof(GetDebuggerDisplay) + "(),nq}")]
public class Room : IJsonOnDeserialized, IDeterministicHash
{
    private static readonly Logger logger = LogManager.GetCurrentClassLogger();

    private const int CONFLICT = -100;

    public string Name { get; set; }
    public string Author { get; set; }
    public string? LinkedRoomName { get; set; }
    /// <summary>The exact name of a room excluded when this room is selected for a pool.</summary>
    public string? Overrides { get; set; }
    public string DuplicateGroup { get; set; } = RoomDefinitionFields.DefaultDuplicateGroup;
    public bool Enabled { get; set; } = RoomDefinitionFields.DefaultEnabled;

    /// <summary>The palace restriction for pool selection. Null allows a shared room.</summary>
    public int? TargetPalaceNumber { get; set; }

    /// <summary>The palace in the vanilla ROM that supplies the room data.</summary>
    public int? VanillaPalaceNumber { get; set; }
    // Keep the source ROM index even when the generator assigns the room a new map.
    private byte? vanillaMap;
    public byte? VanillaMap
    {
        get => Group == RoomGroup.VANILLA ? vanillaMap : null;
        set => vanillaMap = value;
    }
    internal PalaceGrouping? VanillaPalaceGroup => PalaceGroupingExtension.FromNumber(VanillaPalaceNumber);

    public RoomGroup Group { get; set; } = RoomDefinitionFields.DefaultGroup;
    public List<string> Tags { get; set; } = [];
    [JsonIgnore] public bool IsStub { get; set; }

    private int? cachedElevatorScreen;

    private byte[] sideView = [];
    [JsonPropertyName("sideview"), JsonConverter(typeof(HexStringConverter))]
    public byte[] SideView
    {
        get => sideView;
        set
        {
            sideView = value;
            cachedElevatorScreen = null;
        }
    }
    [JsonPropertyName("mirrorSideview"), JsonConverter(typeof(HexStringConverter))]
    public byte[]? MirrorSideView { get; set; }

    [JsonConverter(typeof(HexStringConverter))]
    public byte[]? Enemies { get; set; }
    public RoomEnemyLayout? EnemyShuffle { get; set; }
    /// <summary>
    /// Enemy data for the placed room. The palace assigns it during enemy selection for enabled rooms.
    /// </summary>
    internal GeneratedEnemyData? GeneratedEnemies { get; set; }

    internal bool UsesComplexEnemyShuffle(bool shuffleEnemies) =>
        EnemyShuffle != null && (shuffleEnemies || Enemies == null);

    internal int EnemyBytesLength(bool shufflePalaceEnemies) =>
        UsesComplexEnemyShuffle(shufflePalaceEnemies)
        ? 1 + 2 * EnemyShuffle!.MaximumCount
        : Enemies!.Length;

    /// <summary>
    /// Reads the primary room's <see cref="Enemies"/> or returns the fixed enemies
    /// from every <see cref="EnemyShuffle"/> alternative.
    /// </summary>
    internal IEnumerable<EnemyEntry> GetFixedEnemies(bool shuffleEnemies)
    {
        Room primary = PrimaryRoom; // primary room has the enemy data
        if (!primary.UsesComplexEnemyShuffle(shuffleEnemies))
        {
            return new EnemiesEditable(primary.Enemies!).Enemies;
        }

        return primary.EnemyShuffle!.AllEnemySelections()
            .Where(selection => selection.EnemyId.HasValue)
            .Select(selection => new EnemyEntry
            {
                X = selection.X,
                Y = selection.Y,
                IdByte = selection.EnemyId!.Value
            });
    }

    // Open slots carry ROM destinations in vanilla rooms for Palace.CreateTree.
    [JsonConverter(typeof(RoomConnectionConverter))]
    public byte[] Connections { get; set; }

    // Convenient accessor to either the room itself or the primary linked room
    private Room PrimaryRoom => !Enabled && LinkedRoom is { Enabled: true } primary ? primary : this;

    private bool IsSecondarySegment => !Enabled && LinkedRoomName != null;

    /// <summary>The elevator command's page, or -1 if the room has no elevator connection.</summary>
    [JsonIgnore]
    public int ElevatorScreen
    {
        get
        {
            Room primary = PrimaryRoom;
            if (primary != this) { return primary.ElevatorScreen; }

            bool usesElevator = HasUpExit || (HasDownExit && !HasDrop);
            if (!usesElevator && LinkedRoomName == null) { return -1; }

            return cachedElevatorScreen ??= TargetPalaceNumber == 7
                ? FindElevatorScreen<GreatPalaceObject>()
                : FindElevatorScreen<PalaceObject>();
        }
    }
    public bool HasDroppableElevator { get; set; }
    public bool HasDrop { get; set; }
    public bool IsDropZone { get; set; }

    public bool IsEntrance { get; set; }
    public bool HasItem { get; set; }
    // The boss contained in a final boss room, passthrough room, or item room.
    public Boss Boss { get; set; } = RoomDefinitionFields.DefaultBoss;
    //Specifically indicates this is a "boss room" i.e. boss then a gem statue, then an exit.
    public bool IsBossRoom { get; set; }

    [JsonConverter(typeof(ItemPresenceBitsConverter))]
    public byte[] ItemPresenceBits { get; set; } = [RoomDefinitionFields.DefaultItemBits];

    [JsonPropertyName("requirements"), JsonConverter(typeof(RequirementsJsonConverter))]
    public Requirements LinkRequirements { get; set; } = Requirements.NONE;
    private Requirements MarioRequirements { get; set; } = Requirements.NONE;

    public int Priority { get; set; } = RoomDefinitionFields.DefaultPriority;
    public List<string> SuppressWarnings { get; set; } = [];

    // Generation state.
    /// <summary>The palace assigned during generation. Null before placement.</summary>
    [JsonIgnore] public int? FinalPalaceNumber { get; set; }
    [JsonIgnore] public byte Map { get; set; }
    [JsonIgnore] public PalaceGrouping? PalaceGroup => PalaceGroupingExtension.FromNumber(FinalPalaceNumber);
    [JsonIgnore] public Collectable? Collectable { get; set; }

    public Coord coords;
    [JsonIgnore] public bool IsRoot { get; set; }
    [JsonIgnore] public bool IsReachable { get; set; }
    [JsonIgnore] public bool IsBeforeTbird { get; set; }

    [JsonIgnore] public bool HasLeftExit { get; private set; }
    [JsonIgnore] public bool HasDownExit { get; private set; }
    [JsonIgnore] public bool HasUpExit { get; private set; }
    [JsonIgnore] public bool HasRightExit { get; set; }
    [JsonIgnore]
    public bool IsDeadEnd => (HasLeftExit ? 1 : 0) + (HasRightExit ? 1 : 0) + (HasUpExit ? 1 : 0) + (HasDownExit ? 1 : 0) == 1;

    [JsonIgnore] public Room? Left { get; set; }
    [JsonIgnore] public Room? Down { get; set; }
    [JsonIgnore] public Room? Up { get; set; }
    [JsonIgnore] public Room? Right { get; set; }
    [JsonIgnore] public Room? LinkedRoom { get; set; }
    [JsonIgnore] public Room MergedPrimary { get; set; }
    [JsonIgnore] public Room MergedSecondary { get; set; }

    // The generated JSON reader populates fields after construction.
#pragma warning disable CS8618
    public Room() { }

    /// <summary>
    /// Copy the room data and coordinates for use in another pool or layout.
    /// Links between placed rooms are assigned by the palace generator.
    /// </summary>
    public Room(Room room)
    {
        Name = room.Name;
        Author = room.Author;
        LinkedRoomName = room.LinkedRoomName;
        Overrides = room.Overrides;
        DuplicateGroup = room.DuplicateGroup;
        Enabled = room.Enabled;

        TargetPalaceNumber = room.TargetPalaceNumber;
        VanillaPalaceNumber = room.VanillaPalaceNumber;
        vanillaMap = room.vanillaMap;
        Group = room.Group;
        Tags = room.Tags?.ToList() ?? [];

        SideView = room.SideView.ToArray();
        cachedElevatorScreen = room.cachedElevatorScreen;
        MirrorSideView = room.MirrorSideView?.ToArray();
        Enemies = room.Enemies?.ToArray();
        EnemyShuffle = room.EnemyShuffle;

        SetConnections(room.Connections.ToArray());
        HasDroppableElevator = room.HasDroppableElevator;
        HasDrop = room.HasDrop;
        IsDropZone = room.IsDropZone;

        IsEntrance = room.IsEntrance;
        HasItem = room.HasItem;
        Boss = room.Boss;
        IsBossRoom = room.IsBossRoom;
        ItemPresenceBits = room.ItemPresenceBits.ToArray();

        LinkRequirements = room.LinkRequirements;
        MarioRequirements = room.MarioRequirements;
        Priority = room.Priority;
        SuppressWarnings = room.SuppressWarnings?.ToList() ?? [];
        IsStub = room.IsStub;

        FinalPalaceNumber = room.FinalPalaceNumber;
        Map = room.Map;
        coords = room.coords;
    }

    public Room(string json)
        : this(DeserializeDefinition(json))
    {
        int length = SideView.Length == 0 ? 0 : SideView[0];
        if ((length == 0 && !IsSecondarySegment) || SideView.Length != length)
        {
            throw new JsonException($"Room length header {length} does not match actual length for sideview: {SideView.Length}");
        }
    }
#pragma warning restore CS8618

    private static Room DeserializeDefinition(string json)
    {
        using var document = JsonDocument.Parse(json);
        var data = RoomDefinitionFields.Normalize(document.RootElement, fromYaml: false);
        var enemyGroup = data["targetPalaceNumber"]?.GetValue<int>() == 7 ? EnemyGroup.PalaceGp : EnemyGroup.PalaceRegular;
        return data.Deserialize(RoomSerializationContext.GetRoomTypeInfo(enemyGroup))!;
    }

    public void SetConnections(byte[] connections)
    {
        Connections = connections;
        HasLeftExit = connections[0] < 0xFC;
        HasDownExit = connections[1] < 0xFC;
        HasUpExit = connections[2] < 0xFC;
        HasRightExit = connections[3] < 0xFC;
    }

    public void OnDeserialized()
    {
        if (Group == RoomGroup.VANILLA)
        {
            Map = vanillaMap.GetValueOrDefault();
        }
        else
        {
            VanillaPalaceNumber = null;
            vanillaMap = null;
        }
        SetConnections(Connections);
        if (IsSecondarySegment && SideView.Length == 0) { ItemPresenceBits = []; }
        if (MarioRequirements == null || MarioRequirements.IsEmpty())
        {
            MarioRequirements = LinkRequirements;
        }
    }

    public string Serialize()
    {
        if (!IsSecondarySegment || SideView.Length != 0)
        {
            return JsonSerializer.Serialize(this, RoomSerializationContext.Default.Room);
        }

        var room = JsonSerializer.SerializeToNode(this, RoomSerializationContext.Default.Room)!.AsObject();
        RoomDefinitionFields.RemovePrimaryRoomFields(room);
        return room.ToJsonString();
    }

    public int CountExits()
    {
        return (HasLeftExit ? 1 : 0) + (HasDownExit ? 1 : 0) + (HasUpExit ? 1 : 0) + (HasRightExit ? 1 : 0);
    }

    public int CountOpenExits()
    {
        var exits = 0;
        if (HasRightExit && Right == null)
        {
            exits++;
        }

        if (HasLeftExit && Left == null)
        {
            exits++;
        }

        if (HasUpExit && Up == null)
        {
            exits++;
        }

        if (HasDownExit && Down == null)
        {
            exits++;
        }
        return exits;
    }

    public string OpenExitsDebug()
    {
        StringBuilder sb = new();
        sb.Append($"{Name}: ");
        if (HasRightExit && Right == null)
        {
            sb.Append("Right ");
        }

        if (HasLeftExit && Left == null)
        {
            sb.Append("Left ");
        }

        if (HasUpExit && Up == null)
        {
            sb.Append("Up ");
        }

        if (HasDownExit && Down == null)
        {
            sb.Append(HasDrop ? "Drop " : "Down ");
        }
        return sb.ToString();
    }

    public void AdjustContinuingBossRoom()
    {
        const PalaceObject statueId = PalaceObject.IRON_KNUCKLE_STATUE;
        const byte statueXpos = 62;
        const byte statueYpos = 9;

        var edit = new SideviewEditable<PalaceObject>(SideView);
        var statue = edit.Find(o => o.Id == statueId && o.AbsX == statueXpos && o.Y == statueYpos);
        if (statue != null)
        {
            edit.Remove(statue);
            SideView = edit.Finalize();
        }

        // for key logic: make sure it understands the boss key is not reachable from the right
        LinkRequirements = new Requirements(
            LinkRequirements.IndividualRequirements,
            LinkRequirements.CompositeRequirements,
            [
                .. LinkRequirements.ComplexRequirements,
                new ComplexRequirement(
                    RequirementTarget.KEY,
                    [RequirementType.OUT_OF_LOGIC], [],
                    [new RequirementRoute([Direction.EAST], null)]),
            ]);
    }

    public void AdjustEntrance(int palaceItemRoomCount, Random r)
    {
        Debug.Assert(FinalPalaceNumber != 7);
        var edit = new SideviewEditable<PalaceObject>(SideView);
        // remove existing clouds
        edit.RemoveAll(o => o.Y < 13 && PalaceObjectExtensions.IsCloud(o));
        // add 1 cloud per palace item room
        List<SideviewMapCommand<PalaceObject>> clouds = [];
        for (int i = 0; i < palaceItemRoomCount; i++)
        {
            var id = i == 0 ? PalaceObject.LARGE_CLOUD : PalaceObject.SMALL_CLOUD_08;
            int x, y;
            do
            {
                x = r.Next(1, 8);
            } while (clouds.Find(o => o.AbsX == x) != null);
            do
            {
                y = r.Next(1, 8);
            } while (clouds.Find(o => o.Y == y) != null);
            var cloud = new SideviewMapCommand<PalaceObject>(x, y, id);
            clouds.Add(cloud);
            edit.Add(cloud);
        }
        // also add 1 wall Iron Knuckle per palace item room
        for (int i = 0; i < palaceItemRoomCount; i++)
        {
            var id = PalaceObject.IRON_KNUCKLE_STATUE;
            int x = 42 + i;
            int y = 2;
            var ik = new SideviewMapCommand<PalaceObject>(x, y, id);
            edit.Add(ik);
        }
        SideView = edit.Finalize();
    }

    public bool HasTag(string tag) => Tags != null && Tags.Contains(tag);

    public int Keys(IReadOnlyCollection<RequirementType> requireables, bool bossesDropKeys, Direction? enterFrom = null)
    {
        if (!LinkRequirements.KeyIsAccessible(requireables, enterFrom))
        {
            return 0;
        }

        int keys = CountSmallKeys();
        if (bossesDropKeys && Boss != Boss.NONE)
        {
            keys++;
        }
        return keys;
    }

    internal int CountSmallKeys()
    {
        var bytes = PrimaryRoom.SideView;
        if (bytes.Length == 0) { return 0; }
        SideviewEditable<PalaceObject> sideview = new(bytes);
        return sideview.Commands.Count(cmd => cmd.IsItem(RandomizerCore.Collectable.KEY) && GetItemBit(cmd.Page));
    }

    public int LockedDoors()
    {
        var bytes = PrimaryRoom.SideView;
        if (bytes.Length == 0) { return 0; }
        SideviewEditable<PalaceObject> sv = new(bytes);
        int doors = sv.Commands
            .Count(cmd => cmd.IsLockedDoor() &&
                          GetItemBit(cmd.Page));

        return doors;
    }

    internal bool IsMiniBossCompatibleWithPalace(int palaceNumber) => Boss switch
    {
        Boss.NONE => true,
        Boss.HORSEHEAD => palaceNumber is 1 or 2 or 5,
        Boss.HELMETHEAD => palaceNumber is 1 or 2 or 5,
        Boss.REBONACK => palaceNumber is 3 or 4 or 6,
        //Boss.GOOMA or Boss.CAROCK => false,
        Boss.BARBA => palaceNumber == 6,
        Boss.THUNDERBIRD => palaceNumber == 7,
        //Boss.DARK_LINK => palaceNumber == 7,
        _ => throw new ArgumentOutOfRangeException(nameof(Boss), Boss, "Unsupported mini boss?"),
    };

    /// <summary>Checks palace restrictions and miniboss compatibility before placement.</summary>
    public bool InPoolForPalace(int palaceNumber)
    {
        if (IsBossRoom)
        {
            if (TargetPalaceNumber == null)
        {
                return palaceNumber < 6; // Barba room is not generic
            }

            return TargetPalaceNumber == palaceNumber;
        }

        if (!IsMiniBossCompatibleWithPalace(palaceNumber)) { return false; }

        if (TargetPalaceNumber == null)
        {
            return palaceNumber < 7; // Any non-GP palace is the default meaning of null
        }

        return TargetPalaceNumber == palaceNumber;
    }

    public string DebugString()
    {
        StringBuilder sb = new();
        sb.Append("Map: " + Map + " Name: " + Name + " Sideview: ");
        sb.Append(BitConverter.ToString(SideView).Replace("-", ""));
        sb.Append(" Enemies: ");
        sb.Append(Convert.ToHexString(GeneratedEnemies?.Bytes ?? Enemies ?? []));
        return sb.ToString();
    }

    public string PrintUnsatisfiedExits()
    {
        StringBuilder sb = new();
        if (HasLeftExit && Left == null)
        {
            sb.Append("(Left) ");
        }
        if (HasRightExit && Right == null)
        {
            sb.Append("(Right) ");
        }
        if (HasUpExit && Up == null)
        {
            sb.Append("(Up) ");
        }
        if (HasDownExit && Down == null)
        {
            sb.Append("(Down) ");
        }
        return sb.ToString();
    }

    public string GetDebuggerDisplay()
    {
        StringBuilder sb = new();
        sb.Append(Map + " ");
        sb.Append(Name + " ");
        sb.Append(coords + " ");
        sb.Append(CategorizeExits() + " ");
        sb.Append("[" + BitConverter.ToString(SideView).Replace("-", "") + "] ");
        sb.Append("[" + Convert.ToHexString(Enemies ?? []) + "] ");
        sb.Append(Collectable.ToString());
        return sb.ToString();
    }


    public int FitsWithDown(Room? down)
    {
        if (down == null)
        {
            return 0;
        }
        //This room doesn't go down but the room below goes up.
        if (!HasDownExit && !HasDrop && down.HasUpExit)
        {
            return CONFLICT;
        }
        //Down
        if (HasDownExit)
        {
            //Drop down
            if (HasDrop && down.IsDropZone)
            {
                return 1;
            }
            if (ElevatorScreen >= 0 && down.ElevatorScreen >= 0 && down.HasUpExit && !HasDrop)
            {
                return 1;
            }
            //types don't match
            return CONFLICT;
        }
        if (!HasDownExit && !HasDrop && !down.HasUpExit)
        {
            return 0;
        }
        throw new ImpossibleException("Room " + Name + Util.ByteArrayToHexString(SideView) +
            " Failed in FitsWithDown");
    }

    public int FitsWithUp(Room? up)
    {
        if (up == null)
        {
            return 0;
        }
        //There is a room above, but the room above goes down in a way that doesn't support this room
        //Or, this room goes up, but the room above can't do down
        if ((up.HasDrop && !IsDropZone)
            || (up.HasDrop && !IsDropZone)
            || (HasUpExit && !up.HasDownExit))
        {
            return CONFLICT;
        }
        //Up
        if (HasUpExit)
        {
            if (ElevatorScreen >= 0 && up.ElevatorScreen >= 0 && up.HasDownExit)
            {
                return 1;
            }
            //types don't match
            return CONFLICT;
        }
        else
        {
            if (up.HasDownExit)
            {
                return up.HasDrop && IsDropZone ? 1 : CONFLICT;
            }
        }
        //There is a room Above, but they don't interact at all
        //Theoretically we could just default true but this is a good safety
        if (!HasUpExit && !up.HasDownExit && !up.HasDrop)
        {
            return 0;
        }
        throw new ImpossibleException("Room " + Name + Util.ByteArrayToHexString(SideView) +
            " failed in FitsWithUp");
    }

    public int FitsWithLeft(Room? left)
    {
        //There is no left room or this and the room on the left don't interact
        if (left == null || (!left.HasRightExit && !HasLeftExit))
        {
            return 0;
        }
        //This room doesn't go left, but the room to the left goes right
        if (!HasLeftExit && left.HasRightExit)
        {
            return CONFLICT;
        }
        return left.HasRightExit ? 1 : CONFLICT;
    }
    public int FitsWithRight(Room? right)
    {
        //There is no right room or this and the room on the right don't interact
        if (right == null || (!right.HasLeftExit && !HasRightExit))
        {
            return 0;
        }
        //This room doesn't go right, but the room to the left goes left
        if (!HasRightExit && right.HasLeftExit)
        {
            return CONFLICT;
        }
        return right.HasLeftExit ? 1 : CONFLICT;
    }

    public HashSet<Coord> GetOpenExitCoords()
    {
        HashSet<Coord> exitCoords = [];
        var (x, y) = coords;
        if (coords == Coord.Uninitialized && !IsRoot)
        {
            throw new Exception("Uninitialized coordinates referenced in coordinate palace generation");
        }
        if (HasLeftExit && Left == null)
        {
            exitCoords.Add(new Coord(x - 1, y));
        }
        if (HasRightExit && Right == null)
        {
            exitCoords.Add(new Coord(x + 1, y));
        }
        if (HasUpExit && Up == null)
        {
            exitCoords.Add(new Coord(x, y + 1));
        }
        if (HasDownExit && Down == null)
        {
            exitCoords.Add(new Coord(x, y - 1));
        }

        return exitCoords;
    }

    public RoomExitType CategorizeExits()
    {
        /*
        if(ElevatorScreen >= 0 && (HasDrop || IsDropZone))
        {
            throw new Exception("Room has a mixed drop type. Add categories for this.");
        }
        */
        int flags =
            (HasLeftExit ? RoomExitTypeExtensions.LEFT : 0)
            + (HasRightExit ? RoomExitTypeExtensions.RIGHT : 0)
            + (HasUpExit ? RoomExitTypeExtensions.UP : 0)
            + (HasDownExit && HasDrop ? RoomExitTypeExtensions.DROP : 0)
            + (HasDownExit && !HasDrop ? RoomExitTypeExtensions.DOWN : 0);

        return (RoomExitType)flags;
    }

    public bool ValidateExits()
    {
        if (!HasRightExit && Right != null)
        {
            return false;
        }
        if (!HasLeftExit && Left != null)
        {
            return false;
        }
        if (!HasUpExit && Up != null)
        {
            return false;
        }
        if (!HasDownExit && Down != null)
        {
            return false;
        }
        if (HasRightExit && Right != null && Right.Left != this)
        {
            return false;
        }
        if (HasLeftExit && Left != null && Left.Right != this)
        {
            return false;
        }
        if (HasUpExit && Up != null && Up.Down != this)
        {
            return false;
        }
        if (HasDownExit && !HasDrop && Down != null && Down.Up != this)
        {
            return false;
        }
        return true;
    }

    public IEnumerable<Room?> GetNeighborsOutgoing()
    {
        if (HasLeftExit) { yield return Left; }
        if (HasRightExit) { yield return Right; }
        if (HasUpExit) { yield return Up; }
        if (HasDownExit) { yield return Down; }
    }

    public bool ConnectRandomly(Room otherRoom, Random r)
    {
        Direction[] directons = [Direction.NORTH, Direction.SOUTH, Direction.WEST, Direction.EAST];
        r.Shuffle(directons);

        foreach (Direction direction in directons)
        {
            switch (direction)
            {
                case Direction.NORTH:
                    if (FitsWithUp(otherRoom) == 1 && ElevatorScreen > -1 && otherRoom.ElevatorScreen > -1)
                    {
                        Up = otherRoom;
                        return true;
                    }
                    break;
                case Direction.SOUTH:
                    if (FitsWithDown(otherRoom) == 1)
                    {
                        Down = otherRoom;
                        return true;
                    }
                    break;
                case Direction.WEST:
                    if (FitsWithLeft(otherRoom) == 1)
                    {
                        Left = otherRoom;
                        return true;
                    }
                    break;
                case Direction.EAST:
                    if (FitsWithRight(otherRoom) == 1)
                    {
                        Right = otherRoom;
                        return true;
                    }
                    break;
            }
        }
        return false;
    }

    public Room Merge(Room otherRoom)
    {
        Room mergedRoom = new Room(this);
        mergedRoom.LinkedRoomName = otherRoom.Name;
        mergedRoom.HasDrop = HasDrop | otherRoom.HasDrop;
        mergedRoom.IsDropZone = IsDropZone | otherRoom.IsDropZone;

        mergedRoom.coords = coords;
        mergedRoom.HasLeftExit = HasLeftExit | otherRoom.HasLeftExit;
        mergedRoom.HasDownExit = HasDownExit | otherRoom.HasDownExit;
        mergedRoom.HasUpExit = HasUpExit | otherRoom.HasUpExit;
        mergedRoom.HasRightExit = HasRightExit | otherRoom.HasRightExit;
        mergedRoom.LinkedRoom = null;
        mergedRoom.MergedPrimary = this;
        mergedRoom.MergedSecondary = otherRoom;

        return mergedRoom;
    }

    /*
    public bool IsOrphaned()
    {
        return (HasLeftExit && Left != null)
            || (HasUpExit && Up != null)
            || (HasDownExit && Down != null)
            || (HasRightExit && Right != null);
    }
    */

    public bool IsNormalRoom()
    {
        return !(IsBossRoom || Boss == Boss.THUNDERBIRD || HasItem || IsEntrance);
    }

    public bool IsOpen()
    {
        return HasLeftExit && Left == null
            || HasRightExit && Right == null
            || HasUpExit && Up == null
            || HasDownExit && Down == null;
    }

    public bool HasExitInDirection(Direction direction) => direction switch
    {
        Direction.NORTH => HasUpExit,
        Direction.SOUTH => HasDownExit,
        Direction.WEST => HasLeftExit,
        Direction.EAST => HasRightExit,
        _ => false
    };

    public bool CanBeMirrored()
    {
        if (HasTag("NoMirror")) { return false; }
        if (!IsNormalRoom()) { return false; }
        if (HasDrop && HasUpExit) { return false; }
        return true;
    }

    public Room Mirror<S, E>() where S : struct, Enum where E : Enum
    {
        Room mirror = new(this);

        if (!IsSecondarySegment && SideView.Length != 0)
        {
            SideviewEditable<S> sv = new(SideView);
            int pages = sv.PageCount;

            if (MirrorSideView != null)
            {
                mirror.SideView = MirrorSideView.ToArray();
            }
            else
            {
                sv.Mirror();
                mirror.SideView = sv.Finalize();
            }

            mirror.EnemyShuffle = EnemyShuffle?.Mirror(pages * 16);
            if (Enemies is { } rawEnemies)
            {
                var ee = new EnemiesEditable<E>(rawEnemies);
                ee.Mirror(pages);
                mirror.Enemies = ee.Finalize();
            }

            mirror.ItemPresenceBits = [(byte)(
                 ((ItemPresenceBits[0] & 0b0001) != 0 ? 0b1000 : 0) |
                 ((ItemPresenceBits[0] & 0b0010) != 0 ? 0b0100 : 0) |
                 ((ItemPresenceBits[0] & 0b0100) != 0 ? 0b0010 : 0) |
                 ((ItemPresenceBits[0] & 0b1000) != 0 ? 0b0001 : 0)
            )];
        }

        if (HasDrop && HasUpExit) { throw new Exception($"Cannot mirror room \"{Name}\" with both drop and an up elevator."); }

        byte[] mirroredConnections = [
            HasRightExit ? (byte)0 : (byte)0xFC,
            HasDownExit ? (byte)0 : (byte)0xFC,
            HasUpExit ? (byte)0 : (byte)0xFC,
            HasLeftExit ? (byte)0 : (byte)0xFC,
        ];
        mirror.SetConnections(mirroredConnections);

        return mirror;
    }

    private bool HasComplexKeyRequirement => LinkRequirements.ComplexRequirements
        .Any(requirement => requirement.Target == RequirementTarget.KEY);

    
    internal bool CanGenerateKeys() =>
        !HasComplexKeyRequirement // Do not create new keys that would inherit requirements.
        && Boss == Boss.NONE && (LinkedRoom?.Boss is null or Boss.NONE);

    public bool TryTransmuteMinorItemToKey(Random r)
    {
        if (!CanGenerateKeys() || HasTag("NoKeyTransform")) { return false; }

        Room primary = PrimaryRoom;
        SideviewEditable<PalaceObject> sv = new(primary.SideView);
        var minorItems = sv.Commands
            .Where(cmd => cmd.IsMinorItem()
                       && cmd.Extra != RandomizerCore.Collectable.KEY
                       && GetItemBit(cmd.Page))
            .ToList();
        var replacement = minorItems.Sample(r);
        if (replacement == null)
        {
            return false;
        }

        replacement.Extra = RandomizerCore.Collectable.KEY;
        primary.SideView = sv.Finalize();
        return true;
    }

    public bool TryAddKeyOnFloor()
    {
        if (!CanGenerateKeys() || HasTag("NoKeyCreation")) { return false; }

        Room primary = PrimaryRoom;
        SideviewEditable<PalaceObject> sv = new(primary.SideView);

        var doors = sv.Commands.Where(cmd => cmd.IsLockedDoor());
        var items = sv.Commands.Where(cmd => cmd.IsItem());
        var strikeForJarPages = GetStrikeForJarPages();

        // Reserve every page that a strike-for-jar enemy can occupy in any alternative.
        IEnumerable<int> GetStrikeForJarPages() =>
            GetFixedEnemies(shuffleEnemies: true)
                .Where(enemy => enemy.IdByte == EnemiesPalaceShared.STRIKE_FOR_RED_JAR)
                .Select(enemy => enemy.Page);

        bool ItemPageIsFree(int page)
        {
            if (doors.Any(cmd => cmd.Page == page)) { return false; }
            if (items.Any(cmd => cmd.Page == page)) { return false; }
            if (strikeForJarPages.Contains(page)) { return false; }
            return true;
        }

        bool TryCreateKey(bool[,] solidGrid, int x)
        {
            var floor = SolidGridHelper.FindFloor(solidGrid, x, 10, 1, 1);
            if (floor > 0 && floor < 11)
            {
                var newKey = SideviewMapCommand<PalaceObject>.CreateCollectable(x, floor, RandomizerCore.Collectable.KEY);
                sv.Commands.Add(newKey);
                primary.SideView = sv.Finalize();
                primary.SetItemBit(x / 16, true);
                return true;
            }
            return false;
        }

        if (HasLeftExit && ItemPageIsFree(0))
        {
            var solidGrid = sv.CreateSolidGrid();
            int x = 5;
            if (TryCreateKey(solidGrid, x))
            {
                return true;
            }
        }

        if (HasRightExit && sv.PageCount == 4 && ItemPageIsFree(3))
        {
            var solidGrid = sv.CreateSolidGrid();
            int x = 58;
            if (TryCreateKey(solidGrid, x))
            {
                return true;
            }
        }

        return false;
    }

    public bool GetItemBit(int page)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(page, 3);
        ArgumentOutOfRangeException.ThrowIfNegative(page);

        return (PrimaryRoom.ItemPresenceBits[0] & (0b1000 >> page)) != 0;
    }

    public void SetItemBit(int page, bool value)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(page, 3);
        ArgumentOutOfRangeException.ThrowIfNegative(page);

        byte mask = (byte)(0b1000 >> page);

        if (value)
        {
            ItemPresenceBits[0] |= mask;
        }
        else
        {
            ItemPresenceBits[0] &= (byte)~mask;
        }
    }

    public Requirements GetEffectiveRequirements(bool isMario)
    {
        return isMario ? MarioRequirements : LinkRequirements;
    }
    public void SetEffectiveRequirements(Requirements requirements, bool isMario)
    {
        if (isMario)
        {
            MarioRequirements = requirements;
        }
        else LinkRequirements = requirements;
    }

    /// The room's exits as (exit direction, direction the neighbor is entered from, neighbor).
    public IEnumerable<(Direction ExitTo, Direction EnterFrom, Room Neighbor)> Exits()
    {
        if (Left != null) { yield return (Direction.WEST, Direction.EAST, Left); }
        if (Right != null) { yield return (Direction.EAST, Direction.WEST, Right); }
        if (Up != null) { yield return (Direction.NORTH, Direction.SOUTH, Up); }
        if (Down != null) { yield return (Direction.SOUTH, Direction.NORTH, Down); }
    }

    public IEnumerable<(Direction EnterFrom, Room Left)> PossibleDirections(HashSet<RequirementType> requireables, Direction enterFrom)
    {
        foreach (var (exitTo, neighborEnterFrom, neighbor) in Exits())
        {
            if (LinkRequirements.AreSatisfiedBy(requireables, RequirementTarget.EXIT, enterFrom: enterFrom, exitTo: exitTo))
            {
                yield return (neighborEnterFrom, neighbor);
            }
        }
    }

    /// Exits of a locked-door room that can be used without spending a small key. Only rooms whose
    /// complex requirements contain a KEY requirement in some capacity have any such exits.
    public IEnumerable<(Direction EnterFrom, Room Left)> FreeExitsInLockedDoorRoom(Direction enterFrom)
    {
        if (!LinkRequirements.ComplexRequirementsContains(RequirementType.KEY))
        {
            yield break;
        }
        foreach (var (exitTo, neighborEnterFrom, neighbor) in Exits())
        {
            if (!LinkRequirements.ExitRequiresKey(enterFrom, exitTo))
            {
                yield return (neighborEnterFrom, neighbor);
            }
        }
    }

    // Writes a unique temporary item before shuffling so identical item rooms get separate
    // sideview pointers. PalaceRoomRomWriter writes the final shuffled item after linking.
    public void UpdateSideviewItem(Collectable collectable)
    {
        if (FinalPalaceNumber == 7)
        {
            return;
        }
        if (Collectable == null)
        {
            throw new Exception("Unable to update item on a room with no set collectable.");
        }

        byte[] sideview = SideView;
        sideview[GetItemRoomCollectableOffset(sideview)] = collectable.GetROMCollectableIndex();
    }

    internal int GetItemRoomCollectableOffset(byte[] sideview)
    {
        // Keep offsets relative to the stored bytes, including when a background map is referenced.
        var editable = new SideviewEditable<PalaceObject>(sideview, expandBackgroundMap: false);
        int offset = SideviewEditable<PalaceObject>.HeaderSize;
        int? itemOffset = null;
        foreach (var command in editable.Commands)
        {
            offset += command.Bytes.Length;
            if (!command.IsItem() || command.Extra.IsMinorItem()) { continue; }
            if (itemOffset.HasValue)
            {
                throw new UserFacingException("Invalid Item Room",
                    $"Item room \"{Name}\" has more than one major item in its sideview. The shuffle requires exactly one.");
            }
            itemOffset = offset - 1;
        }

        return itemOffset ?? throw new UserFacingException("Invalid Item Room",
            $"Item room \"{Name}\" has no major item in its sideview for the shuffle to replace.");
    }

    private int FindElevatorScreen<T>() where T : struct, Enum
    {
        if (SideView is not { Length: > 4 }) { return -1; }

        try
        {
            var sideview = new SideviewEditable<T>(SideView);
            int width = sideview.PageCount * 16;
            return sideview.Find(command => command.IsElevator() && command.AbsX + 1 < width)?.Page ?? -1;
        }
        catch (Exception exception) when (exception is ArgumentException or NotImplementedException)
        {
            // Let room validation report malformed sideview data.
            return -1;
        }
    }

    public int GetDeterministicHash()
    {
        int hash = DeterministicHash.Seed;
        hash = DeterministicHash.Combine(hash, Name);
        hash = DeterministicHash.Combine(hash, Author);
        hash = DeterministicHash.Combine(hash, LinkedRoomName);
        if (Overrides != null) { hash = DeterministicHash.Combine(hash, Overrides); }
        hash = DeterministicHash.Combine(hash, DuplicateGroup);
        hash = DeterministicHash.Combine(hash, Enabled);

        hash = DeterministicHash.Combine(hash, VanillaPalaceNumber);
        hash = DeterministicHash.Combine(hash, VanillaMap);
        hash = DeterministicHash.Combine(hash, TargetPalaceNumber);

        hash = DeterministicHash.Combine(hash, (int)Group);
        hash = DeterministicHash.Combine(hash, Tags);

        hash = DeterministicHash.Combine(hash, SideView);
        hash = DeterministicHash.Combine(hash, MirrorSideView);

        hash = DeterministicHash.Combine(hash, Enemies);
        if (EnemyShuffle != null) { hash = DeterministicHash.Combine(hash, EnemyShuffle); }

        hash = DeterministicHash.Combine(hash, Connections);
        hash = DeterministicHash.Combine(hash, ElevatorScreen);
        hash = DeterministicHash.Combine(hash, HasDroppableElevator);
        hash = DeterministicHash.Combine(hash, HasDrop);
        hash = DeterministicHash.Combine(hash, IsDropZone);

        hash = DeterministicHash.Combine(hash, IsEntrance);
        hash = DeterministicHash.Combine(hash, HasItem);
        hash = DeterministicHash.Combine(hash, (int)Boss);
        hash = DeterministicHash.Combine(hash, IsBossRoom);

        hash = DeterministicHash.Combine(hash, ItemPresenceBits);

        hash = DeterministicHash.Combine(hash, LinkRequirements);
        hash = DeterministicHash.Combine(hash, MarioRequirements);

        hash = DeterministicHash.Combine(hash, Priority);
        return hash;
    }
}
