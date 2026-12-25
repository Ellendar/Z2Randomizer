using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Z2Randomizer.RandomizerCore.Enemy;
using Z2Randomizer.RandomizerCore.Sidescroll.Palace;

namespace Z2Randomizer.RandomizerCore.Sidescroll.Room;


public enum RoomDiagnosticSeverity { Warning, Error }


/// <summary>A room to validate and its source location. Room numbers within arrays start at one.</summary>
public sealed record RoomValidationInput(Room Room, string Source, int? RoomIndex = null);


/// <summary>Stores a room field correction and formats it as a line for the source file.</summary>
internal sealed record RoomFieldSuggestion(string Field, string Value)
{
    public string FormatLine(string source) =>
        Path.GetExtension(source).Equals(".json", StringComparison.OrdinalIgnoreCase)
            ? $"\"{Field}\": {Value}" : $"{RoomDefinitionFields.YamlFieldName(Field)}: {Value}";
}


/// <summary>
/// A room loading or validation warning or error with its source location and
/// any suggested correction or warning suppression.
/// </summary>
public sealed record RoomDiagnostic(
    string Id, RoomDiagnosticSeverity Severity, string Source, int? RoomIndex,
    string? RoomName, bool IsMirrored, string Message)
{
    public string? SuppressionLine { get; init; }
    public string? AllRoomWarningsSuppressionLine { get; init; }
    internal RoomFieldSuggestion? SuggestedField { get; init; }
    public string? SuggestedChange => SuggestedField?.FormatLine(Source);

    public override string ToString()
    {
        string location = RoomIndex is int index ? $"{Source}, room {index}" : Source;
        string name = string.IsNullOrWhiteSpace(RoomName) ? "" : $" \"{RoomName}\"";
        string variant = IsMirrored ? " (mirrored)" : "";
        return $"{Severity} [{Id}] {location}{name}{variant}: {Message}";
    }
}


/// <summary>Checks room definitions, linked rooms, and layouts and reports findings at their source locations.</summary>
public static class RoomValidator
{
    /// <summary>
    /// Validate the supplied rooms and return diagnostics in input order within each check pass.
    /// Additional rooms provide name, link, and duplicate-layout context only.
    /// Pass any linked rooms that also need diagnostics as validation inputs.
    /// </summary>
    public static IReadOnlyList<RoomDiagnostic> Validate(
        IEnumerable<RoomValidationInput> rooms, IEnumerable<Room>? contextRooms = null)
    {
        return Validate(rooms, contextRooms, checkReplacements: true);
    }

    internal static IReadOnlyList<RoomDiagnostic> Validate(IEnumerable<RoomValidationInput> rooms,
        IEnumerable<Room>? contextRooms, bool checkReplacements) =>
        new ValidationRun(rooms.ToArray(), contextRooms?.ToArray() ?? []).Validate(checkReplacements);

    private static IEnumerable<string> GetEnemySelectionErrors(Room room, bool[,] solidGrid, PalaceGrouping group)
    {
        var layout = room.EnemyShuffle!;
        return group switch
        {
            PalaceGrouping.Palace125 => CheckSelections(Enemies.GroupedPalace125Enemies),
            PalaceGrouping.Palace346 => CheckSelections(Enemies.GroupedPalace346Enemies),
            PalaceGrouping.PalaceGp => CheckSelections(Enemies.GroupedGreatPalaceEnemies),
            _ => throw new ArgumentOutOfRangeException(nameof(group), group, null),
        };

        IEnumerable<string> CheckSelections<T>(GroupedEnemies<T> pools) where T : struct, Enum
        {
            bool hasGeneratorSelections = false;
            bool hasErrors = false;
            foreach (var selection in layout.AllEnemySelections())
            {
                string enemy = selection.Enemy ?? selection.Type?.ToString() ?? "Enemy";
                string position = $"({selection.X}, {selection.Y})";
                string? error = null;
                if (!PalaceEnemyPlacement.IsInRoom(solidGrid, selection))
                {
                    error = $"Enemy selection {enemy} at {position} is outside the room.";
                }
                else if (selection.Type == null && selection.EnemyId == null)
                {
                    error = $"Enemy {enemy} at {position} is unavailable in {group}.";
                }
                else if (!EligibleEnemies(selection).Any())
                {
                    error = $"No eligible enemy for {enemy} at {position} in {group}.";
                }

                if (error != null)
                {
                    hasErrors = true;
                    yield return error;
                }
                hasGeneratorSelections |= selection.Type == PalaceEnemyType.Generator;
            }

            if (hasGeneratorSelections && !hasErrors && !EveryLayoutHasCommonGenerator())
            {
                yield return $"Some enemy layouts in {group} have no generator allowed at every generator selection. Give each layout a common generator so it works with Generators Always Match.";
            }

            // Turning on size mixing can only add candidates to a Small or Large selection.
            IEnumerable<T> EligibleEnemies(RoomEnemySelection selection) =>
                PalaceEnemyPlacement.GetEligibleEnemies(room, solidGrid, selection, pools, mixSizes: false);

            bool EveryLayoutHasCommonGenerator()
            {
                List<T[]> possiblePools = [pools.Generators];
                foreach (var entry in layout.Entries)
                {
                    IEnumerable<T[]> alternatives = entry switch
                    {
                        RoomEnemySelection selection => [GeneratorsFor([selection])],
                        RoomEnemyChoice choice => choice.Alternatives.Select(alternative => GeneratorsFor(alternative)),
                        _ => throw new InvalidOperationException("Unknown room enemy entry."),
                    };
                    var nextPools = new List<T[]>();
                    // Track distinct intersections so independent choices with the same pool only need one check.
                    foreach (var alternative in alternatives)
                    {
                        foreach (var pool in possiblePools)
                        {
                            var common = PalaceEnemyPlacement.CommonGenerators(pool, [alternative]);
                            if (common.Length == 0) { return false; }
                            if (!nextPools.Any(previous => previous.SequenceEqual(common))) { nextPools.Add(common); }
                        }
                    }
                    possiblePools = nextPools;
                }
                return true;
            }

            T[] GeneratorsFor(IEnumerable<RoomEnemySelection> selections) =>
                PalaceEnemyPlacement.CommonGenerators(pools.Generators, selections
                    .Where(selection => selection.Type == PalaceEnemyType.Generator)
                    .Select(EligibleEnemies));
        }
    }

