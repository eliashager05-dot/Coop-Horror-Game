using System.Collections.Generic;
using Nachtwache.Core.Net;
using Nachtwache.Core.Sim;
using UnityEngine;

namespace Nachtwache.Game.View
{
    /// <summary>
    /// "Der Hohle" – the entity. Purely visual; all behaviour is decided by the host.
    /// A tall (≈2.3 m), emaciated, eyeless figure built from lofted organic meshes (ribs,
    /// vertebrae, sunken cheeks, hanging jaw, overlong arms and fingers) on a transform rig
    /// that is posed procedurally. Outside of a hunt the pose only updates at ~10–14 fps,
    /// which gives it an unnatural stop-motion jerkiness; while observing it tilts its head
    /// and slowly turns it to follow the viewer.
    /// </summary>
    public sealed class EnemyView : MonoBehaviour
    {
        public readonly InterpBuffer Buffer = new InterpBuffer();
        public byte State;
        public bool Visible;
        public float Speed;
        public Vector3 Position => transform.position;
        public float VisibleAlpha { get; private set; }

        private Transform _model, _hips, _spine, _chest, _neck, _head, _jaw;
        private readonly Transform[] _shoulder = new Transform[2], _elbow = new Transform[2], _wrist = new Transform[2];
        private readonly Transform[] _hip = new Transform[2], _knee = new Transform[2], _foot = new Transform[2];
        private readonly List<Transform>[] _fingers = { new List<Transform>(), new List<Transform>() };
        private readonly List<Transform> _rags = new List<Transform>();
        private readonly List<float> _ragYaw = new List<float>();
        private ParticleSystem _smoke;
        private Renderer[] _renderers;

        private float _t, _walk, _poseAcc, _vis;
        private bool _shown = true;
        private float _twitchIn = 1f, _twitchHold;
        private Vector3 _headTwitch;
        private float _tilt, _lookYaw;
        private readonly float[] _fingerTwitch = new float[10];
        private float _fingerTimer;

        private const float HipHeight = 0.99f;

        public static EnemyView Create(Transform parent)
        {
            var go = new GameObject("DerHohle");
            go.transform.SetParent(parent, false);
            var v = go.AddComponent<EnemyView>();
            v.Build();
            return v;
        }

