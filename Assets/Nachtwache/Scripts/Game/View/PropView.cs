using Nachtwache.Core;
using Nachtwache.Core.Map;
using UnityEngine;

namespace Nachtwache.Game.View
{
    /// <summary>Runtime state/animation of a prop (levers, chest lid, altar sockets, wardrobe doors, rocking chair …).</summary>
    public sealed class PropView : MonoBehaviour
    {
        public Prop Prop;
        public Transform Handle, Lid, Pendulum, Rocker, DoorL, DoorR;
        public GameObject[] Sockets;
        public Material Glow;
        public float InteractHeight = 1f;
        public Vector3 InteractOffset;

        private float _leverT, _leverTarget;
        private float _lidT, _lidTarget;
        private float _rockAmp;
        private float _wardrobeOpen;
        private float _glowTarget, _glowNow;
        private Color _glowColor = new Color(1f, 0.6f, 0.2f);
        private float _shake;

        public Vector3 InteractPoint => transform.TransformPoint(InteractOffset) + Vector3.up * InteractHeight;

        public void SetLever(bool down, bool instant = false)
        {
            _leverTarget = down ? 1f : 0f;
            if (instant) _leverT = _leverTarget;
        }

        public void SetChest(bool open) => _lidTarget = open ? 1f : 0f;
        public void Rock(float amount = 18f) => _rockAmp = Mathf.Max(_rockAmp, amount);
        public void OpenWardrobe(float seconds = 1.2f) => _wardrobeOpen = seconds;
        public void Shake() => _shake = 0.6f;

        public void SetGlow(float intensity, Color color)
        {
            _glowTarget = intensity;
            _glowColor = color;
        }

        public void SetAltar(int placed, bool active, bool done)
        {
            if (Sockets != null)
                for (int i = 0; i < Sockets.Length; i++)
                    if (Sockets[i] != null) Sockets[i].SetActive(i < placed);
            SetGlow(done ? 0.3f : active ? 2.2f : placed * 0.25f, active ? new Color(1f, 0.1f, 0.05f) : new Color(0.8f, 0.3f, 0.1f));
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (Handle != null)
            {
                _leverT = Mathf.MoveTowards(_leverT, _leverTarget, dt * 4f);
                Handle.localRotation = Quaternion.Euler(Mathf.Lerp(-35f, 35f, _leverT), 0, 0);
            }
            if (Lid != null)
            {
                _lidT = Mathf.MoveTowards(_lidT, _lidTarget, dt * 1.2f);
                Lid.localRotation = Quaternion.Euler(-_lidT * 100f, 0, 0);
            }
            if (Pendulum != null) Pendulum.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(Time.time * Mathf.PI) * 9f);
            if (Rocker != null)
            {
                _rockAmp = Mathf.MoveTowards(_rockAmp, 0f, dt * 2.5f);
                Rocker.localRotation = Quaternion.Euler(Mathf.Sin(Time.time * 3.2f) * _rockAmp, 0, 0);
            }
            if (DoorL != null && DoorR != null)
            {
                _wardrobeOpen -= dt;
                float a = _wardrobeOpen > 0 ? 70f : 0f;
                float wob = _shake > 0 ? Mathf.Sin(Time.time * 50f) * 4f * _shake : 0f;
                DoorL.localRotation = Quaternion.Slerp(DoorL.localRotation, Quaternion.Euler(0, -a - wob, 0), dt * 8f);
                DoorR.localRotation = Quaternion.Slerp(DoorR.localRotation, Quaternion.Euler(0, a + wob, 0), dt * 8f);
            }
            if (_shake > 0) _shake -= dt;
            if (Glow != null && Mathf.Abs(_glowNow - _glowTarget) > 0.001f)
            {
                _glowNow = Mathf.MoveTowards(_glowNow, _glowTarget, dt * 1.5f);
                Gfx.SetEmission(Glow, _glowColor * _glowNow);
            }
        }
    }
}
