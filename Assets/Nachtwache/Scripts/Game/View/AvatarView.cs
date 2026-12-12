using Nachtwache.Core.Net;
using UnityEngine;

namespace Nachtwache.Game.View
{
    /// <summary>
    /// A remote teammate: a simple low-poly investigator (coat in the player's colour, beanie, boots)
    /// on a small joint rig – walk cycle, crouch and kneel poses, the flashlight held in the right hand
    /// and aimed where the player looks.
    /// </summary>
    public sealed class AvatarView : MonoBehaviour
    {
        public int Id;
        public string Name;
        public Color Color;
        public readonly InterpBuffer Buffer = new InterpBuffer();
        public PlayerFlags Flags;
        public float Rescue;
        public Vector3 HeadPosition => transform.position + Vector3.up * (Crouched ? 1.0f : 1.6f);
        public bool Crouched => (Flags & PlayerFlags.Crouch) != 0;
        public bool Captured => (Flags & PlayerFlags.Captured) != 0;
        public bool Gone => (Flags & (PlayerFlags.Dead | PlayerFlags.Escaped | PlayerFlags.Hidden)) != 0;
        public float Yaw { get; private set; }
        public float Pitch { get; private set; }

        private const float HipHeight = 0.93f;

        private Transform _hips, _spine, _head, _torch;
        private readonly Transform[] _thigh = new Transform[2], _knee = new Transform[2], _ankle = new Transform[2];
        private readonly Transform[] _shoulder = new Transform[2], _elbow = new Transform[2];
        private readonly Transform[] _hand = new Transform[2];
        private Light _beam;

        private static readonly Color[] SkinTones =
        {
            new Color(0.68f, 0.52f, 0.43f), new Color(0.42f, 0.29f, 0.21f), new Color(0.74f, 0.6f, 0.51f), new Color(0.57f, 0.42f, 0.31f),
        };

        private static readonly Color[] HairTones =
        {
            new Color(0.08f, 0.06f, 0.05f), new Color(0.3f, 0.2f, 0.12f), new Color(0.55f, 0.42f, 0.26f), new Color(0.18f, 0.12f, 0.08f),
        };

        /// <summary>Palm, four two-segment fingers and a thumb; the right hand closes around the torch.</summary>
        private void BuildHand(int i, Material skin)
        {
            var hand = _hand[i];
            float s = i == 0 ? -1f : 1f;
            bool grip = i == 1;
            Shapes.Part(hand, AvatarMeshes.Palm, skin, Vector3.zero, Vector3.one, default, "palm");
            for (int f = 0; f < 4; f++)
            {
                float off = (f - 1.5f) * 0.019f;
                float curl = grip ? 82f : 18f + f * 5f;
                var b = Joint(hand, "finger" + f, new Vector3(off, -0.084f, 0.002f));
                b.localRotation = Quaternion.Euler(-curl, 0, -off * 120f * (grip ? 0f : 1f));
                Shapes.Part(b, AvatarMeshes.Finger1, skin, Vector3.zero, new Vector3(1f, f == 3 ? 0.8f : f == 0 ? 0.92f : 1f, 1f), default, "phalanx1");
                var m = Joint(b, "mid", new Vector3(0, -0.04f * (f == 3 ? 0.8f : 1f), 0));
                m.localRotation = Quaternion.Euler(-curl * (grip ? 1.1f : 0.8f), 0, 0);
                Shapes.Part(m, AvatarMeshes.Finger2, skin, Vector3.zero, new Vector3(1f, f == 3 ? 0.8f : 1f, 1f), default, "phalanx2");
            }
            var th = Joint(hand, "thumb", new Vector3(s * 0.03f, -0.025f, 0.012f));
            th.localRotation = Quaternion.Euler(grip ? -55f : -25f, 0, s * (grip ? 20f : 38f));
            Shapes.Part(th, AvatarMeshes.Thumb1, skin, Vector3.zero, Vector3.one, default, "thumb1");
            var tt = Joint(th, "tip", new Vector3(0, -0.044f, 0));
            tt.localRotation = Quaternion.Euler(grip ? -30f : -10f, 0, 0);
            Shapes.Part(tt, AvatarMeshes.Finger2, skin, Vector3.zero, new Vector3(1.2f, 0.9f, 1.2f), default, "thumb2");
        }
        private Light _captureGlow;
        private Renderer[] _renderers;
        private bool _shown = true;
        private float _crouch, _kneel;
        private float _phase, _speed;
        private Vector3 _lastPos;
        private bool _hasLast;