    internal static IEnumerable<RoomDiagnostic> ValidateOverrideReferences(
        IEnumerable<RoomValidationInput> inputs, Func<string, Room?> findRoom)
    {
        foreach (var input in inputs)
        {
            var room = input.Room;
            if (room.Overrides is not { } targetName) { continue; }
            if (findRoom(targetName) is not { } target)
            {
                const string id = "MissingOverrideTarget";
                if (room.SuppressWarnings?.Contains(id) != true)
                {
                    yield return new(id, RoomDiagnosticSeverity.Warning, input.Source, input.RoomIndex,
                        room.Name, false, $"Room to override \"{targetName}\" was not found.");
                }
                continue;
            }

            // Follow definitions even when disabled so a pool override cannot activate a cycle.
            var visited = new HashSet<string>(StringComparer.Ordinal) { room.Name };
            for (Room? next = target; next != null; next = next.Overrides is { } name ? findRoom(name) : null)
            {
                if (visited.Add(next.Name)) { continue; }
                yield return new("CyclicRoomOverride", RoomDiagnosticSeverity.Error, input.Source, input.RoomIndex,
                    room.Name, false, $"The override chain repeats room \"{next.Name}\".");
                break;
            }
        }
    }

    /// <summary>Indexes the rooms and collects diagnostics from the original and mirrored layout checks.</summary>
    private sealed class ValidationRun(RoomValidationInput[] inputs, Room[] contextRooms)
    {
        private const int DROP_MIN_X = 17; // inclusive
        private const int DROP_MAX_X = 45; // inclusive
        private readonly List<RoomDiagnostic> diagnostics = [];
        private readonly ILookup<string, Room> roomsByName = inputs.Select(input => input.Room)
            .Concat(contextRooms).Where(room => !string.IsNullOrWhiteSpace(room.Name))
            .ToLookup(room => room.Name, StringComparer.Ordinal);
        private readonly ILookup<string, Room> enabledRoomsByLinkedName = inputs.Select(input => input.Room)
            .Concat(contextRooms).Where(room => room.Enabled && room.LinkedRoomName != null)
            .ToLookup(room => room.LinkedRoomName!, StringComparer.Ordinal);
        private RoomValidationInput currentInput = null!;
        private bool isMirrored;

        internal IReadOnlyList<RoomDiagnostic> Validate(bool checkReplacements)
        {
            var validInputs = new List<RoomValidationInput>();
            foreach (var input in inputs)
            {
                currentInput = input;
                if (CheckStructure(input.Room)) { validInputs.Add(input); }
            }

            var validRooms = validInputs.Select(input => input.Room).Concat(contextRooms).ToArray();
            var duplicateLayouts = validRooms
                .Where(room => room.SideView is { Length: >= 4 })
                .ToLookup(room => (room.TargetPalaceNumber == 7, Convert.ToHexString(room.SideView)));
            // Include rooms linked from enabled rooms when deciding which rooms to validate.
            var linkedRoomNames = validRooms.Where(room => room.Enabled)
                .Select(room => room.LinkedRoomName).OfType<string>().ToHashSet(StringComparer.Ordinal);
            var activeInputs = validInputs.Where(input => input.Room.Enabled || linkedRoomNames.Contains(input.Room.Name)).ToArray();
            var regularRoomsWithValidLayouts = new List<RoomValidationInput>();
            // Keep the legacy report order: regular rooms, their mirrors, then Great Palace.
            foreach (var input in activeInputs.Where(input => GetPrimaryRoom(input.Room).TargetPalaceNumber != 7))
            {
                if (!CheckOriginal(input)) { continue; }
                regularRoomsWithValidLayouts.Add(input);
                CheckDuplicates(input.Room, duplicateLayouts);
            }
            foreach (var input in regularRoomsWithValidLayouts)
            {
                currentInput = input;
                CheckMirror(input.Room);
            }
            foreach (var input in activeInputs.Where(input => GetPrimaryRoom(input.Room).TargetPalaceNumber == 7))
            {
                if (CheckOriginal(input)) { CheckDuplicates(input.Room, duplicateLayouts); }
            }
            if (checkReplacements)
            {
                diagnostics.AddRange(ValidateOverrideReferences(inputs, name => roomsByName[name].FirstOrDefault()));
            }
            return diagnostics.AsReadOnly();
        }

        private bool CheckStructure(Room room)
        {
            int before = diagnostics.Count;
            bool isPrimaryRoom = GetPrimaryRoom(room) == room;
            if (string.IsNullOrWhiteSpace(room.Name)) { Error("MissingRoomName", "Room is missing a name."); }
            else if (roomsByName[room.Name].Skip(1).Any()) { Error("DuplicateRoomName", "Room name is used more than once."); }
            if (!Enum.IsDefined(room.Group)) { Error("InvalidRoomGroup", "Room group is not recognized."); }
            if (!Enum.IsDefined(room.Boss)) { Error("InvalidBoss", "Room boss is not recognized."); }
            if (isPrimaryRoom && room.TargetPalaceNumber is < 1 or > 7) { Error("InvalidPalaceNumber", "Palace number must be between 1 and 7 when specified."); }

            if (room.Connections is not { Length: 4 }) { Error("InvalidConnections", "Room must have four connection bytes."); }
            if (room.LinkRequirements == null) { Error("InvalidRequirements", "Room requirements must be an array."); }
            if (room.LinkedRoomName is { } name)
            {
                var linkedRooms = roomsByName[name];
                var linked = linkedRooms.FirstOrDefault();
                if (linked == null || linkedRooms.Skip(1).Any() || ReferenceEquals(room, linked) ||
                    !HasReciprocalLink(room, linked) || (room.Enabled && linked.Enabled))
                {
                    Error("InvalidLinkedRoom", $"Linked room \"{name}\" must resolve to a distinct, reciprocal segment. At most one segment may be enabled.");
                }
            }
            if (!isPrimaryRoom) { return diagnostics.Count == before; }
            if (room.ItemPresenceBits is not { Length: 1 } || room.ItemPresenceBits[0] > 0xF) { Error("InvalidBitmask", "Room item bits must fit in four bits."); }
            else if ((room.IsBossRoom || room.Boss != Boss.NONE) && room.ItemPresenceBits[0] != 0b1111)
            {
                Error("InvalidBossItemPresenceBits", "Boss rooms must have all four item-presence bits set (1111).");
            }
            if (room.TargetPalaceNumber == 7)
            {
                CheckSideviewData<GreatPalaceObject>(room.SideView, "InvalidSideview");
                if (room.MirrorSideView != null) { CheckSideviewData<GreatPalaceObject>(room.MirrorSideView, "InvalidMirrorSideview"); }
            }
            else
            {
                CheckSideviewData<PalaceObject>(room.SideView, "InvalidSideview");
                if (room.MirrorSideView != null) { CheckSideviewData<PalaceObject>(room.MirrorSideView, "InvalidMirrorSideview"); }
            }
            if (room.Enemies == null && room.EnemyShuffle == null)
            {
                Error("InvalidEnemies", "Room needs either an enemies or enemy_shuffle field.");
            }
            if (room.Enemies is { } rawEnemies)
            {
                try
                {
                    // All palace enemy lists use the same length header and record layout.
                    _ = new EnemiesEditable<EnemiesPalace125>(rawEnemies);
                }
                catch (ArgumentException exception) { Error("InvalidEnemies", exception.Message); }
            }
            if (diagnostics.Count == before && room.EnemyShuffle is { } layout)
            {
                CheckEnemyNames(room, layout);
            }
            return diagnostics.Count == before;
        }

