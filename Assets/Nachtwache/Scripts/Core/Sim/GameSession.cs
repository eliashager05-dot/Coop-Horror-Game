using System;
using System.Collections.Generic;
using System.Linq;
using Nachtwache.Core.Map;
using Nachtwache.Core.Net;

namespace Nachtwache.Core.Sim
{
    public sealed class SessionConfig
    {
        public string MapId = Maps.Default;
        public uint Seed;
        public Difficulty Difficulty = Difficulty.Normal;
        public List<PlayerInfo> Players = new List<PlayerInfo>();
    }

    public struct NoiseEvent
    {
        public int Storey;
        public float X, Z, Radius, Time;
    }

    /// <summary>
    /// The authoritative game simulation. Transport-agnostic: receives client messages via
    /// Handle() and emits messages through the send callback. Runs on the host for
    /// multiplayer and locally for solo play. No UnityEngine dependency.
    /// </summary>
    public sealed class GameSession
    {
        private const float LeverWindowSolo = 15f;
        private const float LeverWindowCoop = 5f;
        private const float RitualRadius = 3.4f;

        public readonly MapData Map;
        public readonly NavGraph Nav;
        public readonly Rng Rng;
        public readonly World World;
        public readonly Enemy Enemy;
        public readonly Stalker Stalker;
        public readonly Director Director;
        public readonly DifficultySettings Diff;
        public readonly SessionConfig Config;
        public readonly Dictionary<int, PlayerState> Players = new Dictionary<int, PlayerState>();
        public readonly List<NoiseEvent> Noises = new List<NoiseEvent>();

        public float Time { get; set; }
        public int TickCount { get; private set; }
        public GamePhase Phase { get; private set; } = GamePhase.Explore;
        public float GraceUntil = EnemyConst.GraceTime;
        public float QuietTime;
        public bool Ended { get; private set; }

        private readonly Action<int, NetMessage> _send;
        private readonly Action<GameEndMsg> _onEnd;
        private string _objectiveKey = "";
        private bool _introDone;

        public GameSession(SessionConfig config, Action<int, NetMessage> send, Action<GameEndMsg> onEnd = null)
        {
            if (config.Players.Count == 0 || config.Players.Count > GameConst.MaxPlayers) throw new ArgumentException("Invalid player count");
            Config = config;
            _send = send;
            _onEnd = onEnd;
            Diff = DifficultySettings.For(config.Difficulty);
            Map = new MapData(Maps.Get(config.MapId));
            Nav = new NavGraph(Map);
            Rng = new Rng(config.Seed);
            World = new World(Map, Rng);
            World.Setup();

            var def = Map.Def;
            for (int i = 0; i < config.Players.Count; i++)
            {
                var info = config.Players[i];
                var sp = def.Spawn.Points[i % def.Spawn.Points.Length];
                var ps = new PlayerState
                {
                    Id = info.Id, Name = info.Name, Color = info.Color ?? GameConst.PlayerColors[i % GameConst.PlayerColors.Length],
                    Lives = Diff.Lives, Yaw = def.Spawn.Yaw,
                };
                ps.SetPosition(Map, def.Spawn.Storey, sp.X, sp.Z);
                Players[info.Id] = ps;
            }
            Enemy = new Enemy(this, def.EnemySpawn);
            Stalker = new Stalker(this);
            Director = new Director(this);
        }

        // ================================================================ messaging
        public void Send(int id, NetMessage msg)
        {
            if (Players.TryGetValue(id, out var p) && !p.Connected) return;
            try { _send(id, msg); }
            catch (Exception ex) { Log.Error($"[GameSession] send failed: {ex}"); }
        }

        public void Broadcast(NetMessage msg)
        {
            foreach (var id in Players.Keys.ToList()) Send(id, msg);
        }

        private static readonly HashSet<EventKind> PrivateKinds = new HashSet<EventKind>
        {
            EventKind.Whisper, EventKind.Breath, EventKind.Toast, EventKind.Pickup, EventKind.Battery, EventKind.Observe, EventKind.SymbolsResult,
        };

        /// <summary>Emit a game event. Private kinds with a target go to that player only.</summary>
        public void Emit(EventMsg ev)
        {
            if (ev.Target >= 0 && PrivateKinds.Contains(ev.Kind)) Send(ev.Target, ev);
            else Broadcast(ev);
        }

        public void Toast(string text, int target = -1, ToastStyle style = ToastStyle.Info) =>
            Emit(new EventMsg { Kind = EventKind.Toast, Text = text, Target = target, Style = style });

        public void Start()
        {
            foreach (var p in Players.Values) Send(p.Id, BuildStart(p, false));
            UpdateObjective(true);
        }

        /// <summary>Full world state for one player: sent at the start and again when a player rejoins.</summary>
        private GameStartMsg BuildStart(PlayerState p, bool rejoin)
        {
            var m = new GameStartMsg
            {
                Seed = Config.Seed, MapId = Config.MapId, Difficulty = Config.Difficulty, You = p.Id, Lives = p.Lives,
                SpawnX = p.X, SpawnY = p.Y, SpawnZ = p.Z, SpawnYaw = p.Yaw, Rejoin = rejoin,
                Players = Players.Values.Select(q => new PlayerInfo { Id = q.Id, Name = q.Name, Color = q.Color }).ToList(),
            };
            World.FillStart(m);
            return m;
        }

        // ================================================================ queries
        public IEnumerable<PlayerState> AlivePlayers()
        {
            foreach (var p in Players.Values)
                if (p.State == LifeState.Alive && p.Connected) yield return p;
        }

        public int Aggression
        {
            get
            {
                if (Phase == GamePhase.Escape) return 4;
                int a = Math.Max(World.CollectedFragments.Count, World.FragmentsPlaced);
                if (Phase == GamePhase.Ritual) a += 1;
                return Math.Min(4, a);
            }
        }

        public void AddNoise(int storey, float x, float z, float radius) =>
            Noises.Add(new NoiseEvent { Storey = storey, X = x, Z = z, Radius = radius, Time = Time });

        public PlayerState HiddenIn(string propId)
        {
            foreach (var p in Players.Values)
                if (p.Hidden == propId && p.State == LifeState.Alive && p.Connected) return p;
            return null;
        }

