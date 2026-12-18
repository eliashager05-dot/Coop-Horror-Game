using System;
using System.Collections.Generic;

namespace Nachtwache.Core.Net
{
    /// <summary>
    /// Network protocol. Messages are serialised to compact byte arrays and moved by
    /// any transport (Netcode for GameObjects for multiplayer, an in-memory loopback
    /// for solo). The simulation never knows which transport it talks to.
    /// </summary>
    public enum MsgType : byte
    {
        // client -> host
        Hello = 1, LobbyReady, LobbySettings, LobbyStart, Input, Interact, SelectSlot, Drop, UseItem,
        SymbolSubmit, Unhide, VoiceActivity, Ping, VoiceUp,
        // host -> client
        Welcome = 64, Error, LobbyState, GameStart, Snapshot, Patch, Event, Correct, GameEnd, Pong, VoiceDown,
    }

    public abstract class NetMessage
    {
        public abstract MsgType Type { get; }
        public abstract void Write(PacketWriter w);
        public abstract void Read(PacketReader r);

        public byte[] Encode()
        {
            var w = new PacketWriter();
            w.Byte((byte)Type);
            Write(w);
            return w.ToArray();
        }

        /// <summary>Decode a packet; returns null for malformed/unknown data.</summary>
        public static NetMessage Decode(byte[] data)
        {
            if (data == null || data.Length == 0) return null;
            try
            {
                var r = new PacketReader(data);
                NetMessage m = Create((MsgType)r.Byte());
                if (m == null) return null;
                m.Read(r);
                return m;
            }
            catch (Exception)
            {
                return null;
            }
        }

        public static NetMessage Create(MsgType t) => t switch
        {
            MsgType.Hello => new HelloMsg(),
            MsgType.LobbyReady => new LobbyReadyMsg(),
            MsgType.LobbySettings => new LobbySettingsMsg(),
            MsgType.LobbyStart => new LobbyStartMsg(),
            MsgType.Input => new InputMsg(),
            MsgType.Interact => new InteractMsg(),
            MsgType.SelectSlot => new SelectSlotMsg(),
            MsgType.Drop => new DropMsg(),
            MsgType.UseItem => new UseItemMsg(),
            MsgType.SymbolSubmit => new SymbolSubmitMsg(),
            MsgType.Unhide => new UnhideMsg(),
            MsgType.VoiceActivity => new VoiceActivityMsg(),
            MsgType.Ping => new PingMsg(),
            MsgType.VoiceUp => new VoiceUpMsg(),
            MsgType.Welcome => new WelcomeMsg(),
            MsgType.Error => new ErrorMsg(),
            MsgType.LobbyState => new LobbyStateMsg(),
            MsgType.GameStart => new GameStartMsg(),
            MsgType.Snapshot => new SnapshotMsg(),
            MsgType.Patch => new PatchMsg(),
            MsgType.Event => new EventMsg(),
            MsgType.Correct => new CorrectMsg(),
            MsgType.GameEnd => new GameEndMsg(),
            MsgType.Pong => new PongMsg(),
            MsgType.VoiceDown => new VoiceDownMsg(),
            _ => null,
        };

        /// <summary>Whether this message may be dropped (sent unreliably).</summary>
        public virtual bool Unreliable => false;

        protected static void WriteList<T>(PacketWriter w, List<T> list, Action<PacketWriter, T> write)
        {
            w.Bool(list != null);
            if (list == null) return;
            w.Count(list.Count);
            foreach (var it in list) write(w, it);
        }

        protected static List<T> ReadList<T>(PacketReader r, Func<PacketReader, T> read)
        {
            if (!r.Bool()) return null;
            int n = r.Count();
            var list = new List<T>(n);
            for (int i = 0; i < n; i++) list.Add(read(r));
            return list;
        }
    }

    // ===================================================================== client -> host
    public sealed class HelloMsg : NetMessage
    {
        public override MsgType Type => MsgType.Hello;
        public string Name;
        public int Version = GameConst.ProtocolVersion;
        /// <summary>Random secret chosen by the client; lets it take its place again after a disconnect.</summary>
        public string Token;
        // Version comes first so an older/newer client still gets a clean "wrong version" answer.
        public override void Write(PacketWriter w) { w.Int(Version); w.Str(Name); w.Str(Token); }
        public override void Read(PacketReader r)
        {
            Version = r.Int();
            if (Version != GameConst.ProtocolVersion) return;
            Name = r.Str();
            Token = r.Str();
        }
    }