        private Room GetPrimaryRoom(Room room)
        {
            if (room.Enabled || room.LinkedRoomName is not { } link) { return room; }
            // An enabled override can be the primary even if the secondary still names the original.
            return enabledRoomsByLinkedName[room.Name].FirstOrDefault(candidate => HasReciprocalLink(candidate, room))
                ?? roomsByName[link].FirstOrDefault(candidate => candidate.Enabled)
                ?? room;
        }

        private void CheckEnemyNames(Room room, RoomEnemyLayout layout)
        {
            if (!room.IsBossRoom && room.Boss is Boss.CAROCK or Boss.GOOMA or Boss.DARK_LINK or Boss.PALACE_DEFAULT)
            {
                Error("InvalidEnemyShuffle", $"Room \"{room.Name}\" has {room.Boss} but IsBossRoom is not set.");
                return;
            }
            if (room.Boss == Boss.PALACE_DEFAULT || room.IsBossRoom && (room.TargetPalaceNumber == null || room.Boss == Boss.NONE))
            {
                Error("InvalidEnemyShuffle", "A boss room with EnemyShuffle needs a specific Boss and TargetPalaceNumber.");
                return;
            }
            PalaceGrouping[] groups = EnemyShufflePalaceGroups(room);
            if (groups.Length == 0)
            {
                Error("InvalidEnemyShuffle", $"Room \"{room.Name}\" has a mismatch between target palace number and boss {room.Boss}.");
                return;
            }
            if (room.Boss.GetPalaceGroup() is { } bossGroup && groups.Any(group => group != bossGroup))
            {
                Error("InvalidEnemyShuffle", $"Boss {room.Boss} requires {bossGroup}. Set TargetPalaceNumber to a compatible palace.");
                return;
            }
            var allGroups = Enum.GetValues<PalaceGrouping>();
            foreach (var selection in layout.AllEnemySelections())
            {
                if (selection.Enemy is { } enemy)
                {
                    if (!allGroups.Any(group => EnemyIdStringParser.FromString(group, enemy).HasValue))
                    {
                        Error("InvalidEnemyShuffle", $"Unknown enemy '{enemy}' at ({selection.X}, {selection.Y}).");
                    }
                    else
                    {
                        foreach (var group in groups.Where(group => EnemyIdStringParser.FromString(group, enemy) == null))
                        {
                            Error("InvalidEnemyShuffle", $"Enemy '{enemy}' at ({selection.X}, {selection.Y}) does not exist in {group}.");
                        }
                    }
                }
                foreach (string excluded in selection.Exclude)
                {
                    if (!allGroups.Any(group => EnemyIdStringParser.FromString(group, excluded).HasValue))
                    {
                        Error("InvalidEnemyShuffle", $"Unknown excluded enemy '{excluded}' at ({selection.X}, {selection.Y}).");
                    }
                }
            }
        }

        private static PalaceGrouping[] EnemyShufflePalaceGroups(Room room) =>
            room.PalaceGroup is { } assignedGroup
                ? [assignedGroup]
                : Enumerable.Range(1, 7).Where(room.InPoolForPalace)
                    .Select(number => PalaceGroupingExtension.FromNumber(number)!.Value).Distinct().ToArray();

        private bool HasReciprocalLink(Room room, Room linked)
        {
            if (linked.LinkedRoomName == room.Name) { return true; }
            if (room.Overrides == null) { return false; }

            // A room override can retain the reciprocal link of the definition it inherits.
            var seen = new HashSet<string>(StringComparer.Ordinal) { room.Name };
            while (room.Overrides is { } name && seen.Add(name) &&
                roomsByName[name].FirstOrDefault() is { } original && original.LinkedRoomName == linked.Name)
            {
                if (linked.LinkedRoomName == original.Name) { return true; }
                room = original;
            }
            return false;
        }

        private void CheckSideviewData<T>(byte[]? bytes, string id) where T : struct, Enum
        {
            try { _ = new SideviewEditable<T>(bytes ?? []); }
            catch (Exception exception) when (exception is ArgumentException or NotImplementedException)
            {
                Error(id, exception.Message);
            }
        }

        private bool CheckOriginal(RoomValidationInput input)
        {
            currentInput = input;
            var room = input.Room;
            try
            {
                Room primaryRoom = GetPrimaryRoom(room);
                if (primaryRoom.TargetPalaceNumber == 7) { return CheckLayout<GreatPalaceObject, EnemiesGreatPalace>(room, primaryRoom); }
                if (primaryRoom.PalaceGroup == PalaceGrouping.Palace346) { return CheckLayout<PalaceObject, EnemiesPalace346>(room, primaryRoom); }
                return CheckLayout<PalaceObject, EnemiesPalace125>(room, primaryRoom);
            }
            catch (Exception exception) when (IsLayoutDataException(exception))
            {
                Error("InvalidRoomLayout", exception.Message);
                return false;
            }
        }

        private void CheckMirror(Room room)
        {
            if (room.HasTag("NoMirror") || room.Boss != Boss.NONE || room.IsBossRoom || room.HasItem) { return; }
            if (room.LinkedRoomName is { } name && roomsByName[name].FirstOrDefault() is { } linkedRoom && !linkedRoom.CanBeMirrored()) { return; }
            isMirrored = true;
            try
            {
                if (room.HasDrop && room.HasUpExit)
                {
                    Warning("CannotMirror", "A room with both a drop and an up elevator cannot be mirrored. Consider the NoMirror tag.");
                }
                else
                {
                    Room primaryRoom = GetPrimaryRoom(room);
                    if (primaryRoom.PalaceGroup == PalaceGrouping.Palace346) { CheckMirroredLayout<EnemiesPalace346>(room, primaryRoom); }
                    else { CheckMirroredLayout<EnemiesPalace125>(room, primaryRoom); }
                }
            }
            catch (Exception exception) when (IsLayoutDataException(exception))
            {
                Warning("CannotMirror", $"Room could not be validated after mirroring: {exception.Message}");
            }
            finally { isMirrored = false; }
        }

        private void CheckMirroredLayout<T>(Room room, Room primaryRoom) where T : struct, Enum
        {
            Room mirroredRoom = room.Mirror<PalaceObject, T>();
            Room mirroredPrimary = room == primaryRoom ? mirroredRoom : primaryRoom.Mirror<PalaceObject, T>();
            CheckLayout<PalaceObject, T>(mirroredRoom, mirroredPrimary);
        }

