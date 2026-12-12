using System.Collections.Generic;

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

}