    public sealed class LobbyReadyMsg : NetMessage
    {
        public override MsgType Type => MsgType.LobbyReady;
        public bool Ready;
        public override void Write(PacketWriter w) => w.Bool(Ready);
        public override void Read(PacketReader r) => Ready = r.Bool();
    }

    public sealed class LobbySettingsMsg : NetMessage
    {
        public override MsgType Type => MsgType.LobbySettings;
        public Difficulty Difficulty;
        public override void Write(PacketWriter w) => w.Byte((byte)Difficulty);
        public override void Read(PacketReader r) => Difficulty = (Difficulty)Math.Min((byte)2, r.Byte());
    }

    public sealed class LobbyStartMsg : NetMessage
    {
        public override MsgType Type => MsgType.LobbyStart;
        public override void Write(PacketWriter w) { }
        public override void Read(PacketReader r) { }
    }

    public sealed class InputMsg : NetMessage
    {
        public override MsgType Type => MsgType.Input;
        public override bool Unreliable => true;
        public int Seq;
        public float X, Y, Z, Yaw, Pitch;
        public bool Sprint, Crouch, Light;
        /// <summary>Id of a hold-interaction target ("player_3", "self") or null.</summary>
        public string Hold;

        public override void Write(PacketWriter w)
        {
            w.Int(Seq); w.Float(X); w.Float(Y); w.Float(Z); w.Float(Yaw); w.Float(Pitch);
            w.Byte((byte)((Sprint ? 1 : 0) | (Crouch ? 2 : 0) | (Light ? 4 : 0)));
            w.Str(Hold);
        }

        public override void Read(PacketReader r)
        {
            Seq = r.Int(); X = r.Float(); Y = r.Float(); Z = r.Float(); Yaw = r.Float(); Pitch = r.Float();
            byte f = r.Byte();
            Sprint = (f & 1) != 0; Crouch = (f & 2) != 0; Light = (f & 4) != 0;
            Hold = r.Str();
        }
    }

    public sealed class InteractMsg : NetMessage
    {
        public override MsgType Type => MsgType.Interact;
        public string Id;
        public override void Write(PacketWriter w) => w.Str(Id);
        public override void Read(PacketReader r) => Id = r.Str();
    }

    public sealed class SelectSlotMsg : NetMessage
    {
        public override MsgType Type => MsgType.SelectSlot;
        public int Slot;
        public override void Write(PacketWriter w) => w.Int(Slot);
        public override void Read(PacketReader r) => Slot = r.Int();
    }

    public sealed class DropMsg : NetMessage
    {
        public override MsgType Type => MsgType.Drop;
        public override void Write(PacketWriter w) { }
        public override void Read(PacketReader r) { }
    }

    public sealed class UseItemMsg : NetMessage
    {
        public override MsgType Type => MsgType.UseItem;
        public override void Write(PacketWriter w) { }
        public override void Read(PacketReader r) { }
    }

    public sealed class SymbolSubmitMsg : NetMessage
    {
        public override MsgType Type => MsgType.SymbolSubmit;
        public string[] Code = new string[3];
        public override void Write(PacketWriter w) { for (int i = 0; i < 3; i++) w.Str(Code[i]); }
        public override void Read(PacketReader r) { for (int i = 0; i < 3; i++) Code[i] = r.Str(); }
    }

    public sealed class UnhideMsg : NetMessage
    {
        public override MsgType Type => MsgType.Unhide;
        public override void Write(PacketWriter w) { }
        public override void Read(PacketReader r) { }
    }

    /// <summary>Voice activity level (0..1). Prepared for voice chat: talking makes noise.</summary>
    public sealed class VoiceActivityMsg : NetMessage
    {
        public override MsgType Type => MsgType.VoiceActivity;
        public override bool Unreliable => true;
        public float Level;
        public override void Write(PacketWriter w) => w.Float(Level);
        public override void Read(PacketReader r) => Level = r.Float();
    }