        public bool BodyInCell(int storey, int cx, int cz)
        {
            bool In(float x, float z, int s, float r) => s == storey && x + r > cx && x - r < cx + 1 && z + r > cz && z - r < cz + 1;
            foreach (var p in Players.Values)
                if (p.State == LifeState.Alive && p.Connected && p.Hidden == null && In(p.X, p.Z, p.Storey, GameConst.PlayerRadius)) return true;
            if (Stalker.Active && In(Stalker.X, Stalker.Z, Stalker.Storey, 0.25f)) return true;
            return Enemy.Visible && In(Enemy.X, Enemy.Z, Enemy.Storey, 0.3f);
        }

        private bool InRange(PlayerState p, int storey, float x, float z, float range = GameConst.InteractRange + 0.5f) =>
            p.Storey == storey && MathUtil.Dist2D(p.X, p.Z, x, z) <= range;

        private int ActivePlayerCount() => Players.Values.Count(p => p.Connected && p.State != LifeState.Dead && p.State != LifeState.Escaped);

        // ================================================================ input
        public void Handle(int playerId, NetMessage msg)
        {
            if (Ended || msg == null || !Players.TryGetValue(playerId, out var p)) return;
            try
            {
                switch (msg)
                {
                    case InputMsg m: OnInput(p, m); break;
                    case InteractMsg m: OnInteract(p, m.Id ?? ""); break;
                    case SelectSlotMsg m: p.Sel = MathUtil.Clamp(m.Slot, 0, GameConst.InventorySize - 1); break;
                    case DropMsg _: OnDrop(p); break;
                    case UseItemMsg _: OnUse(p); break;
                    case SymbolSubmitMsg m: OnSymbols(p, m.Code); break;
                    case UnhideMsg _: Unhide(p); break;
                    case VoiceActivityMsg m:
                        if (p.State == LifeState.Alive) p.VoiceNoise = MathUtil.Clamp(m.Level, 0f, 1f) * Noise.Voice;
                        break;
                }
            }
            catch (Exception ex)
            {
                Log.Error($"[GameSession] error handling {msg.Type} from {playerId}: {ex}");
            }
        }

        private void OnInput(PlayerState p, InputMsg m)
        {
            p.Yaw = m.Yaw;
            p.Pitch = MathUtil.Clamp(m.Pitch, -1.55f, 1.55f);
            p.Hold = m.Hold != null && m.Hold.Length <= 40 ? m.Hold : null;
            p.Light = m.Light;
            float dtIn = MathUtil.Clamp(Time - p.LastInputAt, GameConst.TickDt * 0.5f, 0.5f);
            p.LastInputAt = Time;
            if (p.State != LifeState.Alive || p.Hidden != null)
            {
                p.Noise = 0;
                p.Moving = false;
                return;
            }
            p.Crouch = m.Crouch;
            float claimed = MathUtil.Dist2D(p.X, p.Z, m.X, m.Z);
            bool sprinting = Movement.UpdateStamina(p.Move, m.Sprint && claimed > 0.02f && !p.Crouch, dtIn);
            float allowed = Movement.MaxSpeed(sprinting || m.Sprint, p.Crouch) * dtIn * 1.4f + 0.3f;
            int newStorey = GameConst.StoreyFromY(m.Y + 0.2f);
            bool ok = claimed <= allowed && Math.Abs(newStorey - p.Storey) <= 1;
            if (ok && Map.CircleBlocked(newStorey, m.X, m.Z, GameConst.PlayerRadius * 0.8f)) ok = false;
            if (ok && MathF.Abs(Map.HeightAt(m.X, m.Z, newStorey) - m.Y) > 0.6f) ok = false;
            if (ok && claimed > 0.3f)
            {
                // sample the segment so nobody walks through a wall within one packet
                int n = (int)MathF.Ceiling(claimed / 0.25f);
                for (int i = 1; i < n && ok; i++)
                {
                    float t = (float)i / n;
                    if (Map.CircleBlocked(newStorey, p.X + (m.X - p.X) * t, p.Z + (m.Z - p.Z) * t, 0.08f)) ok = false;
                }
            }
            if (!ok)
            {
                Send(p.Id, new CorrectMsg { X = p.X, Y = p.Y, Z = p.Z });
                return;
            }
            float speed = claimed / dtIn;
            p.X = m.X;
            p.Y = m.Y;
            p.Z = m.Z;
            p.Storey = newStorey;
            p.Moving = speed > 0.3f;
            p.Sprinting = sprinting && speed > 3.4f;
            p.Noise = !p.Moving ? 0 : p.Crouch ? Noise.Crouch : speed > 3.4f ? Noise.Sprint : speed > 0.8f ? Noise.Walk : Noise.Crouch;
            if (p.VoiceNoise > 0) p.Noise = MathF.Max(p.Noise, p.VoiceNoise);
        }

        // ================================================================ interactions
        private void OnInteract(PlayerState p, string id)
        {
            if (p.State != LifeState.Alive) return;
            if (p.Hidden != null)
            {
                if (id == p.Hidden) Unhide(p);
                return;
            }
            if (id.StartsWith("door_")) { InteractDoor(p, id); return; }
            if (id.StartsWith("item_")) { InteractItem(p, id); return; }
            if (id.StartsWith("player_"))
            {
                if (int.TryParse(id.Substring(7), out int tid)) InteractPlayer(p, tid);
                return;
            }
            var prop = Map.PropById(id);
            if (prop == null || !InRange(p, prop.Storey, prop.CX, prop.CZ, GameConst.InteractRange + 0.9f)) return;
            if (prop.Hide) { Hide(p, prop); return; }
            switch (id)
            {
                case "fusebox": InteractFusebox(p, prop); break;
                case "lever_west":
                case "lever_east": InteractLever(p, id, prop); break;
                case "chest": InteractChest(p); break;
                case "altar": InteractAltar(p, prop); break;
            }
        }

        private EventMsg At(EventKind kind, float x, float y, float z) => new EventMsg { Kind = kind, X = x, Y = y, Z = z };

