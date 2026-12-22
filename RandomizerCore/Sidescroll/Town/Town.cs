using DynamicData;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Text;
using Z2Randomizer.RandomizerCore.Enemy;

namespace Z2Randomizer.RandomizerCore.Sidescroll.Town;

public class Town
{

    public string Name { get; set; } = "";
    public TownType? Type { get; set; }

    public List<TownMap> TownMaps { get; } = [];

    //When custom towns happen, make this real
    //public Town(string townJson)

    public Town(List<TownMap> townMaps, Dictionary<int, byte[]> connections, Dictionary<int, byte[]> doorConnections)
    {
        Debug.Assert(connections.Count == doorConnections.Count);
        TownMaps = townMaps;
        foreach (TownMap townMap in townMaps.OrderBy(i => i.Map).Where(i => !i.IsInternalLocation || (i.Map == 57 && Type == TownType.DARUNIA)))
        {
            if (connections.TryGetValue(townMap.Map, out var connectionsRaw))
            {
                byte connectionMap = (byte)((connectionsRaw[0] & 0xFC) >> 2);
                townMap.Left = townMaps.FirstOrDefault(i => i.Map == connectionMap);
                connectionMap = (byte)((connectionsRaw[3] & 0xFC) >> 2);
                townMap.Right = townMaps.FirstOrDefault(i => i.Map == connectionMap);
            }

            if (doorConnections.TryGetValue(townMap.Map, out var doorConnectionsRaw))
            {
                byte connectionMap = (byte)((doorConnectionsRaw[0] & 0xFC) >> 2);
                townMap.Door0 = townMaps.FirstOrDefault(i => i.Map == connectionMap);
                connectionMap = (byte)((doorConnectionsRaw[1] & 0xFC) >> 2);
                townMap.Door1 = townMaps.FirstOrDefault(i => i.Map == connectionMap);
                connectionMap = (byte)((doorConnectionsRaw[2] & 0xFC) >> 2);
                townMap.Door2 = townMaps.FirstOrDefault(i => i.Map == connectionMap);
                connectionMap = (byte)((doorConnectionsRaw[3] & 0xFC) >> 2);
                townMap.Door3 = townMaps.FirstOrDefault(i => i.Map == connectionMap);
            }
        }
    }

    /// <summary>
    /// Returns a new list of collectables obtainable from the given entrance with the supplied
    /// requirements, in traversal order with one entry per reachable item slot.
    /// Using all in-logic requirements gives the same slot order used by <see cref="SetCollectables"/>.
    /// </summary>
    /// <param name="entranceDirection">The direction of entry (west or east).</param>
    /// <param name="requireables">The requirements currently satisfied by the player.</param>
    /// <param name="shufflableItemsOnly">Whether to exclude fixed slots.</param>
    /// <exception cref="ArgumentException">The nonempty town was queried with an invalid entrance direction.</exception>
    public List<Collectable> GetGettableItems(Direction entranceDirection, IReadOnlySet<RequirementType> requireables, bool shufflableItemsOnly = false)
    {
        return GetCollectableMaps(entranceDirection, requireables, shufflableItemsOnly)
            .Select(map => map.Collectable!.Value).ToList();
    }