    /// <summary>One encoded voice frame from the local player (see VoiceCodec).</summary>
    public sealed class VoiceUpMsg : NetMessage
    {
        public override MsgType Type => MsgType.VoiceUp;
        public override bool Unreliable => true;
        public int Seq;
        public byte[] Data;
        public override void Write(PacketWriter w) { w.Int(Seq); w.Bytes(Data); }
        public override void Read(PacketReader r) { Seq = r.Int(); Data = r.Bytes(); }
    }

    public sealed class PingMsg : NetMessage
    {
        public override MsgType Type => MsgType.Ping;
        public double ClientTime;
        public override void Write(PacketWriter w) => w.Double(ClientTime);
        public override void Read(PacketReader r) => ClientTime = r.Double();
    }

    // ===================================================================== host -> client
    public sealed class WelcomeMsg : NetMessage
    {
        public override MsgType Type => MsgType.Welcome;
        public int Id;
        public override void Write(PacketWriter w) => w.Int(Id);
        public override void Read(PacketReader r) => Id = r.Int();
    }

    public sealed class ErrorMsg : NetMessage
    {
        public override MsgType Type => MsgType.Error;
        public string Message;
        public override void Write(PacketWriter w) => w.Str(Message);
        public override void Read(PacketReader r) => Message = r.Str();
    }

    public sealed class PongMsg : NetMessage
    {
        public override MsgType Type => MsgType.Pong;
        public double ClientTime;
        public override void Write(PacketWriter w) => w.Double(ClientTime);
        public override void Read(PacketReader r) => ClientTime = r.Double();
    }

    public sealed class LobbyPlayer
    {
        public int Id;
        public string Name;
        public string Color;
        public bool Ready, Host;
        /// <summary>False while the player's connection is lost during a match (they may rejoin).</summary>
        public bool Online = true;
    }

    /// <summary>A teammate's voice frame, relayed by the host.</summary>
    public sealed class VoiceDownMsg : NetMessage
    {
        public override MsgType Type => MsgType.VoiceDown;
        public override bool Unreliable => true;
        public int Speaker;
        public int Seq;
        public byte[] Data;
        public override void Write(PacketWriter w) { w.Int(Speaker); w.Int(Seq); w.Bytes(Data); }
        public override void Read(PacketReader r) { Speaker = r.Int(); Seq = r.Int(); Data = r.Bytes(); }
    }

    public sealed class LobbyStateMsg : NetMessage
    {
        public override MsgType Type => MsgType.LobbyState;
        public bool InGame;
        public int HostId;
        public Difficulty Difficulty;
        public List<LobbyPlayer> Players = new List<LobbyPlayer>();

        public override void Write(PacketWriter w)
        {
            w.Bool(InGame); w.Int(HostId); w.Byte((byte)Difficulty);
            WriteList(w, Players, (pw, p) => { pw.Int(p.Id); pw.Str(p.Name); pw.Str(p.Color); pw.Bool(p.Ready); pw.Bool(p.Host); pw.Bool(p.Online); });
        }

        public override void Read(PacketReader r)
        {
            InGame = r.Bool(); HostId = r.Int(); Difficulty = (Difficulty)Math.Min((byte)2, r.Byte());
            Players = ReadList(r, pr => new LobbyPlayer { Id = pr.Int(), Name = pr.Str(), Color = pr.Str(), Ready = pr.Bool(), Host = pr.Bool(), Online = pr.Bool() });
        }
    }

    // ----------------------------------------------------------------- world state
    public sealed class DoorState
    {
        public int Index;
        public bool Open, Locked;
        public static void W(PacketWriter w, DoorState d) { w.Int(d.Index); w.Byte((byte)((d.Open ? 1 : 0) | (d.Locked ? 2 : 0))); }
        public static DoorState R(PacketReader r) { var d = new DoorState { Index = r.Int() }; byte f = r.Byte(); d.Open = (f & 1) != 0; d.Locked = (f & 2) != 0; return d; }
    }

