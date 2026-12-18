using System;
using System.Collections.Generic;
using Nachtwache.Core;
using Nachtwache.Core.Map;
using Nachtwache.Core.Net;
using UnityEngine;

namespace Nachtwache.Game.Net
{
    /// <summary>
    /// Voice chat seam. The game talks to this interface only, so another backend
    /// (Vivox, Photon Voice, Opus …) could replace <see cref="ProximityVoiceChat"/> later.
    /// </summary>
    public interface IVoiceChat
    {
        bool IsAvailable { get; }
        /// <summary>Current speaking level 0..1 of the local player (0 while not transmitting).</summary>
        float LocalLevel { get; }
        /// <summary>True while the local player's voice is being sent.</summary>
        bool Transmitting { get; }
        /// <summary>Microphone level 0..1 while capturing, whether sent or not (voice activation, meters).</summary>
        float InputLevel { get; }
        /// <summary>Encoded frames to send to the host as <see cref="VoiceUpMsg"/>.</summary>
        event Action<VoiceUpMsg> FrameReady;
        /// <summary>Open the microphone (or close it). While open, <see cref="SetTransmitting"/> decides what is sent.</summary>
        void SetCapture(bool on);
        void SetTransmitting(bool on);
        void Tick(float dt);
        /// <summary>A teammate's voice frame arrived.</summary>
        void Receive(VoiceDownMsg msg);
        /// <summary>Where a teammate's voice comes from; null plays them non-positional (lobby, spectators).</summary>
        void SetPeerAnchor(int playerId, Vector3? position);
        /// <summary>Map + listener for occlusion; null outside a match.</summary>
        void SetWorld(MapData map, Transform listener);
        bool IsSpeaking(int playerId);
        float Volume { get; set; }
        void Clear();
    }

    /// <summary>
    /// Proximity voice chat over the game's own connection: microphone → 16 kHz mono →
    /// IMA ADPCM frames of 40 ms (<see cref="VoiceCodec"/>) → host → teammates in range
    /// (the host filters by distance and life state) → a 3D AudioSource per teammate with
    /// wall/storey muffling. Talking still makes noise the entity can hear (VoiceActivityMsg).
    /// </summary>
    public sealed class ProximityVoiceChat : IVoiceChat
    {
        private const int Rate = GameConst.VoiceSampleRate;
        private const int FrameSamples = GameConst.VoiceFrameSamples;
        /// <summary>Keep sending this long after the key is released / the voice falls silent.</summary>
        private const float Hangover = 0.25f;

        private readonly Transform _root;
        private readonly Dictionary<int, VoicePeer> _peers = new Dictionary<int, VoicePeer>();

        private AudioClip _mic;
        private string _device;
        private int _micRate;
        private int _readPos;
        private float[] _chunk = new float[4096];
        private readonly float[] _frame = new float[FrameSamples];
        private int _frameFill;
        private double _resamplePos;
        private float _lastSample;
        private bool _wantTx;
        private float _txHold;
        private int _seq;
        private float _levelPeak;
        private MapData _map;
        private Transform _listener;

        public ProximityVoiceChat(Transform root)
        {
            _root = root;
        }

        public bool IsAvailable => Microphone.devices != null && Microphone.devices.Length > 0;
        public float LocalLevel { get; private set; }
        public bool Transmitting { get; private set; }
        public float InputLevel { get; private set; }
        public float Volume { get; set; } = 1f;
        public event Action<VoiceUpMsg> FrameReady;

        // ------------------------------------------------------------------ capture
        public void SetCapture(bool on)
        {
            if (on == (_mic != null)) return;
            if (on)
            {
                if (!IsAvailable) return;
                _device = Microphone.devices[0];
                Microphone.GetDeviceCaps(_device, out int min, out int max);
                _micRate = min == 0 && max == 0 ? Rate : Mathf.Clamp(Rate, min, max);
                try
                {
                    _mic = Microphone.Start(_device, true, 1, _micRate);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[Voice] Mikrofon konnte nicht geöffnet werden: " + ex.Message);
                    _mic = null;
                }
                if (_mic == null) return;
                _micRate = _mic.frequency;
                _readPos = 0;
                _frameFill = 0;
                _resamplePos = 0;
                Log.Info($"[Voice] Mikrofon \"{_device}\" geöffnet ({_micRate} Hz)");
            }
            else
            {
                if (Microphone.IsRecording(_device)) Microphone.End(_device);
                _mic = null;
                Transmitting = false;
                LocalLevel = 0;
                InputLevel = 0;
            }
        }