        private static bool IsLayoutDataException(Exception exception) => exception is
            ArgumentException or InvalidOperationException or IndexOutOfRangeException or NotImplementedException or OverflowException;

        private bool CheckLayout<T, U>(Room room, Room primaryRoom) where T : struct, Enum where U : struct, Enum
        {
            var sv = new SideviewEditable<T>(primaryRoom.SideView);
            var ee = new EnemiesEditable<U>(primaryRoom.Enemies ?? [1]);
            bool greatPalace = primaryRoom.TargetPalaceNumber == 7;
            bool isPrimaryRoom = room == primaryRoom;
            if (!isMirrored && room.Enabled && room.EnemyShuffle is { } layout)
            {
                int maximumCount = layout.MaximumCount;
                if (maximumCount >= 12)
                {
                    Error("UnsafeEnemyCount", $"The largest enemy set has {maximumCount} enemies. Rooms with 12 enemies can crash the game.");
                    return false;
                }
                if (maximumCount > 9)
                {
                    Warning("TooManyEnemies", $"The largest enemy set has {maximumCount} enemies. Vanilla rooms have at most 9.");
                }
            }
            if (isPrimaryRoom)
            {
                if (!isMirrored && ee.Enemies.Count >= 12)
                {
                    Error("UnsafeEnemyCount", $"Room has {ee.Enemies.Count} enemies. Rooms with 12 enemies can crash the game.");
                    return false;
                }
                if (!isMirrored && ee.Enemies.Count > 9)
                {
                    // Nine is the maximum in vanilla. Testing found that twelve can crash the game.
                    Warning("TooManyEnemies", $"Room has {ee.Enemies.Count} enemies. Vanilla rooms have at most 9.");
                }
                bool hasItem = !greatPalace && room.Enabled && sv.HasItem();
                if (!greatPalace && room.Enabled && hasItem != room.HasItem)
                {
                    Warning("HasItemMismatch", "Room HasItem does not match its sideview data.",
                        new("hasItem", hasItem ? "true" : "false"));
                }
                CheckPageOverflow(sv, ee);
                CheckHeaders(room, sv);
                CheckDoorsAndItems(room, sv, ee);
                if (room.IsBossRoom && room.TargetPalaceNumber == null)
                {
                    // Generic final-boss rooms receive the boss of their destination palace.
                    foreach (int palaceNumber in Enumerable.Range(1, 7).Where(room.InPoolForPalace))
                    {
                        if (Boss.PALACE_DEFAULT.UsesDefeatFlag(palaceNumber))
                        {
                            CheckBossDefeatPage(room, sv, Boss.PALACE_DEFAULT, palaceNumber);
                        }
                    }
                }
                else if (room.Boss.UsesDefeatFlag(room.TargetPalaceNumber))
                {
                    CheckBossDefeatPage(room, sv, room.Boss, room.TargetPalaceNumber);
                }
                CheckForFalseWalls(room, sv);
            }
            if (greatPalace) { CheckDoorsKeyRequirement(room, sv); }
            CheckEnemyPlacements(room, sv, ee);

            bool[,] solidGrid = sv.CreateSolidGrid();
            if (room.Enabled && room.EnemyShuffle is { } enemyShuffle)
            {
                CheckEnemyShuffleLayout<T, U>(room, enemyShuffle, solidGrid, ee.Enemies);
            }
            CheckLeftExit(room, solidGrid);
            CheckRightExit(room, sv.PageCount, solidGrid);
            if (!greatPalace && room.IsBossRoom)
            {
                var statue = sv.Find(o => o.Id is PalaceObject.IRON_KNUCKLE_STATUE && o.AbsX == 62 && o.Y == 9);
                if (statue == null) { Warning("BossRoomMissingStatue", "Boss room is missing exit statue."); }
                if (!FindTileOpeningAtX(solidGrid, (sv.PageCount * 16) - 1))
                {
                    Warning("BossRoomLowCeiling", "Boss room has too low ceiling at exit, preventing re-entry.");
                }
            }

            SortedSet<int> openCeilingTiles = [];
            SortedSet<int> dropTiles = [];
            AddOpenCeilingTiles(sv, solidGrid, openCeilingTiles);
            AddDropTiles(sv, solidGrid, dropTiles);
            var lavaPits = sv.FindAll(o => o.IsLava());
            CheckDropsOverLava(room, sv, lavaPits, openCeilingTiles);
            if (isPrimaryRoom && !greatPalace) { CheckFallingBlockRooms(ee, lavaPits, dropTiles); }
            RemoveTilesThatAreLavaPits(lavaPits, dropTiles);
            var elevators = sv.FindAll(o => o.IsElevator());
            CheckElevatorsAndDrops(room, sv, solidGrid, elevators, dropTiles);
            CheckDropZones(room, solidGrid, openCeilingTiles);
            return true;
        }

        private void CheckEnemyShuffleLayout<TSideview, TEnemy>(Room room, RoomEnemyLayout layout, bool[,] solidGrid,
            IEnumerable<EnemyEntry> originalEnemies) where TSideview : struct, Enum where TEnemy : Enum
        {
            Room roomForPlacement = room;
            if (room.LinkedRoomName is { } name && roomsByName[name].FirstOrDefault() is { } linkedRoom)
            {
                if (isMirrored) { linkedRoom = linkedRoom.Mirror<TSideview, TEnemy>(); }
                roomForPlacement = room.Merge(linkedRoom);
            }

            foreach (var group in EnemyShufflePalaceGroups(room))
            {
                foreach (string error in GetEnemySelectionErrors(roomForPlacement, solidGrid, group))
                {
                    Error("InvalidEnemyShuffle", error);
                }
                if (!isMirrored)
                {
                    CheckRequiredEnemyEntries(layout, originalEnemies, group);
                    CheckEnemyShuffleBosses(room, layout, group);
                }
            }
        }

        private void CheckRequiredEnemyEntries(RoomEnemyLayout layout, IEnumerable<EnemyEntry> originalEnemies, PalaceGrouping group)
        {
            foreach (var entries in originalEnemies.GroupBy(enemy => (enemy.IdByte, enemy.X, enemy.Y)))
            {
                var (id, x, y) = entries.Key;
                if (RequiredEnemyName(id, group) is not { } enemy) { continue; }
                var count = CountEnemyShuffleMatches(layout,
                    selection => selection.EnemyId == id && selection.X == x && selection.Y == y);
                int requiredCount = entries.Count();
                if (count.Minimum < requiredCount)
                {
                    Error("InvalidEnemyShuffle", $"Every enemy layout in {group} must keep {requiredCount} {enemy} at ({x}, {y}) from Enemies.");
                }
            }
        }

