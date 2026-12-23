using System.Collections.Generic;
using System.Linq;
using Nachtwache.Core;
using Nachtwache.Core.Map;
using Nachtwache.Core.Net;
using Nachtwache.Core.Sim;
using Nachtwache.Game.Audio;
using Nachtwache.Game.Net;
using Nachtwache.Game.Player;
using Nachtwache.Game.UI;
using Nachtwache.Game.View;
using UnityEngine;

namespace Nachtwache.Game
{
    public sealed class Toast
    {
        public string Text;
        public ToastStyle Style;
        public float Until;
    }

    /// <summary>
    /// Client-side game: mirrors the host's state (GameStart/Patch/Snapshot/Event messages),
    /// owns all views and the local player. Contains no game rules – those live in the host's
    /// GameSession; this class only predicts local movement and presents everything.
    /// </summary>
    public sealed class ClientGame : MonoBehaviour
    {
        public NetSession Net;
        public Settings Settings;
        public MapData Map;
        public GameStartMsg StartInfo;
        public int You;
        public readonly Dictionary<int, PlayerInfo> Infos = new Dictionary<int, PlayerInfo>();

        public LevelBuilder Level;
        public readonly Dictionary<string, ItemView> ItemViews = new Dictionary<string, ItemView>();
        public readonly List<NoteView> NoteViews = new List<NoteView>();
        public readonly Dictionary<int, AvatarView> Avatars = new Dictionary<int, AvatarView>();
        public EnemyView Enemy;
        public StalkerView Doll;
        public LocalPlayer Local;
        public AudioDirector Audio;

        public ObjectsState Objects = new ObjectsState();
        public Objective Objective;
        public MeSnap Me = new MeSnap { State = LifeState.Alive, Stamina = GameConst.StaminaMax, Battery = GameConst.BatteryMax };
        public SnapshotMsg LastSnap;
        public GameEndMsg EndResult;
        public bool Ended => EndResult != null;
        public readonly List<Toast> Toasts = new List<Toast>();
        public string DeathReason;
        public float RedFlash, WhiteFlash;
        /// <summary>0..1 full-screen black (catch scene).</summary>
        public float Blackout;

        // UI modal state (owned by the HUD)
        public bool SymbolLockOpen;
        public bool SymbolLockShake;
        public NoteState ReadingNote;
        public int ModalOpenedFrame;

        private float _timeOffset;
        private bool _haveTime;
        private float _lastSnapAt;
        private AudioSource _enemyBreath;
        private float _enemyStepAcc;
        private Vector3 _lastEnemyPos;
        private Vector3 _lastDollPos;
        private float _dollStepAcc;
        private float _dollLastSeen = -99f;
        private bool _sawDoll;
        private readonly Dictionary<int, float> _avatarStepAcc = new Dictionary<int, float>();
        private readonly Dictionary<int, Vector3> _avatarLastPos = new Dictionary<int, Vector3>();
        private AudioSource _chant;
        private Transform _itemsRoot;

        public float ServerTime => _haveTime ? Time.time + _timeOffset : 0f;
        public float RenderTime => ServerTime - 0.12f;
        public bool LagWarning => _haveTime && Time.time - _lastSnapAt > 1.5f;

