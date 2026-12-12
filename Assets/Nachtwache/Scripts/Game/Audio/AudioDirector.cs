using System.Collections.Generic;
using Nachtwache.Core;
using Nachtwache.Core.Map;
using UnityEngine;

namespace Nachtwache.Game.Audio
{
    /// <summary>
    /// Plays 3D one-shots from a pool (with simple wall/storey occlusion via a low-pass filter),
    /// manages reverb per storey and mixes the dynamic music layers
    /// (drone → tension → hunt, heartbeat, ritual chant).
    /// </summary>
    public sealed class AudioDirector : MonoBehaviour
    {
        private sealed class Voice
        {
            public AudioSource Src;
            public AudioLowPassFilter Lp;
            public int Storey;
            public float BaseVolume;
            public float Recheck;
        }

        public MapData Map;
        public Transform Listener;
        public float SfxVolume = 1f, MusicVolume = 0.7f;

        private readonly List<Voice> _pool = new List<Voice>();
        private AudioSource _drone, _wind, _tension, _hunt, _heart, _chant2D;
        private float _tDrone = 1f, _tWind = 0.4f, _tTension, _tHunt, _tHeart, _tChant;
        private AudioReverbZone _reverb;
        private int _reverbStorey = -99;

        public void Init(MapData map, Transform listener, float sfx, float music)
        {
            Map = map;
            Listener = listener;
            SfxVolume = sfx;
            MusicVolume = music;
            SoundBank.Build();
            for (int i = 0; i < 24; i++)
            {
                var go = new GameObject("sfx_" + i);
                go.transform.SetParent(transform, false);
                var src = go.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.spatialBlend = 1f;
                src.rolloffMode = AudioRolloffMode.Linear;
                src.dopplerLevel = 0f;
                src.spread = 40f;
                var lp = go.AddComponent<AudioLowPassFilter>();
                lp.cutoffFrequency = 22000f;
                _pool.Add(new Voice { Src = src, Lp = lp });
            }
            _drone = Loop2D("drone");
            _wind = Loop2D("wind");
            _tension = Loop2D("tension");
            _hunt = Loop2D("hunt");
            _heart = Loop2D("heartbeat");
            _chant2D = Loop2D("chant");
            _reverb = listener.gameObject.AddComponent<AudioReverbZone>();
            _reverb.minDistance = 50f;
            _reverb.maxDistance = 60f;
        }

        private AudioSource Loop2D(string clip)
        {
            var go = new GameObject("music_" + clip);
            go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>();
            s.clip = SoundBank.Get(clip);
            s.loop = true;
            s.spatialBlend = 0f;
            s.volume = 0f;
            s.playOnAwake = false;
            if (s.clip != null) s.Play();
            return s;
        }

        /// <summary>A looping 3D source attached to an object (enemy breath, ritual chant …).</summary>
        public AudioSource AttachLoop(string clip, Transform parent, float maxDistance)
        {
            var go = new GameObject("loop_" + clip);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.up * 1.6f;
            var s = go.AddComponent<AudioSource>();
            s.clip = SoundBank.Get(clip);
            s.loop = true;
            s.spatialBlend = 1f;
            s.rolloffMode = AudioRolloffMode.Linear;
            s.maxDistance = maxDistance;
            s.minDistance = 1f;
            s.dopplerLevel = 0f;
            s.volume = 0f;
            if (s.clip != null) s.Play();
            return s;
        }

        // ------------------------------------------------------------------ one-shots
        public void PlayAt(string clip, Vector3 pos, float volume = 1f, float pitch = 1f, float maxDistance = 25f)
        {
            var c = SoundBank.Get(clip);
            if (c == null) return;
            var v = FreeVoice();
            v.Src.transform.position = pos;
            v.Src.clip = c;
            v.Src.spatialBlend = 1f;
            v.Src.maxDistance = maxDistance;
            v.Src.minDistance = Mathf.Min(1.5f, maxDistance * 0.1f);
            v.Src.pitch = pitch * Random.Range(0.95f, 1.05f);
            v.BaseVolume = volume;
            v.Storey = GameConst.StoreyFromY(pos.y - 0.6f);
            v.Recheck = 0f;
            UpdateOcclusion(v);
            v.Src.Play();
        }

