
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using Z2Randomizer.RandomizerCore;
using Z2Randomizer.RandomizerCore.Sidescroll.Room;

namespace Z2Randomizer.Tests;

[TestClass]
public class Utils
{
    [TestMethod]
    public void ConvertRoomsData()
    {
        /*

        string roomsJson = File.ReadAllText("PalaceRooms.json");
        dynamic rooms = JsonConvert.DeserializeObject(roomsJson);
        List<Room> newRooms = new List<Room>();
        foreach (var obj in rooms)
        {
            Room room = new Room(obj.ToString());
            newRooms.Add(room);
            List <RequirementType> blockers = new IReadOnlySet<RequirementType>();
            if(room.IsFairyBlocked)
            {
                blockers.Add(RequirementType.JUMP);
                blockers.Add(RequirementType.FAIRY);
            }
            else if (room.IsJumpBlocked)
            {
                blockers.Add(RequirementType.JUMP);
            }
            if (room.IsGloveBlocked)
            {
                blockers.Add(RequirementType.GLOVE);
            }
            if (room.IsDownstabBlocked)
            {
                blockers.Add(RequirementType.DOWNSTAB);
            }
            if (room.IsUpstabBlocked)
            {
                blockers.Add(RequirementType.UPSTAB);
            }
            room.Requirements = new Requirements(blockers);
        }

        StringBuilder finalJson = new();
        finalJson.Append("[");
        for(int i = 0; i < newRooms.Count; i++)
        {
            finalJson.Append(newRooms[i].Serialize());
            if(i != newRooms.Count -1)
            {
                finalJson.Append(",");
            }
        }
        finalJson.Append("]");

        Debug.WriteLine(finalJson.ToString());
        */
    }

    [TestMethod]
    public void GenerateRoomsMD5()
    {
        string roomsJson = File.ReadAllText("PalaceRooms.json");

        byte[] hash = MD5Hash.ComputeHash(Encoding.UTF8.GetBytes(Regex.Replace(roomsJson, @"[\n\r\f]", "")));
        Debug.WriteLine(Convert.ToBase64String(hash));
    }
    [TestMethod]
    public void GameText()
    {
        byte[] bytes = Util.ToGameText("saved", false);
        Debug.WriteLine(Util.ByteArrayToHexString(bytes));
        bytes = Util.ToGameText("hyrule", false);
        Debug.WriteLine(Util.ByteArrayToHexString(bytes));

        byte[] fromRom = [0x60, 0xF2, 0xE8, 0xEE, 0x00, 0xEC, 0xDA, 0xEF, 0xDE, 0xDD, 0x00, 0xE1, 0xF2, 0xEB, 0xEE, 0xE5];
        Debug.WriteLine(Util.FromGameText(bytes));
    }

