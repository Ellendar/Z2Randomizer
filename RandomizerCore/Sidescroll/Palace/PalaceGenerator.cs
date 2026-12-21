using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;

namespace Z2Randomizer.RandomizerCore.Sidescroll.Palace;

using Z2Randomizer.RandomizerCore.Sidescroll.Room;

public abstract class PalaceGenerator
{
    private readonly float? MINI_BOSS_CHANCE = null;

    protected const int ROOM_SHUFFLE_ATTEMPT_LIMIT = 100;
    protected const int DROP_PLACEMENT_FAILURE_LIMIT = 100;
    protected const int ROOM_PLACEMENT_FAILURE_LIMIT = 100;
    //protected const int DUPLICATE_PREVENTION_CUTOFF_THRESHOLD = 5000;

    protected static readonly IEqualityComparer<byte[]> byteArrayEqualityComparer = new Util.StandardByteArrayEqualityComparer();

    internal abstract Task<Palace> GeneratePalace(RandomizerProperties props, RoomPool rooms, Random r, int roomCount, int palaceNumber, int attempt);

    public virtual bool AddKeysForKeyLogic(RandomizerProperties props, Palace palace, bool createKeys, Random r)
    {
        if (props.RequiresSmallKeyValidation(palace.Number))
        {
            bool solvable = palace.SolveKeyLogic(RequirementTypeExtensions.ALL, !props.BossItem, 0, createKeys, r);
            if (!solvable)
            {
                return false;
            }
        }
        return true;
    }

    public virtual bool AllReachable(RandomizerProperties props, Palace palace)
    {
        return palace.AllReachable(props);
    }

    protected virtual float? GetMiniBossChance(Palace palace) => MINI_BOSS_CHANCE;

    protected static bool AllowDuplicatePrevention(RandomizerProperties props, int palaceNumber)
    {
        if (RoomPoolConfigs.PotentialRoomPools(props.RoomPoolOption) >= 2)
        {
            return true;
        }
        if (palaceNumber < 7)
        {
            //Short normal palace should always be safe regardless of which palace set is being used
            if (props.PalaceLengths[palaceNumber - 1] < 22) // may need to be adjusted
            {
                return true;
            }
            //Vanilla only is too small for full palaces probably (and maybe some vanilla only groups)
            if (!props.AllowV4Rooms && !props.AllowV5_0Rooms)
            {
                return false;
            }
            return true;
        }
        else
        {
            //Short GP is ok with any 2 groups
            if (props.PalaceLengths[6] < 35) // may need to be adjusted
            {
                if (props.AllowV4Rooms && props.AllowV5_0Rooms
                    || props.AllowV5_0Rooms && props.AllowVanillaRooms
                    || props.AllowV4Rooms && props.AllowVanillaRooms)
                {
                    return true;
                }
                return false;
            }
            //Right now same logic with long GP, but this is likely wrong
            else
            {
                if (props.AllowV4Rooms && props.AllowV5_0Rooms
                    || props.AllowV5_0Rooms && props.AllowVanillaRooms
                    || props.AllowV4Rooms && props.AllowVanillaRooms)
                {
                    return true;
                }
            }
            return false;
        }
    }

    [Conditional("DEBUG")]
    public static void DebugCheckDuplicates(RandomizerProperties props, Palace palace)
    {
        switch (props.PalaceStyles[palace.Number - 1])
        {
            case PalaceStyle.VANILLA:
            case PalaceStyle.SHUFFLED:
            case PalaceStyle.TOWER:
            case PalaceStyle.SEQUENTIAL:
            case PalaceStyle.RANDOM_WALK: // not implemented
            case PalaceStyle.VANILLA_WEIGHTED: // based on Random Walk
            case PalaceStyle.MIRROR: // based on Random Walk
                return;
        }
        if (!AllowDuplicatePrevention(props, palace.Number)) { return; }
        if (props.NoDuplicateRoomsBySideview)
        {
            HashSet<byte[]> usedRoomVariants = new(byteArrayEqualityComparer);
            for (int i = 0; i < palace.AllRooms.Count; i++)
            {
                var room = palace.AllRooms[i];
                if (room.Group == RoomGroup.STUBS) { continue; }
                if (room.HasItem) { continue; }
                if (room.LinkedRoom != null) { continue; }
                var sideviewBytes = room.SideView;
                Debug.Assert(!usedRoomVariants.Contains(sideviewBytes));
                usedRoomVariants.Add(sideviewBytes);
            }
        }
    }
}