        private void InteractDoor(PlayerState p, string id)
        {
            var door = Map.DoorById(id);
            if (door == null || !InRange(p, door.Storey, door.CX, door.CZ)) return;
            var st = World.Doors[door.Index];
            float y = GameConst.FloorY(door.Storey) + 1.2f;
            if (st.Locked)
            {
                if (door.Lock != null && door.Lock.StartsWith("key_"))
                {
                    int slot = p.FindItem(door.Lock);
                    if (slot >= 0)
                    {
                        p.Inv[slot] = null;
                        World.UnlockDoor(door.Index);
                        World.SetDoorOpen(door.Index, true, Time);
                        var ev = At(EventKind.Unlock, door.CX, y, door.CZ);
                        ev.Ref = door.Id;
                        Emit(ev);
                        Emit(new EventMsg { Kind = EventKind.Door, Ref = door.Id, Flag = true, X = door.CX, Y = y, Z = door.CZ });
                        AddNoise(door.Storey, door.CX, door.CZ, Noise.Door);
                        Toast($"{p.Name} hat die {door.Name} aufgeschlossen.");
                        return;
                    }
                }
                Emit(new EventMsg { Kind = EventKind.DoorRattle, Ref = door.Id, X = door.CX, Y = y, Z = door.CZ });
                AddNoise(door.Storey, door.CX, door.CZ, 4f);
                Toast(door.IsExit ? "Das Portal ist versiegelt. Solange der Fluch besteht, öffnet es sich nicht." : door.LockedHint, p.Id);
                return;
            }
            bool open = !st.Open;
            if (!open && BodyInCell(door.Storey, door.X, door.Z))
            {
                Toast("Etwas blockiert die Tür.", p.Id);
                return;
            }
            if (door.Secret && open && !st.EverOpened)
            {
                Emit(new EventMsg { Kind = EventKind.SecretOpen, Ref = door.Id, X = door.CX, Y = y, Z = door.CZ });
                Toast(door.Style == "panel" ? "Die Vertäfelung gibt nach – dahinter führt eine Treppe hinab!" : "Das Regal gleitet zur Seite.", -1, ToastStyle.Important);
            }
            World.SetDoorOpen(door.Index, open, Time);
            Emit(new EventMsg { Kind = EventKind.Door, Ref = door.Id, Flag = open, X = door.CX, Y = y, Z = door.CZ, Value = p.Id });
            AddNoise(door.Storey, door.CX, door.CZ, p.Crouch ? Noise.Door * 0.5f : Noise.Door);
        }

        private void InteractItem(PlayerState p, string id)
        {
            if (!World.WorldItems.TryGetValue(id, out var item) || !InRange(p, item.Storey, item.X, item.Z)) return;
            int slot = p.Inv[p.Sel] == null ? p.Sel : p.FreeSlot();
            if (slot < 0)
            {
                Toast("Dein Inventar ist voll. Lege etwas ab [G].", p.Id);
                return;
            }
            World.RemoveItem(id);
            p.Inv[slot] = new InvSlot { Id = item.Id, Type = item.Type };
            p.StatItems++;
            Emit(new EventMsg { Kind = EventKind.Pickup, Target = p.Id, Ref = item.Type });
            var info = Items.Get(item.Type);
            if (info?.Kind == ItemKind.Fragment && World.CollectedFragments.Add(item.Type))
            {
                Toast($"{p.Name} hat ein Siegelfragment gefunden. Etwas im Haus wird unruhig …", -1, ToastStyle.Important);
                Emit(At(EventKind.DistantScream, p.X + 20f, p.Y + 1f, p.Z));
            }
            else if (info?.Kind == ItemKind.Key || info?.Kind == ItemKind.Fuse)
                Toast($"{info.Name} aufgenommen.", p.Id);
        }

        private void InteractPlayer(PlayerState p, int targetId)
        {
            if (!Players.TryGetValue(targetId, out var t) || t == p || !t.Connected || t.State != LifeState.Alive || t.Hidden != null) return;
            if (!InRange(p, t.Storey, t.X, t.Z, 2.6f)) return;
            var item = p.Inv[p.Sel];
            if (item == null)
            {
                Toast("Wähle zuerst einen Gegenstand aus, um ihn zu übergeben.", p.Id);
                return;
            }
            int slot = t.FreeSlot();
            if (slot < 0)
            {
                Toast($"{t.Name} hat keinen Platz mehr.", p.Id);
                return;
            }
            p.Inv[p.Sel] = null;
            t.Inv[slot] = item;
            Toast($"Du hast {t.Name} {Items.Name(item.Type)} gegeben.", p.Id);
            Toast($"{p.Name} hat dir {Items.Name(item.Type)} gegeben.", t.Id);
            Emit(new EventMsg { Kind = EventKind.Pickup, Target = t.Id, Ref = item.Type });
        }

        private void Hide(PlayerState p, Prop prop)
        {
            if (HiddenIn(prop.Id) != null)
            {
                Toast("Hier versteckt sich schon jemand.", p.Id);
                return;
            }
            // Did the hunter watch the player slip in?
            var e = Enemy;
            if (e.State == EnemyState.Hunt && e.TargetId == p.Id && e.CanSee(p) && MathUtil.Dist2D(e.X, e.Z, p.X, p.Z) < 12f)
                e.SawHideProp = prop.Id;
            p.Hidden = prop.Id;
            p.PreHideX = p.X;
            p.PreHideZ = p.Z;
            p.X = prop.CX;
            p.Z = prop.CZ;
            p.Noise = 0;
            Emit(new EventMsg { Kind = EventKind.Hide, Ref = prop.Id, Value = p.Id, X = prop.CX, Y = p.Y + 1f, Z = prop.CZ });
            AddNoise(prop.Storey, prop.CX, prop.CZ, 3f);
        }

        public void Unhide(PlayerState p)
        {
            if (p.Hidden == null) return;
            var prop = Map.PropById(p.Hidden);
            p.Hidden = null;
            var (fx, fz) = Prop.FaceDir(prop.Face);
            float x = prop.CX + fx * 0.9f, z = prop.CZ + fz * 0.9f;
            float rx = x, rz = z;
            Map.ResolveCircle(prop.Storey, ref rx, ref rz);
            if (!Map.CircleBlocked(prop.Storey, rx, rz)) { x = rx; z = rz; }
            else { x = p.PreHideX; z = p.PreHideZ; }
            p.SetPosition(Map, prop.Storey, x, z);
            Send(p.Id, new CorrectMsg { X = p.X, Y = p.Y, Z = p.Z, HasYaw = true, Yaw = prop.Yaw });
            Emit(new EventMsg { Kind = EventKind.Hide, Ref = prop.Id, Value = p.Id, Flag = true, X = prop.CX, Y = p.Y + 1f, Z = prop.CZ });
        }

