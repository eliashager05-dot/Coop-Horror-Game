using System.Linq;
using Nachtwache.Core;
using Nachtwache.Core.Map;
using Nachtwache.Core.Net;
using Nachtwache.Game.View;
using UnityEngine;

namespace Nachtwache.Game.Player
{
    public enum TargetKind { None, Door, Item, Note, Prop, Player, Captured, Self, Unhide }

    public struct InteractTarget
    {
        public TargetKind Kind;
        public string Id;
        public string Hint;
        public bool Hold;
        public float Progress;
        public NoteState Note;
    }

    /// <summary>
    /// First-person controller. Movement is predicted locally with the SAME core code the host
    /// uses for validation (Movement.Step + MapData collision); the host corrects us if needed.
    /// </summary>
    public sealed class LocalPlayer : MonoBehaviour
    {
        public Camera Camera;
        public Light Flashlight;
        public ScreenFx Fx;
        public bool FlashlightOn = true;
        public bool InputBlocked;
        public InteractTarget Target;
        public int SpectateId = -1;
        public string SpectateName;

        private ClientGame _g;
        private readonly MoveState _move = new MoveState();
        private float _yaw, _pitch;
        private bool _crouch, _sprint;
        private float _eye = GameConst.EyeHeight;
        private float _sendAcc;
        private int _seq;
        private float _bobPhase, _bobAmount;
        private float _stepAcc;
        private float _shake;
        private float _hiddenYaw, _hiddenPitch;
        private float _flickerT;
        private bool _wasMoving;

        // catch scene (a monster grabbed us): camera is taken away from the player for a few seconds
        private const float SceneLength = 3.6f;
        private float _scene;
        private Vector3 _sceneFrom, _sceneFace;
        private Quaternion _sceneRotFrom;
        private bool _sceneWhisper;

        /// <summary>True while the "you got caught" sequence plays.</summary>
        public bool InCatchScene => _scene > 0f;

        public float Yaw => _yaw;
        public Vector3 Position => new Vector3(_move.X, _move.Y, _move.Z);
        public int Storey => GameConst.StoreyFromY(_move.Y + 0.2f);
        public float LocalStamina => _move.Stamina;

        public void Init(ClientGame g, float x, float y, float z, float yaw)
        {
            _g = g;
            _move.X = x;
            _move.Y = y;
            _move.Z = z;
            _yaw = yaw;
            var camGo = new GameObject("PlayerCamera");
            camGo.transform.SetParent(transform, false);
            camGo.tag = "MainCamera";
            Camera = camGo.AddComponent<Camera>();
            Camera.nearClipPlane = 0.05f;
            Camera.farClipPlane = 70f;
            Camera.clearFlags = CameraClearFlags.SolidColor;
            Camera.backgroundColor = new Color(0.005f, 0.006f, 0.009f);
            Camera.fieldOfView = g.Settings.Fov;
            Camera.renderingPath = RenderingPath.Forward;
            // keep colours above white (lamp bulbs, flames) for the bloom in ScreenFx
            Camera.allowHDR = true;
            Camera.allowMSAA = true;
            camGo.AddComponent<AudioListener>();
            Fx = camGo.AddComponent<ScreenFx>();
            Fx.enabled = Fx.enabled && g.Settings.ScreenEffects;

            var fl = new GameObject("Flashlight");
            fl.transform.SetParent(camGo.transform, false);
            fl.transform.localPosition = new Vector3(0.18f, -0.18f, 0.1f);
            Flashlight = fl.AddComponent<Light>();
            Flashlight.type = LightType.Spot;
            Flashlight.range = 24f;
            Flashlight.spotAngle = 84f; // the outer part is only the weak spill, see Gfx.FlashlightCookie
            Flashlight.innerSpotAngle = 40f;
            Flashlight.color = new Color(1f, 0.95f, 0.86f);
            Flashlight.intensity = 2.6f;
            Flashlight.shadows = g.Settings.ShadowQuality > 0 ? LightShadows.Soft : LightShadows.None;
            Flashlight.shadowStrength = 0.95f;
            Flashlight.shadowBias = 0.02f;
            Flashlight.cookie = Gfx.FlashlightCookie();
            Flashlight.renderMode = LightRenderMode.ForcePixel;

            // a faint "eye adaptation" fill so the player is never in pitch black
            var fill = new GameObject("Fill").AddComponent<Light>();
            fill.transform.SetParent(camGo.transform, false);
            fill.type = LightType.Point;
            fill.range = 6f;
            fill.intensity = 0.3f * Mathf.Clamp(g.Settings.Brightness, 0.5f, 2f);
            fill.color = new Color(0.55f, 0.6f, 0.8f);
            fill.shadows = LightShadows.None;
            fill.renderMode = LightRenderMode.ForceVertex;
            UpdateCamera(0f);
        }

