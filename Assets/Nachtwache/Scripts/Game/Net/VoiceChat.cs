using UnityEngine;

namespace Nachtwache.Game.Net
{
    /// <summary>
    /// Voice chat is PREPARED, not implemented: this is the seam where a real voice backend
    /// (e.g. Unity Vivox, Photon Voice, or an Opus codec over our own transport) plugs in.
    /// What already works: push-to-talk [V] measures the microphone level and reports it to the
    /// host (VoiceActivityMsg) – talking makes noise the entity can hear, which is the gameplay
    /// hook Pacify-like games rely on. Audio itself is NOT transmitted yet.
    /// </summary>
    public interface IVoiceChat
    {
        bool IsAvailable { get; }
        /// <summary>Current speaking level 0..1 of the local player.</summary>
        float LocalLevel { get; }
        void SetTransmitting(bool on);
        void Tick(float dt);
        /// <summary>Position updates for proximity voice (spatialised playback of teammates).</summary>
        void SetPeerPosition(int playerId, Vector3 position);
    }

    /// <summary>Microphone level meter only (no transmission).</summary>
    public sealed class MicrophoneActivity : IVoiceChat
    {
        private AudioClip _clip;
        private string _device;
        private bool _on;
        private readonly float[] _buf = new float[512];

        public bool IsAvailable => Microphone.devices != null && Microphone.devices.Length > 0;
        public float LocalLevel { get; private set; }

        public void SetTransmitting(bool on)
        {
            if (on == _on) return;
            _on = on;
            if (!IsAvailable) return;
            if (on)
            {
                _device = Microphone.devices[0];
                _clip = Microphone.Start(_device, true, 1, 16000);
            }
            else
            {
                Microphone.End(_device);
                _clip = null;
                LocalLevel = 0;
            }
        }

        public void Tick(float dt)
        {
            if (!_on || _clip == null) { LocalLevel = Mathf.MoveTowards(LocalLevel, 0, dt * 4f); return; }
            int pos = Microphone.GetPosition(_device) - _buf.Length;
            if (pos < 0) return;
            _clip.GetData(_buf, pos);
            float sum = 0;
            foreach (var s in _buf) sum += s * s;
            float rms = Mathf.Sqrt(sum / _buf.Length);
            LocalLevel = Mathf.Clamp01(rms * 8f);
        }

        public void SetPeerPosition(int playerId, Vector3 position) { }
    }
}