    [TestMethod]
    public void GenerateRoomStats()
    {
        //Drop zone room shapes that also have up elevators aren't as needed because the
        //random walk generator can't generate them
        bool ignoreDropZonesWithUps = true;
        //for making reports on what's still needed
        int displayThreshold = 0;
        //For each of GP / Not GP
        //Pull all the rooms
        //Categorize the rooms by their shape
        //Report the number of rooms of each shape / dropness ordered by number and a separate report of 0s

        PalaceRooms palaceRooms = TestRoomFiles.LoadNonVanillaRooms();

        List<Room> normalRooms =
        [
            //.. palaceRooms.NormalPalaceRoomsByGroup(RoomGroup.VANILLA),
            //.. palaceRooms.NormalPalaceRoomsByGroup(RoomGroup.V4_0),
            .. palaceRooms.NormalPalaceRoomsByGroup(RoomGroup.V5_0),
        ];

        List<Room> gpRooms =
        [
            //.. palaceRooms.GpRoomsByGroup(RoomGroup.VANILLA),
            //.. palaceRooms.GpRoomsByGroup(RoomGroup.V4_0),
            .. palaceRooms.GpRoomsByGroup(RoomGroup.V5_0),
        ];

        //This copypasta is lazy as fuck, I don't care.

        //Normal, NON-DROP
        Debug.WriteLine("Normal, Any");
        var categorizedRooms = normalRooms.ToLookup(room => room.CategorizeExits());

        List<RoomExitType> missingExitTypes =
            Enum.GetValues(typeof(RoomExitType))
            .Cast<RoomExitType>().Where(i => !categorizedRooms.Contains(i))
            .Where(i => i != RoomExitType.NO_ESCAPE)
            .ToList();

        List<(RoomExitType, int)> counts = [];
        foreach (var category in categorizedRooms)
        {
            counts.Add((category.Key, category.Count()));
        }
        missingExitTypes.ForEach(i => counts.Add((i, 0)));
        counts = counts.Where(i => i.Item2 <= displayThreshold).ToList();
        counts.OrderByDescending(i => i.Item2).ToList().ForEach(i => Debug.WriteLine(i.Item1 + " : " + i.Item2));

        //Normal, DROP
        Debug.WriteLine("\nNormal, DropZone");
        categorizedRooms = normalRooms.Where(room => room.IsDropZone).ToLookup(room => room.CategorizeExits());

        missingExitTypes =
            Enum.GetValues(typeof(RoomExitType))
            .Cast<RoomExitType>().Where(i => !categorizedRooms.Contains(i))
            .Where(i => i != RoomExitType.NO_ESCAPE)
            .ToList();

        counts.Clear();
        foreach (var category in categorizedRooms)
        {
            counts.Add((category.Key, category.Count()));
        }
        missingExitTypes.ForEach(i => counts.Add((i, 0)));
        counts = counts.Where(i => i.Item2 <= displayThreshold && (!ignoreDropZonesWithUps || !i.Item1.ContainsUp())).ToList();
        counts.OrderByDescending(i => i.Item2).ToList().ForEach(i => Debug.WriteLine(i.Item1 + " : " + i.Item2));

        //GP, NON-DROP
        Debug.WriteLine("\nGP, Any");
        categorizedRooms = gpRooms.ToLookup(room => room.CategorizeExits());

        missingExitTypes =
            Enum.GetValues(typeof(RoomExitType))
            .Cast<RoomExitType>().Where(i => !categorizedRooms.Contains(i))
            .Where(i => i != RoomExitType.NO_ESCAPE)
            .ToList();

        counts.Clear();
        foreach (var category in categorizedRooms)
        {
            counts.Add((category.Key, category.Count()));
        }
        missingExitTypes.ForEach(i => counts.Add((i, 0)));
        counts = counts.Where(i => i.Item2 <= displayThreshold).ToList();
        counts.OrderByDescending(i => i.Item2).ToList().ForEach(i => Debug.WriteLine(i.Item1 + " : " + i.Item2));

        //GP, DROP
        Debug.WriteLine("\nGP, DropZone");
        categorizedRooms = gpRooms.Where(room => room.IsDropZone).ToLookup(room => room.CategorizeExits());

        missingExitTypes =
            Enum.GetValues(typeof(RoomExitType))
            .Cast<RoomExitType>().Where(i => !categorizedRooms.Contains(i))
            .Where(i => i != RoomExitType.NO_ESCAPE)
            .ToList();

        counts.Clear();
        foreach (var category in categorizedRooms)
        {
            counts.Add((category.Key, category.Count()));
        }
        missingExitTypes.ForEach(i => counts.Add((i, 0)));
        counts = counts.Where(i => i.Item2 <= displayThreshold && (!ignoreDropZonesWithUps || !i.Item1.ContainsUp())).ToList();
        counts.OrderByDescending(i => i.Item2).ToList().ForEach(i => Debug.WriteLine(i.Item1 + " : " + i.Item2));

        //Item room counts
        Debug.WriteLine("\nItem Rooms");
        normalRooms = [
            .. palaceRooms.ItemRooms(RoomGroup.V5_0)
        ];
        categorizedRooms = normalRooms.Where(room => room.HasItem).ToLookup(room => room.CategorizeExits());
        counts.Clear();
        foreach (var category in categorizedRooms)
        {
            counts.Add((category.Key, category.Count()));
        }
        counts.OrderByDescending(i => i.Item2).ToList().ForEach(i => Debug.WriteLine(i.Item1 + " : " + i.Item2));
    }
}