        private void InteractFusebox(PlayerState p, Prop prop)
        {
            if (World.Fuse)
            {
                Toast("Der Sicherungskasten summt leise.", p.Id);
                return;
            }
            int slot = p.FindItem(Items.Fuse);
            if (slot < 0)
            {
                Toast("Im Sicherungskasten fehlt eine Sicherung.", p.Id);
                return;
            }
            p.Inv[slot] = null;
            World.Fuse = true;
            World.SetPower(true);
            var gate = Map.Doors.FirstOrDefault(d => d.Lock == "power");
            if (gate != null)
            {
                World.UnlockDoor(gate.Index);
                World.SetDoorOpen(gate.Index, true, Time);
                Emit(new EventMsg { Kind = EventKind.Door, Ref = gate.Id, Flag = true, X = gate.CX, Y = GameConst.FloorY(gate.Storey) + 1.2f, Z = gate.CZ });
            }
            World.MarkObjects();
            Emit(At(EventKind.PowerOn, prop.CX, GameConst.FloorY(prop.Storey) + 1.4f, prop.CZ));
            AddNoise(prop.Storey, prop.CX, prop.CZ, Noise.Machine);
            Toast("Der Strom ist zurück. Irgendwo im Keller rastet ein Gitter aus.", -1, ToastStyle.Important);
        }

        public float LeverWindow() => AlivePlayers().Count() <= 1 ? LeverWindowSolo : LeverWindowCoop;

        private void InteractLever(PlayerState p, string id, Prop prop)
        {
            var lever = id == "lever_west" ? World.LeverWest : World.LeverEast;
            var other = id == "lever_west" ? World.LeverEast : World.LeverWest;
            if (World.ChestOpen)
            {
                Toast("Der Hebel ist eingerastet.", p.Id);
                return;
            }
            if (lever.Down) return;
            lever.Down = true;
            lever.PulledAt = Time;
            World.MarkObjects();
            Emit(new EventMsg { Kind = EventKind.Lever, Ref = id, X = prop.CX, Y = GameConst.FloorY(prop.Storey) + 1.2f, Z = prop.CZ });
            AddNoise(prop.Storey, prop.CX, prop.CZ, Noise.Lever);
            if (other.Down && MathF.Abs(Time - other.PulledAt) <= LeverWindow())
            {
                World.ChestOpen = true;
                var chest = Map.PropById("chest");
                World.SpawnItem(Items.FragmentB, chest.Storey, chest.CX, chest.CZ, 0.75f);
                Emit(At(EventKind.ChestOpen, chest.CX, GameConst.FloorY(chest.Storey) + 0.8f, chest.CZ));
                Toast("Ein Mechanismus rastet ein – die Truhe auf dem Dachboden springt auf!", -1, ToastStyle.Important);
            }
            else Toast($"Der Hebel ist unten … er federt gleich zurück ({(int)LeverWindow()} s).", p.Id);
        }

        private void InteractChest(PlayerState p)
        {
            if (World.ChestOpen) return;
            Toast("Die Truhe ist durch einen Mechanismus verriegelt. Zwei Drahtseile führen zu den Enden des Dachbodens.", p.Id);
        }

        private void InteractAltar(PlayerState p, Prop prop)
        {
            if (World.RitualDone) return;
            if (World.RitualActive)
            {
                Toast("Das Ritual läuft – bleibt im Kreis!", p.Id);
                return;
            }
            int placed = 0;
            for (int i = 0; i < p.Inv.Length; i++)
            {
                var it = p.Inv[i];
                if (it != null && Items.IsFragment(it.Type) && !World.Placed.Contains(it.Type))
                {
                    World.Placed.Add(it.Type);
                    World.CollectedFragments.Add(it.Type);
                    p.Inv[i] = null;
                    placed++;
                }
            }
            if (placed > 0)
            {
                World.MarkObjects();
                Emit(new EventMsg { Kind = EventKind.FragmentPlaced, Value = World.Placed.Count, X = prop.CX, Y = GameConst.FloorY(prop.Storey) + 1f, Z = prop.CZ });
                AddNoise(prop.Storey, prop.CX, prop.CZ, 10f);
                int left = Items.Fragments.Length - World.Placed.Count;
                Toast(left > 0 ? $"Ein Fragment liegt auf dem Altar. Noch {left}." : "Das Siegel ist vollständig. Beginnt das Ritual am Altar!", -1, ToastStyle.Important);
                return;
            }
            if (!World.AllFragmentsPlaced)
            {
                Toast($"Auf dem Altar fehlen noch {Items.Fragments.Length - World.Placed.Count} Siegelfragmente.", p.Id);
                return;
            }
            StartRitual(p);
        }

        private void StartRitual(PlayerState p)
        {
            World.RitualActive = true;
            World.RitualProgress = 0;
            Phase = GamePhase.Ritual;
            World.MarkObjects();
            var altar = Map.PropById("altar");
            Emit(new EventMsg { Kind = EventKind.RitualStart, Value = p.Id, X = altar.CX, Y = GameConst.FloorY(altar.Storey) + 1f, Z = altar.CZ });
            Toast("Das Ritual hat begonnen. Er weiß es. Haltet den Kreis!", -1, ToastStyle.Danger);
            AddNoise(altar.Storey, altar.CX, altar.CZ, Noise.Ritual);
            Enemy.HurryBack(3f);
        }

        private void OnDrop(PlayerState p)
        {
            if (p.State != LifeState.Alive || p.Hidden != null) return;
            var it = p.Inv[p.Sel];
            if (it == null) return;
            p.Inv[p.Sel] = null;
            MathUtil.ForwardFromYaw(p.Yaw, out float fx, out float fz);
            float x = p.X + fx * 0.55f, z = p.Z + fz * 0.55f;
            if (Map.CircleBlocked(p.Storey, x, z, 0.1f)) { x = p.X; z = p.Z; }
            World.PlaceItem(it.Id, it.Type, p.Storey, x, Map.HeightAt(x, z, p.Storey), z);
            AddNoise(p.Storey, x, z, Noise.Drop);
            Emit(At(EventKind.Drop, x, p.Y, z));
        }