        public void SetTransmitting(bool on) => _wantTx = on;

        public void Tick(float dt)
        {
            if (_wantTx) _txHold = Hangover;
            else _txHold = Mathf.Max(0, _txHold - dt);
            Transmitting = _mic != null && _txHold > 0;
            ReadMicrophone();
            LocalLevel = Transmitting ? Mathf.Max(_levelPeak, Mathf.MoveTowards(LocalLevel, 0, dt * 2f)) : 0f;
            _levelPeak = 0;
            UpdatePeers(dt);
        }

        private void ReadMicrophone()
        {
            if (_mic == null) return;
            int pos = Microphone.GetPosition(_device);
            if (pos < 0) return;
            int total = _mic.samples;
            int available = (pos - _readPos + total) % total;
            if (available <= 0) return;
            if (_chunk.Length < available) _chunk = new float[available];
            // GetData wraps around the end of a looping microphone clip
            if (!_mic.GetData(_chunk, _readPos)) return;
            _readPos = pos;
            // resample to 16 kHz (linear) and cut into frames
            double step = _micRate / (double)Rate;
            for (int i = 0; i < available; i++)
            {
                float cur = _chunk[i];
                while (_resamplePos < 1.0)
                {
                    float t = (float)_resamplePos;
                    PushSample(_lastSample + (cur - _lastSample) * t);
                    _resamplePos += step;
                }
                _resamplePos -= 1.0;
                _lastSample = cur;
            }
        }

        private void PushSample(float s)
        {
            _frame[_frameFill++] = s;
            if (_frameFill < FrameSamples) return;
            _frameFill = 0;
            float sum = 0;
            for (int i = 0; i < FrameSamples; i++) sum += _frame[i] * _frame[i];
            float level = Mathf.Clamp01(Mathf.Sqrt(sum / FrameSamples) * 8f);
            InputLevel = level;
            if (!Transmitting) return;
            _levelPeak = Mathf.Max(_levelPeak, level);
            FrameReady?.Invoke(new VoiceUpMsg { Seq = ++_seq, Data = VoiceCodec.Encode(_frame, 0, FrameSamples) });
        }

        // ------------------------------------------------------------------ playback
        public void Receive(VoiceDownMsg msg)
        {
            if (msg?.Data == null) return;
            if (!_peers.TryGetValue(msg.Speaker, out var peer))
            {
                peer = VoicePeer.Create(msg.Speaker, _root);
                _peers[msg.Speaker] = peer;
            }
            peer.Push(msg.Seq, msg.Data);
        }

        public void SetPeerAnchor(int playerId, Vector3? position)
        {
            if (_peers.TryGetValue(playerId, out var peer)) peer.Anchor = position;
        }

        public void SetWorld(MapData map, Transform listener)
        {
            _map = map;
            _listener = listener;
        }

        public bool IsSpeaking(int playerId) => _peers.TryGetValue(playerId, out var p) && p.Speaking;

        private void UpdatePeers(float dt)
        {
            foreach (var p in _peers.Values) p.Tick(dt, _map, _listener, Volume);
        }

        public void Clear()
        {
            foreach (var p in _peers.Values)
                if (p != null) UnityEngine.Object.Destroy(p.gameObject);
            _peers.Clear();
            _map = null;
            _listener = null;
        }
    }

    /// <summary>
    /// Plays one teammate's voice: a small jitter buffer feeding a streamed AudioClip, placed at
    /// the teammate's head and muffled by walls / other storeys like the game's sound effects.
    /// </summary>
    public sealed class VoicePeer : MonoBehaviour
    {
        private const int Rate = GameConst.VoiceSampleRate;
        private const int Capacity = Rate * 2;
        /// <summary>Start playing once this much audio is buffered (jitter protection).</summary>
        private const int StartThreshold = GameConst.VoiceFrameSamples * 3;
        /// <summary>Drop old audio beyond this to keep latency low.</summary>
        private const int MaxBuffered = Rate / 2;

        public int PlayerId;
        public Vector3? Anchor;
        public bool Speaking => Time.unscaledTime - _lastFrameAt < 0.3f;

