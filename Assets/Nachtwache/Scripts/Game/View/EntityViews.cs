using System.Collections.Generic;
using Nachtwache.Core;
using Nachtwache.Core.Net;
using UnityEngine;

namespace Nachtwache.Game.View
{
    /// <summary>Snapshot interpolation buffer (renders remote entities ~100 ms in the past).</summary>
    public sealed class InterpBuffer
    {
        private struct Snap { public float T; public Vector3 P; public float Yaw, Pitch; }
        private readonly List<Snap> _s = new List<Snap>();

        public void Add(float t, Vector3 p, float yaw, float pitch)
        {
            if (_s.Count > 0 && t <= _s[_s.Count - 1].T) return;
            _s.Add(new Snap { T = t, P = p, Yaw = yaw, Pitch = pitch });
            if (_s.Count > 32) _s.RemoveAt(0);
        }

        public void Clear() => _s.Clear();
        public bool Empty => _s.Count == 0;

        public void SnapTo(float t, Vector3 p, float yaw)
        {
            _s.Clear();
            Add(t, p, yaw, 0);
        }

        public void Sample(float t, out Vector3 pos, out float yaw, out float pitch)
        {
            if (_s.Count == 0) { pos = Vector3.zero; yaw = 0; pitch = 0; return; }
            if (t <= _s[0].T) { pos = _s[0].P; yaw = _s[0].Yaw; pitch = _s[0].Pitch; return; }
            for (int i = 0; i < _s.Count - 1; i++)
            {
                var a = _s[i];
                var b = _s[i + 1];
                if (t >= a.T && t <= b.T)
                {
                    float k = (t - a.T) / Mathf.Max(0.0001f, b.T - a.T);
                    // teleports (capture, hiding) must not be smeared across the map
                    if ((b.P - a.P).sqrMagnitude > 9f) k = 1f;
                    pos = Vector3.Lerp(a.P, b.P, k);
                    yaw = Mathf.LerpAngle(a.Yaw * Mathf.Rad2Deg, b.Yaw * Mathf.Rad2Deg, k) * Mathf.Deg2Rad;
                    pitch = Mathf.Lerp(a.Pitch, b.Pitch, k);
                    return;
                }
            }
            var last = _s[_s.Count - 1];
            pos = last.P;
            yaw = last.Yaw;
            pitch = last.Pitch;
        }
    }

    /// <summary>"Der Hohle" – the entity. Purely visual; all behaviour is decided by the host.</summary>
    public sealed class EnemyView : MonoBehaviour
    {
        public readonly InterpBuffer Buffer = new InterpBuffer();
        public byte State;
        public bool Visible;
        public float Speed;
        public Vector3 Position => transform.position;
        public float VisibleAlpha { get; private set; }

        private Transform _model, _torso, _head, _armL, _armR, _legL, _legR;
        private Material _eyes;
        private ParticleSystem _smoke;
        private Renderer[] _renderers;
        private float _walk;
        private float _twitch;
        private float _vis;
        private bool _shown = true;

        public static EnemyView Create(Transform parent)
        {
            var go = new GameObject("DerHohle");
            go.transform.SetParent(parent, false);
            var v = go.AddComponent<EnemyView>();
            v.Build();
            return v;
        }