        private void OnUse(PlayerState p)
        {
            if (p.State != LifeState.Alive || p.Hidden != null) return;
            var it = p.Inv[p.Sel];
            if (it == null) return;
            var info = Items.Get(it.Type);
            if (info == null) return;
            if (info.Kind == ItemKind.Battery)
            {
                if (p.Battery >= GameConst.BatteryMax - 1f)
                {
                    Toast("Die Taschenlampe ist voll geladen.", p.Id);
                    return;
                }
                p.Battery = MathF.Min(GameConst.BatteryMax, p.Battery + GameConst.BatteryItemCharge);
                p.Inv[p.Sel] = null;
                Emit(new EventMsg { Kind = EventKind.Battery, Target = p.Id });
                return;
            }
            if (info.Kind == ItemKind.Salt)
            {
                var doll = Stalker;
                if (doll.Active && doll.Storey == p.Storey && MathUtil.Dist2D(doll.X, doll.Z, p.X, p.Z) < 4.5f &&
                    Map.LineOfSight(p.Storey, p.X, p.Z, doll.X, doll.Z))
                {
                    p.Inv[p.Sel] = null;
                    doll.Withdraw(StalkerConst.SaltBanish, "salt");
                    Emit(new EventMsg { Kind = EventKind.Salt, X = p.X, Y = p.Y + 1f, Z = p.Z, Value = p.Id });
                    Toast($"{p.Name} hat die Puppe mit Salz vertrieben!", -1, ToastStyle.Important);
                    return;
                }
                var e = Enemy;
                bool near = e.Visible && e.Storey == p.Storey && MathUtil.Dist2D(e.X, e.Z, p.X, p.Z) < 5.5f &&
                            Map.LineOfSight(p.Storey, p.X, p.Z, e.X, e.Z) && e.State != EnemyState.Retreat && e.State != EnemyState.Stunned;
                if (!near)
                {
                    Toast("Das Salz ist kostbar. Streue es, wenn er dir nahe ist.", p.Id);
                    return;
                }
                p.Inv[p.Sel] = null;
                e.Stun();
                AddNoise(p.Storey, p.X, p.Z, Noise.Salt);
                Emit(new EventMsg { Kind = EventKind.Salt, X = p.X, Y = p.Y + 1f, Z = p.Z, Value = p.Id });
                Toast($"{p.Name} hat den Hohlen mit Salz zurückgetrieben!", -1, ToastStyle.Important);
                return;
            }
            Toast(info.Kind == ItemKind.Key ? "Benutze den Schlüssel an der passenden Tür [E]." : $"{info.Name}: Bringe es an den richtigen Ort.", p.Id);
        }

        private void OnSymbols(PlayerState p, string[] code)
        {
            if (p.State != LifeState.Alive || code == null || code.Length != 3) return;
            var lectern = Map.PropById("lectern");
            if (!InRange(p, lectern.Storey, lectern.CX, lectern.CZ, 3.5f)) return;
            if (World.LecternSolved || Time - World.LecternLastFail < 1.5f) return;
            bool ok = true;
            for (int i = 0; i < 3; i++) if (code[i] != World.Code[i]) ok = false;
            if (ok)
            {
                World.LecternSolved = true;
                World.MarkObjects();
                var shelf = Map.Doors.First(d => d.Lock == "puzzle_symbols");
                World.UnlockDoor(shelf.Index);
                World.SetDoorOpen(shelf.Index, true, Time);
                float y = GameConst.FloorY(shelf.Storey) + 1.2f;
                Emit(new EventMsg { Kind = EventKind.SecretOpen, Ref = shelf.Id, X = shelf.CX, Y = y, Z = shelf.CZ });
                Emit(new EventMsg { Kind = EventKind.Door, Ref = shelf.Id, Flag = true, X = shelf.CX, Y = y, Z = shelf.CZ });
                AddNoise(shelf.Storey, shelf.CX, shelf.CZ, 9f);
                Toast("Klick. Irgendwo in der Bibliothek schiebt sich ein Regal zur Seite.", -1, ToastStyle.Important);
                Emit(new EventMsg { Kind = EventKind.SymbolsResult, Target = p.Id, Flag = true });
            }
            else
            {
                World.LecternLastFail = Time;
                AddNoise(lectern.Storey, lectern.CX, lectern.CZ, Noise.LockFail);
                Emit(At(EventKind.LockFail, lectern.CX, GameConst.FloorY(lectern.Storey) + 1.2f, lectern.CZ));
                Emit(new EventMsg { Kind = EventKind.SymbolsResult, Target = p.Id, Flag = false });
                Toast("Falsche Reihenfolge. Ein Glockenton hallt durch das Haus …", p.Id, ToastStyle.Danger);
            }
        }

        // ================================================================ capture
        public void CapturePlayer(PlayerState p, string how)
        {
            if (p.State != LifeState.Alive || Time < p.SafeUntil) return;
            p.Lives--;
            p.StatCaptures++;
            p.Hidden = null;
            p.Hold = null;
            Emit(new EventMsg { Kind = EventKind.Capture, Target = p.Id, Ref = how, X = p.X, Y = p.Y, Z = p.Z });
            QuietTime = 0;
            if (p.Lives <= 0)
            {
                KillPlayer(p, "Der Hohle hat dich für immer behalten.");
                return;
            }
            var spot = PickCaptureSpot(p);
            p.State = LifeState.Captured;
            p.CaptureTimer = GameConst.CaptureTimeLimit;
            p.FreeProgress = 0;
            p.RescueProgress = 0;
            p.SetPosition(Map, spot.Storey, spot.X, spot.Z);
            p.Noise = 0;
            Send(p.Id, new CorrectMsg { X = p.X, Y = p.Y, Z = p.Z });
            var room = Map.RoomAt(p.Storey, p.X, p.Z);
            Toast($"{p.Name} wurde verschleppt! ({room?.Name ?? "irgendwo"}) Befreit {p.Name} [E halten].", -1, ToastStyle.Danger);
        }