        private static string? RequiredEnemyName(byte id, PalaceGrouping group) => id switch
        {
            EnemiesPalaceShared.ELEVATOR => nameof(EnemiesPalaceShared.ELEVATOR),
            EnemiesPalaceShared.LOCKED_DOOR => nameof(EnemiesPalaceShared.LOCKED_DOOR),
            EnemiesRegularPalaceShared.CRYSTAL_SPOT when group != PalaceGrouping.PalaceGp => nameof(EnemiesRegularPalaceShared.CRYSTAL_SPOT),
            EnemiesRegularPalaceShared.CRYSTAL when group != PalaceGrouping.PalaceGp => nameof(EnemiesRegularPalaceShared.CRYSTAL),
            (byte)EnemiesGreatPalace.GP_BARRIER when group == PalaceGrouping.PalaceGp => nameof(EnemiesGreatPalace.GP_BARRIER),
            _ => null,
        };

        private void CheckEnemyShuffleBosses(Room room, RoomEnemyLayout layout, PalaceGrouping group)
        {
            var bossesInGroup = Enum.GetValues<Boss>().Where(boss => boss.GetPalaceGroup() == group).ToArray();
            foreach (var selection in layout.AllEnemySelections())
            {
                if (selection.EnemyId is byte id && !room.Boss.IsBossEnemy(id) && bossesInGroup.Any(boss => boss.IsBossEnemy(id)))
                {
                    Error("InvalidEnemyShuffle",
                        $"Enemy {selection.Enemy} at ({selection.X}, {selection.Y}) conflicts with Boss {room.Boss} in {group}.");
                }
            }

            if (room.Boss == Boss.NONE) { return; }
            var count = CountEnemyShuffleMatches(layout, selection => selection.EnemyId is byte id && room.Boss.IsBossEnemy(id));
            if (count.Minimum != 1 || count.Maximum != 1)
            {
                Error("InvalidEnemyShuffle", $"Every enemy layout must contain exactly one fixed enemy for Boss {room.Boss}.");
            }
        }

        private static (int Minimum, int Maximum) CountEnemyShuffleMatches(RoomEnemyLayout layout,
            Func<RoomEnemySelection, bool> matches)
        {
            int minimum = 0;
            int maximum = 0;
            // Each choice rolls independently, so the smallest and largest counts add across entries.
            foreach (var entry in layout.Entries)
            {
                if (entry is RoomEnemySelection selection && matches(selection))
                {
                    minimum++;
                    maximum++;
                }
                else if (entry is RoomEnemyChoice choice)
                {
                    var counts = choice.Alternatives.Select(alternative => alternative.Count(matches)).ToArray();
                    minimum += counts.Min();
                    maximum += counts.Max();
                }
            }
            return (minimum, maximum);
        }

        private void CheckDuplicates(Room room, ILookup<(bool, string), Room> duplicateLayouts)
        {
            if (!room.Enabled || room.IsEntrance || room.IsBossRoom) { return; }
            // A selected override removes its ancestor, don't require them to be in a duplicateGroup
            var copies = duplicateLayouts[(room.TargetPalaceNumber == 7, Convert.ToHexString(room.SideView))]
                .Where(copy => !OverridesRoom(room, copy) && !OverridesRoom(copy, room)).ToArray();
            if (copies.Length == 1)
            {
                if (!string.IsNullOrEmpty(room.DuplicateGroup))
                {
                    // Warning("DuplicateGroupMismatch", "Room has DuplicateGroup set but has no duplicates.", new("duplicateGroup", "\"\""));
                }
                return;
            }
            if (copies.Count(copy => copy.Enabled) < 2) { return; }

            var groups = copies.Select(copy => copy.DuplicateGroup).Where(group => !string.IsNullOrEmpty(group))
                .Distinct(StringComparer.Ordinal).ToArray();
            if (groups.Length > 1)
            {
                Warning("DuplicateGroupOverlap", $"Duplicate groups overlap: {string.Join(", ", groups)}.");
                return;
            }
            string expectedGroup = groups.FirstOrDefault() ?? copies.First(copy => copy.Enabled).Name;
            if (room.DuplicateGroup != expectedGroup)
            {
                Warning("DuplicateGroupMismatch", $"Room duplicate group is not synchronized. Set duplicateGroup to \"{expectedGroup}\".",
                    new("duplicateGroup", $"\"{JsonEncodedText.Encode(expectedGroup)}\""));
            }
        }

        private bool OverridesRoom(Room room, Room other)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            while (room.Overrides is { } name && seen.Add(name))
            {
                if (name == other.Name) { return true; }
                if (roomsByName[name].FirstOrDefault() is not { } target) { break; }
                room = target;
            }
            return false;
        }

        private void CheckHeaders<T>(Room room, SideviewEditable<T> sv) where T : struct, Enum
        {
            if (sv.TilesHeader == 0 /* palace room/cave */)
            {
                //No problems found with this (not thoroughly tested)
                if (room.TargetPalaceNumber == 7 && sv.BackgroundPalette != 1) { Warning("BackgroundPalette", "Using an odd background palette"); }

            }
            else if (sv.TilesHeader == 1 /* palace entrance (blue sky)/forest */)
            {
                if (room.TargetPalaceNumber != 7 && sv.BackgroundPalette != 0) { Warning("BackgroundPalette", "Using a background palette > 0 with Palace forest tiles"); }
                else if (room.TargetPalaceNumber == 7 && sv.BackgroundPalette != 1 && !room.IsEntrance) { Warning("BackgroundPalette", "Using a background palette other than 1 with GP forest tiles"); }
            }
            else if (sv.TilesHeader == 3 && room.TargetPalaceNumber == 7 && room.IsBossRoom)
            {
            }
            else
            {
                Warning("TilesHeader", $"Using odd tiles header byte={sv.TilesHeader}");
            }

            if (room.Group == RoomGroup.VANILLA) { return; }

            // We have enough space, it's not worth maintaining rooms with background maps to save a few bytes.
            if (sv.BackgroundMap != 0) { Warning("BackgroundMapInCustomRoom", "Using a background map in custom rooms"); }
        }

