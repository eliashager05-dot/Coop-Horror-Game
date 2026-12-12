using System;
using System.Collections.Generic;
using System.Linq;
using Nachtwache.Core.Map;
using Nachtwache.Core.Net;

namespace Nachtwache.Core.Sim
{
    public sealed class DoorRuntime
    {
        public bool Open, Locked;
        public float ChangedAt;
        public bool EverOpened;
    }

    public sealed class LampRuntime
    {
        public int Id;
        public LampDef Def;
        public bool Powered, Broken;
        public float OutUntil;
    }

    public sealed class LeverRuntime
    {
        public bool Down;
        public float PulledAt = -100f;
    }

    /// <summary>
    /// Authoritative, synchronisable world state: doors, items, notes, lamps and puzzle
    /// objects. Changes are tracked as dirty sets and shipped as compact patches.
    /// </summary>
    public sealed class World
    {
        public readonly MapData Map;
        private readonly Rng _rng;
        private int _nextItemId = 1;

        public readonly DoorRuntime[] Doors;
        public readonly Dictionary<string, WorldItem> WorldItems = new Dictionary<string, WorldItem>();
        public readonly List<NoteState> Notes = new List<NoteState>();
        public readonly List<LampRuntime> Lamps = new List<LampRuntime>();

        // Puzzle objects
        public bool LecternSolved;
        public float LecternLastFail = -10f;
        public bool Fuse;
        public readonly LeverRuntime LeverWest = new LeverRuntime();
        public readonly LeverRuntime LeverEast = new LeverRuntime();
        public bool ChestOpen;
        public readonly List<string> Placed = new List<string>();
        public bool RitualActive, RitualDone;
        public float RitualProgress;

        public string[] Code = new string[0];
        public readonly HashSet<string> CollectedFragments = new HashSet<string>();

        private readonly HashSet<int> _dirtyDoors = new HashSet<int>();
        private readonly HashSet<string> _dirtyItems = new HashSet<string>();
        private readonly HashSet<int> _dirtyLamps = new HashSet<int>();
        private bool _dirtyObjects;

        public World(MapData map, Rng rng)
        {
            Map = map;
            _rng = rng;
            Doors = new DoorRuntime[map.Doors.Count];
            for (int i = 0; i < Doors.Length; i++) Doors[i] = new DoorRuntime { Locked = map.Doors[i].Lock != null };
            for (int i = 0; i < map.Def.Lamps.Length; i++)
            {
                var l = map.Def.Lamps[i];
                Lamps.Add(new LampRuntime { Id = i, Def = l, Powered = l.Powered });
            }
        }

        // ------------------------------------------------------------ setup
        /// <summary>Randomise item / note placement while guaranteeing solvability.</summary>
        public void Setup()
        {
            var def = Map.Def;
            var used = new HashSet<int>();

            SpotDef Take(string[] areas)
            {
                var cands = new List<int>();
                for (int i = 0; i < def.ItemSpots.Length; i++)
                    if (!used.Contains(i) && Array.IndexOf(areas, def.ItemSpots[i].Area) >= 0) cands.Add(i);
                if (cands.Count == 0) return null;
                int pick = _rng.Pick(cands);
                used.Add(pick);
                return def.ItemSpots[pick];
            }

            // Key items in dependency order (rules only reference areas reachable earlier)
            foreach (var type in new[] { Items.KeyLibrary, Items.KeyCellar, Items.KeyAttic, Items.Fuse })
            {
                var spot = Take(def.ItemRules[type]) ?? throw new InvalidOperationException($"No spot for {type}");
                SpawnItem(type, spot.Storey, spot.X, spot.Z, spot.H);
            }

            // Combination code + three clue notes, spread over distinct areas when possible
            Code = _rng.Shuffle(Symbols.All).Take(3).ToArray();
            var areas = _rng.Shuffle(def.ItemRules["symbolNote"]);
            for (int k = 0; k < 3; k++)
            {
                var spot = Take(new[] { areas[k % areas.Count] }) ?? Take(def.ItemRules["symbolNote"])
                    ?? throw new InvalidOperationException("No spot for symbol note");
                string sym = Code[k];
                Notes.Add(new NoteState
                {
                    Id = $"note_sym_{k}", Storey = spot.Storey, X = spot.X, Y = GameConst.FloorY(spot.Storey) + spot.H, Z = spot.Z,
                    Title = "Zerrissene Tagebuchseite",
                    Text = $"… das {Symbols.Ordinals[k]} Zeichen ist {Symbols.Articles[sym]} {Symbols.Names[sym]}. " +
                           "Vergiss die Reihenfolge nicht, sonst hört er dich …",
                    Symbol = sym, Ordinal = k,
                });
            }

            foreach (var n in def.FixedNotes)
                Notes.Add(new NoteState { Id = n.Id, Storey = n.Storey, X = n.X, Y = GameConst.FloorY(n.Storey) + n.H, Z = n.Z, Title = n.Title, Text = n.Text });

            foreach (var f in def.FixedItems) SpawnItem(f.Type, f.Storey, f.X, f.Z, f.H);

            foreach (var kv in def.ExtraItems)
                for (int k = 0; k < kv.Value; k++)
                {
                    var spot = Take(def.ItemRules[kv.Key]);
                    if (spot == null) break;
                    SpawnItem(kv.Key, spot.Storey, spot.X, spot.Z, spot.H);
                }

            // Some lamps are broken this run – every run feels a bit different
            foreach (var l in Lamps)
                if (l.Def.Type != "ritual" && l.Def.Room != "eingangshalle" && _rng.Chance(0.18f)) l.Broken = true;
        }