        private SpotDef PickCaptureSpot(PlayerState p)
        {
            var def = Map.Def;
            var sp = def.Spawn.Points[0];
            int start = Nav.NodeAt(def.Spawn.Storey, sp.X, sp.Z);
            var reach = Nav.Reachable(start, d => d == null || d.IsExit || World.Doors[d.Index].Locked ? float.PositiveInfinity : 0f);
            var others = AlivePlayers().Where(q => q != p).ToList();
            var cands = def.CaptureSpots.Where(c => reach.Contains(Nav.NodeAt(c.Storey, c.X, c.Z)) &&
                !Players.Values.Any(q => q.State == LifeState.Captured && q.Storey == c.Storey && MathUtil.Dist2D(q.X, q.Z, c.X, c.Z) < 1f)).ToList();
            var pool = cands.Count > 0 ? cands : def.CaptureSpots.ToList();
            SpotDef best = pool[0];
            float bestScore = float.MinValue;
            foreach (var c in pool)
            {
                float d = MathUtil.Dist2D(c.X, c.Z, p.X, p.Z) + Math.Abs(c.Storey - p.Storey) * 10f;
                foreach (var q in others) d = MathF.Min(d, MathUtil.Dist2D(c.X, c.Z, q.X, q.Z) + Math.Abs(c.Storey - q.Storey) * 10f);
                d += Rng.Range(0f, 6f);
                if (d > bestScore) { bestScore = d; best = c; }
            }
            return best;
        }

        private void KillPlayer(PlayerState p, string reason)
        {
            p.State = LifeState.Dead;
            p.Hidden = null;
            DropAll(p);
            Emit(new EventMsg { Kind = EventKind.Death, Target = p.Id, Text = reason, X = p.X, Y = p.Y, Z = p.Z });
            Toast($"{p.Name} ist verloren.", -1, ToastStyle.Danger);
        }

        private void DropAll(PlayerState p)
        {
            for (int i = 0; i < p.Inv.Length; i++)
            {
                var it = p.Inv[i];
                if (it == null) continue;
                float a = i / (float)p.Inv.Length * MathF.PI * 2f;
                float x = p.X + MathF.Cos(a) * 0.35f, z = p.Z + MathF.Sin(a) * 0.35f;
                if (Map.CircleBlocked(p.Storey, x, z, 0.05f)) { x = p.X; z = p.Z; }
                World.PlaceItem(it.Id, it.Type, p.Storey, x, Map.HeightAt(x, z, p.Storey), z);
                p.Inv[i] = null;
            }
        }

        private void FreePlayer(PlayerState p, PlayerState by)
        {
            p.State = LifeState.Alive;
            p.CaptureTimer = 0;
            p.FreeProgress = 0;
            p.RescueProgress = 0;
            p.SafeUntil = Time + 4f;
            p.Move.Stamina = MathF.Max(p.Move.Stamina, 60f);
            p.Move.Exhausted = false;
            Emit(new EventMsg { Kind = EventKind.Freed, Target = p.Id, Value = by?.Id ?? -1, X = p.X, Y = p.Y, Z = p.Z });
            if (by != null)
            {
                by.StatRescues++;
                Toast($"{by.Name} hat {p.Name} befreit!", -1, ToastStyle.Important);
            }
            else Toast($"{p.Name} hat sich selbst befreit.", -1, ToastStyle.Important);
        }

        // ================================================================ connection loss / rejoin
        /// <summary>
        /// A player's connection dropped. The investigator stays in the house, frozen and ignored by the
        /// entity, keeping inventory and lives, for <see cref="GameConst.RejoinGrace"/> seconds. If they
        /// reconnect in time (<see cref="RejoinPlayer"/>) they continue where they were; otherwise
        /// they are removed for good.
        /// </summary>
        public void DisconnectPlayer(int id)
        {
            if (Ended || !Players.TryGetValue(id, out var p) || !p.Connected) return;
            p.Connected = false;
            p.AwaySince = Time;
            p.Hold = null;
            p.Noise = 0;
            p.VoiceNoise = 0;
            p.Moving = false;
            p.Sprinting = false;
            Toast($"{p.Name} hat die Verbindung verloren und kann wieder beitreten.");
            Emit(new EventMsg { Kind = EventKind.Left, Value = p.Id, Flag = true });
            if (!Players.Values.Any(q => q.Connected)) End("abandoned");
        }

        /// <summary>Whether a disconnected player may still take their place again.</summary>
        public bool CanRejoin(int id) => !Ended && Players.TryGetValue(id, out var p) && !p.Connected && p.AwaySince >= 0;

        /// <summary>A disconnected player is back: resend the full world state and resume.</summary>
        public bool RejoinPlayer(int id)
        {
            if (!CanRejoin(id)) return false;
            var p = Players[id];
            p.Connected = true;
            p.AwaySince = -1;
            p.LastInputAt = Time;
            if (p.State == LifeState.Alive) p.SafeUntil = MathF.Max(p.SafeUntil, Time + GameConst.RejoinProtection);
            Send(p.Id, BuildStart(p, true));
            Send(p.Id, new PatchMsg { Objective = ComputeObjective() });
            Emit(new EventMsg { Kind = EventKind.Rejoined, Value = p.Id });
            foreach (var q in Players.Values)
                if (q != p) Toast($"{p.Name} ist wieder da.", q.Id, ToastStyle.Important);
            return true;
        }

        /// <summary>Remove a player from the running game for good (items drop, counts as lost).</summary>
        public void RemovePlayer(int id)
        {
            if (!Players.TryGetValue(id, out var p)) return;
            bool wasAway = !p.Connected && p.AwaySince >= 0;
            if (!p.Connected && !wasAway) return;
            if (p.State == LifeState.Alive || p.State == LifeState.Captured) DropAll(p);
            p.Connected = false;
            p.AwaySince = -1;
            if (p.State != LifeState.Escaped) p.State = LifeState.Dead;
            p.Hidden = null;
            Toast(wasAway ? $"{p.Name} ist nicht zurückgekehrt." : $"{p.Name} hat die Verbindung verloren.");
            if (!wasAway) Emit(new EventMsg { Kind = EventKind.Left, Value = p.Id });
            if (!Players.Values.Any(q => q.Connected)) End("abandoned");
        }

        private void ExpireAwayPlayers()
        {
            foreach (var p in Players.Values.ToList())
                if (!p.Connected && p.AwaySince >= 0 && Time - p.AwaySince > GameConst.RejoinGrace) RemovePlayer(p.Id);
        }