        // ------------------------------------------------------------------ model
        private void Build()
        {
            var skin = Gfx.Lit("hollow_skin", new Color(0.56f, 0.545f, 0.51f), Gfx.Flesh(), 0.2f);
            var dark = Gfx.Lit("hollow_void", Color.black, null, 0f);
            var tar = Gfx.Lit("hollow_tar", new Color(0.025f, 0.015f, 0.015f), null, 0.85f);
            var teeth = Gfx.Lit("hollow_teeth", new Color(0.58f, 0.52f, 0.38f), null, 0.55f);
            var rag = Gfx.Lit("hollow_rag", new Color(0.28f, 0.26f, 0.23f), Gfx.Fabric(), 0.02f);

            _model = Node(transform, "model", Vector3.zero);
            _hips = Node(_model, "hips", new Vector3(0, HipHeight, 0));
            _spine = Node(_hips, "spine", Vector3.zero);
            Mesh(_spine, HollowMeshes.Torso, skin, "torso");
            _chest = Node(_spine, "chest", new Vector3(0, 0.71f, 0));

            // neck and head
            _neck = Node(_chest, "neck", new Vector3(0, -0.01f, 0.02f));
            Mesh(_neck, HollowMeshes.Neck, skin, "neckmesh");
            _head = Node(_neck, "head", new Vector3(0, 0.29f, 0.01f));
            Mesh(_head, HollowMeshes.Skull, skin, "skull");
            for (int s = -1; s <= 1; s += 2)
            {
                // empty, black eye sockets …
                Shapes.Part(_head, Shapes.SphereMesh, dark, new Vector3(s * 0.038f, 0.14f, 0.09f), new Vector3(0.068f, 0.056f, 0.05f), default, "socket", false);
                // … weeping something black and wet down the cheeks
                Shapes.Part(_head, Shapes.CubeMesh, tar, new Vector3(s * 0.04f, 0.088f, 0.104f), new Vector3(0.009f, 0.075f, 0.006f), new Vector3(-12, 0, s * 4), "streak", false);
                Shapes.Part(_head, Shapes.CubeMesh, tar, new Vector3(s * 0.03f, 0.1f, 0.106f), new Vector3(0.006f, 0.045f, 0.005f), new Vector3(-10, 0, -s * 6), "streak", false);
            }
            Shapes.Part(_head, Shapes.SphereMesh, dark, new Vector3(0, -0.035f, 0.03f), new Vector3(0.085f, 0.065f, 0.1f), default, "throat", false);
            for (int k = -3; k <= 3; k++)
            {
                float a = Mathf.PI / 2f + k * 0.24f;
                Shapes.Part(_head, Shapes.CubeMesh, teeth, new Vector3(Mathf.Cos(a) * 0.05f, -0.03f, 0.02f + Mathf.Sin(a) * 0.066f),
                    new Vector3(0.008f, 0.03f + (k & 1) * 0.008f, 0.006f), new Vector3(0, -k * 13f, k * 3f), "tooth", false);
            }
            _jaw = Node(_head, "jaw", new Vector3(0, -0.005f, -0.03f));
            Shapes.Part(_jaw, HollowMeshes.Jaw, skin, Vector3.zero, Vector3.one, new Vector3(117f, 0, 0), "jawmesh");
            var jawDir = new Vector3(0, -0.45f, 0.89f);
            var jawUp = new Vector3(0, 0.89f, 0.45f);
            for (int k = -3; k <= 3; k++)
                Shapes.Part(_jaw, Shapes.CubeMesh, teeth, new Vector3(k * 0.012f, 0, 0) + jawDir * (0.105f - Mathf.Abs(k) * 0.013f) + jawUp * 0.026f,
                    new Vector3(0.007f, 0.028f + (k & 1) * 0.01f, 0.006f), new Vector3(27f, 0, 0), "tooth", false);

            // arms – deliberately asymmetric (the right shoulder hangs lower)
            for (int i = 0; i < 2; i++)
            {
                float s = i == 0 ? -1f : 1f;
                _shoulder[i] = Node(_chest, i == 0 ? "shoulderL" : "shoulderR", new Vector3(s * 0.172f, i == 0 ? -0.1f : -0.13f, -0.01f));
                Mesh(_shoulder[i], HollowMeshes.UpperArm, skin, "upperarm");
                _elbow[i] = Node(_shoulder[i], "elbow", new Vector3(0, -0.4f, 0));
                Mesh(_elbow[i], HollowMeshes.Forearm, skin, "forearm");
                _wrist[i] = Node(_elbow[i], "wrist", new Vector3(0, -0.44f, 0));
                Shapes.Part(_wrist[i], HollowMeshes.Palm, skin, Vector3.zero, Vector3.one, new Vector3(0, s * 90f, 0), "palm");
                for (int f = 0; f < 4; f++)
                {
                    var f1 = Node(_wrist[i], "finger", new Vector3(0.006f * s, -0.095f, (f - 1.5f) * 0.016f));
                    Mesh(f1, HollowMeshes.Finger1, skin, "phalanx");
                    var f2 = Node(f1, "finger2", new Vector3(0, -0.085f - (f == 1 || f == 2 ? 0.01f : 0f), 0));
                    Mesh(f2, HollowMeshes.Finger2, skin, "phalanx");
                    _fingers[i].Add(f1);
                    _fingers[i].Add(f2);
                }
                var thumb = Node(_wrist[i], "thumb", new Vector3(0, -0.035f, 0.03f));
                thumb.localRotation = Quaternion.Euler(-35f, 0, -s * 20f);
                Mesh(thumb, HollowMeshes.Finger2, skin, "thumb");
            }

            // legs
            for (int i = 0; i < 2; i++)
            {
                float s = i == 0 ? -1f : 1f;
                _hip[i] = Node(_hips, i == 0 ? "hipL" : "hipR", new Vector3(s * 0.09f, 0.02f, 0));
                Mesh(_hip[i], HollowMeshes.Thigh, skin, "thigh");
                _knee[i] = Node(_hip[i], "knee", new Vector3(0, -0.5f, 0));
                Mesh(_knee[i], HollowMeshes.Shin, skin, "shin");
                _foot[i] = Node(_knee[i], "foot", new Vector3(0, -0.5f, 0));
                Shapes.Part(_foot[i], HollowMeshes.Foot, skin, new Vector3(0, 0f, -0.03f), Vector3.one, new Vector3(90f, 0, 0), "footmesh");
            }

            // shreds of a burial cloth hanging from the hips
            for (int k = 0; k < 11; k++)
            {
                float a = k / 11f * Mathf.PI * 2f + 0.3f;
                var r = Node(_hips, "rag", new Vector3(Mathf.Cos(a) * 0.145f, 0.06f - (k % 3) * 0.025f, Mathf.Sin(a) * 0.105f));
                _ragYaw.Add(-a * Mathf.Rad2Deg + 90f);
                r.localRotation = Quaternion.Euler(0, _ragYaw[k], 0);
                float len = 0.32f + ((k * 7) % 5) * 0.09f;
                Shapes.Part(r, Shapes.CubeMesh, rag, new Vector3(0, -len / 2f, 0), new Vector3(0.055f + (k % 2) * 0.02f, len, 0.008f), new Vector3(0, 0, (k % 2 == 0 ? 5 : -5)), "shred");
                _rags.Add(r);
            }

            BuildHaze();
            _renderers = _model.GetComponentsInChildren<Renderer>();
            Pose(EnemyState.Passive, 0f, 0.1f, true);
        }