        public static AvatarView Create(int id, string name, Color color, Transform parent)
        {
            var go = new GameObject($"player_{id}_{name}");
            go.transform.SetParent(parent, false);
            var v = go.AddComponent<AvatarView>();
            v.Id = id;
            v.Name = name;
            v.Color = color;
            v.Build();
            return v;
        }

        private static Transform Joint(Transform parent, string name, Vector3 pos)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = pos;
            return t;
        }

        private void Build()
        {
            // per-player look: skin tone, hair style and colour vary with the id
            int look = Mathf.Abs(Id);
            Color skinTone = SkinTones[look % SkinTones.Length];
            Color hairTone = HairTones[(look * 3 + 1) % HairTones.Length];
            int hairStyle = look % 3; // 0 short, 1 long, 2 beanie

            var jacket = Gfx.Lit("jacket_" + Id, Color.Lerp(Color, new Color(0.5f, 0.5f, 0.5f), 0.25f) * 0.72f, Gfx.Workwear(), 1.2f, 0.08f);
            var jacketDark = Gfx.Lit("jacketdark_" + Id, Color * 0.3f, Gfx.Fabric(), 3f, 0.05f);
            var stripe = Gfx.Lit("reflect_stripe", new Color(0.62f, 0.62f, 0.58f), Gfx.Fabric(), 4f, 0.35f);
            var trousers = Gfx.Lit("trousers", new Color(0.16f, 0.16f, 0.17f), Gfx.Workwear(), 1.2f, 0.05f);
            var boots = Gfx.Lit("boots", new Color(0.09f, 0.07f, 0.06f), null, 1f, 0.35f);
            var sole = Gfx.Lit("sole", new Color(0.04f, 0.04f, 0.04f), null, 1f, 0.1f);
            var skin = Gfx.Lit("skin_" + look % SkinTones.Length, skinTone, Gfx.Skin(), 1f, 0.2f);
            var lips = Gfx.Lit("lips_" + look % SkinTones.Length, skinTone * new Color(0.82f, 0.62f, 0.6f), null, 1f, 0.4f);
            var hair = Gfx.Lit("hair_" + (look * 3 + 1) % HairTones.Length, hairTone, Gfx.Hair(), 1f, 0.22f);
            var eyeWhite = Gfx.Lit("eye_white", new Color(0.82f, 0.8f, 0.76f), null, 1f, 0.7f);
            var iris = Gfx.Lit("eye_iris", new Color(0.05f, 0.04f, 0.035f), null, 1f, 0.85f);

            _hips = Joint(transform, "hips", new Vector3(0, HipHeight, 0));
            Shapes.Part(_hips, AvatarMeshes.Pelvis, trousers, Vector3.zero, Vector3.one, default, "pelvis");

            // legs: work trousers with side pockets, boots with soles
            for (int i = 0; i < 2; i++)
            {
                float s = i == 0 ? -1f : 1f;
                _thigh[i] = Joint(_hips, i == 0 ? "thighL" : "thighR", new Vector3(s * 0.1f, -0.02f, 0));
                Shapes.Part(_thigh[i], AvatarMeshes.Thigh, trousers, Vector3.zero, Vector3.one, default, "thigh");
                Shapes.Part(_thigh[i], Shapes.CubeMesh, trousers, new Vector3(s * 0.068f, -0.25f, 0.005f), new Vector3(0.022f, 0.11f, 0.09f), new Vector3(0, 0, s * 3f), "pocket");
                Shapes.Part(_thigh[i], Shapes.CubeMesh, jacketDark, new Vector3(s * 0.072f, -0.2f, 0.005f), new Vector3(0.02f, 0.03f, 0.094f), default, "pocketflap");
                _knee[i] = Joint(_thigh[i], "knee", new Vector3(0, -0.44f, 0));
                Shapes.Part(_knee[i], AvatarMeshes.Shin, trousers, Vector3.zero, Vector3.one, default, "shin");
                _ankle[i] = Joint(_knee[i], "ankle", new Vector3(0, -0.41f, 0));
                Shapes.Part(_ankle[i], AvatarMeshes.Boot, boots, new Vector3(0, -0.03f, -0.03f), Vector3.one, new Vector3(90f, 0, 0), "boot");
                Shapes.Part(_ankle[i], Shapes.CubeMesh, sole, new Vector3(0, -0.068f, 0.105f), new Vector3(0.085f, 0.018f, 0.28f), default, "sole");
                Shapes.Part(_ankle[i], Shapes.CylinderMesh, boots, new Vector3(0, 0.0f, 0f), new Vector3(0.11f, 0.05f, 0.11f), default, "bootcuff");
            }

            // upper body: work jacket with collar, chest pockets, belt and reflective bands
            _spine = Joint(_hips, "spine", new Vector3(0, 0.02f, 0));
            Shapes.Part(_spine, AvatarMeshes.Jacket, jacket, Vector3.zero, Vector3.one, default, "jacket");
            Shapes.Part(_spine, AvatarMeshes.Collar, jacketDark, Vector3.zero, Vector3.one, default, "collar");
            Shapes.Part(_spine, AvatarMeshes.Hem, jacketDark, Vector3.zero, Vector3.one, default, "hem");
            Shapes.Part(_spine, AvatarMeshes.ChestBand, stripe, Vector3.zero, Vector3.one, default, "chestband");
            Shapes.Part(_spine, Shapes.CubeMesh, jacketDark, new Vector3(0, 0.3f, 0.121f), new Vector3(0.012f, 0.52f, 0.006f), new Vector3(-3f, 0, 0), "zip");
            for (int p = -1; p <= 1; p += 2)
            {
                Shapes.Part(_spine, Shapes.CubeMesh, jacket, new Vector3(p * 0.082f, 0.47f, 0.121f), new Vector3(0.08f, 0.085f, 0.016f), new Vector3(-6f, p * 8f, 0), "chestpocket");
                Shapes.Part(_spine, Shapes.CubeMesh, jacketDark, new Vector3(p * 0.082f, 0.515f, 0.126f), new Vector3(0.085f, 0.022f, 0.016f), new Vector3(-6f, p * 8f, 0), "pocketflap");
            }

            // arms: deltoids, sleeves with a reflective band, cuffs, hands with fingers
            for (int i = 0; i < 2; i++)
            {
                float s = i == 0 ? -1f : 1f;
                _shoulder[i] = Joint(_spine, i == 0 ? "shoulderL" : "shoulderR", new Vector3(s * 0.19f, 0.5f, 0));
                Shapes.Part(_shoulder[i], AvatarMeshes.UpperArm, jacket, Vector3.zero, Vector3.one, default, "upperarm");
                Shapes.Part(_shoulder[i], Shapes.CylinderMesh, stripe, new Vector3(0, -0.17f, 0), new Vector3(0.112f, 0.018f, 0.112f), default, "armband");
                _elbow[i] = Joint(_shoulder[i], "elbow", new Vector3(0, -0.29f, 0));
                Shapes.Part(_elbow[i], AvatarMeshes.Forearm, jacket, Vector3.zero, Vector3.one, default, "forearm");
                Shapes.Part(_elbow[i], Shapes.CylinderMesh, jacketDark, new Vector3(0, -0.245f, 0), new Vector3(0.088f, 0.022f, 0.088f), default, "cuff");
                _hand[i] = Joint(_elbow[i], "hand", new Vector3(0, -0.265f, 0));
                // palm towards the body (right hand: towards the torch it grips)
                _hand[i].localRotation = Quaternion.Euler(0, s * -90f, 0);
                BuildHand(i, skin);
                if (i == 1)
                {
                    _torch = Joint(_hand[i], "torch", new Vector3(0, -0.06f, 0.035f));
                    _torch.localRotation = Quaternion.Euler(90f, 0, 0); // forward = along the arm
                }
            }

            // head
            var neck = Joint(_spine, "neck", new Vector3(0, 0.6f, 0.005f));
            Shapes.Part(neck, AvatarMeshes.Neck, skin, Vector3.zero, Vector3.one, default, "neckmesh");
            _head = Joint(neck, "head", new Vector3(0, 0.09f, 0.012f));
            Shapes.Part(_head, AvatarMeshes.Head, skin, Vector3.zero, Vector3.one, default, "headmesh");
            for (int e = -1; e <= 1; e += 2)
            {
                var eye = Joint(_head, e < 0 ? "eyeL" : "eyeR", new Vector3(e * 0.034f, 0.123f, 0.076f));
                Shapes.Part(eye, Shapes.SphereMesh, eyeWhite, Vector3.zero, new Vector3(0.026f, 0.02f, 0.02f), default, "white", false);
                Shapes.Part(eye, Shapes.SphereMesh, iris, new Vector3(0, 0, 0.008f), new Vector3(0.012f, 0.012f, 0.006f), default, "iris", false);
                Shapes.Part(eye, Shapes.CubeMesh, skin, new Vector3(0, 0.009f, 0.004f), new Vector3(0.03f, 0.007f, 0.018f), new Vector3(12f, 0, 0), "lid", false);
                Shapes.Part(_head, Shapes.CubeMesh, hair, new Vector3(e * 0.035f, 0.146f, 0.088f), new Vector3(0.034f, 0.007f, 0.01f), new Vector3(0, -e * 8f, e * -6f), "brow", false);
                Shapes.Part(_head, AvatarMeshes.Ear, skin, new Vector3(e * 0.082f, 0.112f, -0.004f), new Vector3(e, 1f, 1f), new Vector3(0, e * 14f, 0), "ear");
            }
            Shapes.Part(_head, Shapes.CubeMesh, lips, new Vector3(0, 0.064f, 0.097f), new Vector3(0.036f, 0.008f, 0.01f), default, "lips", false);

            // hair (or a beanie over short hair)
            Shapes.Part(_head, hairStyle == 1 ? AvatarMeshes.HairLong : AvatarMeshes.HairShort, hair, Vector3.zero, Vector3.one, default, "hair");
            if (hairStyle == 2) Shapes.Part(_head, AvatarMeshes.Beanie, jacketDark, new Vector3(0, 0.138f, -0.01f), Vector3.one, default, "beanie");

            // flashlight
            var torchMat = Gfx.Lit("torch", new Color(0.15f, 0.15f, 0.15f), Gfx.Metal(), 1f, 0.6f);
            Shapes.Part(_torch, Shapes.CylinderMesh, torchMat, new Vector3(0, 0, 0.02f), new Vector3(0.035f, 0.07f, 0.035f), new Vector3(90, 0, 0), "torchbody");
            Shapes.Part(_torch, Shapes.CylinderMesh, torchMat, new Vector3(0, 0, 0.1f), new Vector3(0.05f, 0.025f, 0.05f), new Vector3(90, 0, 0), "torchhead");
            var lens = Gfx.Glow("torch_lens", new Color(0.9f, 0.88f, 0.8f), new Color(1.6f, 1.5f, 1.25f));
            Shapes.Part(_torch, Shapes.CylinderMesh, lens, new Vector3(0, 0, 0.126f), new Vector3(0.042f, 0.003f, 0.042f), new Vector3(90, 0, 0), "lens", false);
            var lg = new GameObject("beam");
            lg.transform.SetParent(_torch, false);
            lg.transform.localPosition = new Vector3(0, 0, 0.14f);
            _beam = lg.AddComponent<Light>();
            _beam.type = LightType.Spot;
            _beam.range = 16f;
            _beam.spotAngle = 58f;
            _beam.innerSpotAngle = 28f;
            _beam.intensity = 2.2f;
            _beam.color = new Color(1f, 0.95f, 0.86f);
            _beam.shadows = LightShadows.None;
            _beam.cookie = Gfx.FlashlightCookie();

            var cg = new GameObject("captureGlow");
            cg.transform.SetParent(transform, false);
            cg.transform.localPosition = new Vector3(0, 0.8f, 0);
            _captureGlow = cg.AddComponent<Light>();
            _captureGlow.type = LightType.Point;
            _captureGlow.color = new Color(0.9f, 0.1f, 0.08f);
            _captureGlow.range = 3.5f;
            _captureGlow.intensity = 0f;
            _captureGlow.shadows = LightShadows.None;
            _renderers = GetComponentsInChildren<Renderer>();
        }