        public WorldItem SpawnItem(string type, int storey, float x, float z, float h = 0f)
        {
            var item = new WorldItem { Id = $"item_{_nextItemId++}", Type = type, Storey = storey, X = x, Y = GameConst.FloorY(storey) + h, Z = z };
            WorldItems[item.Id] = item;
            _dirtyItems.Add(item.Id);
            return item;
        }

        public WorldItem RemoveItem(string id)
        {
            if (!WorldItems.TryGetValue(id, out var item)) return null;
            WorldItems.Remove(id);
            _dirtyItems.Add(id);
            return item;
        }

        /// <summary>Put an inventory item back into the world (keeps its id).</summary>
        public void PlaceItem(string id, string type, int storey, float x, float y, float z)
        {
            WorldItems[id] = new WorldItem { Id = id, Type = type, Storey = storey, X = x, Y = y, Z = z };
            _dirtyItems.Add(id);
        }

        // ------------------------------------------------------------ doors
        public bool SetDoorOpen(int index, bool open, float time)
        {
            var d = Doors[index];
            if (d.Open == open) return false;
            d.Open = open;
            d.ChangedAt = time;
            if (open) d.EverOpened = true;
            Map.SetDoorOpen(index, open);
            _dirtyDoors.Add(index);
            return true;
        }

        public void UnlockDoor(int index)
        {
            if (!Doors[index].Locked) return;
            Doors[index].Locked = false;
            _dirtyDoors.Add(index);
        }

        // ------------------------------------------------------------ lamps
        public void SetPower(bool on)
        {
            foreach (var l in Lamps)
                if (l.Def.Storey == 0 && l.Def.Type == "bulb")
                {
                    l.Powered = on;
                    _dirtyLamps.Add(l.Id);
                }
        }

        public bool LampOn(LampRuntime l, float time) => l.Powered && !l.Broken && time >= l.OutUntil;

        public bool RoomLit(string roomId, float time)
        {
            foreach (var l in Lamps)
                if (l.Def.Room == roomId && l.Def.Type != "candle" && LampOn(l, time)) return true;
            return false;
        }

        public void LampsOut(string roomId, float until)
        {
            foreach (var l in Lamps)
                if (l.Def.Room == roomId)
                {
                    l.OutUntil = until;
                    _dirtyLamps.Add(l.Id);
                }
        }

        public void RestoreExpiredLamps(float time)
        {
            foreach (var l in Lamps)
                if (l.OutUntil > 0 && time >= l.OutUntil)
                {
                    l.OutUntil = 0;
                    _dirtyLamps.Add(l.Id);
                }
        }

        public void MarkObjects() => _dirtyObjects = true;

        public int FragmentsPlaced => Placed.Count;
        public bool AllFragmentsPlaced
        {
            get
            {
                foreach (var f in Items.Fragments) if (!Placed.Contains(f)) return false;
                return true;
            }
        }

        // ------------------------------------------------------------ serialisation
        public DoorState SerializeDoor(int i) => new DoorState { Index = i, Open = Doors[i].Open, Locked = Doors[i].Locked };

        public LampState SerializeLamp(LampRuntime l) => new LampState { Id = l.Id, On = l.Powered && !l.Broken, OutUntil = l.OutUntil };

        public ObjectsState SerializeObjects() => new ObjectsState
        {
            LecternSolved = LecternSolved, Fuse = Fuse, LeverWest = LeverWest.Down, LeverEast = LeverEast.Down, ChestOpen = ChestOpen,
            RitualActive = RitualActive, RitualDone = RitualDone, RitualProgress = RitualProgress, Placed = new List<string>(Placed),
        };

        public void FillStart(GameStartMsg m)
        {
            for (int i = 0; i < Doors.Length; i++) m.Doors.Add(SerializeDoor(i));
            foreach (var it in WorldItems.Values) m.Items.Add(it);
            m.Notes.AddRange(Notes);
            foreach (var l in Lamps) m.Lamps.Add(SerializeLamp(l));
            m.Objects = SerializeObjects();
        }

        /// <summary>Collect pending changes; null when nothing changed.</summary>
        public PatchMsg TakePatch()
        {
            if (_dirtyDoors.Count == 0 && _dirtyItems.Count == 0 && _dirtyLamps.Count == 0 && !_dirtyObjects) return null;
            var p = new PatchMsg();
            if (_dirtyDoors.Count > 0) p.Doors = _dirtyDoors.Select(SerializeDoor).ToList();
            if (_dirtyItems.Count > 0)
                p.Items = _dirtyItems.Select(id => new ItemPatch { Id = id, Item = WorldItems.TryGetValue(id, out var it) ? it : null }).ToList();
            if (_dirtyLamps.Count > 0) p.Lamps = _dirtyLamps.Select(id => SerializeLamp(Lamps[id])).ToList();
            if (_dirtyObjects) p.Objects = SerializeObjects();
            _dirtyDoors.Clear();
            _dirtyItems.Clear();
            _dirtyLamps.Clear();
            _dirtyObjects = false;
            return p;
        }
    }
}