        // ------------------------------------------------------------------ setup
        public void Init(NetSession net, Settings settings, GameStartMsg start)
        {
            Net = net;
            Settings = settings;
            StartInfo = start;
            You = start.You;
            Map = new MapData(Maps.Get(start.MapId));
            foreach (var p in start.Players) Infos[p.Id] = p;
            Me.Lives = start.Lives;

            SetupAtmosphere();

            var levelRoot = new GameObject("Level").transform;
            levelRoot.SetParent(transform, false);
            Level = new LevelBuilder(Map, levelRoot);
            Level.Build();

            _itemsRoot = new GameObject("Items").transform;
            _itemsRoot.SetParent(transform, false);
            foreach (var d in start.Doors) ApplyDoor(d, true);
            foreach (var it in start.Items) SpawnItem(it);
            foreach (var n in start.Notes) NoteViews.Add(NoteView.Create(n, _itemsRoot));
            foreach (var l in start.Lamps) ApplyLamp(l);
            ApplyObjects(start.Objects, true);

            Enemy = EnemyView.Create(transform);
            Doll = StalkerView.Create(transform);
            foreach (var p in start.Players)
            {
                if (p.Id == You) continue;
                var av = AvatarView.Create(p.Id, p.Name, Gfx.Hex(p.Color, Color.gray), transform);
                av.transform.position = new Vector3(start.SpawnX, start.SpawnY, start.SpawnZ);
                // when rejoining, teammates are shown once the first snapshot says where they are
                // (someone who is away themselves never appears in snapshots)
                if (start.Rejoin) av.gameObject.SetActive(false);
                Avatars[p.Id] = av;
            }

            var lp = new GameObject("LocalPlayer");
            lp.transform.SetParent(transform, false);
            Local = lp.AddComponent<LocalPlayer>();
            Local.Init(this, start.SpawnX, start.SpawnY, start.SpawnZ, start.SpawnYaw);

            var ad = new GameObject("Audio");
            ad.transform.SetParent(transform, false);
            Audio = ad.AddComponent<AudioDirector>();
            Audio.Init(Map, Local.Camera.transform, settings.SfxVolume, settings.MusicVolume);
            _enemyBreath = Audio.AttachLoop("enemy_breath", Enemy.transform, 14f);
            var altar = Map.PropById("altar");
            if (altar != null && Level.Props.TryGetValue("altar", out var altarView))
                _chant = Audio.AttachLoop("chant", altarView.transform, 18f);
        }

        private void SetupAtmosphere()
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.008f, 0.009f, 0.012f);
            RenderSettings.fogDensity = 0.085f;
            // a faint cold light from above and almost none from below, so shapes still read in
            // the dark (a flat ambient makes every surface the same grey)
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            float b = Mathf.Clamp(Settings.Brightness, 0.5f, 2f);
            // these values were tuned in gamma space; in linear space dark colours get much darker
            if (QualitySettings.activeColorSpace == ColorSpace.Linear) b *= 1.8f;
            RenderSettings.ambientSkyColor = new Color(0.027f, 0.028f, 0.038f) * b;
            RenderSettings.ambientEquatorColor = new Color(0.022f, 0.022f, 0.029f) * b;
            RenderSettings.ambientGroundColor = new Color(0.012f, 0.011f, 0.012f) * b;
            RenderSettings.skybox = null;
            RenderSettings.reflectionIntensity = 0.15f;
            QualitySettings.pixelLightCount = 8;

