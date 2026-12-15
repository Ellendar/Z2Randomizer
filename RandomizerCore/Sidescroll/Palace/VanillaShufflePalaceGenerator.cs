using System;
using System.Threading.Tasks;

namespace Z2Randomizer.RandomizerCore.Sidescroll.Palace;

using Z2Randomizer.RandomizerCore.Sidescroll.Room;

/// <summary>Builds the vanilla palace, then shuffles where its exits lead.</summary>
/// <remarks>
/// Starts with the room graph produced by <see cref="VanillaPalaceGenerator"/>.
/// <see cref="Palace.ShuffleRooms"/> swaps destinations within each exit
/// direction and shuffles drops separately. The generator retries until the
/// graph passes reachability, drop, and Great Palace checks or reaches its
/// attempt limit.
/// </remarks>
public class VanillaShufflePalaceGenerator() : VanillaPalaceGenerator()
{
    internal override async Task<Palace> GeneratePalace(RandomizerProperties props, RoomPool rooms, Random r, int roomCount, int palaceNumber, int attempt)
    {
        Palace palace = await base.GeneratePalace(props, rooms, r, roomCount, palaceNumber, attempt);

        palace.ResetRooms();
        palace.ShuffleRooms(r);

        int tries = 0;
        while (
            !palace.AllReachable(props) 
            || (palaceNumber == 7 && props.RequireTbird && !palace.RequiresThunderbird())
            || (palaceNumber == 7 && !palace.IsBossRoomAtLeastMinDistance(props.DarkLinkMinDistance))
            || palace.HasDisallowedDrop(props.BossRoomsExitToPalace[palace.Number - 1], props.PalaceDropStyle, r)
        )
        {
            palace.ResetRooms();
            palace.ShuffleRooms(r);
            if (++tries > ROOM_SHUFFLE_ATTEMPT_LIMIT)
            {
                palace.IsValid = false;
                return palace;
            }
        }
        return palace;
    }
}