        public void Render(float renderTime, float dt)
        {
            if (!Buffer.Empty)
            {
                Buffer.Sample(renderTime, out var p, out float yaw, out float pitch);
                transform.position = p;
                transform.rotation = Quaternion.Euler(0, yaw * Mathf.Rad2Deg, 0);
                Yaw = yaw;
                Pitch = pitch;
            }
            var pos = transform.position;
            if (_hasLast && dt > 0f)
            {
                var d = pos - _lastPos;
                d.y = 0;
                float v = d.magnitude / dt;
                if (v > 8f) v = 0f; // teleport
                _speed = Mathf.Lerp(_speed, v, 1f - Mathf.Exp(-dt * 10f));
            }
            _lastPos = pos;
            _hasLast = true;

            bool show = !Gone;
            if (show != _shown)
            {
                foreach (var r in _renderers) r.enabled = show;
                _shown = show;
            }
            _beam.enabled = show && (Flags & PlayerFlags.Light) != 0;
            _captureGlow.intensity = Captured ? 0.8f + Mathf.Sin(Time.time * 3f) * 0.4f : 0f;
            if (!show) return;
            Pose(dt);
        }

        private void Pose(float dt)
        {
            _crouch = Mathf.MoveTowards(_crouch, Crouched && !Captured ? 1f : 0f, dt * 4f);
            _kneel = Mathf.MoveTowards(_kneel, Captured ? 1f : 0f, dt * 3f);

            float stride = Mathf.Clamp01(_speed / 1.5f);
            float sprint = Mathf.Clamp01((_speed - 3f) / 2f);
            _phase += dt * (_speed > 0.05f ? Mathf.Lerp(5.5f, 9f, sprint) * Mathf.Lerp(0.6f, 1f, stride) : 0f);
            if (_speed < 0.05f) _phase = Mathf.MoveTowards(_phase, Mathf.Round(_phase / Mathf.PI) * Mathf.PI, dt * 4f);
            float sw = Mathf.Sin(_phase);
            float swingAmp = Mathf.Lerp(28f, 42f, sprint) * stride;
            float breathe = Mathf.Sin(Time.time * 1.7f + Id) * 0.006f;

            // hips: bob with the steps, drop when crouching / kneeling
            float bob = Mathf.Abs(Mathf.Cos(_phase)) * 0.035f * stride;
            float hipY = HipHeight - _crouch * 0.36f - _kneel * 0.45f + bob;
            _hips.localPosition = new Vector3(0, hipY, -_crouch * 0.08f);
            _hips.localRotation = Quaternion.Euler(0, sw * 6f * stride, 0);

            float lean = 4f * stride + 14f * sprint + 28f * _crouch + 10f * _kneel;
            _spine.localRotation = Quaternion.Euler(lean, -sw * 8f * stride, 0);
            _spine.localScale = new Vector3(1f, 1f + breathe, 1f + breathe * 2f);

            for (int i = 0; i < 2; i++)
            {
                float s = i == 0 ? 1f : -1f; // legs swing in opposition
                float legSwing = s * sw * swingAmp;
                // a bent knee on the swing-through, straight on the stance leg
                float knee = Mathf.Max(0f, -s * Mathf.Cos(_phase)) * 45f * stride;
                float thighX = -legSwing - _crouch * 75f - _kneel * (i == 0 ? 90f : 10f);
                float kneeX = knee + _crouch * 105f + _kneel * (i == 0 ? 90f : 100f);
                _thigh[i].localRotation = Quaternion.Euler(thighX, 0, (i == 0 ? -1f : 1f) * (2f + _crouch * 6f));
                _knee[i].localRotation = Quaternion.Euler(kneeX, 0, 0);
                _ankle[i].localRotation = Quaternion.Euler(-(thighX + kneeX) * (1f - _kneel * 0.6f), 0, 0);
            }

            // left arm swings, right arm holds the flashlight where the player looks
            float pitchDeg = Pitch * Mathf.Rad2Deg;
            float armL = sw * swingAmp * 0.8f;
            _shoulder[0].localRotation = Quaternion.Euler(armL - _kneel * 25f, 0, -6f - _crouch * 8f);
            _elbow[0].localRotation = Quaternion.Euler(-12f - stride * 18f - _kneel * 40f, 0, 0);
            float aim = 80f + pitchDeg + lean; // the arm hangs from the leaning spine: add the lean back
            _shoulder[1].localRotation = Quaternion.Euler(-aim + sw * 3f * stride, -14f, 4f);
            _elbow[1].localRotation = Quaternion.Euler(-14f, 0, 0);
            // the torch must point along the view, whatever the elbow bend does
            _torch.rotation = transform.rotation * Quaternion.Euler(-pitchDeg, 0, 0);

            float headPitch = -pitchDeg * 0.7f - lean * 0.6f + _kneel * 25f;
            _head.localRotation = Quaternion.Euler(headPitch, Mathf.Sin(Time.time * 0.4f + Id * 2f) * 4f, 0);
        }
    }


    /// <summary>Cached meshes of the teammate model.</summary>
    internal static class AvatarMeshes
    {
        private static Mesh _pelvis, _thigh, _shin, _boot, _jacket, _collar, _hem, _band, _upperArm, _forearm;
        private static Mesh _neck, _head, _ear, _hairShort, _hairLong, _beanie, _palm, _finger1, _finger2, _thumb1;

        public static Mesh Pelvis => _pelvis != null ? _pelvis : (_pelvis = Loft.Build("av_pelvis", 8, 16, (float t, out Vector3 c, out float x, out float z) =>
        {
            c = new Vector3(0, -0.1f + t * 0.16f, 0);
            x = Mathf.Lerp(0.15f, 0.168f, t);
            z = Mathf.Lerp(0.1f, 0.108f, t);
        }));

        public static Mesh Thigh => _thigh != null ? _thigh : (_thigh = Loft.Limb("av_thigh", 0.45f, new[] { 0f, 0.3f, 0.85f, 1f }, new[] { 0.083f, 0.076f, 0.06f, 0.062f }, null, true));
        public static Mesh Shin => _shin != null ? _shin : (_shin = Loft.Limb("av_shin", 0.44f, new[] { 0f, 0.1f, 0.35f, 0.8f, 1f }, new[] { 0.062f, 0.058f, 0.06f, 0.052f, 0.055f }, null, true));
        public static Mesh Boot => _boot != null ? _boot : (_boot = Loft.Limb("av_boot", 0.27f, new[] { 0f, 0.3f, 0.85f, 1f }, new[] { 0.05f, 0.052f, 0.05f, 0.038f }, new[] { 0.045f, 0.04f, 0.034f, 0.03f }, false));
        public static Mesh UpperArm => _upperArm != null ? _upperArm : (_upperArm = Loft.Limb("av_upperarm", 0.3f, new[] { 0f, 0.12f, 0.35f, 1f }, new[] { 0.06f, 0.07f, 0.062f, 0.05f }, null, true));
        public static Mesh Forearm => _forearm != null ? _forearm : (_forearm = Loft.Limb("av_forearm", 0.26f, new[] { 0f, 0.25f, 0.85f, 1f }, new[] { 0.05f, 0.052f, 0.043f, 0.045f }, null, true));

        public static Mesh Jacket => _jacket != null ? _jacket : (_jacket = Loft.Build("av_jacket", 30, 24, (float t, out Vector3 c, out float x, out float z) =>
        {
            c = JacketCentre(t);
            JacketRadius(t, out x, out z);
        }, (t, a) =>
        {
            float front = Mathf.Sin(a), side = Mathf.Abs(Mathf.Cos(a));
            float k = 1f;
            if (t > 0.78f && t < 0.95f && side > 0.85f) k += 0.07f * Mathf.Sin((t - 0.78f) / 0.17f * Mathf.PI); // shoulder caps
            if (t > 0.5f && t < 0.8f && front > 0.3f) k += 0.025f * Mathf.Sin((t - 0.5f) / 0.3f * Mathf.PI); // chest
            if (t > 0.55f && t < 0.85f && front < -0.4f && side > 0.3f) k += 0.02f; // shoulder blades
            return k;
        }));

        /// <summary>A band hugging the jacket between two heights (scaled slightly outwards).</summary>
        private static Mesh Band(string name, float t0, float t1, float grow) => Loft.Build(name, 4, 24, (float t, out Vector3 c, out float x, out float z) =>
        {
            float u = Mathf.Lerp(t0, t1, t);
            c = JacketCentre(u);
            JacketRadius(u, out x, out z);
            x *= grow;
            z *= grow;
        });

        public static Mesh Hem => _hem != null ? _hem : (_hem = Band("av_hem", 0f, 0.07f, 1.035f));
        public static Mesh ChestBand => _band != null ? _band : (_band = Band("av_chestband", 0.585f, 0.625f, 1.05f));

        public static Mesh Collar => _collar != null ? _collar : (_collar = Loft.Build("av_collar", 6, 20, (float t, out Vector3 c, out float x, out float z) =>
        {
            c = new Vector3(0, 0.575f + t * 0.085f, 0.004f - 0.008f * t);
            x = Mathf.Lerp(0.088f, 0.074f, t);
            z = Mathf.Lerp(0.08f, 0.068f, t);
        }, (t, a) => Mathf.Sin(a) > 0.92f ? 0.92f : 1f)); // a small notch at the front

        private static Vector3 JacketCentre(float t) => new Vector3(0, t * 0.64f, 0.01f * Mathf.Sin(t * Mathf.PI));

        private static void JacketRadius(float t, out float x, out float z)
        {
            x = Loft.Keys(t, new[] { 0f, 0.3f, 0.62f, 0.84f, 0.94f, 1f }, new[] { 0.178f, 0.168f, 0.19f, 0.2f, 0.15f, 0.07f });
            z = Loft.Keys(t, new[] { 0f, 0.3f, 0.62f, 0.84f, 0.94f, 1f }, new[] { 0.114f, 0.106f, 0.122f, 0.114f, 0.095f, 0.06f });
        }

        public static Mesh Neck => _neck != null ? _neck : (_neck = Loft.Build("av_neck", 8, 14, (float t, out Vector3 c, out float x, out float z) =>
        {
            c = new Vector3(0, -0.01f + t * 0.13f, -0.004f + 0.01f * t);
            x = Mathf.Lerp(0.052f, 0.046f, t);
            z = Mathf.Lerp(0.054f, 0.05f, t);
        }, (t, a) => Mathf.Sin(a) > 0.9f && t > 0.35f && t < 0.6f ? 1.06f : 1f)); // larynx

        // ---- head
        private static readonly float[] HeadTs = { 0f, 0.12f, 0.3f, 0.5f, 0.7f, 0.88f, 1f };
        private static readonly float[] HeadRx = { 0.03f, 0.062f, 0.072f, 0.079f, 0.083f, 0.07f, 0.02f };
        private static readonly float[] HeadRz = { 0.03f, 0.072f, 0.088f, 0.095f, 0.1f, 0.085f, 0.025f };
        private const float HeadHeight = 0.25f;

        private static Vector3 HeadCentre(float t) => new Vector3(0, -0.01f + t * HeadHeight, 0.018f - 0.025f * t);

        /// <summary>Angle from straight ahead (radians, 0..π).</summary>
        private static float FromFront(float a) => Mathf.Abs(Mathf.DeltaAngle(a * Mathf.Rad2Deg, 90f)) * Mathf.Deg2Rad;

        private static float Window(float v, float a, float b) => v <= a || v >= b ? 0f : Mathf.Sin((v - a) / (b - a) * Mathf.PI);

        public static Mesh Head => _head != null ? _head : (_head = Loft.Build("av_head", 34, 30, (float t, out Vector3 c, out float x, out float z) =>
        {
            c = HeadCentre(t);
            x = Loft.Keys(t, HeadTs, HeadRx);
            z = Loft.Keys(t, HeadTs, HeadRz);
        }, (t, a) =>
        {
            float d = FromFront(a);
            float k = 1f;
            if (t < 0.16f && d < 0.9f) k += 0.09f * (1f - d / 0.9f) * (1f - t / 0.16f); // chin
            if (t > 0.1f && t < 0.26f && d > 0.95f && d < 1.45f) k += 0.04f * Window(t, 0.1f, 0.26f); // jaw angle
            if (t > 0.3f && t < 0.56f && d < 0.24f) // nose: tip low, bridge up to the brow
            {
                float p = (t - 0.3f) / 0.26f;
                float h = p < 0.16f ? Mathf.Lerp(0.08f, 0.27f, p / 0.16f) : Mathf.Lerp(0.27f, 0.05f, (p - 0.16f) / 0.84f);
                k += h * Mathf.Pow(1f - d / 0.24f, 1.3f);
            }
            if (t > 0.25f && t < 0.33f && d < 0.42f) k += 0.035f * (1f - d / 0.42f) * Window(t, 0.25f, 0.33f); // lips
            if (t > 0.47f && t < 0.62f && d > 0.24f && d < 0.88f) k -= 0.075f * Window(t, 0.47f, 0.62f) * Window(d, 0.24f, 0.88f); // eye sockets
            if (t > 0.6f && t < 0.7f && d < 0.95f) k += 0.028f * Window(t, 0.6f, 0.7f); // brow
            if (t > 0.38f && t < 0.52f && d > 0.6f && d < 1.15f) k += 0.035f * Window(t, 0.38f, 0.52f) * Window(d, 0.6f, 1.15f); // cheekbones
            return k;
        }));

        public static Mesh Ear => _ear != null ? _ear : (_ear = Loft.Build("av_ear", 8, 10, (float t, out Vector3 c, out float x, out float z) =>
        {
            c = new Vector3(0, -0.028f + t * 0.058f, 0);
            float r = Mathf.Sin(Mathf.Lerp(0.25f, 2.9f, t));
            x = 0.009f * r + 0.002f;
            z = 0.024f * r + 0.004f;
        }));

        private static Mesh Hair(string name, float tStart, bool long_) => Loft.Build(name, long_ ? 34 : 22, 26, (float t, out Vector3 c, out float x, out float z) =>
        {
            float u = Mathf.Lerp(tStart, 1f, t);
            if (u >= 0f)
            {
                c = HeadCentre(u);
                x = Loft.Keys(u, HeadTs, HeadRx) * 1.07f + 0.005f;
                z = Loft.Keys(u, HeadTs, HeadRz) * 1.07f + 0.005f;
            }
            else
            {
                // long hair below the skull: falls behind the neck onto the shoulders
                c = HeadCentre(0f) + new Vector3(0, u * HeadHeight, -0.035f + u * 0.02f);
                x = Mathf.Lerp(0.072f, 0.11f, -u);
                z = Mathf.Lerp(0.082f, 0.07f, -u);
            }
        }, (t, a) =>
        {
            float u = Mathf.Lerp(tStart, 1f, t);
            float d = FromFront(a);
            // hairline: the face stays free (pulled inside the head), a slight fringe dips at the centre
            float hairline = 0.73f - 0.04f * Mathf.Max(0f, 1f - d / 0.5f);
            if (d < 1.3f && u < hairline) return long_ && u < 0f ? 0.5f : 0.82f;
            if (!long_ && d < 1.9f && u < 0.55f) return 0.85f; // ears and sideburns stay free on short hair
            if (long_ && u < 0.4f) return 1f + 0.06f * Mathf.Sin(a * 7f + u * 9f); // a few strands
            return 1f;
        });

        public static Mesh HairShort => _hairShort != null ? _hairShort : (_hairShort = Hair("av_hair_short", 0.36f, false));
        public static Mesh HairLong => _hairLong != null ? _hairLong : (_hairLong = Hair("av_hair_long", -0.95f, true));

        public static Mesh Beanie => _beanie != null ? _beanie : (_beanie = Loft.Build("av_beanie", 12, 22, (float t, out Vector3 c, out float x, out float z) =>
        {
            c = new Vector3(0, t * 0.1f, -0.004f * t);
            float dome = Mathf.Sqrt(Mathf.Max(0f, 1f - t * t * t));
            x = 0.1f * Mathf.Max(0.12f, dome);
            z = 0.117f * Mathf.Max(0.12f, dome);
        }, (t, a) => t < 0.2f ? 1.05f : 1f));

        // ---- hands (hanging from the wrist, palm facing local +Z)
        public static Mesh Palm => _palm != null ? _palm : (_palm = Loft.Build("av_palm", 8, 12, (float t, out Vector3 c, out float x, out float z) =>
        {
            c = new Vector3(0, -t * 0.088f, 0.004f * Mathf.Sin(t * Mathf.PI));
            x = Mathf.Lerp(0.03f, 0.041f, Mathf.Sin(Mathf.Min(1f, t * 1.4f) * Mathf.PI * 0.5f));
            z = Mathf.Lerp(0.019f, 0.014f, t);
        }));

        public static Mesh Finger1 => _finger1 != null ? _finger1 : (_finger1 = Loft.Limb("av_finger1", 0.042f, new[] { 0f, 1f }, new[] { 0.0092f, 0.0082f }, null, true));
        public static Mesh Finger2 => _finger2 != null ? _finger2 : (_finger2 = Loft.Limb("av_finger2", 0.036f, new[] { 0f, 0.8f, 1f }, new[] { 0.0082f, 0.0072f, 0.005f }, null, true));
        public static Mesh Thumb1 => _thumb1 != null ? _thumb1 : (_thumb1 = Loft.Limb("av_thumb1", 0.045f, new[] { 0f, 1f }, new[] { 0.012f, 0.0095f }, null, true));
    }
}