        private void CheckPageOverflow<T, U>(SideviewEditable<T> sv, EnemiesEditable<U> ee) where T : struct, Enum where U : struct, Enum
        {
            foreach (var cmd in sv.Commands)
            {
                if (cmd.AbsX + cmd.Width - 1 > 63)
                {
                    Warning("PageOverflow", $" has command that overflows into page 4.\n{cmd.DebugString()}\n{FixedCommandBytes(sv, cmd, fixedCommand =>
                    {
                        fixedCommand.AbsX = Math.Min(63, fixedCommand.AbsX);
                        if (fixedCommand.HasParam()) { fixedCommand.Param = 63 - fixedCommand.AbsX; }
                    })}");
                    break;
                }
                if (cmd.Y < 13 && (cmd.Y + cmd.Height - 1 > 12))
                {
                    Warning("PageOverflow", $" has command that overflows below the last row.\n{cmd.DebugString()}");
                    break;
                }
            }
            foreach (var e in ee.Enemies)
            {
                if (e.X > 63)
                {
                    Warning("PageOverflow", $" has enemy that overflows into page 4.\n{e.DebugString()}\n");
                    break;
                }
                if (e.Y > 12)
                {
                    Warning("PageOverflow", $" has enemy that overflows below the last row.\n{e.DebugString()}\n");
                    break;
                }
            }
        }

        private void CheckDoorsAndItems<T, U>(Room room, SideviewEditable<T> sv, EnemiesEditable<U> ee) where T : struct, Enum where U : struct, Enum
        {
            var lockedDoorCmds = sv.FindAll(o => o.Y < 12 && (int)(object)o.Id == (int)PalaceObjectShared.LOCKED_DOOR);
            var itemCmds = sv.Commands.Where(o => o.HasExtra());

            var lockedDoorEnemies = ee.Enemies.Where(o => (int)(object)o.Id == (int)EnemiesShared.LOCKED_DOOR);
            var elevatorEnemies = ee.Enemies.Where(o => (int)(object)o.Id == (int)EnemiesPalaceShared.ELEVATOR);
            var strikeForJarEnemies = ee.Enemies.Where(o => o.IsStrikeForJarLike());

            if (lockedDoorEnemies.Count() > 0) { Warning("LockedDoorEnemy", "Room uses LockedDoor enemy."); }
            if (elevatorEnemies.Count() > 0) { Warning("ElevatorEnemy", "Room uses Elevator enemy."); }

            if (room.Group == RoomGroup.VANILLA) { return; }

            for (int page = 0; page < 4; page++)
            {
                List<string> itemsOnPage = new();

                foreach (var o in lockedDoorCmds.Where(o => o.Page == page)) { itemsOnPage.Add($"Cmd:{o.Id} ({Convert.ToHexString(o.Bytes)})"); }
                foreach (var o in itemCmds.Where(o => o.Page == page)) { itemsOnPage.Add($"Cmd:{o.Extra} ({Convert.ToHexString(o.Bytes)})"); }
                if (itemsOnPage.Count == 0)
                {
                    continue; // if no locked doors or items are involved, we don't mind.
                }
                foreach (var o in strikeForJarEnemies.Where(o => o.Page == page)) { itemsOnPage.Add($"Enemy:{o.Id} ({Convert.ToHexString(o.Bytes)})"); }

                if (itemsOnPage.Count > 1)
                {
                    Warning("MultipleItemsOnPage", $"Has multiple items on page {page + 1}: {string.Join(", ", itemsOnPage)}");
                }
            }
        }

        private void CheckDoorsKeyRequirement<T>(Room room, SideviewEditable<T> sv) where T : struct, Enum
        {
            var lockedDoorCmds = sv.FindAll(o => o.Y < 12 && (int)(object)o.Id == (int)PalaceObjectShared.LOCKED_DOOR);

            if (lockedDoorCmds.Count > 0 && !room.LinkRequirements.Contains(RequirementType.KEY)) { Warning("LockedDoorNotInRequirements", $"Locked doors in GP are supposed to be in requirements."); }
        }

        private void CheckBossDefeatPage<T>(Room room, SideviewEditable<T> sv, Boss boss, int? palaceNumber)
            where T : struct, Enum
        {
            // Validate both enemy shuffle settings.
            var firstPageEnemyIds = room.GetFixedEnemies(shuffleEnemies: false)
                .Concat(room.GetFixedEnemies(shuffleEnemies: true))
                .Where(enemy => enemy.Page == 0)
                .Select(enemy => enemy.IdByte);
            if (sv.Commands.Any(cmd => cmd.Page == 0 && (cmd.IsItem() || cmd.IsLockedDoor())) ||
                firstPageEnemyIds.Any(id => id is EnemiesRegularPalaceShared.ITEM_IN_PALACE_SPRITE or
                    EnemiesShared.LOCKED_DOOR or EnemiesRegularPalaceShared.STRIKE_FOR_RED_JAR))
            {
                Error("BossDefeatPageOccupied", "Page 0 is reserved for boss defeat. Move its collectable, locked door, or strike-for-jar enemy to another page.");
            }

            if (firstPageEnemyIds.Any(id => boss.IsBossEnemy(id, palaceNumber)))
            {
                Error("BossOnDefeatPage", "In boss rooms page 0's item-presence bit is reserved for tracking boss defeat.");
            }
        }

        private void CheckEnemyPlacements<T, U>(Room room, SideviewEditable<T> sv, EnemiesEditable<U> ee) where T : struct, Enum where U : struct, Enum
        {
            var xEnd = sv.PageCount * 16 - 6;
            foreach (var enemy in ee.Enemies)
            {
                if (!(enemy.IsShufflableSmallOrLarge())) { continue; }
                if (room.HasLeftExit && enemy.X < 5) { Warning("EnemyTooCloseToEntrance", $"Room has an enemy too close to the left entrance: {enemy.DebugString()}"); }
                if (room.HasRightExit && enemy.X > xEnd) { Warning("EnemyTooCloseToEntrance", $"Room has an enemy too close to the right entrance: {enemy.DebugString()}"); }
            }
        }

        private void CheckForFalseWalls<T>(Room room, SideviewEditable<T> sv) where T : struct, Enum
        {
            foreach (var cmd in sv.Commands)
            {
                if (cmd.Id is PalaceObject.WALKTHROUGH_WALL || cmd.Id is GreatPalaceObject.WALKTHROUGH_WALL)
                {
                    if (room.Tags == null || !room.Tags.Contains("WalkthroughWall"))
                    {
                        Warning("WalkthroughWall", $"Room uses walkthrough walls: {cmd.DebugString()}");
                    }
                    break;
                }
            }
        }

        private static void AddOpenCeilingTiles<T>(SideviewEditable<T> sv, bool[,] solidGrid, SortedSet<int> openCeilingTiles) where T : struct, Enum
        {
            int w = sv.PageCount * 16;
            for (var x = 0; x < w; x++)
            {
                if (!solidGrid[x, 0])
                {
                    openCeilingTiles.Add(x);
                }
            }
        }

        private static void AddDropTiles<T>(SideviewEditable<T> sv, bool[,] solidGrid, SortedSet<int> dropTiles) where T : struct, Enum
        {
            int w = sv.PageCount * 16;
            for (var x = 0; x < w; x++)
            {
                if (!solidGrid[x, 12] && !solidGrid[x, 11])
                {
                    dropTiles.Add(x);
                }
            }
        }

        private static void RemoveTilesThatAreLavaPits<T>(List<SideviewMapCommand<T>> pits, SortedSet<int> dropTiles) where T : struct, Enum
        {
            foreach (var pit in pits)
            {
                for (var i = 0; i < pit.Param + 1; i++)
                {
                    dropTiles.Remove(pit.AbsX + i);
                }
            }
        }

        private void CheckDropsOverLava<T>(Room room, SideviewEditable<T> sv, List<SideviewMapCommand<T>> lavaPits, SortedSet<int> openCeilingTiles) where T : struct, Enum
        {
            if (!room.IsDropZone) { return; }

            SortedSet<int> dropTilesOverLava = [];

            foreach (var lavaPit in lavaPits)
            {
                var endX = lavaPit.AbsX + lavaPit.Width;
                for (int x = lavaPit.AbsX; x < endX; x++)
                {
                    if (x < 16 || x > 47) { continue; }
                    if (openCeilingTiles.Contains(x))
                    {
                        if (!sv.Commands.Any(o => o.IsSolid && o.Intersects(x, x, 8, 11)))
                        {
                            dropTilesOverLava.Add(x);
                        }
                    }
                }
            }
            if (dropTilesOverLava.Count > 0)
            {
                Warning("DropOverLava", $"Room is a drop zone over lava at x={ConvertToRangeString(dropTilesOverLava)}");
            }
        }

        private void CheckFallingBlockRooms<T, U>(EnemiesEditable<U> ee, List<SideviewMapCommand<T>> lavaPits, SortedSet<int> dropTiles) where T : struct, Enum where U : struct, Enum
        {
            var singles = ee.Enemies.Where(e => e.Id is EnemiesPalace125.SINGLE_FALLING_BLOCK || e.Id is EnemiesPalace346.SINGLE_FALLING_BLOCK).ToList();
            // Generators create blocks from positions X-5 to X+4 (inclusive)
            var gens = ee.Enemies.Where(e => e.Id is EnemiesPalace125.FALLING_BLOCK_GENERATOR || e.Id is EnemiesPalace346.FALLING_BLOCK_GENERATOR).ToList();

            foreach (var lavaPit in lavaPits)
            {
                var endX = lavaPit.AbsX + lavaPit.Width;
                for (int x = lavaPit.AbsX; x < endX; x++)
                {
                    foreach (var gen in gens)
                    {
                        if (x <= gen.X + 4 && gen.X - 5 <= endX)
                        {
                            Warning("FallingBlockGenerator", $"Room has a falling block generator over lava");
                            return;
                        }
                    }
                    foreach (var single in singles)
                    {
                        if (x <= single.X && single.X <= endX)
                        {
                            Warning("SingleFallingBlock", $"Room has a falling block generator over lava");
                            return;
                        }
                    }
                }
            }

            foreach (var x in dropTiles)
            {
                foreach (var gen in gens)
                {
                    if (x <= gen.X + 4 && gen.X - 5 <= x)
                    {
                        Warning("FallingBlockGenerator", $"Room has a falling block generator over drop");
                        return;
                    }
                }
                foreach (var single in singles)
                {
                    if (x == single.X)
                    {
                        Warning("SingleFallingBlock", $"Room has a falling block generator over drop");
                        return;
                    }
                }
            }
        }

        private void CheckLeftExit(Room room, bool[,] solidGrid)
        {
            bool hasLeftOpeningWall = FindTileOpeningAtX(solidGrid, 0);
            if (room.HasLeftExit && !hasLeftOpeningWall) { Warning("LeftExitNotOpen", "The room needs an opening on its left side for the declared exit."); }
        }

        private void CheckRightExit(Room room, int pageCount, bool[,] solidGrid)
        {
            if (pageCount == 1 && room.HasRightExit) { Warning("SinglePageRightExit", "Single page rooms can not have a right exit"); }
            bool hasRightOpeningWall = FindTileOpeningAtX(solidGrid, (pageCount * 16) - 1);
            if (room.HasRightExit && !hasRightOpeningWall) { Warning("RightExitNotOpen", "The room needs an opening on its right side for the declared exit."); }
        }

        private static bool FindTileOpeningAtX(bool[,] solidGrid, int x, int n = 3)
        {
            int count = 0;
            for (int j = 0; j < solidGrid.GetLength(1); j++)
            {
                count = !solidGrid[x, j] ? count + 1 : 0;
                if (count == n) return true;
            }
            return false;
        }

        private void CheckElevatorsAndDrops<T>(Room room, SideviewEditable<T> sv, bool[,] solidGrid, List<SideviewMapCommand<T>> allElevators, SortedSet<int> dropTiles) where T : struct, Enum
        {
            bool hasMultipleElevators = allElevators.Count > 1;
            if (hasMultipleElevators) { Warning("MultipleExitElevators", "Room has more than one elevator"); }
            int gridWidth = solidGrid.GetLength(0);
            if (allElevators.Any(elevator => elevator.AbsX + 1 >= gridWidth))
            {
                Warning("ElevatorOutsideRoom", "Room has an elevator that extends beyond the last column.");
                allElevators = allElevators.Where(elevator => elevator.AbsX + 1 < gridWidth).ToList();
            }

            foreach (var elevator in allElevators)
            {
                // calculate optimal elevator param (y position)
                if (elevator.CanElevatorGoDown(solidGrid))
                {
                    // if you go above param 2 for down elevators you will respawn below the elevator
                    if (elevator.Param > 2)
                    {
                        Warning("ElevatorParam", $"Down elevator has param > 2.\n{FixedCommandBytes(sv, elevator, command => command.Param = 2)}");
                    }
                }
                else
                {
                    int y = 0;
                    for (; y < 11; y++)
                    {
                        if (solidGrid[elevator.AbsX, y] && solidGrid[elevator.AbsX + 1, y]) { break; }
                    }
                    if (y < 3) { continue; /* not up elevator */ }
                    int optimalParam = Math.Min((11 - y) * 2, 0xf);
                    if (Math.Abs(elevator.Param - optimalParam) > 2) // allow a little offset from the optimal position for style
                    {
                        Warning("ElevatorParam", $"Up elevator optimal param is {optimalParam}.\n{FixedCommandBytes(sv, elevator, command => command.Param = optimalParam)}");
                    }
                }
            }

            // skip non-exit elevators
            var exitElevators = allElevators.Where(elevator => elevator.HasOpenElevatorShaft(solidGrid)).ToList();

            foreach (var elevator in exitElevators)
            {
                var x = elevator.AbsX;
                var pageX = x % 16;
                if (pageX < 7) { Warning("ElevatorNotCentered", $"Elevator.xpos={x} is too far left on the page"); }
                if (pageX > 7) { Warning("ElevatorNotCentered", $"Elevator.xpos={x} is too far right on the page"); }
            }

            if (room.HasUpExit)
            {
                if (exitElevators.Count == 0) { Warning("ElevatorMissing", "Room has no exit elevator but is marked as having an up exit"); }
                else
                {
                    if (!exitElevators.Any(elevator => elevator.CanElevatorGoUp(solidGrid)))
                    {
                        Warning("ElevatorCannotGoUp", "Elevator cannot go up but room is marked as having an up exit");
                    }
                }
            }
            if (room.HasDownExit && !room.HasDrop)
            {
                if (exitElevators.Count == 0) { Warning("ElevatorMissing", "Room has no exit elevator but is marked as having a down exit"); }
                else
                {
                    if (!exitElevators.Any(elevator => elevator.CanElevatorGoDown(solidGrid)))
                    {
                        Warning("ElevatorCannotGoDown", "Elevator cannot go down but room is marked as having a down exit");
                    }
                }
            }
            if (room.IsDropZone)
            {
                if (exitElevators.Any(elevator => elevator.CanElevatorGoUp(solidGrid)))
                {
                    Warning("ElevatorUpInDropZone", "Room cannot be a drop zone that has an up elevator");
                }
            }

            if (room.HasDownExit || room.LinkedRoomName is { } linkedName1 && roomsByName[linkedName1].Any(linked => linked.HasDownExit))
            {
                foreach (var elevator in exitElevators)
                {
                    dropTiles.Remove(elevator.AbsX);
                    dropTiles.Remove(elevator.AbsX + 1);
                }
            }

            if (!room.HasDrop && (room.LinkedRoomName is not { } linkedName2 || !roomsByName[linkedName2].Any(linked => linked.HasDrop)))
            {
                // probably this is something like a bridge over a drop that you can't get to
                if (dropTiles.Count > 0) { Warning("DropTilesInNonDropRoom", $"Room is not a drop room, but has drop tiles at x={ConvertToRangeString(dropTiles)}"); }
            }
            else
            {
                if (dropTiles.Count == 0)
                {
                    Warning("NoDropTilesInDropRoom", "Room HasDrop but no drop tiles found.");
                }
                else
                {
                    var badDropTiles = dropTiles.Where(x => x < DROP_MIN_X || x > DROP_MAX_X).ToArray();
                    if (badDropTiles.Length > 0)
                    {
                        Warning("DropTilesOutsideRange", $"Drop tiles outside of valid range at x={ConvertToRangeString(badDropTiles)}");
                    }

                    if (dropTiles.Any(x => x / 16 == 2) &&
                        (room.HasUpExit || room.LinkedRoomName is { } linkedName3 && roomsByName[linkedName3].Any(linked => linked.HasUpExit)))
                    {
                        Warning("DropConnectorConflict", "A drop on page 2 and an up elevator share the third connection slot.");
                    }
                }
            }
            if (room.HasDroppableElevator)
            {
                if (exitElevators.Count == 0) { Warning("ElevatorMissing", "HasDroppableElevator==true but room has no elevator"); }
                else { CheckElevatorDropConnector(room, exitElevators[0].Page); }
            }
        }

        private void CheckElevatorDropConnector(Room room, int dropScreen)
        {
            switch (dropScreen)
            {
                case 0:
                    if (room.HasLeftExit) { Warning("DropConnectorConflict", "Drop on first page and Left exit cannot both use the 1st connection byte"); }
                    break;
                case 2:
                    if (room.HasUpExit) { Warning("DropConnectorConflict", "Drop on third page and Up elevator exit cannot both use the 3rd connection byte"); }
                    break;
                case 3:
                    if (room.HasRightExit) { Warning("DropConnectorConflict", "Drop on fourth page and Right exit cannot both use the 4th connection byte"); }
                    break;
            }
        }

        private void CheckDropZones(Room room, bool[,] solidGrid, SortedSet<int> openCeilingTiles)
        {
            if (!room.IsDropZone) { return; }
            SortedSet<int> shouldBeOpen = new(Enumerable.Range(16, 32));
            shouldBeOpen.IntersectWith(openCeilingTiles);
            if (shouldBeOpen.Count < 6) // not sure what is the lowest allowed
            {
                Warning("DropZoneNotOpen", $"Is drop zone but is only open at x={ConvertToRangeString(shouldBeOpen)}");
            }
            int lastRespawnColumn = Math.Min(DROP_MAX_X, solidGrid.GetLength(0) - 1);
            for (int x = DROP_MIN_X; x < lastRespawnColumn; x++)
            {
                if (!FindTileOpeningAtX(solidGrid, x))
                {
                    // you'd respawn at y = 0 inside the wall in this case
                    // a few untested theories below
                    if (!solidGrid[x, 0]) // small 1 gap tile at top could be enough to break free?
                    {
                        continue;
                    }
                    if (!solidGrid[x, 2] && !solidGrid[x, 3]) // 2-high opening under where you would respawn in the wall - does that mean you fall down?
                    {
                        continue;
                    }
                    if (!solidGrid[x - 1, 0] && !solidGrid[x - 1, 1]) // 2-high opening to the left of where you'll spawn - can you just walk out?
                    {
                        continue;
                    }
                    if (!solidGrid[x + 1, 0] && !solidGrid[x + 1, 1]) // 2-high opening to the right
                    {
                        continue;
                    }
                    Warning("DropZoneNoRespawnPoint", $"Is drop zone but there is no respawn point at x={x}");
                    break;
                }
            }
        }

        private static string ConvertToRangeString(IEnumerable<int> numbers)
        {
            return string.Join(",", numbers
                .Select((num, index) => new { num, index })
                .GroupBy(x => x.num - x.index) // group by how many numbers skipped
                .Select(g => g.Count() > 1 ? $"{g.First().num}-{g.Last().num}" : $"{g.First().num}"));
        }

        private static string FixedCommandBytes<T>(SideviewEditable<T> sideview, SideviewMapCommand<T> command,
            Action<SideviewMapCommand<T>> edit) where T : struct, Enum
        {
            var commands = sideview.Commands;
            var copy = sideview.Copy();
            edit(copy.Commands[commands.IndexOf(command)]);
            return $"Fixed bytes:\n{Convert.ToHexString(copy.Finalize())}\n\n";
        }

        private void Warning(string id, string message, RoomFieldSuggestion? suggestion = null)
        {
            if (currentInput.Room.SuppressWarnings?.Contains(id) == true) { return; }
            Add(id, RoomDiagnosticSeverity.Warning, message, isMirrored ? null : suggestion);
        }

        private void Error(string id, string message) => Add(id, RoomDiagnosticSeverity.Error, message);

        private void Add(string id, RoomDiagnosticSeverity severity, string message, RoomFieldSuggestion? suggestion = null) => diagnostics.Add(
            new RoomDiagnostic(id, severity, currentInput.Source, currentInput.RoomIndex,
                currentInput.Room.Name, isMirrored, message) { SuggestedField = suggestion });
    }
}
