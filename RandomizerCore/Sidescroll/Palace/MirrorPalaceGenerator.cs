using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Z2Randomizer.RandomizerCore.Enemy;

namespace Z2Randomizer.RandomizerCore.Sidescroll.Palace;

using Z2Randomizer.RandomizerCore.Sidescroll.Room;

/// <summary>Builds a mirrored palace from a random walk along the center and right side.</summary>
/// <remarks>
/// The walk favors horizontal steps and increases the chance of drops. The
/// generator reflects the right-hand coordinates and exits across the center
/// column. During room placement, it pairs mirrored rooms on the left with
/// their original versions on the right where possible.
/// </remarks>
public class MirrorPalaceGenerator : RandomWalkCoordinatePalaceGenerator
{
    private const float DROP_CHANCE = 0.3f;
    private readonly float? MINI_BOSS_CHANCE = 0.2f;
    private const float MIN_EFFECTIVE_PALACE = 1.0f;
    private static readonly TableWeightedRandom<int> WeightedRandomDirections = new([
        (0, 14),  // left
        (1, 6),  // down
        (2, 6),  // up
        (3, 8),  // right
    ]);

    private static ImmutableHashSet<RoomExitType> UNMIRRORABLE_SHAPES = new HashSet<RoomExitType>([
        RoomExitType.DROP_ELEVATOR_UP,
        RoomExitType.DROP_RIGHT_T,
        RoomExitType.DROP_LEFT_T,
        RoomExitType.DROP_FOUR_WAY
    ]).ToImmutableHashSet();

    protected override IWeightedSampler<int> GetDirectionWeights(int palaceNumber)
    {
        return WeightedRandomDirections;
    }

    protected override async Task<Dictionary<Coord, RoomExitType>> GetPalaceShape(RandomizerProperties props, Palace palace, RoomPool roomPool, Random r, int roomCount)
    {
        int rightSideCount = roomCount / 2 + 1;
        Dictionary<Coord, RoomExitType> palaceShape = await base.GetPalaceShape(props, palace, roomPool, r, rightSideCount);
        var nonLeftCoords = palaceShape.Keys;
        var centerCoords = nonLeftCoords.Where(coord => coord.X == 0).Except([new(0, 0)]);
        var rightCoords = nonLeftCoords.Where(coord => coord.X > 0).ToArray();

        foreach (var coord in centerCoords)
        {
            var shape = palaceShape[coord];
            if (shape.ContainsRight())
            {
                palaceShape[coord] = shape.AddLeft();
            }
        }

        foreach (var right in rightCoords)
        {
            Coord left = new(-right.X, right.Y);
            palaceShape[left] = palaceShape[right].Mirror();
        }

        return palaceShape;
    }

    /// build the shape of the right side only - don't allow expanding left of center
    protected override bool CanExpandTo(Coord currentCoord, Coord nextCoord, Room entrance)
    {
        return !(nextCoord == Coord.Uninitialized
            || nextCoord.X < 0
            || (currentCoord == Coord.Uninitialized && nextCoord == new Coord(1, 0) && !entrance.HasRightExit)
            || (currentCoord == Coord.Uninitialized && nextCoord == new Coord(0, 1) && !entrance.HasUpExit)
            || (currentCoord == Coord.Uninitialized && nextCoord == new Coord(0, -1) && !entrance.HasDownExit)
        );
    }

    /// Only the the boss room shape and its mirror are allowed
    protected override IEnumerable<RoomExitType> GetItemRoomShapes(RoomPool roomPool, Palace palace)
    {
        Debug.Assert(palace.BossRoom != null);
        var bossRoomShape = palace.BossRoom.CategorizeExits();
        return new RoomExitType[]{ bossRoomShape.Mirror(), bossRoomShape }.Intersect(roomPool.GetItemRoomShapes());
    }

    protected override int GetBossMinDistance(RandomizerProperties props, int palaceNumber)
    {
        if (palaceNumber == 7)
        {
            // still just use the selected value for GP
            return props.DarkLinkMinDistance;
        }

        double length = props.PalaceLengths[palaceNumber - 1];

        return (int)Math.Round(length / 3);
    }