        // ================================================================ voice
        /// <summary>
        /// Proximity voice routing: should the host forward <paramref name="speakerId"/>'s voice to
        /// <paramref name="listenerId"/>? Investigators in the house hear each other within range
        /// (playback attenuates further). The lost and the escaped hear everyone but can only be
        /// heard by each other.
        /// </summary>
        public bool CanHear(int speakerId, int listenerId)
        {
            if (speakerId == listenerId) return false;
            if (!Players.TryGetValue(speakerId, out var s) || !Players.TryGetValue(listenerId, out var l)) return false;
            if (!s.Connected || !l.Connected) return false;
            bool sOut = s.State == LifeState.Dead || s.State == LifeState.Escaped;
            bool lOut = l.State == LifeState.Dead || l.State == LifeState.Escaped;
            if (sOut) return lOut;
            if (lOut) return true;
            int ds = Math.Abs(s.Storey - l.Storey);
            if (ds > 1) return false;
            float d = MathUtil.Dist2D(s.X, s.Z, l.X, l.Z);
            return ds == 0 ? d <= GameConst.VoiceRange : d <= GameConst.VoiceRange * 0.4f;
        }

        // ================================================================ tick
        public void Tick(float dt = GameConst.TickDt)
        {
            if (Ended) return;
            Time += dt;
            TickCount++;

            if (!_introDone && Time > 2.5f)
            {
                _introDone = true;
                var ex = Map.Doors.First(d => d.IsExit);
                Emit(At(EventKind.IntroSlam, ex.CX + 0.5f, GameConst.FloorY(ex.Storey) + 1.5f, ex.CZ));
            }

            ExpireAwayPlayers();
            if (Ended) return;
            UpdatePlayers(dt);
            Director.Update(dt);
            if (!Enemy.Frozen) Enemy.Update(dt);
            if (!Ended) Stalker.Update(dt);
            QuietTime = Enemy.State == EnemyState.Hunt ? 0 : QuietTime + dt;
            UpdatePuzzles(dt);
            Noises.RemoveAll(n => Time - n.Time >= 0.35f);

            CheckEnd();
            if (Ended) return;
            UpdateObjective(false);
            var patch = World.TakePatch();
            if (patch != null) Broadcast(patch);
            SendSnapshots();
        }

        private void UpdatePlayers(float dt)
        {
            bool solo = ActivePlayerCount() <= 1;
            foreach (var p in Players.Values) p.RescuedThisTick = false;
            foreach (var p in Players.Values.ToList())
            {
                if (!p.Connected) continue;
                if (p.State == LifeState.Alive)
                {
                    if (p.LightOn) p.Battery = MathF.Max(0, p.Battery - GameConst.BatteryDrain * Diff.BatteryDrain * dt);
                    if (Time - p.LastInputAt > 0.3f)
                    {
                        p.Noise = 0;
                        p.Moving = false;
                        Movement.UpdateStamina(p.Move, false, dt); // regenerate even without input
                    }
                    if (p.VoiceNoise > 0) p.VoiceNoise = MathF.Max(0, p.VoiceNoise - dt * 20f);
                    // rescue a teammate by holding E
                    if (p.Hold != null && p.Hold.StartsWith("player_") && p.Hidden == null &&
                        int.TryParse(p.Hold.Substring(7), out int tid) && Players.TryGetValue(tid, out var t) &&
                        t.State == LifeState.Captured && t.Storey == p.Storey && MathUtil.Dist2D(t.X, t.Z, p.X, p.Z) < 2.2f)
                    {
                        t.RescueProgress += dt;
                        t.RescuedThisTick = true;
                        if (t.RescueProgress >= GameConst.RescueTime) FreePlayer(t, p);
                    }
                    // escape through the opened portal
                    if (Phase == GamePhase.Escape && p.Storey == Map.Def.Exit.Storey)
                    {
                        int cx = (int)MathF.Floor(p.X), cz = (int)MathF.Floor(p.Z);
                        if (Map.Def.Exit.Cells.Any(c => c[0] == cx && c[1] == cz) || p.Z > Map.D - 0.6f)
                        {
                            p.State = LifeState.Escaped;
                            Emit(new EventMsg { Kind = EventKind.Escaped, Value = p.Id });
                            Toast($"{p.Name} ist entkommen!", -1, ToastStyle.Important);
                        }
                    }
                }
                else if (p.State == LifeState.Captured)
                {
                    p.CaptureTimer -= dt;
                    if (p.Hold == "self")
                    {
                        p.FreeProgress += dt;
                        if (p.FreeProgress >= (solo ? GameConst.SelfFreeTimeSolo : GameConst.SelfFreeTimeCoop)) FreePlayer(p, null);
                    }
                    if (p.State == LifeState.Captured && p.CaptureTimer <= 0) KillPlayer(p, "Niemand kam rechtzeitig.");
                }
            }
            // rescue progress fades when nobody keeps holding E
            foreach (var p in Players.Values)
                if (p.State == LifeState.Captured && !p.RescuedThisTick) p.RescueProgress = MathF.Max(0, p.RescueProgress - dt * 0.5f);
        }

        private void UpdatePuzzles(float dt)
        {
            float win = LeverWindow();
            foreach (var (id, lever) in new[] { ("lever_west", World.LeverWest), ("lever_east", World.LeverEast) })
            {
                if (lever.Down && !World.ChestOpen && Time - lever.PulledAt > win)
                {
                    lever.Down = false;
                    World.MarkObjects();
                    var prop = Map.PropById(id);
                    Emit(new EventMsg { Kind = EventKind.LeverReset, Ref = id, X = prop.CX, Y = GameConst.FloorY(prop.Storey) + 1.2f, Z = prop.CZ });
                }
            }
            World.RestoreExpiredLamps(Time);

            if (World.RitualActive && !World.RitualDone)
            {
                var altar = Map.PropById("altar");
                int inside = AlivePlayers().Count(p => p.Storey == altar.Storey && MathUtil.Dist2D(p.X, p.Z, altar.CX, altar.CZ) < RitualRadius);
                if (inside > 0)
                {
                    float before = World.RitualProgress;
                    // more people in the circle speed it up slightly
                    World.RitualProgress += dt / Diff.RitualTime * (1f + (inside - 1) * 0.15f);
                    if ((int)(World.RitualProgress * 20) != (int)(before * 20)) World.MarkObjects();
                }
                if (World.RitualProgress >= 1f) CompleteRitual();
            }
        }

