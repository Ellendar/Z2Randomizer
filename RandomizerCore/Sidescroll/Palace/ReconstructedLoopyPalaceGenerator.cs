using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Z2Randomizer.RandomizerCore.Sidescroll.Palace;

using Z2Randomizer.RandomizerCore.Sidescroll.Room;

/// <summary>Builds a reconstructed palace with a preference for longer loops.</summary>
/// <remarks>
/// Removes drop rooms from the room pool and limits dead ends to entrances,
/// boss rooms, and item rooms. When pairing open exits, it tries rooms farther
/// away in the current graph first. Reachability also allows entering miniboss
/// and final boss rooms while moving left.
/// </remarks>
public class ReconstructedLoopyPalaceGenerator(CancellationToken ct) : ReconstructedPalaceGenerator(ct)
{
    internal override Task<Palace> GeneratePalace(RandomizerProperties props, RoomPool rooms, Random r, int roomCount, int palaceNumber, int attempt)
    {
        rooms.RemoveRooms(room => room.HasDrop);
        rooms.RemoveRooms(room => !room.IsEntrance && !room.IsBossRoom && !room.HasItem
                                  && RoomExitTypeExtensions.DEADENDS.Contains(room.CategorizeExits()));
        return base.GeneratePalace(props, rooms, r, roomCount, palaceNumber, attempt);
    }

    public override void Consolidate(List<Room> openRooms, RandomizerProperties props, int palaceNumber)
    {
        Room[] openCopy = new Room[openRooms.Count];
        openRooms.CopyTo(openCopy); // shallow copy 
        foreach (Room r2 in openCopy)
        {
            var furthestFirst = openRooms.OrderBy(room => -Palace.RoomDistance(r2, room));
            foreach (Room r3 in furthestFirst)
            {
                if (r2 != r3 && openRooms.Contains(r2) && openRooms.Contains(r3))
                {
                    if (AttachToOpen(r2, r3, openRooms))
                    {
                        break;
                    }
                }
            }
        }
    }

    public override bool AllReachable(RandomizerProperties props, Palace palace)
    {
        return palace.AllReachable(
            props,
            allowMiniBossEnterGoingLeft: true,
            allowFinalBossEnterGoingLeft: true);
    }
}
