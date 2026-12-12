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
        private Light _beam;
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
            var coat = Gfx.Lit("coat_" + Id, Color * 0.62f, Gfx.Fabric(), 2.5f, 0.06f);
            var coatDark = Gfx.Lit("coatdark_" + Id, Color * 0.32f, Gfx.Fabric(), 3f, 0.04f);
            var trousers = Gfx.Lit("trousers", new Color(0.13f, 0.13f, 0.14f), Gfx.Fabric(), 3f, 0.05f);
            var boots = Gfx.Lit("boots", new Color(0.09f, 0.07f, 0.06f), null, 1f, 0.35f);
            var skin = Gfx.Lit("skin", new Color(0.74f, 0.58f, 0.48f), null, 1f, 0.28f);
            var dark = Gfx.Lit("eyes", new Color(0.03f, 0.025f, 0.02f), null, 1f, 0.6f);
            var scarf = Gfx.Lit("scarf", new Color(0.32f, 0.3f, 0.27f), Gfx.Fabric(), 3f, 0.03f);

            _hips = Joint(transform, "hips", new Vector3(0, HipHeight, 0));
            Shapes.Part(_hips, AvatarMeshes.Pelvis, trousers, Vector3.zero, Vector3.one, default, "pelvis");

            // legs
            for (int i = 0; i < 2; i++)
            {
                float s = i == 0 ? -1f : 1f;
                _thigh[i] = Joint(_hips, i == 0 ? "thighL" : "thighR", new Vector3(s * 0.1f, -0.02f, 0));
                Shapes.Part(_thigh[i], AvatarMeshes.Thigh, trousers, Vector3.zero, Vector3.one, default, "thigh");
                _knee[i] = Joint(_thigh[i], "knee", new Vector3(0, -0.44f, 0));
                Shapes.Part(_knee[i], AvatarMeshes.Shin, trousers, Vector3.zero, Vector3.one, default, "shin");
                _ankle[i] = Joint(_knee[i], "ankle", new Vector3(0, -0.41f, 0));
                Shapes.Part(_ankle[i], AvatarMeshes.Boot, boots, new Vector3(0, -0.03f, -0.03f), Vector3.one, new Vector3(90f, 0, 0), "boot");
            }

            // upper body: coat with a short skirt, collar and scarf
            _spine = Joint(_hips, "spine", new Vector3(0, 0.02f, 0));
            Shapes.Part(_spine, AvatarMeshes.Coat, coat, Vector3.zero, Vector3.one, default, "coat");
            Shapes.Part(_spine, AvatarMeshes.Skirt, coat, new Vector3(0, 0.04f, 0), Vector3.one, default, "skirt");
            Shapes.Part(_spine, Shapes.CylinderMesh, coatDark, new Vector3(0, 0.3f, 0.002f), new Vector3(0.39f, 0.03f, 0.26f), default, "belt");
            Shapes.Part(_spine, Shapes.CylinderMesh, scarf, new Vector3(0, 0.6f, 0), new Vector3(0.2f, 0.05f, 0.2f), default, "scarf");
            Shapes.Part(_spine, Shapes.CubeMesh, scarf, new Vector3(0.06f, 0.48f, 0.12f), new Vector3(0.06f, 0.2f, 0.02f), new Vector3(-8f, 0, 6f), "scarfend");
            for (int b = 0; b < 4; b++)
                Shapes.Part(_spine, Shapes.SphereMesh, coatDark, new Vector3(0, 0.12f + b * 0.12f, 0.122f + (b == 2 ? 0.01f : 0f)), Vector3.one * 0.022f, default, "button");

            // arms
            for (int i = 0; i < 2; i++)
            {
                float s = i == 0 ? -1f : 1f;
                _shoulder[i] = Joint(_spine, i == 0 ? "shoulderL" : "shoulderR", new Vector3(s * 0.2f, 0.5f, 0));
                Shapes.Part(_shoulder[i], AvatarMeshes.UpperArm, coat, Vector3.zero, Vector3.one, default, "upperarm");
                _elbow[i] = Joint(_shoulder[i], "elbow", new Vector3(0, -0.29f, 0));
                Shapes.Part(_elbow[i], AvatarMeshes.Forearm, coat, Vector3.zero, Vector3.one, default, "forearm");
                Shapes.Part(_elbow[i], Shapes.CylinderMesh, coatDark, new Vector3(0, -0.24f, 0), new Vector3(0.085f, 0.02f, 0.085f), default, "cuff");
                var hand = Joint(_elbow[i], "hand", new Vector3(0, -0.27f, 0));
                Shapes.Part(hand, Shapes.SphereMesh, skin, new Vector3(0, -0.045f, 0.005f), new Vector3(0.07f, 0.1f, 0.05f), default, "hand");
                if (i == 1)
                {
                    _torch = Joint(hand, "torch", new Vector3(0, -0.05f, 0.03f));
                    _torch.localRotation = Quaternion.Euler(90f, 0, 0); // forward = along the arm
                }
            }

            // head
            var neck = Joint(_spine, "neck", new Vector3(0, 0.6f, 0));
            Shapes.Part(neck, Shapes.CylinderMesh, skin, new Vector3(0, 0.04f, 0), new Vector3(0.09f, 0.05f, 0.09f), default, "neckmesh");
            _head = Joint(neck, "head", new Vector3(0, 0.09f, 0.01f));
            Shapes.Part(_head, AvatarMeshes.Head, skin, Vector3.zero, Vector3.one, default, "headmesh");
            Shapes.Part(_head, AvatarMeshes.Beanie, coatDark, new Vector3(0, 0.142f, -0.008f), Vector3.one, default, "beanie");
            for (int e = -1; e <= 1; e += 2)
            {
                Shapes.Part(_head, Shapes.SphereMesh, dark, new Vector3(e * 0.034f, 0.1f, 0.088f), new Vector3(0.022f, 0.016f, 0.01f), default, "eye");
                Shapes.Part(_head, Shapes.SphereMesh, skin, new Vector3(e * 0.098f, 0.085f, 0f), new Vector3(0.022f, 0.045f, 0.03f), default, "ear");
            }
            Shapes.Part(_head, Shapes.SphereMesh, skin, new Vector3(0, 0.075f, 0.1f), new Vector3(0.026f, 0.04f, 0.03f), default, "nose");
            Shapes.Part(_head, Shapes.CubeMesh, dark, new Vector3(0, 0.035f, 0.093f), new Vector3(0.035f, 0.005f, 0.005f), default, "mouth");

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
        private static Mesh _pelvis, _thigh, _shin, _boot, _coat, _skirt, _upperArm, _forearm, _head, _beanie;

        public static Mesh Pelvis => _pelvis != null ? _pelvis : (_pelvis = Loft.Build("av_pelvis", 8, 14, (float t, out Vector3 c, out float x, out float z) =>
        {
            c = new Vector3(0, -0.1f + t * 0.16f, 0);
            x = Mathf.Lerp(0.15f, 0.17f, t);
            z = Mathf.Lerp(0.1f, 0.11f, t);
        }));

        public static Mesh Thigh => _thigh != null ? _thigh : (_thigh = Loft.Limb("av_thigh", 0.45f, new[] { 0f, 0.3f, 1f }, new[] { 0.082f, 0.075f, 0.058f }, null, true));
        public static Mesh Shin => _shin != null ? _shin : (_shin = Loft.Limb("av_shin", 0.44f, new[] { 0f, 0.3f, 0.8f, 1f }, new[] { 0.058f, 0.056f, 0.05f, 0.056f }, null, true));
        public static Mesh Boot => _boot != null ? _boot : (_boot = Loft.Limb("av_boot", 0.27f, new[] { 0f, 0.3f, 0.85f, 1f }, new[] { 0.05f, 0.052f, 0.05f, 0.038f }, new[] { 0.045f, 0.04f, 0.034f, 0.03f }, false));
        public static Mesh UpperArm => _upperArm != null ? _upperArm : (_upperArm = Loft.Limb("av_upperarm", 0.3f, new[] { 0f, 0.2f, 1f }, new[] { 0.064f, 0.06f, 0.05f }, null, true));
        public static Mesh Forearm => _forearm != null ? _forearm : (_forearm = Loft.Limb("av_forearm", 0.26f, new[] { 0f, 0.8f, 1f }, new[] { 0.05f, 0.044f, 0.046f }, null, true));

        public static Mesh Coat => _coat != null ? _coat : (_coat = BuildCoat());
        public static Mesh Skirt => _skirt != null ? _skirt : (_skirt = BuildSkirt());
        public static Mesh Head => _head != null ? _head : (_head = BuildHead());
        public static Mesh Beanie => _beanie != null ? _beanie : (_beanie = BuildBeanie());

        private static Mesh BuildCoat()
        {
            float[] ts = { 0f, 0.3f, 0.6f, 0.82f, 0.93f, 1f };
            float[] rx = { 0.18f, 0.175f, 0.2f, 0.215f, 0.16f, 0.07f };
            float[] rz = { 0.115f, 0.11f, 0.125f, 0.12f, 0.1f, 0.065f };
            return Loft.Build("av_coat", 20, 18, (float t, out Vector3 c, out float x, out float z) =>
            {
                c = new Vector3(0, t * 0.62f, 0.008f * Mathf.Sin(t * Mathf.PI));
                x = Loft.Keys(t, ts, rx);
                z = Loft.Keys(t, ts, rz);
            }, (t, a) =>
            {
                float front = Mathf.Sin(a);
                // lapels: a slight ridge down the front
                return t > 0.55f && t < 0.9f && front > 0.85f ? 1.04f : 1f;
            });
        }

        private static Mesh BuildSkirt()
        {
            return Loft.Build("av_skirt", 6, 18, (float t, out Vector3 c, out float x, out float z) =>
            {
                c = new Vector3(0, -t * 0.3f, -0.012f * t);
                x = Mathf.Lerp(0.185f, 0.215f, t);
                z = Mathf.Lerp(0.12f, 0.15f, t);
            }, (t, a) =>
            {
                // an open front: pull the front panel in so the legs read through the gap
                float front = Mathf.Sin(a);
                return front > 0.93f ? 1f - 0.25f * t : 1f;
            });
        }

        private static Mesh BuildHead()
        {
            float[] ts = { 0f, 0.15f, 0.4f, 0.7f, 0.9f, 1f };
            float[] rx = { 0.045f, 0.07f, 0.083f, 0.09f, 0.075f, 0.03f };
            float[] rz = { 0.055f, 0.085f, 0.1f, 0.105f, 0.09f, 0.04f };
            return Loft.Build("av_head", 16, 16, (float t, out Vector3 c, out float x, out float z) =>
            {
                c = new Vector3(0, -0.01f + t * 0.23f, 0.01f - 0.02f * t);
                x = Loft.Keys(t, ts, rx);
                z = Loft.Keys(t, ts, rz);
            }, (t, a) =>
            {
                float front = Mathf.Sin(a);
                if (t < 0.2f && front > 0.6f) return 1.05f; // chin
                return 1f;
            });
        }

        private static Mesh BuildBeanie()
        {
            return Loft.Build("av_beanie", 8, 16, (float t, out Vector3 c, out float x, out float z) =>
            {
                c = new Vector3(0, t * 0.11f, 0);
                float dome = Mathf.Sqrt(Mathf.Max(0f, 1f - t * t));
                x = 0.094f * Mathf.Max(0.25f, dome);
                z = 0.109f * Mathf.Max(0.25f, dome);
            }, (t, a) => t < 0.18f ? 1.05f : 1f);
        }
    }
}