        public void Shake(float amount) => _shake = Mathf.Max(_shake, amount);

        /// <summary>
        /// Play the capture sequence: the view snaps to the attacker's face, is pulled towards it,
        /// then dragged down into darkness. The host has already moved us; the camera stays at the
        /// spot of the attack until the screen is black.
        /// </summary>
        public void PlayCatchScene(Vector3 attackerFace)
        {
            var t = Camera.transform;
            _sceneFrom = t.position;
            _sceneRotFrom = t.rotation;
            _sceneFace = attackerFace;
            if ((_sceneFace - _sceneFrom).sqrMagnitude < 0.04f) _sceneFace = _sceneFrom + t.forward * 0.6f;
            _scene = 0.0001f;
            _sceneWhisper = false;
            _shake = 1.2f;
        }

        /// <returns>true while the scene owns the camera</returns>
        private bool UpdateCatchScene(float dt)
        {
            if (_scene <= 0f) return false;
            _scene += dt;
            float t = _scene;
            var cam = Camera.transform;
            var toFace = _sceneFace - _sceneFrom;
            var face = Quaternion.LookRotation(toFace.normalized);
            var jitter = Quaternion.Euler(Random.Range(-1f, 1f) * _shake * 3f, Random.Range(-1f, 1f) * _shake * 3f, Random.Range(-1f, 1f) * _shake * 4f);
            _shake = Mathf.Max(0, _shake - dt * 0.4f);
            float baseFov = _g.Settings.Fov;
            if (t < 0.22f)
            {
                // whipped around to face it
                float k = t / 0.22f;
                k = k * k * (3f - 2f * k);
                cam.SetPositionAndRotation(_sceneFrom, Quaternion.Slerp(_sceneRotFrom, face, k) * jitter);
                Camera.fieldOfView = Mathf.Lerp(baseFov, baseFov - 22f, k);
                _g.Blackout = 0f;
                return true;
            }
            if (t < 1.3f)
            {
                // held, pulled towards its face
                float k = (t - 0.22f) / 1.08f;
                cam.SetPositionAndRotation(Vector3.Lerp(_sceneFrom, _sceneFace, 0.35f * k * k), face * jitter);
                Camera.fieldOfView = Mathf.Lerp(baseFov - 22f, baseFov - 30f, k);
                _g.Blackout = 0f;
                return true;
            }
            if (t < 2.1f)
            {
                // dragged down and away; the world goes dark
                float k = (t - 1.3f) / 0.8f;
                var pos = Vector3.Lerp(_sceneFrom, _sceneFace, 0.35f) + Vector3.down * 1.3f * k * k - toFace.normalized * 0.8f * k;
                cam.SetPositionAndRotation(pos, face * Quaternion.Euler(-35f * k, 0, 70f * k) * jitter);
                Camera.fieldOfView = Mathf.Lerp(baseFov - 30f, baseFov + 15f, k);
                _g.Blackout = k * k;
                return true;
            }
            if (t < 3f)
            {
                if (!_sceneWhisper)
                {
                    _sceneWhisper = true;
                    _g.Audio?.Play2D("whisper", 0.9f, 0.8f);
                }
                _g.Blackout = 1f;
                return true;
            }
            if (t < SceneLength)
            {
                // wake up wherever it left us
                _g.Blackout = 1f - (t - 3f) / (SceneLength - 3f);
                return false;
            }
            _scene = 0f;
            _g.Blackout = 0f;
            Camera.fieldOfView = baseFov;
            return false;
        }