        private void CompleteRitual()
        {
            World.RitualProgress = 1f;
            World.RitualActive = false;
            World.RitualDone = true;
            Phase = GamePhase.Escape;
            World.MarkObjects();
            foreach (var d in Map.Doors)
                if (d.IsExit)
                {
                    World.UnlockDoor(d.Index);
                    World.SetDoorOpen(d.Index, true, Time);
                }
            var altar = Map.PropById("altar");
            Emit(At(EventKind.CurseBroken, altar.CX, GameConst.FloorY(altar.Storey) + 1f, altar.CZ));
            Toast("Das Siegel ist erneuert! Das Portal ist offen – FLIEHT!", -1, ToastStyle.Danger);
            Enemy.HurryBack(2f);
        }

        private void CheckEnd()
        {
            int alive = 0, captured = 0, escaped = 0, away = 0;
            foreach (var p in Players.Values)
            {
                if (p.State == LifeState.Escaped) escaped++;
                if (!p.Connected)
                {
                    // someone who may still reconnect can still act: wait for them
                    if (p.AwaySince >= 0 && (p.State == LifeState.Alive || p.State == LifeState.Captured)) away++;
                    continue;
                }
                if (p.State == LifeState.Alive) alive++;
                else if (p.State == LifeState.Captured) captured++;
            }
            if (alive == 0 && captured == 0 && away == 0) End(escaped > 0 ? "victory" : "defeat");
        }

        public void End(string result)
        {
            if (Ended) return;
            Ended = true;
            Phase = GamePhase.Ended;
            var msg = new GameEndMsg
            {
                Result = result, Time = MathF.Round(Time), Fragments = World.FragmentsPlaced, RitualDone = World.RitualDone,
                Hunts = Enemy.StatHunts, EnemyCaptures = Enemy.StatCaptures + Stalker.StatCaptures,
                Players = Players.Values.Select(p => new PlayerResult
                {
                    Id = p.Id, Name = p.Name, Color = p.Color, State = p.State, Captures = p.StatCaptures, Rescues = p.StatRescues, Items = p.StatItems,
                }).ToList(),
            };
            Broadcast(msg);
            _onEnd?.Invoke(msg);
        }

        // ================================================================ objective
        public Objective ComputeObjective()
        {
            var o = new Objective { Phase = Phase.ToString().ToLowerInvariant() };
            switch (Phase)
            {
                case GamePhase.Explore:
                {
                    int found = Math.Max(World.CollectedFragments.Count, World.Placed.Count);
                    o.Lines.Add(new ObjectiveLine { Text = $"Findet die Siegelfragmente ({found}/3)", Done = found >= 3 });
                    o.Lines.Add(new ObjectiveLine { Text = $"Legt sie auf den Altar im Keller ({World.Placed.Count}/3)", Done = World.Placed.Count >= 3 });
                    if (World.Placed.Count >= 3) o.Lines.Add(new ObjectiveLine { Text = "Beginnt das Ritual am Altar" });
                    break;
                }
                case GamePhase.Ritual:
                    o.Lines.Add(new ObjectiveLine { Text = $"Haltet den Ritualkreis ({(int)(World.RitualProgress * 100)} %)" });
                    o.Lines.Add(new ObjectiveLine { Text = "Überlebt, bis das Siegel erneuert ist" });
                    break;
                case GamePhase.Escape:
                    o.Lines.Add(new ObjectiveLine { Text = "Flieht durch das Hauptportal!" });
                    break;
            }
            return o;
        }

        private void UpdateObjective(bool force)
        {
            var obj = ComputeObjective();
            string key = obj.Key();
            if (!force && key == _objectiveKey) return;
            _objectiveKey = key;
            Broadcast(new PatchMsg { Objective = obj });
        }

        // ================================================================ snapshots
        private void SendSnapshots()
        {
            var plist = new List<PlayerSnap>();
            foreach (var p in Players.Values)
            {
                if (!p.Connected) continue;
                var f = PlayerFlags.None;
                if (p.Crouch) f |= PlayerFlags.Crouch;
                if (p.LightOn) f |= PlayerFlags.Light;
                if (p.Moving) f |= PlayerFlags.Moving;
                if (p.Sprinting) f |= PlayerFlags.Sprint;
                if (p.State == LifeState.Captured) f |= PlayerFlags.Captured;
                if (p.Hidden != null) f |= PlayerFlags.Hidden;
                if (p.State == LifeState.Dead) f |= PlayerFlags.Dead;
                if (p.State == LifeState.Escaped) f |= PlayerFlags.Escaped;
                plist.Add(new PlayerSnap
                {
                    Id = p.Id, X = MathUtil.Round2(p.X), Y = MathUtil.Round2(p.Y), Z = MathUtil.Round2(p.Z), Yaw = MathUtil.Round2(p.Yaw),
                    Pitch = MathUtil.Round2(p.Pitch), Flags = f,
                    Rescue = p.State == LifeState.Captured ? MathUtil.Round2(p.RescueProgress / GameConst.RescueTime) : 0f,
                });
            }
            var enemy = Enemy.Snapshot();
            var doll = Stalker.Snapshot();
            bool solo = ActivePlayerCount() <= 1;
            foreach (var p in Players.Values)
            {
                if (!p.Connected) continue;
                var me = new MeSnap
                {
                    Stamina = MathF.Round(p.Move.Stamina), Exhausted = p.Move.Exhausted, Battery = MathF.Round(p.Battery * 10f) / 10f,
                    Selected = p.Sel, State = p.State, Lives = p.Lives, CaptureTimer = MathF.Max(0, MathF.Round(p.CaptureTimer)),
                    FreeProgress = p.State == LifeState.Captured ? MathUtil.Round2(p.FreeProgress / (solo ? GameConst.SelfFreeTimeSolo : GameConst.SelfFreeTimeCoop)) : 0f,
                    RescueProgress = MathUtil.Round2(p.RescueProgress / GameConst.RescueTime), Hidden = p.Hidden,
                };
                for (int i = 0; i < p.Inv.Length; i++) me.Inventory[i] = p.Inv[i]?.Type;
                Send(p.Id, new SnapshotMsg { Tick = TickCount, Time = MathUtil.Round2(Time), Players = plist, Enemy = enemy, Stalker = doll, Me = me });
            }
        }
    }
}
