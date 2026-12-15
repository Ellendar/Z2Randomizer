using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using NLog;

namespace Z2Randomizer.RandomizerCore.Sidescroll.Palace;

using Z2Randomizer.RandomizerCore.Sidescroll.Room;

/// <summary>Base class for palace generators that place rooms on a coordinate grid.</summary>
/// <remarks>
/// Provides shared finalization for <see cref="SequentialPlacementCoordinatePalaceGenerator"/>
/// and <see cref="ShapeFirstCoordinatePalaceGenerator"/>. It places any remaining
/// special rooms by replacement, restores separate segments of linked rooms, and
/// checks reachability.
/// </remarks>
public abstract class CoordinatePalaceGenerator : PalaceGenerator
{
    private static readonly RoomExitType[] PRIORITY_ROOM_SHAPES = [RoomExitType.DROP_STUB, RoomExitType.DROP_T];
    protected static readonly Logger logger = LogManager.GetCurrentClassLogger();
    protected abstract ItemRoomSelectionStrategy GetItemRoomSelectionStrategy();

    protected bool AddSpecialRoomsByReplacement(Palace palace, RoomPool roomPool, Random r, RandomizerProperties props, ItemRoomSelectionStrategy itemRoomSelector)
    {
        bool duplicateProtection = (props.NoDuplicateRooms || props.NoDuplicateRoomsBySideview) && AllowDuplicatePrevention(props, palace.Number);

        palace.ItemRooms ??= [];

        int itemRoomTotal = palace.Number < 7 ? props.PalaceItemRoomCounts[palace.Number - 1] : 0;

        //ItemRoom
        if (palace.Number < 7)
        {
            if (palace.ItemRooms.Count != itemRoomTotal)
            {
                Room[] itemRooms = itemRoomSelector.SelectItemRooms(palace, roomPool, itemRoomTotal, duplicateProtection, r);
                if (itemRooms == null || itemRooms.Length != itemRoomTotal)
                {
                    return false;
                }

                foreach (Room itemRoom in itemRooms)
                {
                    Room? itemRoomReplacementRoom = palace.AllRooms.FirstOrDefault(i => i.coords == itemRoom.coords);
                    if (itemRoomReplacementRoom == null)
                    {
                        throw new Exception("ItemRoomSelectionStrategy generated an item room replacement for a room that doesn't exist");
                    }
                    palace.ReplaceRoom(itemRoomReplacementRoom, itemRoom);
                    palace.ItemRooms.Add(itemRoom);
                }
            }
        }
        //Tbird Room
        else if (!props.RemoveTbird)
        {
            if (roomPool.TbirdRooms.Count == 0)
            {
                throw new Exception("No tbird rooms for generated palace");
            }
            List<Room> tbirdRoomCandidates = roomPool.TbirdRooms.ToList();
            tbirdRoomCandidates = tbirdRoomCandidates.ShuffleByPriority(r);

            foreach (Room tbirdRoomCandidate in tbirdRoomCandidates)
            {
                if (palace.TbirdRoom != null)
                {
                    break;
                }
                List<Room> tbirdRoomReplacementCandidates =
                    palace.AllRooms.Where(i => i.CategorizeExits() == tbirdRoomCandidate.CategorizeExits() && i.IsNormalRoom()).ToList();
                tbirdRoomReplacementCandidates = tbirdRoomReplacementCandidates.ShuffleReplacementTargets(r);
                foreach (Room tbirdRoomReplacementRoom in tbirdRoomReplacementCandidates)
                {
                    Room? upRoom = palace.AllRooms.FirstOrDefault(
                        i => i.coords == tbirdRoomReplacementRoom.coords with { Y = tbirdRoomReplacementRoom.coords.Y + 1 });
                    if (tbirdRoomReplacementRoom != null &&
                        (upRoom == null || !upRoom.HasDownExit || upRoom.HasDrop == tbirdRoomCandidate.IsDropZone))
                    {
                        palace.TbirdRoom = new(tbirdRoomCandidate);
                        palace.ReplaceRoom(tbirdRoomReplacementRoom, palace.TbirdRoom);
                        break;
                    }
                }
            }
        }

        //BossRoom
        if (palace.BossRoom == null)
        {
            if (roomPool.BossRooms.Count == 0)
            {
                throw new Exception("No boss rooms for generated palace");
            }
            List<Room> bossRoomCandidates = roomPool.BossRooms.ToList();
            bossRoomCandidates = bossRoomCandidates.ShuffleByPriority(r);

            foreach (Room bossRoomCandidate in bossRoomCandidates)
            {
                if (palace.BossRoom != null)
                {
                    break;
                }
                RoomExitType bossRoomExitType = bossRoomCandidate.CategorizeExits();
                if (palace.Number < 7 && props.BossRoomsExitToPalace[palace.Number - 1])
                {
                    bossRoomExitType = bossRoomExitType.AddRight();
                }
                List<Room> bossRoomReplacementCandidates =
                    palace.AllRooms.Where(i => i.CategorizeExits() == bossRoomExitType && i.IsNormalRoom()).ToList();

                bossRoomReplacementCandidates = bossRoomReplacementCandidates.ShuffleReplacementTargets(r);
                foreach (Room bossRoomReplacementRoom in bossRoomReplacementCandidates)
                {
                    Room? upRoom = palace.AllRooms.FirstOrDefault(
                        i => i.coords == bossRoomReplacementRoom.coords with { Y = bossRoomReplacementRoom.coords.Y + 1 });
                    if (bossRoomReplacementRoom != null &&
                        (upRoom == null || !upRoom.HasDownExit || upRoom.HasDrop == bossRoomCandidate.IsDropZone))
                    {
                        palace.BossRoom = new(bossRoomCandidate);
                        if (palace.Number < 7 && props.BossRoomsExitToPalace[palace.Number - 1])
                        {
                            palace.BossRoom.HasRightExit = true;
                            palace.BossRoom.AdjustContinuingBossRoom();
                        }
                        palace.ReplaceRoom(bossRoomReplacementRoom, palace.BossRoom);
                        break;
                    }
                }
            }
        }

        if (palace.BossRoom == null
            || palace.Entrance == null
            || (palace.Number == 7 && palace.TbirdRoom == null)
            || palace.ItemRooms.Count != itemRoomTotal)
        {
            logger.Debug("Failed to place critical room in palace");
            return false;
        }

        UnmergeMergedRooms(palace, roomPool);

        //TODO: This is REALLY late to abandon ship on the whole palace, but 
        //refactoring the boss placement to do the check properly without a million stupid room swaps
        //was not a thing I felt like figuring out.
        //Maybe we use ShuffleRooms()?
        //So for now we suffer lesser performance (but still way better than Reconstructed so do we care?)
        if (!AllReachable(props, palace)
            || (palace.Number == 7 && props.RequireTbird && !palace.RequiresThunderbird())
            || (palace.Number == 7 && !palace.IsBossRoomAtLeastMinDistance(props.DarkLinkMinDistance))
        )
        {
            return false;
        }

        return true;
    }