        // ------------------------------------------------------------------ server sync
        public void Correct(CorrectMsg c)
        {
            _move.X = c.X;
            _move.Y = c.Y;
            _move.Z = c.Z;
            if (c.HasYaw)
            {
                _yaw = c.Yaw;
                _pitch = 0;
            }
        }

        public void OnServerSelf(PlayerSnap ps, LifeState prevState)
        {
            var me = _g.Me;
            // while not freely moving, the host's position is the truth
            if (me.State != LifeState.Alive || me.Hidden != null)
            {
                _move.X = ps.X;
                _move.Y = ps.Y;
                _move.Z = ps.Z;
            }
            else if (prevState != LifeState.Alive)
            {
                _move.X = ps.X;
                _move.Y = ps.Y;
                _move.Z = ps.Z;
            }
            // stamina: trust prediction unless it drifted
            if (Mathf.Abs(_move.Stamina - me.Stamina) > 12f)
            {
                _move.Stamina = me.Stamina;
                _move.Exhausted = me.Exhausted;
            }
        }

        // ------------------------------------------------------------------ frame
        private void Update()
        {
            if (_g == null) return;
            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            var me = _g.Me;
            bool canAct = !InputBlocked && !_g.Ended && !InCatchScene;
            if (canAct) Look(dt, me);

            bool alive = me.State == LifeState.Alive;
            bool hidden = me.Hidden != null;
            bool moving = false;
            if (alive && !hidden && !_g.Ended)
            {
                var mv = canAct ? InputAdapter.Move() : Vector2.zero;
                _crouch = canAct && InputAdapter.Crouch;
                _sprint = canAct && InputAdapter.Sprint && !_crouch;
                var input = new MoveInput { Forward = mv.y, Right = mv.x, Yaw = _yaw, Sprint = _sprint, Crouch = _crouch };
                var before = Position;
                var (mov, spr) = Movement.Step(_g.Map, _move, input, dt);
                moving = mov;
                float dist = Vector3.Distance(before, Position);
                Footsteps(dist, spr);
                _bobAmount = Mathf.MoveTowards(_bobAmount, moving ? (spr ? 1.4f : _crouch ? 0.5f : 1f) : 0f, dt * 4f);
                _bobPhase += dist * (spr ? 2.1f : 2.6f);
            }
            else
            {
                _crouch = false;
                _sprint = false;
                _bobAmount = Mathf.MoveTowards(_bobAmount, 0f, dt * 4f);
            }
            if (!moving && _wasMoving) _stepAcc = 0.4f;
            _wasMoving = moving;

            if (canAct) HandleActions(me);
            else Target = default;

            // flashlight
            bool lightAvailable = me.Battery > 0.01f && alive && !hidden;
            Flashlight.enabled = FlashlightOn && lightAvailable;
            float level = Mathf.Clamp01(me.Battery / 25f);
            float inten = 2.6f * Mathf.Lerp(0.35f, 1f, level);
            if (me.Battery < 12f)
            {
                _flickerT -= dt;
                if (_flickerT < 0) _flickerT = Random.Range(0.05f, 0.6f);
                if (_flickerT < 0.08f) inten *= 0.1f;
            }
            Flashlight.intensity = inten;

            // send input at the network tick rate
            _sendAcc += dt;
            if (_sendAcc >= GameConst.TickDt)
            {
                _sendAcc = 0;
                SendInput(me);
            }
            UpdateCamera(dt);
        }

        private void Look(float dt, MeSnap me)
        {
            var d = InputAdapter.Look() * InputAdapter.LookScale * _g.Settings.MouseSensitivity;
            if (Cursor.lockState != CursorLockMode.Locked) d = Vector2.zero;
            float inv = _g.Settings.InvertY ? -1f : 1f;
            if (me.Hidden != null)
            {
                _hiddenYaw = Mathf.Clamp(_hiddenYaw + d.x, -0.6f, 0.6f);
                _hiddenPitch = Mathf.Clamp(_hiddenPitch + d.y * inv, -0.4f, 0.3f);
                return;
            }
            _hiddenYaw = _hiddenPitch = 0;
            _yaw = MathUtil.WrapAngle(_yaw + d.x);
            _pitch = Mathf.Clamp(_pitch + d.y * inv, -1.5f, 1.5f);
        }

