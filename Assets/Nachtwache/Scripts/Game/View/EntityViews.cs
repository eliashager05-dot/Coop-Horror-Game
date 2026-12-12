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