    public sealed class WorldItem
    {
        public string Id, Type;
        public int Storey;
        public float X, Y, Z;
        public static void W(PacketWriter w, WorldItem i) { w.Str(i.Id); w.Str(i.Type); w.Int(i.Storey); w.Float(i.X); w.Float(i.Y); w.Float(i.Z); }
        public static WorldItem R(PacketReader r) => new WorldItem { Id = r.Str(), Type = r.Str(), Storey = r.Int(), X = r.Float(), Y = r.Float(), Z = r.Float() };
    }

    /// <summary>Item change: Item == null means removed (picked up).</summary>
    public sealed class ItemPatch
    {
        public string Id;
        public WorldItem Item;
        public static void W(PacketWriter w, ItemPatch p) { w.Str(p.Id); w.Bool(p.Item != null); if (p.Item != null) WorldItem.W(w, p.Item); }
        public static ItemPatch R(PacketReader r) { var p = new ItemPatch { Id = r.Str() }; if (r.Bool()) p.Item = WorldItem.R(r); return p; }
    }

    public sealed class NoteState
    {
        public string Id;
        public int Storey;
        public float X, Y, Z;
        public string Title, Text, Symbol;
        public int Ordinal = -1;
        public static void W(PacketWriter w, NoteState n)
        {
            w.Str(n.Id); w.Int(n.Storey); w.Float(n.X); w.Float(n.Y); w.Float(n.Z); w.Str(n.Title); w.Str(n.Text); w.Str(n.Symbol); w.Int(n.Ordinal);
        }
        public static NoteState R(PacketReader r) => new NoteState
        {
            Id = r.Str(), Storey = r.Int(), X = r.Float(), Y = r.Float(), Z = r.Float(), Title = r.Str(), Text = r.Str(), Symbol = r.Str(), Ordinal = r.Int(),
        };
    }

    public sealed class LampState
    {
        public int Id;
        public bool On;
        /// <summary>Simulation time until which the lamp is out (lights-out event), 0 = not out.</summary>
        public float OutUntil;
        public static void W(PacketWriter w, LampState l) { w.Int(l.Id); w.Bool(l.On); w.Float(l.OutUntil); }
        public static LampState R(PacketReader r) => new LampState { Id = r.Int(), On = r.Bool(), OutUntil = r.Float() };
    }

    public sealed class ObjectsState
    {
        public bool LecternSolved, Fuse, LeverWest, LeverEast, ChestOpen, RitualActive, RitualDone;
        public float RitualProgress;
        public List<string> Placed = new List<string>();

        public static void W(PacketWriter w, ObjectsState o)
        {
            w.Bool(o.LecternSolved); w.Bool(o.Fuse); w.Bool(o.LeverWest); w.Bool(o.LeverEast); w.Bool(o.ChestOpen);
            w.Bool(o.RitualActive); w.Bool(o.RitualDone); w.Float(o.RitualProgress);
            w.Count(o.Placed.Count);
            foreach (var p in o.Placed) w.Str(p);
        }

        public static ObjectsState R(PacketReader r)
        {
            var o = new ObjectsState
            {
                LecternSolved = r.Bool(), Fuse = r.Bool(), LeverWest = r.Bool(), LeverEast = r.Bool(), ChestOpen = r.Bool(),
                RitualActive = r.Bool(), RitualDone = r.Bool(), RitualProgress = r.Float(),
            };
            int n = r.Count();
            for (int i = 0; i < n; i++) o.Placed.Add(r.Str());
            return o;
        }
    }

    public sealed class ObjectiveLine
    {
        public string Text;
        public bool Done;
    }

    public sealed class Objective
    {
        public string Phase;
        public List<ObjectiveLine> Lines = new List<ObjectiveLine>();

        public string Key()
        {
            var sb = new System.Text.StringBuilder(Phase);
            foreach (var l in Lines) sb.Append('|').Append(l.Text).Append(l.Done ? '1' : '0');
            return sb.ToString();
        }

        public static void W(PacketWriter w, Objective o)
        {
            w.Str(o.Phase);
            w.Count(o.Lines.Count);
            foreach (var l in o.Lines) { w.Str(l.Text); w.Bool(l.Done); }
        }