    //Linked rooms were linked ahead of time for the purposes of palace generation, but need to be unlinked for
    //logical calculation
    private static void UnmergeMergedRooms(Palace palace, RoomPool roomPool)
    {

        List<(Room, Room, Room)> replacements = [];
        //only the primary linked rooms
        foreach (Room primaryRoom in palace.AllRooms.Where(i => i.LinkedRoomName != null && i.Enabled && i.LinkedRoom == null))
        {
            // Use existing segments so we don't break mirrored rooms
            Room secondaryRoom = new(primaryRoom.MergedSecondary ?? roomPool.LinkedRooms[primaryRoom.LinkedRoomName!]);
            Room newPrimaryRoom = new(primaryRoom.MergedPrimary ?? roomPool.LinkedRooms[primaryRoom.Name]);

            newPrimaryRoom.coords = primaryRoom.coords;
            newPrimaryRoom.LinkedRoom = secondaryRoom;
            secondaryRoom.coords = primaryRoom.coords;
            secondaryRoom.LinkedRoom = newPrimaryRoom;

            replacements.Add((primaryRoom, newPrimaryRoom, secondaryRoom));
            //Handle this one differently to account for drops
            if (palace.AllRooms.Any(i => i.Down == primaryRoom))
            {
                Room upRoom = palace.AllRooms.First(i => i.Down == primaryRoom);
                //This specifically handles the case where the room above is connected by elevator to another linked room
                //AllRooms will still have a reference to the merged room, but we need to make sure the up reference is to
                //the new room not the old room.
                //This doesn't matter for drops because the Up reference should be null, so it will continue to be
                if (primaryRoom.Up != null && primaryRoom.Up != upRoom)
                {
                    upRoom = primaryRoom.Up;
                }
                if (newPrimaryRoom.HasUpExit)
                {
                    newPrimaryRoom.Up = primaryRoom.Up;
                    upRoom.Down = newPrimaryRoom;
                }
                else if (secondaryRoom.HasUpExit)
                {
                    secondaryRoom.Up = primaryRoom.Up;
                    upRoom.Down = secondaryRoom;
                }
                if (newPrimaryRoom.IsDropZone && upRoom.HasDrop)
                {
                    upRoom.Down = newPrimaryRoom;
                }
                else if (secondaryRoom.IsDropZone && upRoom.HasDrop)
                {
                    upRoom.Down = secondaryRoom;
                }
            }
            if (primaryRoom.Down != null)
            {
                if (newPrimaryRoom.HasDownExit)
                {
                    newPrimaryRoom.Down = primaryRoom.Down;
                    if (primaryRoom.Down.HasUpExit)
                    {
                        primaryRoom.Down.Up = newPrimaryRoom;
                    }
                }
                else if (secondaryRoom.HasDownExit)
                {
                    secondaryRoom.Down = primaryRoom.Down;
                    if (primaryRoom.Down.HasUpExit)
                    {
                        primaryRoom.Down.Up = secondaryRoom;
                    }
                }
            }
            if (primaryRoom.Left != null)
            {
                if (newPrimaryRoom.HasLeftExit)
                {
                    newPrimaryRoom.Left = primaryRoom.Left;
                    primaryRoom.Left.Right = newPrimaryRoom;
                }
                else if (secondaryRoom.HasLeftExit)
                {
                    secondaryRoom.Left = primaryRoom.Left;
                    primaryRoom.Left.Right = secondaryRoom;
                }
            }
            if (primaryRoom.Right != null)
            {
                if (newPrimaryRoom.HasRightExit)
                {
                    newPrimaryRoom.Right = primaryRoom.Right;
                    primaryRoom.Right.Left = newPrimaryRoom;
                }
                else if (secondaryRoom.HasRightExit)
                {
                    secondaryRoom.Right = primaryRoom.Right;
                    primaryRoom.Right.Left = secondaryRoom;
                }
            }
            if (primaryRoom.HasItem)
            {
                int index = palace.ItemRooms.IndexOf(primaryRoom);
                palace.ItemRooms[index] = newPrimaryRoom;
            }
            if (primaryRoom.IsBossRoom)
            {
                palace.BossRoom = newPrimaryRoom;
            }
            if (primaryRoom.Boss == Boss.THUNDERBIRD)
            {
                palace.TbirdRoom = newPrimaryRoom;
            }
        }

        foreach ((Room, Room, Room) replacement in replacements)
        {
            palace.AllRooms.Remove(replacement.Item1);
            palace.AllRooms.Add(replacement.Item2);
            palace.AllRooms.Add(replacement.Item3);
        }
    }

}