        private readonly float[] _ring = new float[Capacity];
        private readonly float[] _decode = new float[GameConst.MaxVoiceFrameBytes * 2];
        private readonly object _lock = new object();
        private int _read, _write, _count;
        private bool _buffering = true;
        private float _gain = 1f;
        private int _lastSeq;
        private float _lastFrameAt = -10f;
        private AudioSource _src;
        private AudioLowPassFilter _lp;
        private float _recheck;
        private float _occlusionVolume = 1f;

        public static VoicePeer Create(int playerId, Transform parent)
        {
            var go = new GameObject("voice_" + playerId);
            go.transform.SetParent(parent, false);
            var peer = go.AddComponent<VoicePeer>();
            peer.PlayerId = playerId;
            peer.Setup();
            return peer;
        }

        private void Setup()
        {
            _src = gameObject.AddComponent<AudioSource>();
            _src.playOnAwake = false;
            _src.loop = true;
            _src.dopplerLevel = 0f;
            _src.rolloffMode = AudioRolloffMode.Linear;
            _src.minDistance = 1.5f;
            _src.maxDistance = GameConst.VoiceRange;
            _src.spread = 30f;
            _src.clip = AudioClip.Create("voice_" + PlayerId, Rate, 1, Rate, true, OnAudioRead);
            _lp = gameObject.AddComponent<AudioLowPassFilter>();
            _lp.cutoffFrequency = 22000f;
            _src.Play();
        }

        /// <summary>Decode a frame into the jitter buffer (main thread).</summary>
        public void Push(int seq, byte[] data)
        {
            // stale or duplicate (sequence restarts when the speaker reconnects)
            if (seq <= _lastSeq && _lastSeq - seq < 1000) return;
            _lastSeq = seq;
            int n = VoiceCodec.Decode(data, _decode);
            if (n == 0) return;
            _lastFrameAt = Time.unscaledTime;
            lock (_lock)
            {
                for (int i = 0; i < n; i++)
                {
                    _ring[_write] = _decode[i];
                    _write = (_write + 1) % Capacity;
                    if (_count < Capacity) _count++;
                    else _read = (_read + 1) % Capacity;
                }
                if (_count > MaxBuffered)
                {
                    int drop = _count - StartThreshold;
                    _read = (_read + drop) % Capacity;
                    _count -= drop;
                }
            }
        }

        /// <summary>Audio thread: fill the streamed clip from the jitter buffer.</summary>
        private void OnAudioRead(float[] data)
        {
            lock (_lock)
            {
                if (_buffering && _count >= StartThreshold) _buffering = false;
                float g = _gain;
                for (int i = 0; i < data.Length; i++)
                {
                    if (_buffering || _count == 0)
                    {
                        if (_count == 0) _buffering = true;
                        data[i] = 0f;
                        continue;
                    }
                    data[i] = Mathf.Clamp(_ring[_read] * g, -1f, 1f);
                    _read = (_read + 1) % Capacity;
                    _count--;
                }
            }
        }

        public void Tick(float dt, MapData map, Transform listener, float volume)
        {
            _gain = Mathf.Clamp(volume, 0f, 2f) * 1.6f; // ADPCM speech sits quiet next to the effects
            bool spatial = Anchor.HasValue && listener != null;
            if (spatial) transform.position = Anchor.Value;
            _src.spatialBlend = spatial ? 1f : 0f;
            _recheck -= dt;
            if (_recheck <= 0)
            {
                _recheck = 0.15f;
                float cutoff = 22000f;
                _occlusionVolume = 1f;
                if (spatial && map != null)
                {
                    var lp = listener.position;
                    var sp = transform.position;
                    int ls = GameConst.StoreyFromY(lp.y - 1.2f);
                    int ss = GameConst.StoreyFromY(sp.y - 1.2f);
                    if (ls != ss) { cutoff = 700f; _occlusionVolume = 0.6f; }
                    else if (!map.LineOfSight(ls, lp.x, lp.z, sp.x, sp.z)) { cutoff = 1800f; _occlusionVolume = 0.85f; }
                }
                _lp.cutoffFrequency = cutoff;
            }
            _src.volume = _occlusionVolume;
            if (!_src.isPlaying) _src.Play();
        }

        private void OnDestroy()
        {
            if (_src != null && _src.clip != null) Destroy(_src.clip);
        }
    }
}