        public static Objective R(PacketReader r)
        {
            var o = new Objective { Phase = r.Str() };
            int n = r.Count();
            for (int i = 0; i < n; i++) o.Lines.Add(new ObjectiveLine { Text = r.Str(), Done = r.Bool() });
            return o;
        }
    }

    /// <summary>Incremental world change (doors, items, lamps, puzzle objects, objective).</summary>
    public sealed class PatchMsg : NetMessage
    {
        public override MsgType Type => MsgType.Patch;
        public List<DoorState> Doors;
        public List<ItemPatch> Items;
        public List<LampState> Lamps;
        public ObjectsState Objects;
        public Objective Objective;

        public override void Write(PacketWriter w)
        {
            WriteList(w, Doors, DoorState.W);
            WriteList(w, Items, ItemPatch.W);
            WriteList(w, Lamps, LampState.W);
            w.Bool(Objects != null); if (Objects != null) ObjectsState.W(w, Objects);
            w.Bool(Objective != null); if (Objective != null) Objective.W(w, Objective);
        }

        public override void Read(PacketReader r)
        {
            Doors = ReadList(r, DoorState.R);
            Items = ReadList(r, ItemPatch.R);
            Lamps = ReadList(r, LampState.R);
            if (r.Bool()) Objects = ObjectsState.R(r);
            if (r.Bool()) Objective = Objective.R(r);
        }
    }

    public sealed class PlayerInfo
    {
        public int Id;
        public string Name, Color;
    }

    public sealed class GameStartMsg : NetMessage
    {
        public override MsgType Type => MsgType.GameStart;
        public uint Seed;
        public string MapId;
        public Difficulty Difficulty;
        public int You;
        public int Lives;
        public float SpawnX, SpawnY, SpawnZ, SpawnYaw;
        /// <summary>True when this resumes a running match after a reconnect.</summary>
        public bool Rejoin;
        public List<PlayerInfo> Players = new List<PlayerInfo>();
        public List<DoorState> Doors = new List<DoorState>();
        public List<WorldItem> Items = new List<WorldItem>();
        public List<NoteState> Notes = new List<NoteState>();
        public List<LampState> Lamps = new List<LampState>();
        public ObjectsState Objects = new ObjectsState();

        public override void Write(PacketWriter w)
        {
            w.UInt(Seed); w.Str(MapId); w.Byte((byte)Difficulty); w.Int(You); w.Int(Lives);
            w.Float(SpawnX); w.Float(SpawnY); w.Float(SpawnZ); w.Float(SpawnYaw); w.Bool(Rejoin);
            WriteList(w, Players, (pw, p) => { pw.Int(p.Id); pw.Str(p.Name); pw.Str(p.Color); });
            WriteList(w, Doors, DoorState.W);
            WriteList(w, Items, WorldItem.W);
            WriteList(w, Notes, NoteState.W);
            WriteList(w, Lamps, LampState.W);
            ObjectsState.W(w, Objects);
        }

        public override void Read(PacketReader r)
        {
            Seed = r.UInt(); MapId = r.Str(); Difficulty = (Difficulty)Math.Min((byte)2, r.Byte()); You = r.Int(); Lives = r.Int();
            SpawnX = r.Float(); SpawnY = r.Float(); SpawnZ = r.Float(); SpawnYaw = r.Float(); Rejoin = r.Bool();
            Players = ReadList(r, pr => new PlayerInfo { Id = pr.Int(), Name = pr.Str(), Color = pr.Str() });
            Doors = ReadList(r, DoorState.R);
            Items = ReadList(r, WorldItem.R);
            Notes = ReadList(r, NoteState.R);
            Lamps = ReadList(r, LampState.R);
            Objects = ObjectsState.R(r);
        }
    }

    // ----------------------------------------------------------------- snapshots
    public enum LifeState : byte { Alive = 0, Captured = 1, Dead = 2, Escaped = 3 }

    [Flags]
    public enum PlayerFlags : byte
    {
        None = 0, Crouch = 1, Light = 2, Moving = 4, Sprint = 8, Captured = 16, Hidden = 32, Dead = 64, Escaped = 128,
    }