    protected override bool ValidateShape(Palace palace, Dictionary<Coord, RoomExitType> palaceShape)
    {
        // reject unmirrorable drop shapes
        if (UNMIRRORABLE_SHAPES.Intersect(palaceShape.Values).Any())
        {
            return false;
        }

        int palaceSize = palaceShape.Count;
        var centerRooms = palaceShape.Where(pair => pair.Key.X == 0);
        int centerRoomCount = centerRooms.Count();
        if (centerRoomCount * 2 > palaceSize)
        {
            return false;
        }

        var center4Ways = centerRooms.Where(pair => pair.Value == RoomExitType.FOUR_WAY);
        int center4WayCount = center4Ways.Count();
        if (center4WayCount > 0)
        {
            return false;
        }

        var shapeCounts = palaceShape.GroupBy(kvp => kvp.Value).ToDictionary(v => v.Key, v => v.Count());
        var verticalCount = shapeCounts.GetValueOrDefault(RoomExitType.VERTICAL_PASSTHROUGH, 0);
        //var fourwayCount = shapeCounts.GetValueOrDefault(RoomExitType.FOUR_WAY, 0);
        // disallow too many vertical rooms
        if (verticalCount * 7 > palaceSize)
        {
            return false;
        }

        // pretty strong effective palace check to force boss and items to be spread out
        return VanillaWeightedPalaceGenerator.EffectivePalaceCheck(palace, palaceShape, palaceSize, MIN_EFFECTIVE_PALACE);
    }

    protected override float GetDropChance() => DROP_CHANCE;

    // Since minibosses are mirrored and duplicated, we only allow one miniboss placement per palace.
    protected override float? GetMiniBossChance(Palace palace)
        => palace.AllRooms.Any(room => room.Boss != Boss.NONE && !room.IsBossRoom) ? 0f : MINI_BOSS_CHANCE;

    protected override List<Room> GetNormalRoomsForExitType(RoomPool roomPool, Coord roomCoords, RoomExitType roomExitType)
    {
        var shape = roomExitType;
        if (roomCoords.X < 0)
        {
            shape = shape.Mirror();
        }
        return base.GetNormalRoomsForExitType(roomPool, roomCoords, shape);
    }

    protected override Room? SelectRoomForCoord(Palace palace, RoomPool rooms, RoomPool roomPool, Dictionary<Coord, RoomExitType> palaceShape, Coord roomCoords, bool dropZone, List<Room> shuffledRoomCandidates)
    {
        var x = roomCoords.X;
        Coord mirrorCoords = new(-x, roomCoords.Y);

        var nonLinkedCandidates = shuffledRoomCandidates.Where(room => room.LinkedRoomName == null).ToList();

        if (x == 0) // center column
        {
            return base.SelectRoomForCoord(palace, rooms, roomPool, palaceShape, roomCoords, dropZone, nonLinkedCandidates);
        }

        if (x < 0) // left-side (will be populated before right-side in the sequence)
        {
            var mirrorableCandidates = shuffledRoomCandidates.Where(room =>
                room.CanBeMirrored() && (room.LinkedRoomName is not { } companionName ||
                                         rooms.LinkedRooms[companionName].CanBeMirrored()))
                .ToList();
            Room? unmirrored = base.SelectRoomForCoord(palace, rooms, roomPool, palaceShape, roomCoords, dropZone, mirrorableCandidates);
            if (unmirrored == null) { return null; }
            Room mirrored = unmirrored.Mirror<PalaceObject, EnemiesPalace125>();
            // Mirror each segment individually
            if (unmirrored.LinkedRoomName is { } linkedName)
            {
                mirrored.LinkedRoom = rooms.LinkedRooms[linkedName].Mirror<PalaceObject, EnemiesPalace125>();
            }
            return mirrored;
        }

        // right-side
        Room? mirrorRoom = palace.AllRooms.FirstOrDefault(room => room.coords == mirrorCoords);
        Debug.Assert(mirrorRoom != null);

        if (mirrorRoom != null && mirrorRoom.CanBeMirrored())
        {
            Room? unmirrored = rooms.NormalRooms.SingleOrDefault(room => room.Name == mirrorRoom.Name);
            // Elevator stubs face the same direction on both sides. Let shape filling
            // pick the opposite-facing fallback for a horizontal stub.
            if (unmirrored == null && mirrorRoom.IsStub)
            {
                var exitType = mirrorRoom.CategorizeExits();
                return exitType is RoomExitType.DEADEND_EXIT_UP or RoomExitType.DEADEND_EXIT_DOWN ? mirrorRoom : null;
            }
            Debug.Assert(unmirrored != null);
            // I don't think merging linked rooms here is needed
            return unmirrored;
        }
        else // left-side room is not a normal room, so just pick any (not linked) room
        {
            return base.SelectRoomForCoord(palace, rooms, roomPool, palaceShape, roomCoords, dropZone, nonLinkedCandidates);
        }
    }

    public override bool AllReachable(RandomizerProperties props, Palace palace)
    {
        return palace.AllReachable(
            props,
            allowMiniBossEnterGoingLeft: true,
            allowFinalBossEnterGoingLeft: false);
    }
}