        private void SendInput(MeSnap me)
        {
            string hold = null;
            if (!InputBlocked && InputAdapter.InteractHeld)
            {
                if (me.State == LifeState.Captured) hold = "self";
                else if (Target.Kind == TargetKind.Captured) hold = Target.Id;
            }
            _g.Net.Send(new InputMsg
            {
                Seq = ++_seq, X = _move.X, Y = _move.Y, Z = _move.Z, Yaw = _yaw, Pitch = _pitch,
                Sprint = _sprint, Crouch = _crouch, Light = FlashlightOn && me.Battery > 0, Hold = hold,
            });
        }

        private void Footsteps(float dist, bool sprint)
        {
            if (dist <= 0.0001f) return;
            _stepAcc += dist;
            float stride = _crouch ? 0.55f : sprint ? 0.95f : 0.72f;
            if (_stepAcc < stride) return;
            _stepAcc = 0;
            int s = Storey;
            var room = _g.Map.RoomAt(s, _move.X, _move.Z);
            string theme = room?.Def.Theme ?? "";
            bool stone = s == 0 || theme == "kitchen" || theme == "pantry" || theme == "entrance" || theme == "hidden" || theme == "passage";
            _g.Audio?.PlayAt(stone ? "step_stone" : "step_wood", new Vector3(_move.X, _move.Y + 0.05f, _move.Z),
                _crouch ? 0.15f : sprint ? 0.65f : 0.35f, Random.Range(0.9f, 1.1f), 10f);
        }

        // ------------------------------------------------------------------ camera
        private void UpdateCamera(float dt)
        {
            if (UpdateCatchScene(dt)) return;
            var me = _g.Me;
            var t = Camera.transform;
            _shake = Mathf.Max(0, _shake - dt * 1.5f);
            Vector3 shake = _shake > 0 ? Random.insideUnitSphere * _shake * 0.06f : Vector3.zero;

            // spectating (dead or escaped): look through a teammate's eyes
            if (me.State == LifeState.Dead || me.State == LifeState.Escaped)
            {
                var alive = _g.Avatars.Values.Where(a => !a.Gone || a.Captured).OrderBy(a => a.Id).ToList();
                if (!InputBlocked && InputAdapter.SpectateNextDown && alive.Count > 0)
                {
                    int idx = alive.FindIndex(a => a.Id == SpectateId);
                    SpectateId = alive[(idx + 1) % alive.Count].Id;
                }
                var target = alive.FirstOrDefault(a => a.Id == SpectateId) ?? alive.FirstOrDefault();
                if (target != null)
                {
                    SpectateId = target.Id;
                    SpectateName = target.Name;
                    var back = Quaternion.Euler(0, target.Yaw * Mathf.Rad2Deg, 0) * new Vector3(0, 0.35f, -1.6f);
                    var desired = target.HeadPosition + back;
                    t.position = Vector3.Lerp(t.position, desired, dt * 6f);
                    t.rotation = Quaternion.Slerp(t.rotation, Quaternion.LookRotation(target.HeadPosition - t.position), dt * 6f);
                }
                else
                {
                    SpectateName = null;
                    t.rotation = Quaternion.Euler(-_pitch * Mathf.Rad2Deg, _yaw * Mathf.Rad2Deg, 0);
                }
                return;
            }
            SpectateName = null;

            if (me.Hidden != null)
            {
                var prop = _g.Map.PropById(me.Hidden);
                if (prop != null)
                {
                    var (fx, fz) = Prop.FaceDir(prop.Face);
                    t.position = new Vector3(prop.CX + fx * 0.15f, GameConst.FloorY(prop.Storey) + 1.55f, prop.CZ + fz * 0.15f) + shake;
                    t.rotation = Quaternion.Euler(-_hiddenPitch * Mathf.Rad2Deg, (prop.Yaw + _hiddenYaw) * Mathf.Rad2Deg, 0);
                    return;
                }
            }

            float targetEye = _crouch ? GameConst.CrouchEyeHeight : GameConst.EyeHeight;
            if (me.State == LifeState.Captured) targetEye = 0.9f;
            _eye = Mathf.MoveTowards(_eye, targetEye, dt * 3.5f);
            float bobY = Mathf.Sin(_bobPhase * 2f) * 0.035f * _bobAmount;
            float bobX = Mathf.Cos(_bobPhase) * 0.025f * _bobAmount;
            var rot = Quaternion.Euler(-_pitch * Mathf.Rad2Deg, _yaw * Mathf.Rad2Deg, Mathf.Cos(_bobPhase) * 0.6f * _bobAmount);
            t.rotation = rot;
            t.position = new Vector3(_move.X, _move.Y + _eye + bobY, _move.Z) + rot * new Vector3(bobX, 0, 0) + shake;
            Camera.fieldOfView = Mathf.Lerp(Camera.fieldOfView, _g.Settings.Fov + (_sprint && _bobAmount > 1.1f ? 5f : 0f), dt * 5f);
        }

