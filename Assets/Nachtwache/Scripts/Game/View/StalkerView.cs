using Nachtwache.Core.Net;
using UnityEngine;

namespace Nachtwache.Game.View
{
    /// <summary>
    /// "Die Puppe" – a life-size porcelain doll in a yellowed christening gown, built from
    /// procedural parts: glazed cracked face with one shattered eye, ball-jointed arms, a stiff
    /// wig. It is never animated in view. While the local player looks at it the view holds its
    /// last position (even if the host's state lags a little), and every time it moved unseen it
    /// comes back in a slightly different, wrong pose.
    /// </summary>
    public sealed class StalkerView : MonoBehaviour
    {
        public readonly InterpBuffer Buffer = new InterpBuffer();
        public bool Active;
        public bool Moving;
        /// <summary>Set by the game each frame: the local player is looking at it.</summary>
        public bool HeldByView;
        /// <summary>Stay visible until this time even after it withdrew (the face in the catch scene).</summary>
        public float LingerUntil;
        public Vector3 Position => transform.position;
        public Vector3 FacePosition => _head != null ? _head.position : transform.position + Vector3.up * 1.55f;
        public bool Shown => _shown;

        private Transform _model, _body, _neck, _head;
        private readonly Transform[] _shoulder = new Transform[2], _elbow = new Transform[2];
        private Renderer[] _renderers;
        private bool _shown = true;
        private Vector3 _lastPosePos;
        private bool _hasPose;

        public static StalkerView Create(Transform parent)
        {
            var go = new GameObject("DiePuppe");
            go.transform.SetParent(parent, false);
            var v = go.AddComponent<StalkerView>();
            v.Build();
            v.SetShown(false);
            return v;
        }