    public sealed class PlayerSnap
    {
        public int Id;
        public float X, Y, Z, Yaw, Pitch;
        public PlayerFlags Flags;
        /// <summary>Rescue progress 0..1 when captured.</summary>
        public float Rescue;
    }

    public sealed class EnemySnap
    {
        public float X, Y, Z, Yaw, Speed;
        public byte State;
        public bool Visible;
    }

    public sealed class StalkerSnap
    {
        public float X, Y, Z, Yaw;
        public bool Active, Moving;
    }

    public sealed class MeSnap
    {
        public float Stamina, Battery, CaptureTimer, FreeProgress, RescueProgress;
        public bool Exhausted;
        public string[] Inventory = new string[GameConst.InventorySize];
        public int Selected, Lives;
        public LifeState State;
        public string Hidden;
    }

    public sealed class SnapshotMsg : NetMessage
    {
        public override MsgType Type => MsgType.Snapshot;
        public override bool Unreliable => true;
        public int Tick;
        public float Time;
        public List<PlayerSnap> Players = new List<PlayerSnap>();
        public EnemySnap Enemy = new EnemySnap();
        public StalkerSnap Stalker = new StalkerSnap();
        public MeSnap Me = new MeSnap();

        public override void Write(PacketWriter w)
        {
            w.Int(Tick); w.Float(Time);
            w.Count(Players.Count);
            foreach (var p in Players)
            {
                w.Int(p.Id); w.Float(p.X); w.Float(p.Y); w.Float(p.Z); w.Float(p.Yaw); w.Float(p.Pitch); w.Byte((byte)p.Flags); w.Float(p.Rescue);
            }
            var e = Enemy;
            w.Float(e.X); w.Float(e.Y); w.Float(e.Z); w.Float(e.Yaw); w.Float(e.Speed); w.Byte(e.State); w.Bool(e.Visible);
            var st = Stalker;
            w.Float(st.X); w.Float(st.Y); w.Float(st.Z); w.Float(st.Yaw); w.Byte((byte)((st.Active ? 1 : 0) | (st.Moving ? 2 : 0)));
            var m = Me;
            w.Float(m.Stamina); w.Bool(m.Exhausted); w.Float(m.Battery);
            for (int i = 0; i < GameConst.InventorySize; i++) w.Str(m.Inventory[i]);
            w.Int(m.Selected); w.Byte((byte)m.State); w.Int(m.Lives); w.Float(m.CaptureTimer); w.Float(m.FreeProgress);
            w.Float(m.RescueProgress); w.Str(m.Hidden);
        }

        public override void Read(PacketReader r)
        {
            Tick = r.Int(); Time = r.Float();
            int n = r.Count();
            Players = new List<PlayerSnap>(n);
            for (int i = 0; i < n; i++)
                Players.Add(new PlayerSnap
                {
                    Id = r.Int(), X = r.Float(), Y = r.Float(), Z = r.Float(), Yaw = r.Float(), Pitch = r.Float(),
                    Flags = (PlayerFlags)r.Byte(), Rescue = r.Float(),
                });
            Enemy = new EnemySnap { X = r.Float(), Y = r.Float(), Z = r.Float(), Yaw = r.Float(), Speed = r.Float(), State = r.Byte(), Visible = r.Bool() };
            Stalker = new StalkerSnap { X = r.Float(), Y = r.Float(), Z = r.Float(), Yaw = r.Float() };
            byte sf = r.Byte();
            Stalker.Active = (sf & 1) != 0;
            Stalker.Moving = (sf & 2) != 0;
            Me = new MeSnap { Stamina = r.Float(), Exhausted = r.Bool(), Battery = r.Float() };
            for (int i = 0; i < GameConst.InventorySize; i++) Me.Inventory[i] = r.Str();
            Me.Selected = r.Int(); Me.State = (LifeState)r.Byte(); Me.Lives = r.Int(); Me.CaptureTimer = r.Float(); Me.FreeProgress = r.Float();
            Me.RescueProgress = r.Float(); Me.Hidden = r.Str();
        }
    }