            // floating dust in the flashlight
            var dust = new GameObject("Dust").AddComponent<ParticleSystem>();
            dust.transform.SetParent(transform, false);
            dust.gameObject.AddComponent<DustFollower>();
            var main = dust.main;
            main.startLifetime = 9f;
            main.startSpeed = 0.02f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.008f, 0.02f);
            main.startColor = new Color(0.9f, 0.85f, 0.75f, 0.5f);
            main.maxParticles = 600;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = dust.emission;
            em.rateOverTime = 60f;
            var sh = dust.shape;
            sh.shapeType = ParticleSystemShapeType.Box;
            sh.scale = new Vector3(9f, 3f, 9f);
            var noise = dust.noise;
            noise.enabled = true;
            noise.strength = 0.05f;
            noise.frequency = 0.3f;
            var pr = dust.GetComponent<ParticleSystemRenderer>();
            pr.material = Gfx.Fade("dust", new Color(1f, 0.95f, 0.85f, 0.35f), Gfx.SoftDot());
        }

        // ------------------------------------------------------------------ messages
        public void Handle(NetMessage msg)
        {
            switch (msg)
            {
                case SnapshotMsg s: OnSnapshot(s); break;
                case PatchMsg p: OnPatch(p); break;
                case EventMsg e: OnEvent(e); break;
                case CorrectMsg c: Local?.Correct(c); break;
                case GameEndMsg g: OnGameEnd(g); break;
            }
        }

        private void OnSnapshot(SnapshotMsg s)
        {
            if (LastSnap != null && s.Tick <= LastSnap.Tick) return; // stale (unreliable channel)
            float offset = s.Time - Time.time;
            if (!_haveTime) { _timeOffset = offset; _haveTime = true; }
            else if (offset > _timeOffset) _timeOffset = Mathf.Lerp(_timeOffset, offset, 0.5f);
            else _timeOffset = Mathf.Lerp(_timeOffset, offset, 0.05f);
            _lastSnapAt = Time.time;
            LastSnap = s;
            var prevState = Me.State;
            Me = s.Me;
            foreach (var ps in s.Players)
            {
                if (ps.Id == You)
                {
                    Local?.OnServerSelf(ps, prevState);
                    continue;
                }
                if (!Avatars.TryGetValue(ps.Id, out var av)) continue;
                if (!av.gameObject.activeSelf)
                {
                    av.transform.position = new Vector3(ps.X, ps.Y, ps.Z);
                    av.gameObject.SetActive(true);
                }
                av.Flags = ps.Flags;
                av.Rescue = ps.Rescue;
                av.Buffer.Add(s.Time, new Vector3(ps.X, ps.Y, ps.Z), ps.Yaw, ps.Pitch);
            }
            Enemy.SetFromSnapshot(s.Enemy, s.Time);
            Doll.SetFromSnapshot(s.Stalker, s.Time);
        }

        private void OnPatch(PatchMsg p)
        {
            if (p.Doors != null) foreach (var d in p.Doors) ApplyDoor(d, false);
            if (p.Items != null)
                foreach (var ip in p.Items)
                {
                    if (ip.Item == null)
                    {
                        if (ItemViews.TryGetValue(ip.Id, out var v)) { Destroy(v.gameObject); ItemViews.Remove(ip.Id); }
                    }
                    else if (ItemViews.TryGetValue(ip.Id, out var v)) v.Apply(ip.Item);
                    else SpawnItem(ip.Item);
                }
            if (p.Lamps != null) foreach (var l in p.Lamps) ApplyLamp(l);
            if (p.Objects != null) ApplyObjects(p.Objects, false);
            if (p.Objective != null) Objective = p.Objective;
        }

        private void ApplyDoor(DoorState d, bool instant)
        {
            if (d.Index < 0 || d.Index >= Map.Doors.Count) return;
            Map.SetDoorOpen(d.Index, d.Open);
            var v = Level.Doors[d.Index];
            v.SetState(d.Open, d.Locked);
            if (instant) v.SnapToState();
        }

        private void SpawnItem(WorldItem it) => ItemViews[it.Id] = ItemView.Create(it, _itemsRoot);

        private void ApplyLamp(LampState l)
        {
            if (l.Id < 0 || l.Id >= Level.Lamps.Count) return;
            Level.Lamps[l.Id].On = l.On;
            Level.Lamps[l.Id].OutUntil = l.OutUntil;
        }

        private void ApplyObjects(ObjectsState o, bool instant)
        {
            Objects = o;
            if (Level.Props.TryGetValue("lever_west", out var lw)) lw.SetLever(o.LeverWest, instant);
            if (Level.Props.TryGetValue("lever_east", out var le)) le.SetLever(o.LeverEast, instant);
            if (Level.Props.TryGetValue("chest", out var ch)) ch.SetChest(o.ChestOpen);
            if (Level.Props.TryGetValue("fusebox", out var fb)) fb.SetGlow(o.Fuse ? 1.2f : 0.6f, o.Fuse ? new Color(0.1f, 1f, 0.2f) : new Color(1f, 0.1f, 0.05f));
            if (Level.Props.TryGetValue("altar", out var al)) al.SetAltar(o.Placed.Count, o.RitualActive, o.RitualDone);
            if (Level.Props.TryGetValue("lectern", out var lc)) lc.SetGlow(o.LecternSolved ? 1.5f : 0.15f, o.LecternSolved ? new Color(0.4f, 0.9f, 0.5f) : new Color(0.8f, 0.6f, 0.2f));
        }

        public void AddToast(string text, ToastStyle style, float seconds = 5f)
        {
            if (string.IsNullOrEmpty(text)) return;
            Toasts.Add(new Toast { Text = text, Style = style, Until = Time.time + seconds + text.Length * 0.03f });
            if (Toasts.Count > 5) Toasts.RemoveAt(0);
        }

        private Vector3 P(EventMsg e) => new Vector3(e.X, e.Y, e.Z);

        private float DistToMe(Vector3 p) => Local != null ? Vector3.Distance(Local.Camera.transform.position, p) : 99f;

        private void OnEvent(EventMsg e)
        {
            var pos = P(e);
            switch (e.Kind)
            {
                case EventKind.Toast: AddToast(e.Text, e.Style); break;
                case EventKind.HuntStart:
                    Audio.PlayAt("hunt_scream", pos + Vector3.up * 2f, 1f, 1f, 40f);
                    if (e.Target == You)
                    {
                        Audio.Play2D("stinger", 0.8f);
                        Local.Shake(0.5f);
                        RedFlash = 0.35f;
                    }
                    BurstLamps(pos, 12f);
                    break;
                case EventKind.HuntEnd: Audio.PlayAt("hunt_end", Enemy.Position + Vector3.up * 2f, 0.7f, 1f, 30f); break;
                case EventKind.Observe:
                    Audio.Play2D("breath", 0.25f, 0.8f);
                    break;
                case EventKind.Door:
                {
                    var d = Map.DoorById(e.Ref);
                    if (d != null)
                    {
                        Map.SetDoorOpen(d.Index, e.Flag);
                        Level.Doors[d.Index].SetState(e.Flag, Level.Doors[d.Index].Locked);
                    }
                    if (e.Flag2) Audio.PlayAt("slam", pos, 1f, Random.Range(0.85f, 1f), 35f);
                    else if (d != null && (d.Style == "bookshelf" || d.Style == "panel")) Audio.PlayAt("grind", pos, 0.8f);
                    else if (d != null && d.Style == "gate") Audio.PlayAt("lever", pos, 0.9f, 0.6f, 25f);
                    else Audio.PlayAt(e.Flag ? "creak" : "door_close", pos, e.Flag ? 0.7f : 0.8f, Random.Range(0.9f, 1.15f), 22f);
                    break;
                }
                case EventKind.Phase:
                    Audio.PlayAt("whisper", pos, 0.6f, 0.6f, 15f);
                    break;
                case EventKind.EnemyStunned:
                    Audio.PlayAt("hunt_scream", pos, 0.8f, 1.5f, 30f);
                    Enemy.Puff();
                    break;
                case EventKind.EnemyAttack:
                    Audio.PlayAt("hunt_scream", pos, 1f, 0.7f, 20f);
                    if (e.Target == You) Local.Shake(0.8f);
                    break;
                case EventKind.EnemyVanish:
                    Enemy.Puff();
                    if (DistToMe(Enemy.Position) < 15f) Audio.PlayAt("whisper", Enemy.Position + Vector3.up * 1.8f, 0.5f, 0.7f, 15f);
                    break;
                case EventKind.EnemyAppear:
                    Enemy.Puff();
                    BurstLamps(pos, 10f);
                    if (DistToMe(pos) < 12f) Audio.Play2D("stinger", 0.35f, 0.9f);
                    break;
                case EventKind.EnemyHeard:
                    Audio.PlayAt("enemy_breath", pos, 0.8f, 0.7f, 18f);
                    break;
                case EventKind.WardrobeCheck:
                    if (Level.Props.TryGetValue(e.Ref ?? "", out var wv)) wv.Shake();
                    Audio.PlayAt("rattle", pos, 0.9f, 0.7f, 18f);
                    if (Me.Hidden == e.Ref) { Local.Shake(0.4f); Audio.Play2D("heartbeat", 0.8f, 1.4f); }
                    break;
                case EventKind.Capture:
                {
                    bool byDoll = e.Ref == "stalker";
                    if (e.Target == You)
                    {
                        Audio.Play2D("catch_hit", 1f);
                        Audio.Play2D("capture", 0.7f);
                        if (byDoll) Audio.Play2D("doll_crack", 0.8f, 0.7f);
                        RedFlash = 1f;
                        Vector3 face;
                        if (byDoll)
                        {
                            Doll.LingerUntil = Time.time + 1.4f;
                            face = Doll.Shown ? Doll.FacePosition : pos + Vector3.up * 1.5f + Local.Camera.transform.forward * 0.7f;
                        }
                        else face = Enemy.VisibleAlpha > 0.1f ? Enemy.Position + Vector3.up * 2.05f : pos + Vector3.up * 1.9f + Local.Camera.transform.forward * 0.8f;
                        Local.PlayCatchScene(face);
                    }
                    else
                    {
                        Audio.PlayAt("capture", pos + Vector3.up, 0.9f, 1f, 35f);
                        AddToast($"{NameOf(e.Target)} wurde {(byDoll ? "von der Puppe" : "vom Hohlen")} verschleppt! Findet und befreit {NameOf(e.Target)}!", ToastStyle.Danger);
                    }
                    break;
                }
                case EventKind.StalkerAppear:
                    Audio.PlayAt("doll_crack", pos, 0.6f, Random.Range(0.9f, 1.1f), 22f);
                    break;
                case EventKind.StalkerVanish:
                    Audio.PlayAt("doll_crack", pos, 1f, 0.8f, 25f);
                    if (e.Ref == "light" && DistToMe(pos) < 16f) AddToast("Die Puppe weicht vor dem Licht zurück …", ToastStyle.Info);
                    break;
                case EventKind.Freed:
                    Audio.PlayAt("pickup", pos + Vector3.up, 0.9f, 0.7f, 20f);
                    if (e.Target == You) { AddToast(e.Value >= 0 ? $"{NameOf(e.Value)} hat dich befreit!" : "Du hast dich befreit!", ToastStyle.Important); WhiteFlash = 0.3f; }
                    else AddToast(e.Value >= 0 ? $"{NameOf(e.Value)} hat {NameOf(e.Target)} befreit." : $"{NameOf(e.Target)} hat sich befreit.", ToastStyle.Info);
                    break;
                case EventKind.Death:
                    if (e.Target == You) { DeathReason = e.Text; Audio.Play2D("capture", 1f, 0.7f); RedFlash = 1.5f; }
                    else AddToast($"{NameOf(e.Target)} ist verloren. {e.Text}", ToastStyle.Danger);
                    break;
                case EventKind.Escaped:
                    if (e.Value == You) { WhiteFlash = 1f; Audio.Play2D("victory", 0.6f); }
                    break;
                case EventKind.Rejoined:
                    if (e.Value != You && !Avatars.ContainsKey(e.Value) && Infos.TryGetValue(e.Value, out var back))
                    {
                        var av = AvatarView.Create(back.Id, back.Name, Gfx.Hex(back.Color, Color.gray), transform);
                        av.gameObject.SetActive(false); // appears with the next snapshot
                        Avatars[back.Id] = av;
                    }
                    break;
                case EventKind.Left:
                    if (Avatars.TryGetValue(e.Value, out var gone)) { Destroy(gone.gameObject); Avatars.Remove(e.Value); }
                    AddToast($"{NameOf(e.Value)} hat das Spiel verlassen.", ToastStyle.Info);
                    break;
                case EventKind.Unlock: Audio.PlayAt("unlock", pos, 0.9f); break;
                case EventKind.DoorRattle:
                {
                    var d = Map.DoorById(e.Ref);
                    if (d != null) Level.Doors[d.Index].Rattle();
                    Audio.PlayAt("rattle", pos, 0.8f, 1f, 20f);
                    break;
                }
                case EventKind.SecretOpen: Audio.PlayAt("grind", pos, 1f, 0.8f, 25f); break;
                case EventKind.Pickup: Audio.Play2D("pickup", 0.5f); break;
                case EventKind.Drop: Audio.PlayAt("drop", pos, 0.7f, 1f, 15f); break;
                case EventKind.Battery: Audio.Play2D("battery", 0.6f); break;
                case EventKind.Salt:
                    Audio.PlayAt("salt", pos, 1f, 1f, 20f);
                    WhiteFlash = Mathf.Max(WhiteFlash, DistToMe(pos) < 8f ? 0.25f : 0f);
                    break;
                case EventKind.Hide:
                    if (Level.Props.TryGetValue(e.Ref ?? "", out var hv)) hv.OpenWardrobe(e.Flag ? 0.9f : 0.6f);
                    Audio.PlayAt("wardrobe", pos, 0.6f, 1f, 12f);
                    break;
                case EventKind.PowerOn:
                    Audio.PlayAt("power", pos, 1f, 1f, 40f);
                    AddToast("Irgendwo springt ein Generator an …", ToastStyle.Info, 3f);
                    break;
                case EventKind.Lever: Audio.PlayAt("lever", pos, 1f, 1f, 30f); break;
                case EventKind.LeverReset: Audio.PlayAt("lever", pos, 0.8f, 1.3f, 30f); break;
                case EventKind.ChestOpen: Audio.PlayAt("chest", pos, 1f, 0.8f, 25f); break;
                case EventKind.FragmentPlaced: Audio.PlayAt("fragment", pos, 1f, 1f, 40f); break;
                case EventKind.RitualStart:
                    Audio.Play2D("stinger", 0.7f, 0.8f);
                    Audio.PlayAt("bell", pos, 1f, 0.8f, 60f);
                    Local.Shake(0.4f);
                    break;
                case EventKind.CurseBroken:
                    Audio.Play2D("victory", 0.8f);
                    WhiteFlash = 1.2f;
                    break;
                case EventKind.LockFail: Audio.PlayAt("bell", pos, 1f, 1f, 60f); break;
                case EventKind.SymbolsResult:
                    if (e.Flag) SymbolLockOpen = false;
                    else SymbolLockShake = true;
                    break;
                case EventKind.IntroSlam:
                    Audio.PlayAt("slam", pos, 1f, 0.75f, 40f);
                    Local.Shake(0.5f);
                    AddToast("Das Portal fällt hinter euch ins Schloss. Ihr seid eingeschlossen.", ToastStyle.Danger, 5f);
                    break;
                case EventKind.DistantScream: Audio.PlayAt("scream", pos, 0.9f, Random.Range(0.85f, 1.1f), 60f); break;
                case EventKind.Knock: Audio.PlayAt("knock", pos, 1f, 1f, 25f); break;
                case EventKind.Whisper:
                {
                    var side = Local.Camera.transform.right * (Random.value < 0.5f ? -0.6f : 0.6f);
                    Audio.PlayAt("whisper", Local.Camera.transform.position + side, 0.6f, Random.Range(0.85f, 1.05f), 4f);
                    break;
                }
                case EventKind.Breath:
                    Audio.PlayAt("breath", Local.Camera.transform.position - Local.Camera.transform.forward * 0.7f, 0.5f, 0.9f, 4f);
                    break;
                case EventKind.LightsOut:
                    Audio.PlayAt("lightsout", pos, 0.8f, 1f, 25f);
                    BurstLamps(pos, 8f);
                    break;
                case EventKind.Footsteps: Audio.PlayAt("footsteps_far", pos, 1f, 1f, 30f); break;
                case EventKind.MusicBox: Audio.PlayAt("musicbox", pos, 0.8f, 1f, 25f); break;
                case EventKind.ClockChime: Audio.PlayAt("clock", pos, 0.9f, 1f, 45f); break;
                case EventKind.RockingChair:
                    Audio.PlayAt("rocking", pos, 1f, 1f, 22f);
                    if (Level.Props.TryGetValue("rockingchair", out var rc)) rc.Rock(22f);
                    break;
                case EventKind.ObjectFall: Audio.PlayAt("objectfall", pos, 1f, Random.Range(0.85f, 1.1f), 30f); break;
            }
        }

        public string NameOf(int id) => Infos.TryGetValue(id, out var p) ? p.Name : "Jemand";

        private void BurstLamps(Vector3 pos, float radius)
        {
            foreach (var l in Level.Lamps)
                if (Vector3.Distance(l.Light.transform.position, pos) < radius) l.Burst(Random.Range(0.8f, 1.8f));
        }

        private void OnGameEnd(GameEndMsg g)
        {
            EndResult = g;
            Audio.SetMood(0, 0, 0, 0);
            if (g.Result == "victory") Audio.Play2D("victory", 0.8f);
        }

        // ------------------------------------------------------------------ frame
        private void Update()
        {
            float dt = Time.deltaTime;
            float rt = RenderTime;
            foreach (var av in Avatars.Values) av.Render(rt, dt);
            Enemy.Render(rt, dt);
            Doll.HeldByView = LocalSeesDoll();
            Doll.Render(rt);
            UpdateLamps(dt);
            UpdateAudio(dt);
            for (int i = Toasts.Count - 1; i >= 0; i--) if (Time.time > Toasts[i].Until) Toasts.RemoveAt(i);
            RedFlash = Mathf.Max(0, RedFlash - dt * 0.8f);
            WhiteFlash = Mathf.Max(0, WhiteFlash - dt * 0.8f);
        }

        /// <summary>Is the doll on our screen, in line of sight? Then the view keeps it perfectly still.</summary>
        private bool LocalSeesDoll()
        {
            if (Local == null || Me.State != LifeState.Alive || Me.Hidden != null || !Doll.Shown) return false;
            var cam = Local.Camera;
            var target = Doll.Position + Vector3.up * 1.2f;
            var vp = cam.WorldToViewportPoint(target);
            if (vp.z <= 0f || vp.z > 22f || vp.x < -0.08f || vp.x > 1.08f || vp.y < -0.4f || vp.y > 1.4f) return false;
            var cp = cam.transform.position;
            if (Mathf.Abs(Doll.Position.y - (cp.y - 1.6f)) > 2f) return false;
            return Map.LineOfSight(GameConst.StoreyFromY(cp.y - 1.2f), cp.x, cp.z, target.x, target.z);
        }

        private int CamStorey => GameConst.StoreyFromY(Local.Camera.transform.position.y - 1.2f);

        private void UpdateLamps(float dt)
        {
            var cam = Local.Camera.transform.position;
            int cs = CamStorey;
            float st = ServerTime;
            var enemyPos = Enemy.Position;
            int es = GameConst.StoreyFromY(enemyPos.y + 0.2f);
            bool enemyVis = Enemy.Visible;
            // keep only the closest lit lamps as real-time lights (performance)
            var candidates = new List<(LampView l, float d)>();
            foreach (var l in Level.Lamps)
            {
                float d = Vector3.Distance(cam, l.Light.transform.position);
                bool near = d < 24f && Mathf.Abs(l.Def.Storey - cs) <= 1;
                l.EnemyProximity = enemyVis && es == l.Def.Storey ? Mathf.Clamp01(1f - Vector3.Distance(enemyPos, l.Light.transform.position) / 9f) : 0f;
                l.Culled = true;
                if (near && l.IsLit(st)) candidates.Add((l, d + (l.Def.Storey == cs ? 0 : 8f)));
            }
            foreach (var c in candidates.OrderBy(c => c.d).Take(7)) c.l.Culled = false;
            foreach (var l in Level.Lamps) l.Tick(st, dt);
            foreach (var w in Level.WindowLights)
                if (w != null) w.enabled = Vector3.Distance(cam, w.transform.position) < 16f;
        }

        private void UpdateAudio(float dt)
        {
            var cam = Local.Camera.transform.position;
            var st = (EnemyState)Enemy.State;
            bool hunting = st == EnemyState.Hunt || st == EnemyState.Attack;
            float dEnemy = Vector3.Distance(cam, Enemy.Position);
            bool sameStorey = Mathf.Abs(Enemy.Position.y - (cam.y - 1.6f)) < 2f;
            float near = Enemy.Visible && sameStorey ? Mathf.Clamp01(1f - dEnemy / 14f) : 0f;
            bool alive = Me.State == LifeState.Alive;
            float tension = Mathf.Clamp01((st == EnemyState.Search ? 0.5f : st == EnemyState.Observe ? 0.6f : 0.15f) + near * 0.5f + (Objects.RitualActive ? 0.4f : 0f));
            float hunt = hunting ? (near > 0 ? 1f : 0.45f) : 0f;
            if (LastSnap != null && Objects.RitualDone) tension = Mathf.Max(tension, 0.6f);
            float heart = alive ? Mathf.Clamp01(near * 1.3f + (Me.Hidden != null && near > 0 ? 0.4f : 0f)) : 0f;
            // the doll: close and in view is the worst place to be
            float dollNear = Doll.Shown ? Mathf.Clamp01(1f - Vector3.Distance(cam, Doll.Position) / 9f) : 0f;
            heart = Mathf.Max(heart, alive ? dollNear * (Doll.HeldByView ? 1f : 0.6f) : 0f);
            if (Local.InCatchScene) heart = 1f;
            float chant = Objects.RitualActive && !Objects.RitualDone ? 1f : 0f;
            if (Ended) { tension = hunt = heart = chant = 0f; }
            Audio.SetMood(tension, hunt, heart, 0f);
            if (Local.Fx != null) Local.Fx.Fear = Local.InCatchScene ? 1f : alive && !Ended ? Mathf.Max(near, hunt * 0.75f, st == EnemyState.Observe ? near * 0.8f : 0f, dollNear * 0.8f) : 0f;

            // the doll scraping over the floor when it moved; a jolt when you turn and it is right there
            var dp = Doll.Position;
            float dMoved = (dp - _lastDollPos).magnitude;
            _lastDollPos = dp;
            if (Doll.Shown && dMoved < 2f)
            {
                _dollStepAcc += dMoved;
                if (_dollStepAcc > 0.9f)
                {
                    _dollStepAcc = 0;
                    Audio.PlayAt("doll_scrape", dp, 0.85f, Random.Range(0.85f, 1.1f), 14f);
                }
            }
            bool seesDoll = Doll.HeldByView;
            if (seesDoll && !_sawDoll && Time.time - _dollLastSeen > 6f && Vector3.Distance(cam, dp) < 7f)
            {
                Audio.Play2D("stinger", 0.45f, 1.15f);
                Local.Shake(0.3f);
            }
            if (seesDoll) _dollLastSeen = Time.time;
            _sawDoll = seesDoll;
            if (_chant != null) _chant.volume = Mathf.MoveTowards(_chant.volume, chant * Settings.MusicVolume, dt * 0.5f);

            // enemy loops / steps
            if (_enemyBreath != null) _enemyBreath.volume = Enemy.VisibleAlpha * (hunting ? 1f : 0.55f) * Settings.SfxVolume;
            var ep = Enemy.Position;
            float moved = (ep - _lastEnemyPos).magnitude;
            _lastEnemyPos = ep;
            if (moved < 2f && Enemy.Visible)
            {
                _enemyStepAcc += moved;
                if (_enemyStepAcc > (hunting ? 1.3f : 0.95f))
                {
                    _enemyStepAcc = 0;
                    Audio.PlayAt("enemy_step", ep, hunting ? 1f : 0.75f, Random.Range(0.8f, 1f), hunting ? 28f : 20f);
                }
            }
            // teammates' footsteps
            foreach (var av in Avatars.Values)
            {
                var p = av.transform.position;
                if (!_avatarLastPos.TryGetValue(av.Id, out var last)) last = p;
                float m = (p - last).magnitude;
                _avatarLastPos[av.Id] = p;
                if (m > 2f || av.Gone) continue;
                _avatarStepAcc.TryGetValue(av.Id, out float acc);
                acc += m;
                bool sprint = (av.Flags & PlayerFlags.Sprint) != 0;
                float stride = av.Crouched ? 0.55f : sprint ? 0.95f : 0.75f;
                if (acc > stride)
                {
                    acc = 0;
                    int s = GameConst.StoreyFromY(p.y + 0.2f);
                    Audio.PlayAt(s == 0 ? "step_stone" : "step_wood", p, av.Crouched ? 0.2f : sprint ? 0.8f : 0.45f, Random.Range(0.9f, 1.1f), av.Crouched ? 6f : sprint ? 18f : 12f);
                }
                _avatarStepAcc[av.Id] = acc;
            }
        }

        private void OnDestroy()
        {
            RenderSettings.fog = false;
        }
    }

    /// <summary>Keeps the dust particle volume around the camera.</summary>
    public sealed class DustFollower : MonoBehaviour
    {
        private void LateUpdate()
        {
            var cam = Camera.main;
            if (cam != null) transform.position = cam.transform.position + cam.transform.forward * 3f;
        }
    }
}