        private void BuildHaze()
        {
            var ps = new GameObject("haze").AddComponent<ParticleSystem>();
            ps.transform.SetParent(transform, false);
            ps.transform.localPosition = new Vector3(0, 0.25f, 0);
            var main = ps.main;
            main.startLifetime = 2.4f;
            main.startSpeed = 0.12f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.5f, 1.2f);
            main.startColor = new Color(0.02f, 0.02f, 0.025f, 0.6f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 90;
            var em = ps.emission;
            em.rateOverTime = 16f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 0.35f;
            shape.rotation = new Vector3(90, 0, 0);
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            // all three axes must use the same curve mode (TwoConstants), otherwise Unity warns every frame
            vel.x = new ParticleSystem.MinMaxCurve(0f, 0f);
            vel.y = new ParticleSystem.MinMaxCurve(0.12f, 0.4f);
            vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.black, 0), new GradientColorKey(Color.black, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(0.6f, 0.3f), new GradientAlphaKey(0, 1) });
            col.color = g;
            ps.GetComponent<ParticleSystemRenderer>().material = Gfx.Haze("enemy_haze", new Color(0.03f, 0.03f, 0.035f, 0.7f), Gfx.Smoke());
            _smoke = ps;
        }

        private static Transform Node(Transform parent, string name, Vector3 localPos)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = localPos;
            return t;
        }

        private static void Mesh(Transform parent, Mesh mesh, Material mat, string name) =>
            Shapes.Part(parent, mesh, mat, Vector3.zero, Vector3.one, default, name);

        // ------------------------------------------------------------------ network
        public void SetFromSnapshot(EnemySnap e, float serverTime)
        {
            State = e.State;
            Speed = e.Speed;
            Visible = e.Visible;
            Buffer.Add(serverTime, new Vector3(e.X, e.Y, e.Z), e.Yaw, 0);
        }

        public void Puff()
        {
            if (_smoke != null) _smoke.Emit(40);
        }

        // ------------------------------------------------------------------ animation
        public void Render(float renderTime, float dt)
        {
            if (!Buffer.Empty)
            {
                Buffer.Sample(renderTime, out var p, out float yaw, out _);
                transform.position = p;
                transform.rotation = Quaternion.Euler(0, yaw * Mathf.Rad2Deg, 0);
            }
            var st = (EnemyState)State;
            bool hunting = st == EnemyState.Hunt || st == EnemyState.Attack;

            // visibility (vanish/appear is instant on the host – fade quickly for readability)
            _vis = Mathf.MoveTowards(_vis, Visible ? 1f : 0f, dt * (Visible ? 3f : 5f));
            VisibleAlpha = _vis;
            bool show = _vis > 0.02f;
            if (show != _shown)
            {
                foreach (var r in _renderers) r.enabled = show;
                _shown = show;
            }
            var em = _smoke.emission;
            em.rateOverTime = Visible ? (hunting ? 30f : 14f) : 0f;
            _model.localScale = new Vector3(1f, Mathf.Lerp(0.9f, 1f, _vis), 1f);

            _t += dt;
            float speed = Mathf.Clamp(Speed, 0f, 5f);
            _walk += dt * speed * (hunting ? 2.2f : 2.9f);

            // stop-motion: outside of a hunt the body only updates a dozen times a second
            _poseAcc += dt;
            float step = hunting ? 0f : st == EnemyState.Observe ? 1f / 9f : 1f / 13f;
            if (_poseAcc < step) return;
            float pdt = _poseAcc;
            _poseAcc = 0f;
            Pose(st, speed, pdt, false);
        }

        private void Pose(EnemyState st, float speed, float dt, bool snap)
        {
            bool hunting = st == EnemyState.Hunt || st == EnemyState.Attack;
            float stride = Mathf.Clamp01(speed / (hunting ? 4f : 1.5f));
            float ph = _walk;

            float lean, headPitch, jaw, armFwd, elbow, curl, splay, kneeBase, hipBase, tiltTarget = 0f, breathe = 2f;
            switch (st)
            {
                case EnemyState.Hunt:
                    lean = 40f; headPitch = -55f; jaw = 50f + Random.Range(-8f, 8f); armFwd = -128f; elbow = -12f; curl = 8f; splay = 14f; kneeBase = 34f; hipBase = -22f;
                    break;
                case EnemyState.Attack:
                    lean = 24f; headPitch = -42f; jaw = 74f; armFwd = -112f; elbow = -15f; curl = 0f; splay = 18f; kneeBase = 25f; hipBase = -14f;
                    break;
                case EnemyState.Stunned:
                    lean = -14f; headPitch = 30f; jaw = 35f; armFwd = -115f; elbow = -125f; curl = 70f; splay = 4f; kneeBase = 22f; hipBase = -8f;
                    break;
                case EnemyState.Observe:
                    lean = 14f; headPitch = -20f; jaw = 18f + 10f * Mathf.Sin(_t * 0.8f); armFwd = 2f; elbow = -8f; curl = 38f; splay = 6f; kneeBase = 10f; hipBase = -4f;
                    tiltTarget = 38f; breathe = 4.5f;
                    break;
                case EnemyState.Search:
                    lean = 32f; headPitch = -18f; jaw = 12f; armFwd = -14f; elbow = -24f; curl = 42f; splay = 8f; kneeBase = 18f; hipBase = -10f;
                    break;
                default:
                    lean = 24f; headPitch = 8f; jaw = 7f; armFwd = 0f; elbow = -14f; curl = 32f; splay = 5f; kneeBase = 12f; hipBase = -6f;
                    break;
            }

            // hips and spine
            _hips.localPosition = new Vector3(0, HipHeight - Mathf.Abs(Mathf.Sin(ph)) * 0.05f * stride - (hunting ? 0.1f : 0f), 0);
            _hips.localRotation = Quaternion.Euler(0, Mathf.Sin(ph) * 5f * stride, Mathf.Sin(ph) * 4f * stride);
            float br = Mathf.Sin(_t * (st == EnemyState.Observe ? 1.1f : 1.6f)) * breathe;
            _spine.localRotation = Quaternion.Euler(lean + br, -Mathf.Sin(ph) * 7f * stride, 0);
            _chest.localScale = new Vector3(1f + br * 0.008f, 1f, 1f + br * 0.012f);

            // head: twitches, a slow sideways tilt while watching, follows the viewer
            _twitchIn -= dt;
            if (_twitchHold > 0f && (_twitchHold -= dt) <= 0f) _headTwitch = Vector3.zero;
            if (_twitchIn <= 0f)
            {
                _twitchIn = Random.Range(0.35f, st == EnemyState.Observe ? 1.6f : 2.6f);
                float k = st == EnemyState.Observe ? 1f : 0.55f;
                _headTwitch = new Vector3(Random.Range(-14f, 20f), Random.Range(-28f, 28f), Random.Range(-45f, 45f)) * k;
                _twitchHold = Random.Range(0.08f, 0.3f);
            }
            _tilt = snap ? tiltTarget : Mathf.MoveTowards(_tilt, tiltTarget, 45f * dt);
            float wantYaw = 0f;
            var cam = Camera.main;
            if (cam != null && st != EnemyState.Passive && st != EnemyState.Retreat && st != EnemyState.Stunned)
            {
                var local = _neck.InverseTransformPoint(cam.transform.position);
                wantYaw = Mathf.Clamp(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, -85f, 85f);
            }
            _lookYaw = snap ? wantYaw : Mathf.MoveTowardsAngle(_lookYaw, wantYaw, (st == EnemyState.Observe ? 30f : 240f) * dt);
            var shiver = hunting ? new Vector3(Random.Range(-5f, 5f), Random.Range(-5f, 5f), Random.Range(-6f, 6f)) : Vector3.zero;
            _neck.localRotation = Quaternion.Euler(18f + headPitch * 0.35f, 0, 0);
            _head.localRotation = Quaternion.Euler(headPitch * 0.65f + _headTwitch.x + shiver.x,
                _lookYaw + _headTwitch.y + shiver.y, 8f + _tilt + _headTwitch.z + shiver.z);
            _jaw.localRotation = Quaternion.Euler(Mathf.Max(0f, jaw), 0, hunting ? Random.Range(-4f, 4f) : 3f);

            // finger twitches while it stands and stares
            _fingerTimer -= dt;
            if (_fingerTimer <= 0f)
            {
                _fingerTimer = Random.Range(0.12f, 0.45f);
                _fingerTwitch[Random.Range(0, _fingerTwitch.Length)] = Random.Range(25f, 60f);
            }
            for (int f = 0; f < _fingerTwitch.Length; f++) _fingerTwitch[f] = Mathf.MoveTowards(_fingerTwitch[f], 0f, 160f * dt);

            for (int i = 0; i < 2; i++)
            {
                float s = i == 0 ? -1f : 1f;
                float legSwing = Mathf.Sin(ph + i * Mathf.PI) * (hunting ? 42f : 24f) * stride;
                float armSwing = -legSwing * (hunting ? 0.25f : 0.7f);
                float lag = st == EnemyState.Hunt ? Mathf.Sin(_t * 9f + i) * 6f : 0f;
                float outward = st == EnemyState.Attack ? 22f : st == EnemyState.Hunt ? 16f : 7f;
                _shoulder[i].localRotation = Quaternion.Euler(armFwd + armSwing + lag, 0, s * outward);
                _elbow[i].localRotation = Quaternion.Euler(elbow - Mathf.Max(0f, Mathf.Sin(ph + i * Mathf.PI)) * 10f * stride, 0, 0);
                _wrist[i].localRotation = Quaternion.Euler(-8f, 0, s * 4f);
                var fl = _fingers[i];
                for (int f = 0; f < fl.Count; f++)
                {
                    int finger = f / 2;
                    bool tip = (f & 1) == 1;
                    float tw = st == EnemyState.Observe || st == EnemyState.Passive ? _fingerTwitch[(i * 4 + finger) % _fingerTwitch.Length] : 0f;
                    float c = (curl + tw) * (tip ? 1.1f : 0.6f);
                    // fingers hang with the palm towards the body: curl = towards the body, splay = front/back
                    fl[f].localRotation = Quaternion.Euler(tip ? 0f : -(finger - 1.5f) * splay, 0, -s * c);
                }

                float hipX = hipBase - legSwing;
                float knee = kneeBase + Mathf.Max(0f, Mathf.Cos(ph + i * Mathf.PI)) * (hunting ? 75f : 40f) * stride;
                _hip[i].localRotation = Quaternion.Euler(hipX, 0, s * 2.5f);
                _knee[i].localRotation = Quaternion.Euler(knee, 0, 0);
                _foot[i].localRotation = Quaternion.Euler(-(hipX + knee), 0, 0); // keep the sole level
            }

            for (int k = 0; k < _rags.Count; k++)
            {
                _rags[k].localRotation = Quaternion.Euler(0, _ragYaw[k], 0) *
                                  Quaternion.Euler(Mathf.Sin(_t * 2.1f + k) * 6f + speed * 7f, 0, Mathf.Sin(_t * 1.7f + k * 1.3f) * 5f);
            }

            _model.localPosition = st == EnemyState.Stunned ? new Vector3(Mathf.Sin(_t * 40f) * 0.03f, -0.05f, 0) : Vector3.zero;
        }
    }

    /// <summary>Organic meshes of the Hollow, lofted from elliptical rings (built once).</summary>
    internal static class HollowMeshes
    {
        private static Mesh _torso, _neck, _skull, _jaw, _upperArm, _forearm, _palm, _finger1, _finger2, _thigh, _shin, _foot;

        public static Mesh Torso => _torso != null ? _torso : (_torso = BuildTorso());
        public static Mesh Neck => _neck != null ? _neck : (_neck = BuildNeck());
        public static Mesh Skull => _skull != null ? _skull : (_skull = BuildSkull());
        public static Mesh Jaw => _jaw != null ? _jaw : (_jaw = Loft.Limb("hollow_jaw", 0.125f, new[] { 0f, 0.5f, 1f }, new[] { 0.058f, 0.05f, 0.032f }, new[] { 0.026f, 0.024f, 0.02f }, false));
        public static Mesh UpperArm => _upperArm != null ? _upperArm : (_upperArm = Loft.Limb("hollow_upperarm", 0.4f, new[] { 0f, 0.15f, 0.7f, 0.92f, 1f }, new[] { 0.05f, 0.036f, 0.028f, 0.034f, 0.029f }, null, true));
        public static Mesh Forearm => _forearm != null ? _forearm : (_forearm = Loft.Limb("hollow_forearm", 0.44f, new[] { 0f, 0.2f, 0.85f, 1f }, new[] { 0.031f, 0.029f, 0.019f, 0.021f }, null, true));
        public static Mesh Palm => _palm != null ? _palm : (_palm = Loft.Limb("hollow_palm", 0.1f, new[] { 0f, 1f }, new[] { 0.028f, 0.036f }, new[] { 0.012f, 0.011f }, true));
        public static Mesh Finger1 => _finger1 != null ? _finger1 : (_finger1 = Loft.Limb("hollow_finger1", 0.09f, new[] { 0f, 0.9f, 1f }, new[] { 0.0085f, 0.0065f, 0.007f }, null, true));
        public static Mesh Finger2 => _finger2 != null ? _finger2 : (_finger2 = Loft.Limb("hollow_finger2", 0.085f, new[] { 0f, 0.7f, 1f }, new[] { 0.0068f, 0.0045f, 0.0012f }, null, true));
        public static Mesh Thigh => _thigh != null ? _thigh : (_thigh = Loft.Limb("hollow_thigh", 0.5f, new[] { 0f, 0.2f, 0.85f, 1f }, new[] { 0.06f, 0.05f, 0.036f, 0.044f }, null, true));
        public static Mesh Shin => _shin != null ? _shin : (_shin = Loft.Limb("hollow_shin", 0.5f, new[] { 0f, 0.25f, 0.9f, 1f }, new[] { 0.038f, 0.036f, 0.022f, 0.026f }, null, true));
        public static Mesh Foot => _foot != null ? _foot : (_foot = Loft.Limb("hollow_foot", 0.22f, new[] { 0f, 0.6f, 1f }, new[] { 0.032f, 0.036f, 0.02f }, new[] { 0.02f, 0.014f, 0.01f }, false));

        private static Mesh BuildTorso()
        {
            float[] ts = { 0f, 0.12f, 0.32f, 0.55f, 0.75f, 0.9f, 1f };
            float[] rx = { 0.11f, 0.122f, 0.1f, 0.145f, 0.168f, 0.18f, 0.1f };
            float[] rz = { 0.085f, 0.088f, 0.066f, 0.1f, 0.112f, 0.095f, 0.065f };
            return Loft.Build("hollow_torso", 56, 24, (float t, out Vector3 c, out float x, out float z) =>
            {
                c = new Vector3(0, t * 0.74f, -0.02f * Mathf.Sin(t * Mathf.PI));
                x = Loft.Keys(t, ts, rx);
                z = Loft.Keys(t, ts, rz);
            }, (t, a) =>
            {
                float front = Mathf.Sin(a), side = Mathf.Abs(Mathf.Cos(a));
                float k = 1f;
                // ribs: thin ridges that slope down towards the sternum, fading out at the back and the front centre
                float ribT = t + front * 0.035f;
                if (ribT > 0.44f && ribT < 0.84f && front > -0.5f)
                {
                    float rib = Mathf.Pow(Mathf.Max(0f, Mathf.Sin((ribT - 0.44f) / 0.4f * Mathf.PI * 7f)), 6f);
                    float fade = Mathf.Clamp01((front + 0.5f) * 1.5f) * (1f - Mathf.Clamp01((front - 0.85f) * 6f));
                    k += 0.06f * rib * fade;
                }
                if (t > 0.16f && t < 0.42f && front > 0f) k -= 0.2f * front * Mathf.Sin((t - 0.16f) / 0.26f * Mathf.PI); // sunken belly
                if (front < -0.88f) k += 0.12f * Mathf.Max(0f, Mathf.Sin(t * Mathf.PI * 17f)); // vertebrae
                if (t > 0.04f && t < 0.2f && side > 0.8f) k += 0.12f * Mathf.Sin((t - 0.04f) / 0.16f * Mathf.PI); // hip bones
                if (t > 0.84f && t < 0.95f && front > 0.3f) k += 0.07f; // collarbones
                if (t > 0.6f && t < 0.9f && front < -0.3f && side > 0.4f) k += 0.06f; // shoulder blades
                return k;
            });
        }

        private static Mesh BuildNeck()
        {
            return Loft.Build("hollow_neck", 12, 12, (float t, out Vector3 c, out float x, out float z) =>
            {
                c = new Vector3(0, t * 0.31f, 0);
                x = Mathf.Lerp(0.05f, 0.04f, t);
                z = Mathf.Lerp(0.055f, 0.045f, t);
            }, (t, a) =>
            {
                float front = Mathf.Sin(a), side = Mathf.Abs(Mathf.Cos(a));
                if (front > 0.3f && side > 0.35f && side < 0.75f) return 1.16f; // tendons
                if (front > 0.9f && t > 0.4f && t < 0.6f) return 1.08f; // larynx
                return 1f;
            });
        }

        private static Mesh BuildSkull()
        {
            float[] ts = { 0f, 0.2f, 0.35f, 0.6f, 0.82f, 1f };
            float[] rx = { 0.058f, 0.072f, 0.082f, 0.095f, 0.09f, 0.04f };
            float[] rz = { 0.07f, 0.085f, 0.1f, 0.11f, 0.1f, 0.05f };
            return Loft.Build("hollow_skull", 24, 18, (float t, out Vector3 c, out float x, out float z) =>
            {
                c = new Vector3(0, -0.02f + t * 0.27f, 0.02f - 0.04f * t * t);
                x = Loft.Keys(t, ts, rx);
                z = Loft.Keys(t, ts, rz);
            }, (t, a) =>
            {
                float front = Mathf.Sin(a), side = Mathf.Abs(Mathf.Cos(a));
                float k = 1f;
                if (t > 0.1f && t < 0.34f && side > 0.5f && front > -0.2f) k -= 0.18f * Mathf.Sin((t - 0.1f) / 0.24f * Mathf.PI); // hollow cheeks
                if (t > 0.5f && t < 0.62f && front > 0.65f) k += 0.06f; // brow ridge
                if (t > 0.6f && t < 0.75f && side > 0.85f) k -= 0.06f; // temples
                return k;
            });
        }
    }

    /// <summary>Builds closed tubes from a stack of horizontal elliptical rings.</summary>
    internal static class Loft
    {
        public delegate void Profile(float t, out Vector3 center, out float rx, out float rz);
        public delegate float Bump(float t, float angle);

        /// <summary>Smoothly interpolated keyframes (ts ascending, 0..1).</summary>
        public static float Keys(float t, float[] ts, float[] vs)
        {
            if (t <= ts[0]) return vs[0];
            for (int i = 1; i < ts.Length; i++)
            {
                if (t > ts[i]) continue;
                float u = (t - ts[i - 1]) / (ts[i] - ts[i - 1]);
                return Mathf.Lerp(vs[i - 1], vs[i], u * u * (3f - 2f * u));
            }
            return vs[vs.Length - 1];
        }

        /// <summary>A limb hanging from its pivot (y = 0 → -length) or, if !down, rising along +Y.</summary>
        public static Mesh Limb(string name, float length, float[] ts, float[] rx, float[] rz, bool down)
        {
            return Build(name, 14, 10, (float t, out Vector3 c, out float x, out float z) =>
            {
                c = new Vector3(0, (down ? -t : t) * length, 0);
                x = Keys(t, ts, rx);
                z = rz != null ? Keys(t, ts, rz) : x * 0.94f;
            });
        }

        /// <summary>
        /// UVs are in metres. The texture runs around one half of the tube and is mirrored on the
        /// other, so there is no visible seam whatever the circumference. The two columns where it
        /// turns round (left and right side) are doubled to keep the normal map's directions clean.
        /// </summary>
        public static Mesh Build(string name, int rings, int segs, Profile profile, Bump bump = null)
        {
            int half = segs / 2, cols = segs + 2;
            var v = new List<Vector3>(rings * cols + 2);
            var uv = new List<Vector2>(rings * cols + 2);
            var tris = new List<int>(rings * segs * 6);
            var centers = new Vector3[rings];
            var radii = new float[rings];
            float meanRadius = 0f;
            for (int i = 0; i < rings; i++)
            {
                profile(i / (float)(rings - 1), out centers[i], out float rx, out float rz);
                radii[i] = Mathf.Min(rx, rz);
                meanRadius += (rx + rz) * 0.5f / rings;
            }
            float along = 0f;
            for (int i = 0; i < rings; i++)
            {
                float t = i / (float)(rings - 1);
                profile(t, out var c, out float rx, out float rz);
                if (i > 0) along += (centers[i] - centers[i - 1]).magnitude;
                for (int col = 0; col < cols; col++)
                {
                    int j = col <= half ? col : col - 1; // column half + 1 repeats column half, the last one repeats the first
                    float a = (j % segs) / (float)segs * Mathf.PI * 2f;
                    float k = bump != null ? bump(t, a) : 1f;
                    v.Add(c + new Vector3(Mathf.Cos(a) * rx * k, 0, Mathf.Sin(a) * rz * k));
                    int turn = j <= half ? j : segs - j;
                    uv.Add(new Vector2(turn / (float)segs * Mathf.PI * 2f * meanRadius, along));
                }
            }
            for (int i = 0; i < rings - 1; i++)
                for (int col = 0; col < cols - 1; col++)
                {
                    if (col == half) continue; // between the doubled columns
                    int a = i * cols + col, b = a + 1, c = b + cols, d = a + cols;
                    var outward = v[a] - centers[i];
                    Tri(v, tris, a, b, c, outward);
                    Tri(v, tris, a, c, d, outward);
                }
            Cap(v, uv, tris, centers, radii, segs, 0, 1);
            Cap(v, uv, tris, centers, radii, segs, rings - 1, rings - 2);

            var m = new Mesh { name = name };
            m.SetVertices(v);
            m.SetUVs(0, uv);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            // the doubled columns share their normal, otherwise a shading edge would show
            var n = m.normals;
            for (int i = 0; i < rings; i++)
            {
                Weld(n, i * cols + half, i * cols + half + 1);
                Weld(n, i * cols, i * cols + cols - 1);
            }
            m.normals = n;
            m.RecalculateBounds();
            m.RecalculateTangents();
            return m;
        }

        private static void Weld(Vector3[] n, int a, int b)
        {
            var avg = n[a] + n[b];
            if (avg.sqrMagnitude > 1e-8f) n[a] = n[b] = avg.normalized;
        }

        private static void Cap(List<Vector3> v, List<Vector2> uv, List<int> tris, Vector3[] centers, float[] radii, int segs, int ring, int neighbour)
        {
            int half = segs / 2, cols = segs + 2;
            var axis = (centers[ring] - centers[neighbour]).normalized;
            float bulge = radii[ring] * 0.6f;
            int pole = v.Count;
            v.Add(centers[ring] + axis * bulge);
            // beyond the ring in UV as well: with the same v every cap triangle would be flat in UV
            // space and its tangent undefined, which shows as broken pixels with a normal map
            var edge = uv[ring * cols + half / 2];
            uv.Add(new Vector2(edge.x, edge.y + (ring == 0 ? -1f : 1f) * Mathf.Max(0.002f, radii[ring])));
            for (int col = 0; col < cols - 1; col++)
                if (col != half) Tri(v, tris, pole, ring * cols + col, ring * cols + col + 1, axis);
        }

        private static void Tri(List<Vector3> v, List<int> tris, int a, int b, int c, Vector3 outward)
        {
            var n = Vector3.Cross(v[b] - v[a], v[c] - v[a]);
            if (Vector3.Dot(n, outward) >= 0f) { tris.Add(a); tris.Add(b); tris.Add(c); }
            else { tris.Add(a); tris.Add(c); tris.Add(b); }
        }
    }
}