        // ------------------------------------------------------------------ actions
        private void HandleActions(MeSnap me)
        {
            if (InputAdapter.FlashlightDown && me.State == LifeState.Alive)
            {
                FlashlightOn = !FlashlightOn;
                _g.Audio?.Play2D("click", 0.6f);
            }
            int slot = InputAdapter.SlotDown();
            float scroll = InputAdapter.Scroll();
            if (scroll != 0) slot = ((me.Selected - (int)scroll) % GameConst.InventorySize + GameConst.InventorySize) % GameConst.InventorySize;
            if (slot >= 0 && slot != me.Selected)
            {
                me.Selected = slot; // predicted until the next snapshot
                _g.Net.Send(new SelectSlotMsg { Slot = slot });
            }
            if (me.State == LifeState.Alive && me.Hidden == null)
            {
                if (InputAdapter.DropDown) _g.Net.Send(new DropMsg());
                if (InputAdapter.UseDown) _g.Net.Send(new UseItemMsg());
            }

            Target = FindTarget(me);
            if (InputAdapter.InteractDown)
            {
                switch (Target.Kind)
                {
                    case TargetKind.Door:
                    case TargetKind.Item:
                    case TargetKind.Prop:
                    case TargetKind.Player:
                        if (Target.Id == "lectern")
                        {
                            if (!_g.Objects.LecternSolved) { _g.SymbolLockOpen = true; _g.ModalOpenedFrame = Time.frameCount; }
                            else _g.AddToast("Das Symbolschloss ist bereits geöffnet.", ToastStyle.Info, 2f);
                        }
                        else _g.Net.Send(new InteractMsg { Id = Target.Id });
                        break;
                    case TargetKind.Note:
                        _g.ReadingNote = Target.Note;
                        _g.ModalOpenedFrame = Time.frameCount;
                        _g.Audio?.Play2D("click", 0.4f, 0.6f);
                        break;
                    case TargetKind.Unhide:
                        _g.Net.Send(new UnhideMsg());
                        break;
                }
            }
        }