    // Keep the slot order and entrance scope identical for item queries and mutations.
    private List<TownMap> GetCollectableMaps(Direction entranceDirection, IReadOnlySet<RequirementType> requireables, bool shufflableItemsOnly)
    {
        if (TownMaps.Count == 0)
        {
            return [];
        }

        TownMap startMap = entranceDirection switch
        {
            Direction.WEST => TownMaps.First(i => i.Left == null && !i.IsInternalLocation),
            Direction.EAST => TownMaps.First(i => i.Right == null && !i.IsInternalLocation),
            _ => throw new ArgumentException("Invalid entrance direction. Towns can only enter from the west/east")
        };

        List<TownMap> collectableMaps = [];

        List<TownMap> checkedMaps = [];
        List<TownMap> mapsToCheck = [startMap];
        TownMap currentMap;
        do
        {
            currentMap = mapsToCheck[0];
            if (currentMap.AccessRequirements.AreSatisfiedBy(requireables))
            {
                if (currentMap.Door0 != null && !checkedMaps.Contains(currentMap.Door0) && !mapsToCheck.Contains(currentMap.Door0))
                {
                    mapsToCheck.Add(currentMap.Door0);
                }
                if (currentMap.Door1 != null && !checkedMaps.Contains(currentMap.Door1) && !mapsToCheck.Contains(currentMap.Door1))
                {
                    mapsToCheck.Add(currentMap.Door1);
                }
                if (currentMap.Door2 != null && !checkedMaps.Contains(currentMap.Door2) && !mapsToCheck.Contains(currentMap.Door2))
                {
                    mapsToCheck.Add(currentMap.Door2);
                }
                if (currentMap.Door3 != null && !checkedMaps.Contains(currentMap.Door3) && !mapsToCheck.Contains(currentMap.Door3))
                {
                    mapsToCheck.Add(currentMap.Door3);
                }
                if (entranceDirection == Direction.WEST
                    //This is a hacky fix for the darunia upstab guy intermediary room, which is the only vanilla room
                    //after shortenWizards that connects to another internal room. Normal internal rooms specifically need
                    //to not consider their connections because there's often multiple rooms in the same map,
                    //but this specific one does so it's special cased here. This will need to be fixed for custom towns.
                    && (!currentMap.IsInternalLocation || (currentMap.Map == 57 && Type == TownType.DARUNIA))
                    && currentMap.Right != null
                    && !checkedMaps.Contains(currentMap.Right)
                    && !mapsToCheck.Contains(currentMap.Right))
                {
                    mapsToCheck.Add(currentMap.Right);
                }
                if (entranceDirection == Direction.EAST
                    && !currentMap.IsInternalLocation
                    && currentMap.Left != null
                    && !checkedMaps.Contains(currentMap.Left)
                    && !mapsToCheck.Contains(currentMap.Left))
                {
                    mapsToCheck.Add(currentMap.Left);
                }
                if (currentMap.Collectable != null && (currentMap.CollectableIsShufflable || !shufflableItemsOnly))
                {
                    collectableMaps.Add(currentMap);
                }
            }
            checkedMaps.Add(currentMap);
            mapsToCheck.Remove(currentMap);
        }
        while (mapsToCheck.Count > 0);

        return collectableMaps;
    }

    public bool CanBeTraversed(IReadOnlySet<RequirementType> requireables)
    {
        TownMap leftMap = TownMaps.First(i => i.Left == null && !i.IsInternalLocation);

        //This currently only checks left-right because all towns are either bi-directionally traversable or oneway deadending right (new kasuto)
        //This means it will perform weirdly if you somehow create a monodirectional town entered from the right that you also
        //for some reason set as a connection. Don't do that.
        List<TownMap> coveredMaps = [];
        TownMap currentMap = leftMap;
        while (coveredMaps.Count < 63)
        {
            if (coveredMaps.Contains(currentMap))
            {
                throw new Exception($"Loop detected in town connection routing. Check your town connections for town {Name}.");
            }
            if (!currentMap.AccessRequirements.AreSatisfiedBy(requireables))
            {
                return false;
            }
            if (currentMap.RightExitIsOutside)
            {
                return true;
            }
            if (currentMap.Right == null)
            {
                return false;
            }
            coveredMaps.Add(currentMap);
            currentMap = currentMap.Right;
        }
        throw new ImpossibleException("Too many non-looping maps in town traversal check");
    }

    /// <summary>
    /// Counts item slots reachable from the given entrance with all in-logic requirements.
    /// Duplicate collectables count separately; maps without a collectable are not slots.
    /// </summary>
    /// <param name="entranceDirection">The direction of entry (west or east).</param>
    /// <param name="shufflableOnly">Whether to count only shufflable slots.</param>
    /// <exception cref="ArgumentException">The nonempty town was queried with an invalid entrance direction.</exception>
    public int GetCollectableCount(Direction entranceDirection, bool shufflableOnly = false)
    {
        return GetCollectableMaps(entranceDirection, RequirementTypeExtensions.ALL, shufflableOnly).Count;
    }