        private void Build()
        {
            var skin = Gfx.Lit("enemy_skin", new Color(0.32f, 0.3f, 0.29f), Gfx.RoughStone(), 2f, 0.35f);
            var cloth = Gfx.Lit("enemy_cloth", new Color(0.06f, 0.055f, 0.06f), Gfx.Fabric(), 3f, 0.02f);
            var hollow = Gfx.Lit("enemy_hollow", Color.black, null, 1f, 0f);
            _eyes = Gfx.GlowInstance("enemy_eyes", new Color(0.1f, 0.1f, 0.1f), new Color(0.6f, 0.55f, 0.5f));
            _model = new GameObject("model").transform;
            _model.SetParent(transform, false);

            _legL = Limb(_model, cloth, new Vector3(-0.11f, 1.05f, 0), 0.09f, 1.05f);
            _legR = Limb(_model, cloth, new Vector3(0.11f, 1.05f, 0), 0.09f, 1.05f);
            _torso = new GameObject("torso").transform;
            _torso.SetParent(_model, false);
            _torso.localPosition = new Vector3(0, 1.05f, 0);
            Shapes.Part(_torso, Shapes.CylinderMesh, cloth, new Vector3(0, 0.45f, 0), new Vector3(0.36f, 0.45f, 0.22f), default, "chest");
            Shapes.Part(_torso, Shapes.SphereMesh, skin, new Vector3(0, 0.86f, 0), new Vector3(0.44f, 0.12f, 0.2f), default, "shoulders");
            // ragged strips hanging from the torso
            for (int i = 0; i < 9; i++)
            {
                float a = i / 9f * Mathf.PI * 2f;
                Shapes.Part(_torso, Shapes.CubeMesh, cloth, new Vector3(Mathf.Cos(a) * 0.17f, -0.05f - (i % 3) * 0.08f, Mathf.Sin(a) * 0.11f),
                    new Vector3(0.07f, 0.55f + (i % 4) * 0.12f, 0.015f), new Vector3(0, -a * Mathf.Rad2Deg, (i % 2 == 0 ? 6 : -6)), "rag");
            }
            Shapes.Part(_torso, Shapes.CylinderMesh, skin, new Vector3(0, 1.0f, 0.02f), new Vector3(0.08f, 0.12f, 0.08f), default, "neck");
            _head = new GameObject("head").transform;
            _head.SetParent(_torso, false);
            _head.localPosition = new Vector3(0, 1.14f, 0.03f);
            Shapes.Part(_head, Shapes.SphereMesh, skin, new Vector3(0, 0.08f, 0), new Vector3(0.2f, 0.34f, 0.22f), default, "skull");
            Shapes.Part(_head, Shapes.SphereMesh, hollow, new Vector3(-0.05f, 0.12f, 0.085f), new Vector3(0.075f, 0.09f, 0.06f), default, "socketL");
            Shapes.Part(_head, Shapes.SphereMesh, hollow, new Vector3(0.05f, 0.12f, 0.085f), new Vector3(0.075f, 0.09f, 0.06f), default, "socketR");
            Shapes.Part(_head, Shapes.SphereMesh, _eyes, new Vector3(-0.05f, 0.12f, 0.11f), new Vector3(0.018f, 0.018f, 0.018f), default, "eyeL", false);
            Shapes.Part(_head, Shapes.SphereMesh, _eyes, new Vector3(0.05f, 0.12f, 0.11f), new Vector3(0.018f, 0.018f, 0.018f), default, "eyeR", false);
            Shapes.Part(_head, Shapes.SphereMesh, hollow, new Vector3(0, -0.04f, 0.09f), new Vector3(0.06f, 0.14f, 0.05f), default, "mouth");
            _armL = Limb(_torso, skin, new Vector3(-0.24f, 0.86f, 0), 0.06f, 1.15f, true);
            _armR = Limb(_torso, skin, new Vector3(0.24f, 0.86f, 0), 0.06f, 1.15f, true);

            // drifting dark haze
            var ps = new GameObject("haze").AddComponent<ParticleSystem>();
            ps.transform.SetParent(transform, false);
            ps.transform.localPosition = new Vector3(0, 0.3f, 0);
            var main = ps.main;
            main.startLifetime = 2.2f;
            main.startSpeed = 0.15f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.5f, 1.1f);
            main.startColor = new Color(0.02f, 0.02f, 0.025f, 0.55f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 80;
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
            vel.y = new ParticleSystem.MinMaxCurve(0.15f, 0.45f);
            vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.black, 0), new GradientColorKey(Color.black, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(0.6f, 0.3f), new GradientAlphaKey(0, 1) });
            col.color = g;
            var pr = ps.GetComponent<ParticleSystemRenderer>();
            pr.material = Gfx.Fade("enemy_haze", new Color(0.03f, 0.03f, 0.035f, 0.7f), Gfx.Smoke());
            _smoke = ps;
            _renderers = _model.GetComponentsInChildren<Renderer>();
        }

        private static Transform Limb(Transform parent, Material m, Vector3 pivot, float d, float len, bool fingers = false)
        {
            var t = new GameObject("limb").transform;
            t.SetParent(parent, false);
            t.localPosition = pivot;
            Shapes.Part(t, Shapes.CylinderMesh, m, new Vector3(0, -len / 2f, 0), new Vector3(d, len / 2f, d), default, "bone");
            if (fingers)
                for (int i = 0; i < 4; i++)
                    Shapes.Part(t, Shapes.CylinderMesh, m, new Vector3((i - 1.5f) * 0.018f, -len - 0.1f, 0.02f), new Vector3(0.012f, 0.11f, 0.012f), new Vector3(10, 0, (i - 1.5f) * 6), "finger");
            return t;
        }

        public void SetFromSnapshot(EnemySnap e, float serverTime)
        {
            State = e.State;
            Speed = e.Speed;
            Visible = e.Visible;
            Buffer.Add(serverTime, new Vector3(e.X, e.Y, e.Z), e.Yaw, 0);
        }

        public void Render(float renderTime, float dt)
        {
            if (!Buffer.Empty)
            {
                Buffer.Sample(renderTime, out var p, out float yaw, out _);
                transform.position = p;
                transform.rotation = Quaternion.Euler(0, yaw * Mathf.Rad2Deg, 0);
            }
            var st = (Core.Sim.EnemyState)State;
            bool hunting = st == Core.Sim.EnemyState.Hunt || st == Core.Sim.EnemyState.Attack;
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

            // animation
            float moveSpeed = Mathf.Clamp(Speed, 0f, 4f);
            _walk += dt * (1.2f + moveSpeed * 1.6f);
            float stride = Mathf.Clamp01(moveSpeed / 2f);
            float swing = Mathf.Sin(_walk) * 28f * stride;
            _legL.localRotation = Quaternion.Euler(swing, 0, 0);
            _legR.localRotation = Quaternion.Euler(-swing, 0, 0);
            float lean = hunting ? 24f : st == Core.Sim.EnemyState.Stunned ? 35f : st == Core.Sim.EnemyState.Search ? 8f : 2f;
            _torso.localRotation = Quaternion.Slerp(_torso.localRotation, Quaternion.Euler(lean, 0, Mathf.Sin(_walk * 0.5f) * 3f), dt * 4f);
            float armRaise = st == Core.Sim.EnemyState.Attack ? -95f : hunting ? -35f : st == Core.Sim.EnemyState.Stunned ? -150f : 0f;
            _armL.localRotation = Quaternion.Slerp(_armL.localRotation, Quaternion.Euler(armRaise - swing * 0.6f, 0, 8f), dt * 6f);
            _armR.localRotation = Quaternion.Slerp(_armR.localRotation, Quaternion.Euler(armRaise + swing * 0.6f, 0, -8f), dt * 6f);
            // unsettling head twitches
            _twitch -= dt;
            if (_twitch <= 0)
            {
                _twitch = Random.Range(0.4f, 2.5f);
                _head.localRotation = Quaternion.Euler(Random.Range(-10f, 15f), Random.Range(-25f, 25f), Random.Range(-35f, 35f) * (st == Core.Sim.EnemyState.Observe ? 1.2f : 0.5f));
            }
            Color eye = hunting ? new Color(1f, 0.12f, 0.06f) * 4f : st == Core.Sim.EnemyState.Observe ? new Color(0.9f, 0.85f, 0.75f) * 1.5f : new Color(0.5f, 0.45f, 0.4f);
            _eyes.SetColor("_EmissionColor", eye * _vis);
            if (st == Core.Sim.EnemyState.Stunned) _model.localPosition = new Vector3(Mathf.Sin(Time.time * 40f) * 0.03f, -0.3f, 0);
            else _model.localPosition = Vector3.Lerp(_model.localPosition, Vector3.zero, dt * 5f);
        }

        public void Puff()
        {
            if (_smoke != null) _smoke.Emit(40);
        }
    }

    /// <summary>A remote teammate.</summary>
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

        private Transform _body, _head, _torch;
        private Light _beam;
        private Light _captureGlow;
        private Renderer[] _renderers;
        private bool _shown = true;
        private float _crouch;
        private float _bob;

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

        private void Build()
        {
            var coat = Gfx.Lit("coat_" + Id, Color * 0.6f, Gfx.Fabric(), 2f, 0.05f);
            var dark = Gfx.Lit("trousers", new Color(0.1f, 0.1f, 0.11f), Gfx.Fabric(), 2f, 0.05f);
            var skin = Gfx.Lit("skin", new Color(0.72f, 0.56f, 0.46f), null, 1f, 0.3f);
            _body = new GameObject("body").transform;
            _body.SetParent(transform, false);
            Shapes.Cyl(_body, dark, new Vector3(-0.09f, 0, 0), 0.13f, 0.85f);
            Shapes.Cyl(_body, dark, new Vector3(0.09f, 0, 0), 0.13f, 0.85f);
            Shapes.Part(_body, Shapes.CylinderMesh, coat, new Vector3(0, 1.1f, 0), new Vector3(0.44f, 0.33f, 0.28f), default, "torso");
            Shapes.Part(_body, Shapes.CylinderMesh, coat, new Vector3(-0.27f, 1.1f, 0.05f), new Vector3(0.11f, 0.3f, 0.11f), new Vector3(-20, 0, 8), "armL");
            Shapes.Part(_body, Shapes.CylinderMesh, coat, new Vector3(0.27f, 1.15f, 0.12f), new Vector3(0.11f, 0.3f, 0.11f), new Vector3(-70, 0, -5), "armR");
            _head = new GameObject("head").transform;
            _head.SetParent(_body, false);
            _head.localPosition = new Vector3(0, 1.6f, 0);
            Shapes.Ball(_head, skin, Vector3.zero, 0.24f);
            Shapes.Part(_head, Shapes.CylinderMesh, coat, new Vector3(0, 0.1f, 0), new Vector3(0.26f, 0.04f, 0.26f), default, "cap");
            _torch = new GameObject("torch").transform;
            _torch.SetParent(_body, false);
            _torch.localPosition = new Vector3(0.28f, 1.25f, 0.35f);
            Shapes.Part(_torch, Shapes.CylinderMesh, Gfx.Lit("torch", new Color(0.15f, 0.15f, 0.15f), null, 1f, 0.6f), Vector3.zero, new Vector3(0.05f, 0.09f, 0.05f), new Vector3(90, 0, 0), "torchbody");
            var lg = new GameObject("beam");
            lg.transform.SetParent(_torch, false);
            lg.transform.localPosition = new Vector3(0, 0, 0.1f);
            _beam = lg.AddComponent<Light>();
            _beam.type = LightType.Spot;
            _beam.range = 14f;
            _beam.spotAngle = 50f;
            _beam.intensity = 1.6f;
            _beam.color = new Color(1f, 0.95f, 0.85f);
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
            _renderers = _body.GetComponentsInChildren<Renderer>();
        }

        public void Render(float renderTime, float dt)
        {
            if (!Buffer.Empty)
            {
                Buffer.Sample(renderTime, out var p, out float yaw, out float pitch);
                var prev = transform.position;
                transform.position = p;
                transform.rotation = Quaternion.Euler(0, yaw * Mathf.Rad2Deg, 0);
                Yaw = yaw;
                Pitch = pitch;
                _bob += (p - prev).magnitude * 6f;
            }
            bool show = !Gone;
            if (show != _shown)
            {
                foreach (var r in _renderers) r.enabled = show;
                _shown = show;
            }
            _beam.enabled = show && (Flags & PlayerFlags.Light) != 0;
            _crouch = Mathf.MoveTowards(_crouch, Crouched || Captured ? 1f : 0f, dt * 4f);
            _body.localScale = new Vector3(1f, Mathf.Lerp(1f, 0.62f, _crouch), 1f);
            _body.localPosition = new Vector3(0, Mathf.Abs(Mathf.Sin(_bob)) * 0.04f, 0);
            _head.localRotation = Quaternion.Euler(-Pitch * Mathf.Rad2Deg * 0.6f, 0, 0);
            _torch.localRotation = Quaternion.Euler(-Pitch * Mathf.Rad2Deg, 0, 0);
            _captureGlow.intensity = Captured ? 0.8f + Mathf.Sin(Time.time * 3f) * 0.4f : 0f;
        }
    }
}