        private InteractTarget FindTarget(MeSnap me)
        {
            if (me.State == LifeState.Captured)
                return new InteractTarget { Kind = TargetKind.Self, Hold = true, Hint = "[E halten] Dich selbst befreien", Progress = me.FreeProgress };
            if (me.State != LifeState.Alive) return default;
            if (me.Hidden != null) return new InteractTarget { Kind = TargetKind.Unhide, Hint = "[E] Versteck verlassen" };

            var cam = Camera.transform;
            Vector3 eye = cam.position, fwd = cam.forward;
            int s = Storey;
            float range = GameConst.InteractRange;
            InteractTarget best = default;
            float bestScore = float.MaxValue;

            void Consider(TargetKind kind, string id, Vector3 point, int storey, float extraRange, string hint, NoteState note = null, bool hold = false, float progress = 0f)
            {
                if (storey != s) return;
                var to = point - eye;
                float dist = to.magnitude;
                if (dist > range + extraRange) return;
                float cos = Vector3.Dot(fwd, to / Mathf.Max(0.001f, dist));
                float need = dist < 1f ? 0.55f : 0.82f;
                if (cos < need) return;
                if (!_g.Map.LineOfSight(s, eye.x, eye.z, point.x, point.z)) return;
                float score = (1f - cos) * 6f + dist * 0.15f;
                if (score < bestScore)
                {
                    bestScore = score;
                    best = new InteractTarget { Kind = kind, Id = id, Hint = hint, Note = note, Hold = hold, Progress = progress };
                }
            }

            foreach (var iv in _g.ItemViews.Values)
                Consider(TargetKind.Item, iv.Item.Id, iv.Point, iv.Item.Storey, 0.3f, $"[E] {Items.Name(iv.Item.Type)} aufheben");
            foreach (var nv in _g.NoteViews)
                Consider(TargetKind.Note, nv.Note.Id, nv.Point, nv.Note.Storey, 0.3f, $"[E] Lesen: {nv.Note.Title}", nv.Note);
            foreach (var dv in _g.Level.Doors)
                Consider(TargetKind.Door, dv.Door.Id, dv.Center, dv.Door.Storey, 0.4f, DoorHint(dv, me));
            foreach (var pv in _g.Level.Props.Values)
            {
                string hint = PropHint(pv.Prop, me);
                if (hint != null) Consider(TargetKind.Prop, pv.Prop.Id, pv.InteractPoint, pv.Prop.Storey, 0.8f, hint);
            }
            foreach (var av in _g.Avatars.Values)
            {
                if (av.Captured)
                    Consider(TargetKind.Captured, "player_" + av.Id, av.transform.position + Vector3.up * 0.8f, GameConst.StoreyFromY(av.transform.position.y + 0.2f), -0.2f,
                        $"[E halten] {av.Name} befreien", null, true, av.Rescue);
                else if (!av.Gone)
                {
                    string item = me.Inventory[me.Selected];
                    if (item != null)
                        Consider(TargetKind.Player, "player_" + av.Id, av.transform.position + Vector3.up * 1.2f, GameConst.StoreyFromY(av.transform.position.y + 0.2f), 0.2f,
                            $"[E] {Items.Name(item)} an {av.Name} geben");
                }
            }
            return best;
        }

        private bool Has(MeSnap me, string type) => me.Inventory.Contains(type);

        private string DoorHint(DoorView dv, MeSnap me)
        {
            var d = dv.Door;
            if (d.IsExit) return dv.Locked ? "Hauptportal (versiegelt)" : "[E] Hauptportal " + (dv.Open ? "schließen" : "öffnen");
            if (dv.Locked)
            {
                if (d.Lock != null && d.Lock.StartsWith("key_")) return Has(me, d.Lock) ? $"[E] {d.Name} aufschließen" : $"{d.Name} – verschlossen";
                if (d.Style == "bookshelf") return "[E] Bücherregal untersuchen";
                return $"{d.Name} – verriegelt";
            }
            if (d.Secret && !dv.Open && d.Style == "panel") return "[E] Wandvertäfelung abklopfen";
            return $"[E] {d.Name} {(dv.Open ? "schließen" : "öffnen")}";
        }

        private string PropHint(Prop p, MeSnap me)
        {
            if (p.Hide) return "[E] Im Schrank verstecken";
            switch (p.Id)
            {
                case "lectern": return _g.Objects.LecternSolved ? null : "[E] Symbolschloss benutzen";
                case "fusebox": return _g.Objects.Fuse ? "Sicherungskasten (läuft)" : Has(me, Items.Fuse) ? "[E] Sicherung einsetzen" : "[E] Sicherungskasten untersuchen";
                case "lever_west":
                case "lever_east": return _g.Objects.ChestOpen ? null : "[E] Hebel ziehen";
                case "chest": return _g.Objects.ChestOpen ? null : "[E] Truhe untersuchen";
                case "altar":
                    if (_g.Objects.RitualDone) return null;
                    if (_g.Objects.RitualActive) return "Ritual läuft – bleibt in der Nähe!";
                    if (me.Inventory.Any(i => i != null && Items.IsFragment(i))) return "[E] Siegelfragmente auf den Altar legen";
                    return _g.Objects.Placed.Count >= Items.Fragments.Length ? "[E] Das Ritual beginnen" : "[E] Altar untersuchen";
            }
            return null;
        }
    }
}