        private void Build()
        {
            var porcelain = Gfx.Lit("doll_porcelain", new Color(0.86f, 0.83f, 0.78f), null, 1f, 0.82f);
            var crack = Gfx.Lit("doll_crack", new Color(0.08f, 0.06f, 0.05f), null, 1f, 0.2f);
            var eye = Gfx.Lit("doll_eye", new Color(0.02f, 0.02f, 0.025f), null, 1f, 0.95f);
            var hole = Gfx.Lit("doll_hole", Color.black, null, 1f, 0f);
            var lips = Gfx.Lit("doll_lips", new Color(0.45f, 0.08f, 0.08f), null, 1f, 0.6f);
            var cheek = Gfx.Lit("doll_cheek", new Color(0.8f, 0.55f, 0.52f), null, 1f, 0.7f);
            var gown = Gfx.Lit("doll_gown", new Color(0.62f, 0.58f, 0.47f), Gfx.Fabric(), 2.5f, 0.03f);
            var hair = Gfx.Lit("doll_hair", new Color(0.12f, 0.08f, 0.05f), Gfx.Fabric(), 4f, 0.15f);

            _model = Node(transform, "model", Vector3.zero);
            _body = Node(_model, "body", Vector3.zero);

            // gown: a stiff bell from the shoulders to the floor
            Shapes.Part(_body, DollMeshes.Gown, gown, Vector3.zero, Vector3.one, default, "gown");
            // lace collar
            Shapes.Part(_body, Shapes.CylinderMesh, gown, new Vector3(0, 1.38f, 0), new Vector3(0.3f, 0.02f, 0.26f), default, "collar");

            _neck = Node(_body, "neck", new Vector3(0, 1.4f, 0));
            Shapes.Part(_neck, Shapes.CylinderMesh, porcelain, new Vector3(0, 0.04f, 0), new Vector3(0.07f, 0.05f, 0.07f), default, "neckmesh");
            _head = Node(_neck, "head", new Vector3(0, 0.17f, 0));
            Shapes.Part(_head, Shapes.SphereMesh, porcelain, Vector3.zero, new Vector3(0.21f, 0.25f, 0.21f), default, "skull");
            // wig: a dark cap with stiff ringlets
            Shapes.Part(_head, Shapes.SphereMesh, hair, new Vector3(0, 0.035f, -0.02f), new Vector3(0.225f, 0.24f, 0.22f), new Vector3(-12f, 0, 0), "wig");
            for (int k = 0; k < 7; k++)
            {
                float a = Mathf.Lerp(-110f, 110f, k / 6f) * Mathf.Deg2Rad;
                Shapes.Part(_head, Shapes.CylinderMesh, hair, new Vector3(Mathf.Sin(a) * 0.1f, -0.1f, -Mathf.Cos(a) * 0.09f - 0.01f),
                    new Vector3(0.035f, 0.09f, 0.035f), new Vector3(0, 0, Mathf.Sin(a) * -8f), "ringlet");
            }
            // face – painted eyes; the left one is broken out
            Shapes.Part(_head, Shapes.SphereMesh, eye, new Vector3(0.042f, 0.02f, 0.094f), new Vector3(0.04f, 0.03f, 0.02f), default, "eyeR", false);
            Shapes.Part(_head, Shapes.SphereMesh, hole, new Vector3(-0.045f, 0.015f, 0.09f), new Vector3(0.058f, 0.052f, 0.03f), default, "brokenEye", false);
            Shapes.Part(_head, Shapes.SphereMesh, lips, new Vector3(0, -0.06f, 0.098f), new Vector3(0.036f, 0.012f, 0.012f), default, "lips", false);
            Shapes.Part(_head, Shapes.SphereMesh, cheek, new Vector3(0.06f, -0.025f, 0.08f), new Vector3(0.035f, 0.022f, 0.012f), new Vector3(0, 35f, 0), "cheek", false);
            Shapes.Part(_head, Shapes.SphereMesh, cheek, new Vector3(-0.06f, -0.025f, 0.08f), new Vector3(0.035f, 0.022f, 0.012f), new Vector3(0, -35f, 0), "cheek", false);
            // cracks running from the broken eye
            Crack(_head, crack, new Vector3(-0.03f, 0.065f, 0.093f), 0.07f, 25f);
            Crack(_head, crack, new Vector3(-0.07f, -0.02f, 0.08f), 0.06f, -40f);
            Crack(_head, crack, new Vector3(-0.02f, -0.035f, 0.1f), 0.05f, 70f);
            Crack(_head, crack, new Vector3(-0.055f, 0.08f, 0.07f), 0.05f, -15f);

            // ball-jointed porcelain arms hanging out of the sleeves
            for (int i = 0; i < 2; i++)
            {
                float s = i == 0 ? -1f : 1f;
                _shoulder[i] = Node(_body, i == 0 ? "shoulderL" : "shoulderR", new Vector3(s * 0.17f, 1.33f, 0));
                Shapes.Part(_shoulder[i], DollMeshes.Sleeve, gown, Vector3.zero, Vector3.one, default, "sleeve");
                Shapes.Part(_shoulder[i], Shapes.SphereMesh, porcelain, new Vector3(0, -0.3f, 0), Vector3.one * 0.055f, default, "balljoint");
                _elbow[i] = Node(_shoulder[i], "elbow", new Vector3(0, -0.3f, 0));
                Shapes.Part(_elbow[i], Shapes.CylinderMesh, porcelain, new Vector3(0, -0.13f, 0), new Vector3(0.045f, 0.13f, 0.045f), default, "forearm");
                Shapes.Part(_elbow[i], Shapes.SphereMesh, porcelain, new Vector3(0, -0.29f, 0.01f), new Vector3(0.06f, 0.085f, 0.035f), default, "hand");
            }
            _renderers = _model.GetComponentsInChildren<Renderer>();
            NewPose(true);
        }

        private static void Crack(Transform head, Material m, Vector3 at, float len, float angle) =>
            Shapes.Part(head, Shapes.CubeMesh, m, at, new Vector3(0.004f, len, 0.004f), new Vector3(0, 0, angle), "crack", false);