    public sealed class CorrectMsg : NetMessage
    {
        public override MsgType Type => MsgType.Correct;
        public float X, Y, Z;
        public bool HasYaw;
        public float Yaw;
        public override void Write(PacketWriter w) { w.Float(X); w.Float(Y); w.Float(Z); w.Bool(HasYaw); w.Float(Yaw); }
        public override void Read(PacketReader r) { X = r.Float(); Y = r.Float(); Z = r.Float(); HasYaw = r.Bool(); Yaw = r.Float(); }
    }

    // ----------------------------------------------------------------- events
    public enum EventKind : byte
    {
        Toast, HuntStart, HuntEnd, Observe, Door, Phase, EnemyStunned, EnemyAttack, EnemyVanish, EnemyAppear, EnemyHeard,
        WardrobeCheck, Capture, Freed, Death, Escaped, Left, Unlock, DoorRattle, SecretOpen, Pickup, Drop, Battery, Salt,
        Hide, PowerOn, Lever, LeverReset, ChestOpen, FragmentPlaced, RitualStart, CurseBroken, LockFail, SymbolsResult,
        IntroSlam, DistantScream, Knock, Whisper, Breath, LightsOut, Footsteps, MusicBox, ClockChime, RockingChair, ObjectFall,
        Rejoined, StalkerAppear, StalkerVanish,
    }

    public enum ToastStyle : byte { Info, Important, Danger }

    /// <summary>One-shot game event (sounds, notifications, scares). Positions are world coordinates.</summary>
    public sealed class EventMsg : NetMessage
    {
        public override MsgType Type => MsgType.Event;
        public EventKind Kind;
        public int Target = -1;
        public float X, Y, Z;
        /// <summary>Generic reference (door id, prop id, item type, room id …).</summary>
        public string Ref;
        public string Text;
        public bool Flag, Flag2;
        public int Value;
        public ToastStyle Style;

        public override void Write(PacketWriter w)
        {
            w.Byte((byte)Kind); w.Int(Target); w.Float(X); w.Float(Y); w.Float(Z); w.Str(Ref); w.Str(Text);
            w.Byte((byte)((Flag ? 1 : 0) | (Flag2 ? 2 : 0))); w.Int(Value); w.Byte((byte)Style);
        }

        public override void Read(PacketReader r)
        {
            Kind = (EventKind)r.Byte(); Target = r.Int(); X = r.Float(); Y = r.Float(); Z = r.Float(); Ref = r.Str(); Text = r.Str();
            byte f = r.Byte(); Flag = (f & 1) != 0; Flag2 = (f & 2) != 0; Value = r.Int(); Style = (ToastStyle)r.Byte();
        }
    }

    // ----------------------------------------------------------------- end
    public sealed class PlayerResult
    {
        public int Id;
        public string Name, Color;
        public LifeState State;
        public int Captures, Rescues, Items;
    }

    public sealed class GameEndMsg : NetMessage
    {
        public override MsgType Type => MsgType.GameEnd;
        /// <summary>"victory", "defeat" or "abandoned".</summary>
        public string Result;
        public float Time;
        public int Fragments, Hunts, EnemyCaptures;
        public bool RitualDone;
        public List<PlayerResult> Players = new List<PlayerResult>();

        public override void Write(PacketWriter w)
        {
            w.Str(Result); w.Float(Time); w.Int(Fragments); w.Int(Hunts); w.Int(EnemyCaptures); w.Bool(RitualDone);
            WriteList(w, Players, (pw, p) =>
            {
                pw.Int(p.Id); pw.Str(p.Name); pw.Str(p.Color); pw.Byte((byte)p.State); pw.Int(p.Captures); pw.Int(p.Rescues); pw.Int(p.Items);
            });
        }

        public override void Read(PacketReader r)
        {
            Result = r.Str(); Time = r.Float(); Fragments = r.Int(); Hunts = r.Int(); EnemyCaptures = r.Int(); RitualDone = r.Bool();
            Players = ReadList(r, pr => new PlayerResult
            {
                Id = pr.Int(), Name = pr.Str(), Color = pr.Str(), State = (LifeState)pr.Byte(), Captures = pr.Int(), Rescues = pr.Int(), Items = pr.Int(),
            });
        }
    }
}