        public void Play2D(string clip, float volume = 1f, float pitch = 1f)
        {
            var c = SoundBank.Get(clip);
            if (c == null) return;
            var v = FreeVoice();
            v.Src.clip = c;
            v.Src.spatialBlend = 0f;
            v.Src.pitch = pitch;
            v.BaseVolume = volume;
            v.Storey = int.MinValue;
            v.Lp.cutoffFrequency = 22000f;
            v.Src.volume = volume * SfxVolume;
            v.Src.Play();
        }

        private Voice FreeVoice()
        {
            Voice oldest = _pool[0];
            float best = -1;
            foreach (var v in _pool)
            {
                if (!v.Src.isPlaying) return v;
                float progress = v.Src.clip != null ? v.Src.time / Mathf.Max(0.01f, v.Src.clip.length) : 1f;
                if (progress > best) { best = progress; oldest = v; }
            }
            oldest.Src.Stop();
            return oldest;
        }

        private int ListenerStorey => Listener != null ? GameConst.StoreyFromY(Listener.position.y - 1.2f) : 1;

        private void UpdateOcclusion(Voice v)
        {
            if (v.Storey == int.MinValue || Listener == null || Map == null)
            {
                v.Src.volume = v.BaseVolume * SfxVolume;
                return;
            }
            var lp = Listener.position;
            var sp = v.Src.transform.position;
            int ls = ListenerStorey;
            float cutoff = 22000f, vol = 1f;
            if (ls != v.Storey)
            {
                cutoff = 650f;
                vol = 0.55f;
            }
            else if (!Map.LineOfSight(ls, lp.x, lp.z, sp.x, sp.z))
            {
                cutoff = 1500f;
                vol = 0.8f;
            }
            v.Lp.cutoffFrequency = cutoff;
            v.Src.volume = v.BaseVolume * vol * SfxVolume;
        }

        // ------------------------------------------------------------------ music
        /// <summary>Target levels 0..1 for each music layer – mixed smoothly every frame.</summary>
        public void SetMood(float tension, float hunt, float heart, float chant)
        {
            _tTension = tension;
            _tHunt = hunt;
            _tHeart = heart;
            _tChant = chant;
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            foreach (var v in _pool)
            {
                if (!v.Src.isPlaying || v.Storey == int.MinValue) continue;
                v.Recheck -= dt;
                if (v.Recheck <= 0)
                {
                    v.Recheck = 0.15f;
                    UpdateOcclusion(v);
                }
            }
            float m = MusicVolume;
            Mix(_drone, _tDrone * 0.55f * m * (1f - _tHunt * 0.5f), dt, 0.5f);
            Mix(_wind, _tWind * 0.35f * m * (ListenerStorey == 0 ? 0.3f : 1f), dt, 0.5f);
            Mix(_tension, _tTension * 0.45f * m, dt, 0.35f);
            Mix(_hunt, _tHunt * 0.7f * m, dt, 1.5f);
            Mix(_heart, _tHeart * 0.9f * SfxVolume, dt, 1f);
            Mix(_chant2D, _tChant * 0.4f * m, dt, 0.4f);
            if (_heart != null) _heart.pitch = 0.9f + _tHeart * 0.5f;

            int ls = ListenerStorey;
            if (_reverb != null && ls != _reverbStorey)
            {
                _reverbStorey = ls;
                _reverb.reverbPreset = ls == 0 ? AudioReverbPreset.StoneCorridor : ls == 2 ? AudioReverbPreset.Room : AudioReverbPreset.Hallway;
            }
        }

        private static void Mix(AudioSource s, float target, float dt, float speed)
        {
            if (s == null) return;
            s.volume = Mathf.MoveTowards(s.volume, target, dt * speed);
        }

        public void StopAll()
        {
            foreach (var v in _pool) v.Src.Stop();
            SetMood(0, 0, 0, 0);
        }
    }
}