        private static Transform Node(Transform parent, string name, Vector3 localPos)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = localPos;
            return t;
        }

        /// <summary>A new frozen pose – never quite the same twice.</summary>
        private void NewPose(bool neutral)
        {
            float tilt = neutral ? 14f : Random.Range(-38f, 38f);
            _neck.localRotation = Quaternion.Euler(neutral ? 6f : Random.Range(-10f, 22f), 0, 0);
            _head.localRotation = Quaternion.Euler(neutral ? 4f : Random.Range(-15f, 25f), neutral ? 0f : Random.Range(-35f, 35f), tilt);
            _body.localRotation = Quaternion.Euler(neutral ? 2f : Random.Range(-3f, 9f), 0, neutral ? 0f : Random.Range(-4f, 4f));
            for (int i = 0; i < 2; i++)
            {
                float s = i == 0 ? -1f : 1f;
                bool reach = !neutral && Random.value < 0.35f;
                _shoulder[i].localRotation = Quaternion.Euler(reach ? Random.Range(-95f, -60f) : Random.Range(-12f, 8f), 0, s * Random.Range(3f, 12f));
                _elbow[i].localRotation = Quaternion.Euler(reach ? Random.Range(-15f, 0f) : Random.Range(-35f, -5f), 0, 0);
            }
        }

        public void SetFromSnapshot(StalkerSnap s, float serverTime)
        {
            bool wasActive = Active;
            Active = s.Active;
            Moving = s.Moving;
            var p = new Vector3(s.X, s.Y, s.Z);
            if (s.Active && !wasActive) Buffer.SnapTo(serverTime, p, s.Yaw);
            else Buffer.Add(serverTime, p, s.Yaw, 0);
        }

        private void SetShown(bool show)
        {
            if (show == _shown) return;
            foreach (var r in _renderers) r.enabled = show;
            _shown = show;
        }

        public void Render(float renderTime)
        {
            // it can vanish in plain sight (banished), but only appears/moves where nobody looks
            if (!Active)
            {
                SetShown(_shown && Time.time < LingerUntil);
                return;
            }
            if (!_shown && HeldByView) return; // never pop into existence in front of you
            if (!HeldByView && !Buffer.Empty)
            {
                Buffer.Sample(renderTime, out var p, out float yaw, out _);
                transform.SetPositionAndRotation(p, Quaternion.Euler(0, yaw * Mathf.Rad2Deg, 0));
                if (!_hasPose || (p - _lastPosePos).sqrMagnitude > 0.09f)
                {
                    NewPose(!_hasPose);
                    _hasPose = true;
                    _lastPosePos = p;
                }
            }
            SetShown(true);
        }
    }

    internal static class DollMeshes
    {
        private static Mesh _gown, _sleeve;

        public static Mesh Gown => _gown != null ? _gown : (_gown = Loft.Build("doll_gown", 18, 16, (float t, out Vector3 c, out float rx, out float rz) =>
        {
            // t = 0 at the hem (floor), 1 at the shoulders
            c = new Vector3(0, 0.02f + t * 1.36f, 0);
            rx = Loft.Keys(t, new[] { 0f, 0.15f, 0.55f, 0.75f, 0.9f, 1f }, new[] { 0.42f, 0.38f, 0.2f, 0.15f, 0.17f, 0.1f });
            rz = rx * 0.82f;
        }, (t, a) => 1f + (t < 0.3f ? Mathf.Sin(a * 9f) * 0.05f * (1f - t / 0.3f) : 0f)));

        public static Mesh Sleeve => _sleeve != null ? _sleeve : (_sleeve = Loft.Limb("doll_sleeve", 0.3f, new[] { 0f, 0.6f, 1f }, new[] { 0.05f, 0.055f, 0.07f }, null, true));
    }
}