    /// <summary>
    /// Assigns one collectable to each eligible item slot reachable from the given entrance
    /// with all in-logic requirements, in the same traversal order as <see cref="GetGettableItems"/>.
    /// All input is enumerated and the count validated before any slots are changed.
    /// An empty input is required when no slots are eligible.
    /// </summary>
    /// <param name="entranceDirection">The direction of entry (west or east).</param>
    /// <param name="collectables">Exactly one collectable per eligible slot, in traversal order.</param>
    /// <param name="shufflableOnly">Whether to restrict the write to shufflable slots.</param>
    /// <exception cref="ArgumentNullException"><paramref name="collectables"/> is null.</exception>
    /// <exception cref="ArgumentException">The input count does not match the eligible slots,
    /// or the entrance direction is invalid for a nonempty town.</exception>
    public void SetCollectables(Direction entranceDirection, IEnumerable<Collectable> collectables, bool shufflableOnly = false)
    {
        ArgumentNullException.ThrowIfNull(collectables);
        List<TownMap> collectableMaps = GetCollectableMaps(entranceDirection, RequirementTypeExtensions.ALL, shufflableOnly);
        List<Collectable> items = [.. collectables];
        if (items.Count != collectableMaps.Count)
        {
            throw new ArgumentException($"Expected {collectableMaps.Count} town collectables, but received {items.Count}.", nameof(collectables));
        }

        for (int i = 0; i < items.Count; i++)
        {
            collectableMaps[i].Collectable = items[i];
        }
    }

    /// <summary>
    /// Replaces exactly one matching collectable reachable from the given entrance with all in-logic
    /// requirements. Chooses the first matching slot in traversal order, or a random match if an RNG is supplied.
    /// </summary>
    /// <param name="entranceDirection">The direction of entry (west or east).</param>
    /// <param name="toReplace">The collectable to find.</param>
    /// <param name="replacement">The collectable to assign.</param>
    /// <param name="r">An optional RNG for choosing among matching slots.</param>
    /// <param name="shufflableOnly">Whether to restrict the search to shufflable slots.</param>
    /// <returns>True if a matching slot was found and assigned; false if none matched, without modifying any collectables.</returns>
    /// <exception cref="ArgumentException">The nonempty town was queried with an invalid entrance direction.</exception>
    public bool ReplaceCollectable(Direction entranceDirection, Collectable toReplace, Collectable replacement, Random? r = null, bool shufflableOnly = false)
    {
        List<TownMap> replacementCandidates = GetCollectableMaps(entranceDirection, RequirementTypeExtensions.ALL, shufflableOnly)
            .Where(map => map.Collectable == toReplace).ToList();
        if (replacementCandidates.Count == 0)
        {
            return false;
        }
        if (r != null)
        {
            replacementCandidates.FisherYatesShuffle(r);
        }
        replacementCandidates[0].Collectable = replacement;
        return true;
    }

    public TownMap? GetWizard()
    {
        if (Type == null) return null;

        VanillaTownMap map = Type switch
        {
            TownType.RAURU => VanillaTownMap.RAURU_WIZARD,
            TownType.RUTO => VanillaTownMap.RUTO_WIZARD,
            TownType.SARIA => VanillaTownMap.SARIA_WIZARD,
            TownType.MIDO => VanillaTownMap.MIDO_WIZARD,
            TownType.NABOORU => VanillaTownMap.NABOORU_WIZARD,
            TownType.DARUNIA => VanillaTownMap.DARUNIA_WIZARD,
            TownType.NEW_KASUTO => VanillaTownMap.NEW_KASUTO_WIZARD,
            TownType.OLD_KASUTO => VanillaTownMap.OLD_KASUTO_WIZARD,
            TownType.BAGU => VanillaTownMap.BAGU_INDOORS,
            _ => throw new ImpossibleException("Unrecognized town type in GetWizard()")
        };
        return GetTownMap(map);
    }

    public TownMap? GetTownMap(int mapNumber)
    {
        return TownMaps.FirstOrDefault(i => i.Map == mapNumber);
    }

    public TownMap? GetTownMap(VanillaTownMap map)
    {
        return GetTownMap((int)map);
    }

    /// <summary>
    /// Returns whether any map in the town contains a shufflable collectable, without filtering
    /// by entrance direction or access requirements.
    /// </summary>
    public bool HasShufflableItems()
    {
        return TownMaps.Any(i => i.CollectableIsShufflable);
    }

    public string GenerateSpoiler()
    {
        return string.Join("\n", TownMaps.Where(i => i.Collectable != null).Select(i => $"\t{i.Name} : {i.Collectable?.EnglishText() ?? ""}"));
    }
}
