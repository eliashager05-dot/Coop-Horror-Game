using System.Collections.Generic;

namespace Nachtwache.Core.Map
{
    /// <summary>
    /// Declarative map definition (data only). Storeys are ASCII grids, 1 char = 1 m cell:
    /// '#' wall, '.' floor, 'D' door, 'E' exit door, 'S' stair cell, '1'-'9' special doors.
    /// Storey 0 = Keller, 1 = Erdgeschoss, 2 = Dachboden.
    /// Cell coordinates: x = column (Unity X), z = row (Unity Z). World = cell + 0.5 for centres.
    /// </summary>
    public sealed class MapDef
    {
        public string Id;
        public string Name;
        public int Width;
        public int Depth;
        public StoreyDef[] Storeys;
        /// <summary>Per storey: door char -> config.</summary>
        public Dictionary<int, Dictionary<char, DoorDef>> SpecialDoors = new Dictionary<int, Dictionary<char, DoorDef>>();
        public StairDef[] Stairs;
        public RoomDef[] Rooms;
        public PropDef[] Props;
        public LampDef[] Lamps;
        public SpawnDef Spawn;
        public SpotDef EnemySpawn;
        public SpotDef[] ItemSpots;
        /// <summary>Item type -> areas it may spawn in (guarantees solvability).</summary>
        public Dictionary<string, string[]> ItemRules = new Dictionary<string, string[]>();
        public Dictionary<string, int> ExtraItems = new Dictionary<string, int>();
        public FixedItemDef[] FixedItems;
        public NoteDef[] FixedNotes;
        public SpotDef[] CaptureSpots;
        public ExitDef Exit;
        /// <summary>Positions where ambient music boxes may play (world coords).</summary>
        public SpotDef[] MusicBoxSpots;
    }

    public sealed class StoreyDef
    {
        public string Name;
        public string[] Rows;
    }

    public sealed class DoorDef
    {
        public string Name;
        public string Lock;
        public string Style = "door";
        public bool Secret;
        public string LockedHint;
    }

    public sealed class StairDef
    {
        public string Id;
        public string Name;
        public int X0, X1, Z0, Z1;
        public int Lower, Upper;
        /// <summary>Which end of the run sits at the lower storey: true = small z.</summary>
        public bool LowAtMinZ;
        public int Index;
    }

    public sealed class RoomDef
    {
        public string Id;
        public string Name;
        public int Storey;
        public int[][] Rects;
        public string Theme;
        public string Area;
    }

    public sealed class PropDef
    {
        public string Type;
        public int Storey;
        public int X, Z, W = 1, D = 1;
        public char Face = 's';
        public string Id;
        public bool Hide;
        public bool? Block;
    }

    public sealed class LampDef
    {
        public int Storey;
        public string Room;
        public float X, Z;
        public string Type;
        public bool Powered = true;
    }

    public sealed class SpawnDef
    {
        public int Storey;
        public float Yaw;
        public SpotDef[] Points;
    }

    public sealed class SpotDef
    {
        public int Storey;
        public float X, Z;
        public float H;
        public string Area;
    }

    public sealed class FixedItemDef
    {
        public string Type;
        public int Storey;
        public float X, Z, H;
    }

    public sealed class NoteDef
    {
        public string Id;
        public int Storey;
        public float X, Z, H;
        public string Title;
        public string Text;
    }

    public sealed class ExitDef
    {
        public int Storey;
        public int[][] Cells;
    }
}
