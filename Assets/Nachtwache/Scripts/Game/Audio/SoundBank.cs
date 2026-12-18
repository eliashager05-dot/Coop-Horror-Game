using System;
using System.Collections.Generic;
using UnityEngine;

namespace Nachtwache.Game.Audio
{
    /// <summary>
    /// All sound effects and music layers are synthesized at startup (no audio files needed).
    /// Simple building blocks: noise, oscillators, one-pole filters, envelopes and a feedback
    /// delay for "room" tails. The sounds are deliberately dry/dark – Unity's reverb zone adds space.
    /// </summary>
    public static class SoundBank
    {
        public const int Rate = 22050;
        private static readonly Dictionary<string, AudioClip[]> Clips = new Dictionary<string, AudioClip[]>();
        private static System.Random _rnd = new System.Random(1234);
        public static bool Ready { get; private set; }

        public static AudioClip Get(string name)
        {
            if (!Ready) Build();
            if (!Clips.TryGetValue(name, out var arr) || arr.Length == 0) return null;
            return arr[UnityEngine.Random.Range(0, arr.Length)];
        }

        // ------------------------------------------------------------------ dsp helpers
        private static float Noise() => (float)(_rnd.NextDouble() * 2.0 - 1.0);

        private sealed class OnePole
        {
            private float _y;
            private readonly float _a;
            public OnePole(float cutoff) { _a = Mathf.Exp(-2f * Mathf.PI * cutoff / Rate); }
            public float Low(float x) { _y = x * (1 - _a) + _y * _a; return _y; }
            public float High(float x) { _y = x * (1 - _a) + _y * _a; return x - _y; }
        }

        /// <summary>Simple resonant band-pass (state variable filter).</summary>
        private sealed class Svf
        {
            private float _low, _band;
            private float _f, _q;
            public Svf(float freq, float q) { Set(freq, q); }
            public void Set(float freq, float q) { _f = 2f * Mathf.Sin(Mathf.PI * Mathf.Min(freq, Rate * 0.2f) / Rate); _q = 1f / Mathf.Max(0.5f, q); }
            public float Band(float x)
            {
                _low += _f * _band;
                float high = x - _low - _q * _band;
                _band += _f * high;
                return _band;
            }
            public float LowOut => _low;
        }

        private static float Env(float t, float attack, float decay) => t < attack ? t / attack : Mathf.Exp(-(t - attack) / decay);

        private static float[] Buf(float seconds) => new float[Mathf.Max(1, (int)(seconds * Rate))];

        private static void Echo(float[] b, float delaySec, float feedback, float mix)
        {
            int d = (int)(delaySec * Rate);
            if (d <= 0 || d >= b.Length) return;
            var wet = new float[b.Length];
            for (int i = d; i < b.Length; i++) wet[i] = b[i - d] + wet[i - d] * feedback;
            for (int i = 0; i < b.Length; i++) b[i] += wet[i] * mix;
        }

        private static void Normalize(float[] b, float peak = 0.9f)
        {
            float m = 0.0001f;
            for (int i = 0; i < b.Length; i++)
            {
                if (float.IsNaN(b[i]) || float.IsInfinity(b[i])) b[i] = 0f;
                m = Mathf.Max(m, Mathf.Abs(b[i]));
            }
            float k = peak / m;
            for (int i = 0; i < b.Length; i++) b[i] *= k;
        }

        private static void FadeEdges(float[] b, float sec = 0.01f)
        {
            int n = Mathf.Min(b.Length / 2, (int)(sec * Rate));
            for (int i = 0; i < n; i++)
            {
                float k = (float)i / n;
                b[i] *= k;
                b[b.Length - 1 - i] *= k;
            }
        }

        /// <summary>Make a loop seamless by cross-fading its tail into its head.</summary>
        private static float[] LoopXfade(float[] b, float sec)
        {
            int n = (int)(sec * Rate);
            var o = new float[b.Length - n];
            Array.Copy(b, o, o.Length);
            for (int i = 0; i < n; i++)
            {
                float k = (float)i / n;
                o[i] = b[i] * k + b[o.Length + i] * (1 - k);
            }
            return o;
        }

        private static AudioClip ToClip(string name, float[] data, float peak = 0.9f, bool fade = true)
        {
            Normalize(data, peak);
            if (fade) FadeEdges(data);
            var c = AudioClip.Create(name, data.Length, 1, Rate, false);
            c.SetData(data, 0);
            return c;
        }

        private static void Add(string name, params AudioClip[] clips) => Clips[name] = clips;

        // ------------------------------------------------------------------ build
        public static void Build()
        {
            if (Ready) return;
            Ready = true;
            float t0 = Time.realtimeSinceStartup;
            try
            {
                Add("step_wood", Step(0, 1), Step(0, 2), Step(0, 3), Step(0, 4));
                Add("step_stone", Step(1, 5), Step(1, 6), Step(1, 7));
                Add("creak", Creak(1, 0.9f), Creak(2, 1.2f), Creak(3, 0.7f));
                Add("door_close", DoorClose(false));
                Add("slam", DoorClose(true));
                Add("rattle", Rattle());
                Add("unlock", Unlock());
                Add("pickup", Chime(new[] { 880f, 1320f }, 0.6f, "pickup"));
                Add("drop", Thud(0.35f, 90f, "drop"));
                Add("whisper", Whisper(1), Whisper(2), Whisper(3));
                Add("breath", Breath());
                Add("heartbeat", Heartbeat());
                Add("scream", Scream(1, 2.8f, false), Scream(2, 2.4f, false));
                Add("hunt_scream", Scream(3, 1.8f, true));
                Add("knock", Knock());
                Add("musicbox", MusicBox());
                Add("clock", ClockChime());
                Add("rocking", Rocking());
                Add("objectfall", ObjectFall());
                Add("lightsout", LightsOut());
                Add("drone", Drone());
                Add("tension", Tension());
                Add("hunt", HuntLoop());
                Add("stinger", Stinger());
                Add("enemy_step", EnemyStep(1), EnemyStep(2));
                Add("enemy_breath", EnemyBreath());
                Add("hunt_end", HuntEnd());
                Add("salt", Salt());
                Add("lever", Lever());
                Add("power", Power());
                Add("chant", Chant());
                Add("bell", Bell(110f, 4f, "bell"));
                Add("capture", Capture());
                Add("victory", Victory());
                Add("battery", Battery());
                Add("click", Click());
                Add("chest", Creak(9, 1.6f));
                Add("fragment", Bell(220f, 3f, "fragment"));
                Add("grind", Grind());
                Add("wardrobe", Creak(11, 0.5f));
                Add("footsteps_far", FarSteps());
                Add("wind", Wind());
                Add("doll_scrape", DollScrape(1), DollScrape(2), DollScrape(3));
                Add("doll_crack", DollCrack(1), DollCrack(2));
                Add("catch_hit", CatchHit());
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
            }
            Debug.Log($"[Audio] {Clips.Count} Klänge synthetisiert in {(Time.realtimeSinceStartup - t0) * 1000f:0} ms");
        }

        // ------------------------------------------------------------------ recipes
        private static AudioClip Step(int surface, int seed)
        {
            _rnd = new System.Random(seed * 77);
            var b = Buf(0.28f);
            var lp = new OnePole(surface == 0 ? 420f : 1600f);
            var lp2 = new OnePole(180f);
            float creakF = 300f + seed * 40f;
            bool creak = surface == 0 && seed % 2 == 0;
            for (int i = 0; i < b.Length; i++)
            {
                float t = (float)i / Rate;
                float n = Noise();
                float body = lp.Low(n) * Env(t, 0.004f, surface == 0 ? 0.04f : 0.025f);
                float thump = lp2.Low(n) * Env(t, 0.002f, 0.06f) * 2f;
                float grit = surface == 1 ? n * Env(t, 0.001f, 0.012f) * 0.25f : 0f;
                float cr = creak ? Mathf.Sin(2 * Mathf.PI * creakF * t * (1 + 0.1f * Mathf.Sin(t * 40))) * Env(t - 0.05f, 0.03f, 0.06f) * (t > 0.05f ? 0.08f : 0) : 0;
                b[i] = body + thump + grit + cr;
            }
            return ToClip("step", b, 0.7f);
        }

        private static AudioClip Creak(int seed, float len)
        {
            _rnd = new System.Random(seed * 31);
            var b = Buf(len);
            var bp = new Svf(700f, 6f);
            float phase = 0;
            float f0 = 90f + seed * 7f;
            for (int i = 0; i < b.Length; i++)
            {
                float t = (float)i / Rate;
                float k = t / len;
                float f = f0 * (1f + 0.6f * Mathf.Sin(k * Mathf.PI * (1.5f + seed % 3)) + 0.15f * Mathf.PerlinNoise(t * 12f, seed));
                phase += f / Rate;
                // stick-slip: impulse train with jittery spacing
                float saw = (phase % 1f) < 0.08f ? 1f : -0.05f;
                bp.Set(500f + 900f * Mathf.PerlinNoise(t * 3f, seed + 9), 8f);
                float env = Mathf.Sin(Mathf.PI * Mathf.Clamp01(k)) * (0.6f + 0.4f * Mathf.PerlinNoise(t * 20f, seed));
                b[i] = bp.Band(saw + Noise() * 0.1f) * env;
            }
            return ToClip("creak", b, 0.6f);
        }

        private static AudioClip DoorClose(bool slam)
        {
            _rnd = new System.Random(slam ? 3 : 4);
            var b = Buf(slam ? 1.4f : 0.6f);
            var lp = new OnePole(slam ? 300f : 500f);
            var lp2 = new OnePole(90f);
            for (int i = 0; i < b.Length; i++)
            {
                float t = (float)i / Rate;
                float n = Noise();
                b[i] = lp.Low(n) * Env(t, 0.002f, slam ? 0.12f : 0.05f) * 1.5f + lp2.Low(n) * Env(t, 0.003f, slam ? 0.3f : 0.1f) * 4f
                       + n * Env(t, 0.001f, 0.01f) * 0.3f;
            }
            if (slam) Echo(b, 0.11f, 0.45f, 0.5f);
            return ToClip(slam ? "slam" : "door_close", b, slam ? 1f : 0.7f);
        }

        private static AudioClip Rattle()
        {
            _rnd = new System.Random(5);
            var b = Buf(0.9f);
            var bp = new Svf(1800f, 5f);
            for (int k = 0; k < 7; k++)
            {
                int start = (int)((0.04f + k * 0.11f + (float)_rnd.NextDouble() * 0.03f) * Rate);
                for (int i = 0; i < 2500 && start + i < b.Length; i++)
                {
                    float t = (float)i / Rate;
                    b[start + i] += (Noise() * 0.6f + Mathf.Sin(2 * Mathf.PI * (2400f + k * 50f) * t) * 0.5f) * Env(t, 0.001f, 0.015f);
                }
            }
            for (int i = 0; i < b.Length; i++) b[i] = bp.Band(b[i]) + b[i] * 0.3f;
            return ToClip("rattle", b, 0.7f);
        }

        private static AudioClip Unlock()
        {
            _rnd = new System.Random(6);
            var b = Buf(0.5f);
            foreach (var (at, f) in new[] { (0.02f, 3200f), (0.18f, 2100f), (0.22f, 900f) })
            {
                int s0 = (int)(at * Rate);
                for (int i = 0; i < 3000 && s0 + i < b.Length; i++)
                {
                    float t = (float)i / Rate;
                    b[s0 + i] += (Mathf.Sin(2 * Mathf.PI * f * t) + Noise() * 0.5f) * Env(t, 0.0005f, 0.012f);
                }
            }
            return ToClip("unlock", b, 0.7f);
        }

        private static AudioClip Chime(float[] freqs, float len, string name)
        {
            var b = Buf(len);
            for (int i = 0; i < b.Length; i++)
            {
                float t = (float)i / Rate;
                float s = 0;
                for (int k = 0; k < freqs.Length; k++) s += Mathf.Sin(2 * Mathf.PI * freqs[k] * t) * Env(t - k * 0.07f, 0.005f, 0.25f) * (t > k * 0.07f ? 1 : 0);
                b[i] = s;
            }
            return ToClip(name, b, 0.4f);
        }

        private static AudioClip Thud(float len, float cutoff, string name)
        {
            _rnd = new System.Random(name.Length);
            var b = Buf(len);
            var lp = new OnePole(cutoff);
            for (int i = 0; i < b.Length; i++)
            {
                float t = (float)i / Rate;
                b[i] = lp.Low(Noise()) * Env(t, 0.002f, 0.07f) + Noise() * Env(t, 0.001f, 0.006f) * 0.1f;
            }
            return ToClip(name, b, 0.8f);
        }

        private static AudioClip Whisper(int seed)
        {
            _rnd = new System.Random(seed * 101);
            float len = 1.6f + seed * 0.3f;
            var b = Buf(len);
            var f1 = new Svf(800f, 4f);
            var f2 = new Svf(2400f, 6f);
            var hp = new OnePole(900f);
            for (int i = 0; i < b.Length; i++)
            {
                float t = (float)i / Rate;
                float syl = Mathf.PerlinNoise(t * 7f, seed * 3.1f);
                float amp = Mathf.Clamp01((syl - 0.35f) * 2.5f) * Mathf.Sin(Mathf.PI * t / len);
                f1.Set(500f + 900f * Mathf.PerlinNoise(t * 5f, seed), 5f);
                f2.Set(1800f + 1400f * Mathf.PerlinNoise(t * 6f, seed + 2), 7f);
                float n = hp.High(Noise());
                b[i] = (f1.Band(n) + f2.Band(n) * 0.7f + n * 0.15f) * amp;
            }
            Echo(b, 0.09f, 0.3f, 0.3f);
            return ToClip("whisper", b, 0.5f);
        }

        private static AudioClip Breath()
        {
            _rnd = new System.Random(21);
            var b = Buf(3.2f);
            var bp = new Svf(600f, 2f);
            for (int i = 0; i < b.Length; i++)
            {
                float t = (float)i / Rate;
                float cyc = (t % 1.6f) / 1.6f;
                float amp = cyc < 0.45f ? Mathf.Sin(cyc / 0.45f * Mathf.PI) : Mathf.Sin((cyc - 0.45f) / 0.55f * Mathf.PI) * 0.7f;
                bp.Set(cyc < 0.45f ? 700f : 450f, 2f);
                b[i] = bp.Band(Noise()) * amp * amp;
            }
            return ToClip("breath", b, 0.5f);
        }

        private static AudioClip Heartbeat()
        {
            var b = Buf(0.95f);
            foreach (var (at, a) in new[] { (0.0f, 1f), (0.28f, 0.7f) })
            {
                int s0 = (int)(at * Rate);
                for (int i = 0; i < (int)(0.25f * Rate) && s0 + i < b.Length; i++)
                {
                    float t = (float)i / Rate;
                    b[s0 + i] += Mathf.Sin(2 * Mathf.PI * (55f - t * 60f) * t) * Env(t, 0.008f, 0.06f) * a;
                }
            }
            return ToClip("heartbeat", b, 0.9f, false);
        }

        private static AudioClip Scream(int seed, float len, bool close)
        {
            _rnd = new System.Random(seed * 13);
            var b = Buf(len);
            float phase = 0, phase2 = 0;
            var bp = new Svf(1200f, 3f);
            var lp = new OnePole(close ? 4000f : 1500f);
            for (int i = 0; i < b.Length; i++)
            {
                float t = (float)i / Rate;
                float k = t / len;
                float f = (close ? 380f : 520f) + 260f * Mathf.Sin(k * Mathf.PI) - (close ? 200f * k : 0) + 18f * Mathf.Sin(t * 37f);
                phase += f / Rate;
                phase2 += f * 1.49f / Rate;
                float tone = (phase % 1f) * 2f - 1f;
                tone = tone * 0.6f + Mathf.Sin(2 * Mathf.PI * phase2) * 0.3f;
                if (close) tone = Mathf.Clamp(tone * 2.5f, -1f, 1f);
                bp.Set(900f + 1500f * k, 3f);
                float env = Mathf.Clamp01(t / 0.08f) * Mathf.Clamp01((len - t) / (len * 0.6f));
                b[i] = lp.Low(bp.Band(tone + Noise() * 0.4f)) * env;
            }
            if (!close) Echo(b, 0.23f, 0.55f, 0.6f);
            else Echo(b, 0.07f, 0.3f, 0.3f);
            return ToClip("scream", b, close ? 1f : 0.6f);
        }

        private static AudioClip Knock()
        {
            _rnd = new System.Random(8);
            var b = Buf(1.6f);
            var lp = new OnePole(600f);
            foreach (var at in new[] { 0.05f, 0.33f, 0.61f })
            {
                int s0 = (int)(at * Rate);
                for (int i = 0; i < (int)(0.2f * Rate) && s0 + i < b.Length; i++)
                {
                    float t = (float)i / Rate;
                    b[s0 + i] += (Mathf.Sin(2 * Mathf.PI * 160f * t) * 0.8f + Noise() * 0.4f) * Env(t, 0.001f, 0.035f);
                }
            }
            for (int i = 0; i < b.Length; i++) b[i] = lp.Low(b[i]);
            Echo(b, 0.13f, 0.4f, 0.45f);
            return ToClip("knock", b, 0.8f);
        }

        private static AudioClip MusicBox()
        {
            // a slightly detuned, original minor lullaby phrase
            float[] notes = { 659.3f, 587.3f, 523.3f, 493.9f, 523.3f, 440f, 415.3f, 440f, 523.3f, 493.9f, 440f, 329.6f };
            float step = 0.42f;
            var b = Buf(notes.Length * step + 1.5f);
            for (int n = 0; n < notes.Length; n++)
            {
                int s0 = (int)(n * step * (1f + 0.03f * Mathf.Sin(n)) * Rate);
                float f = notes[n] * (1f - n * 0.002f);
                for (int i = 0; i < (int)(1.4f * Rate) && s0 + i < b.Length; i++)
                {
                    float t = (float)i / Rate;
                    b[s0 + i] += (Mathf.Sin(2 * Mathf.PI * f * t) + 0.35f * Mathf.Sin(2 * Mathf.PI * f * 2.76f * t) * Env(t, 0.001f, 0.08f)) * Env(t, 0.002f, 0.45f);
                }
            }
            Echo(b, 0.17f, 0.35f, 0.3f);
            return ToClip("musicbox", b, 0.5f);
        }

        private static AudioClip ClockChime()
        {
            var b = Buf(5f);
            for (int s = 0; s < 3; s++)
            {
                int s0 = (int)(s * 1.4f * Rate);
                for (int i = 0; i < (int)(3.5f * Rate) && s0 + i < b.Length; i++)
                {
                    float t = (float)i / Rate;
                    float f = 196f;
                    b[s0 + i] += (Mathf.Sin(2 * Mathf.PI * f * t) + 0.5f * Mathf.Sin(2 * Mathf.PI * f * 2.4f * t) * Env(t, 0.001f, 0.4f) + 0.3f * Mathf.Sin(2 * Mathf.PI * f * 5.95f * t) * Env(t, 0.001f, 0.1f)) * Env(t, 0.002f, 1.2f);
                }
            }
            return ToClip("clock", b, 0.6f);
        }

        private static AudioClip Bell(float f, float len, string name)
        {
            var b = Buf(len);
            for (int i = 0; i < b.Length; i++)
            {
                float t = (float)i / Rate;
                b[i] = (Mathf.Sin(2 * Mathf.PI * f * t) + 0.6f * Mathf.Sin(2 * Mathf.PI * f * 2.01f * t) * Env(t, 0.001f, 0.9f)
                        + 0.4f * Mathf.Sin(2 * Mathf.PI * f * 2.97f * t) * Env(t, 0.001f, 0.4f) + 0.25f * Mathf.Sin(2 * Mathf.PI * f * 4.2f * t) * Env(t, 0.001f, 0.2f))
                       * Env(t, 0.003f, len * 0.35f);
            }
            return ToClip(name, b, 0.7f);
        }

        private static AudioClip Rocking()
        {
            _rnd = new System.Random(10);
            var b = Buf(3.6f);
            var bp = new Svf(400f, 7f);
            for (int i = 0; i < b.Length; i++)
            {
                float t = (float)i / Rate;
                float cyc = (t % 1.2f) / 1.2f;
                float amp = Mathf.Exp(-Mathf.Pow((cyc - 0.5f) * 6f, 2)) * Mathf.Exp(-t * 0.3f);
                bp.Set(300f + 200f * cyc, 9f);
                float imp = Mathf.Sin(2 * Mathf.PI * 70f * t) > 0.92f ? 1f : 0f;
                b[i] = bp.Band(imp + Noise() * 0.05f) * amp;
            }
            return ToClip("rocking", b, 0.5f);
        }

        private static AudioClip ObjectFall()
        {
            _rnd = new System.Random(12);
            var b = Buf(1.4f);
            var lp = new OnePole(700f);
            foreach (var (at, a, f) in new[] { (0.0f, 1f, 140f), (0.21f, 0.5f, 900f), (0.33f, 0.35f, 1300f), (0.42f, 0.25f, 1100f), (0.55f, 0.15f, 1500f) })
            {
                int s0 = (int)(at * Rate);
                for (int i = 0; i < (int)(0.3f * Rate) && s0 + i < b.Length; i++)
                {
                    float t = (float)i / Rate;
                    b[s0 + i] += (Mathf.Sin(2 * Mathf.PI * f * t) * 0.5f + lp.Low(Noise()) * 1.5f) * Env(t, 0.001f, 0.05f) * a;
                }
            }
            Echo(b, 0.12f, 0.35f, 0.4f);
            return ToClip("objectfall", b, 0.8f);
        }

        private static AudioClip LightsOut()
        {
            _rnd = new System.Random(14);
            var b = Buf(1.2f);
            for (int i = 0; i < b.Length; i++)
            {
                float t = (float)i / Rate;
                float buzz = Mathf.Sign(Mathf.Sin(2 * Mathf.PI * 100f * t)) * 0.3f * Mathf.Clamp01(1f - t / 0.8f) * (Mathf.PerlinNoise(t * 30f, 1f) > 0.4f ? 1f : 0.1f);
                float pop = t > 0.8f ? Noise() * Env(t - 0.8f, 0.001f, 0.03f) : 0f;
                b[i] = buzz * 0.4f + pop;
            }
            return ToClip("lightsout", b, 0.6f);
        }

        private static AudioClip Drone()
        {
            _rnd = new System.Random(16);
            float len = 12f;
            var b = Buf(len + 2f);
            var lp = new OnePole(220f);
            var lp2 = new OnePole(60f);
            for (int i = 0; i < b.Length; i++)
            {
                float t = (float)i / Rate;
                float s = Mathf.Sin(2 * Mathf.PI * 41.2f * t) * 0.5f + Mathf.Sin(2 * Mathf.PI * 41.7f * t) * 0.5f + Mathf.Sin(2 * Mathf.PI * 61.7f * t) * 0.25f * (0.5f + 0.5f * Mathf.Sin(t * 0.4f));
                float wind = lp.Low(Noise()) * (0.6f + 0.4f * Mathf.Sin(t * 0.7f + Mathf.Sin(t * 0.23f) * 2f));
                b[i] = s * 0.5f + wind * 1.4f + lp2.Low(Noise()) * 1.2f;
            }
            return ToClip("drone", LoopXfade(b, 2f), 0.5f, false);
        }

        private static AudioClip Wind()
        {
            _rnd = new System.Random(17);
            var b = Buf(10f);
            var bp = new Svf(500f, 3f);
            for (int i = 0; i < b.Length; i++)
            {
                float t = (float)i / Rate;
                bp.Set(300f + 500f * Mathf.PerlinNoise(t * 0.4f, 3f), 4f);
                b[i] = bp.Band(Noise()) * (0.3f + 0.7f * Mathf.PerlinNoise(t * 0.3f, 7f));
            }
            return ToClip("wind", LoopXfade(b, 2f), 0.4f, false);
        }

        private static AudioClip Tension()
        {
            float len = 8f;
            var b = Buf(len + 1.5f);
            float[] f = { 233.1f, 246.9f, 349.2f, 370f };
            for (int i = 0; i < b.Length; i++)
            {
                float t = (float)i / Rate;
                float s = 0;
                for (int k = 0; k < f.Length; k++)
                {
                    float vib = 1f + 0.004f * Mathf.Sin(t * (5f + k));
                    s += Mathf.Sin(2 * Mathf.PI * f[k] * vib * t) * (0.6f + 0.4f * Mathf.Sin(t * (0.5f + k * 0.21f)));
                    s += 0.2f * Mathf.Sin(2 * Mathf.PI * f[k] * 2f * vib * t);
                }
                b[i] = s * (0.8f + 0.2f * Mathf.Sin(t * 12f));
            }
            return ToClip("tension", LoopXfade(b, 1.5f), 0.35f, false);
        }

        private static AudioClip HuntLoop()
        {
            _rnd = new System.Random(18);
            float len = 4f;
            var b = Buf(len + 0.5f);
            var lp = new OnePole(150f);
            for (int i = 0; i < b.Length; i++)
            {
                float t = (float)i / Rate;
                float beat = (t * 2.5f) % 1f;
                float kick = Mathf.Sin(2 * Mathf.PI * (60f - beat * 30f) * t) * Mathf.Exp(-beat * 9f);
                float bass = Mathf.Sin(2 * Mathf.PI * 36.7f * t) * 0.5f + ((t * 73.4f % 1f) * 2f - 1f) * 0.15f;
                float hiss = lp.Low(Noise()) * 0.8f;
                float stab = (t % 2f) < 0.08f ? Noise() * 0.5f : 0f;
                b[i] = kick * 1.2f + bass * (0.7f + 0.3f * Mathf.Sin(t * 5f)) + hiss + stab;
            }
            return ToClip("hunt", LoopXfade(b, 0.5f), 0.6f, false);
        }

        private static AudioClip Stinger()
        {
            var b = Buf(2.2f);
            float[] f = { 110f, 116.5f, 155.6f, 164.8f, 233.1f, 246.9f };
            for (int i = 0; i < b.Length; i++)
            {
                float t = (float)i / Rate;
                float s = 0;
                foreach (var x in f) s += ((x * t * (1f + t * 0.05f)) % 1f * 2f - 1f) * 0.3f;
                b[i] = s * Mathf.Clamp01(t / 0.05f) * Mathf.Exp(-t * 1.4f) + Noise() * Env(t, 0.001f, 0.12f) * 0.6f;
            }
            Echo(b, 0.12f, 0.4f, 0.5f);
            return ToClip("stinger", b, 0.9f);
        }

        private static AudioClip EnemyStep(int seed)
        {
            _rnd = new System.Random(seed * 3 + 40);
            var b = Buf(0.6f);
            var lp = new OnePole(120f);
            var bp = new Svf(900f, 2f);
            for (int i = 0; i < b.Length; i++)
            {
                float t = (float)i / Rate;
                float n = Noise();
                float thump = lp.Low(n) * Env(t, 0.003f, 0.09f) * 4f;
                float drag = bp.Band(n) * (t > 0.12f ? Env(t - 0.12f, 0.08f, 0.15f) : 0f) * 0.4f;
                b[i] = thump + drag;
            }
            return ToClip("enemy_step", b, 0.9f);
        }

        private static AudioClip EnemyBreath()
        {
            _rnd = new System.Random(41);
            var b = Buf(4.5f);
            var bp = new Svf(300f, 3f);
            float phase = 0;
            for (int i = 0; i < b.Length; i++)
            {
                float t = (float)i / Rate;
                float cyc = (t % 2.25f) / 2.25f;
                float amp = Mathf.Sin(Mathf.PI * Mathf.Clamp01(cyc / 0.8f)) * (cyc < 0.8f ? 1f : 0f);
                phase += (48f + 10f * cyc) / Rate;
                float rattle = ((phase % 1f) < 0.15f ? 1f : 0f) * 0.5f;
                bp.Set(250f + 200f * cyc, 3f);
                b[i] = bp.Band(Noise() * 0.8f + rattle) * amp;
            }
            return ToClip("enemy_breath", b, 0.7f, false);
        }

        private static AudioClip HuntEnd()
        {
            _rnd = new System.Random(43);
            var b = Buf(2.5f);
            var bp = new Svf(400f, 2f);
            for (int i = 0; i < b.Length; i++)
            {
                float t = (float)i / Rate;
                bp.Set(600f - t * 150f, 2f);
                b[i] = bp.Band(Noise()) * Mathf.Sin(Mathf.PI * t / 2.5f);
            }
            Echo(b, 0.2f, 0.4f, 0.4f);
            return ToClip("hunt_end", b, 0.5f);
        }

        private static AudioClip Salt()
        {
            _rnd = new System.Random(44);
            var b = Buf(1.4f);
            var hp = new OnePole(3000f);
            for (int i = 0; i < b.Length; i++)
            {
                float t = (float)i / Rate;
                b[i] = hp.High(Noise()) * Env(t, 0.02f, 0.4f) * (0.6f + 0.4f * Mathf.PerlinNoise(t * 40f, 1f)) + Mathf.Sin(2 * Mathf.PI * (1200f - t * 600f) * t) * Env(t, 0.01f, 0.3f) * 0.2f;
            }
            return ToClip("salt", b, 0.7f);
        }

        private static AudioClip Lever()
        {
            _rnd = new System.Random(45);
            var b = Buf(0.9f);
            var lp = new OnePole(800f);
            for (int i = 0; i < b.Length; i++)
            {
                float t = (float)i / Rate;
                float scrape = lp.Low(Noise()) * (t < 0.35f ? 0.6f : 0f);
                float clunk = t > 0.35f ? (Mathf.Sin(2 * Mathf.PI * 120f * t) + Noise() * 0.5f) * Env(t - 0.35f, 0.002f, 0.08f) * 2f : 0f;
                b[i] = scrape + clunk;
            }
            Echo(b, 0.1f, 0.3f, 0.3f);
            return ToClip("lever", b, 0.8f);
        }

        private static AudioClip Power()
        {
            _rnd = new System.Random(46);
            var b = Buf(2.5f);
            for (int i = 0; i < b.Length; i++)
            {
                float t = (float)i / Rate;
                float f = 30f + 30f * Mathf.Clamp01(t / 1.2f);
                float hum = (Mathf.Sin(2 * Mathf.PI * f * t) + 0.5f * Mathf.Sin(2 * Mathf.PI * f * 3f * t)) * Mathf.Clamp01(t / 0.8f) * Mathf.Clamp01((2.5f - t) / 0.6f);
                float thunk = Noise() * Env(t, 0.001f, 0.05f);
                b[i] = hum * 0.6f + thunk;
            }
            return ToClip("power", b, 0.7f);
        }

        private static AudioClip Chant()
        {
            _rnd = new System.Random(47);
            float len = 6f;
            var b = Buf(len + 1f);
            float phase = 0;
            var f1 = new Svf(700f, 6f);
            var f2 = new Svf(1100f, 8f);
            for (int i = 0; i < b.Length; i++)
            {
                float t = (float)i / Rate;
                float pitch = 98f * (1f + 0.01f * Mathf.Sin(t * 4f)) * ((int)(t / 1.5f) % 2 == 0 ? 1f : 1.122f);
                phase += pitch / Rate;
                float src = (phase % 1f) * 2f - 1f;
                float vowel = Mathf.PerlinNoise(t * 0.8f, 2f);
                f1.Set(400f + 500f * vowel, 6f);
                f2.Set(900f + 900f * (1f - vowel), 8f);
                b[i] = (f1.Band(src) + f2.Band(src) * 0.5f) * (0.7f + 0.3f * Mathf.Sin(t * 2f));
            }
            Echo(b, 0.21f, 0.5f, 0.6f);
            return ToClip("chant", LoopXfade(b, 1f), 0.5f, false);
        }

        private static AudioClip Capture()
        {
            _rnd = new System.Random(48);
            var b = Buf(2f);
            var lp = new OnePole(200f);
            for (int i = 0; i < b.Length; i++)
            {
                float t = (float)i / Rate;
                float hit = lp.Low(Noise()) * Env(t, 0.002f, 0.2f) * 4f;
                float screech = Mathf.Clamp(((t * (700f + 400f * Mathf.Sin(t * 9f))) % 1f * 2f - 1f) * 3f, -1, 1) * Env(t, 0.02f, 0.5f) * 0.5f;
                b[i] = hit + screech + Noise() * Env(t, 0.001f, 0.3f) * 0.3f;
            }
            Echo(b, 0.15f, 0.4f, 0.4f);
            return ToClip("capture", b, 1f);
        }

        private static AudioClip Victory()
        {
            var b = Buf(5f);
            float[] f = { 196f, 246.9f, 293.7f, 392f };
            for (int i = 0; i < b.Length; i++)
            {
                float t = (float)i / Rate;
                float s = 0;
                for (int k = 0; k < f.Length; k++) s += Mathf.Sin(2 * Mathf.PI * f[k] * t) * Mathf.Clamp01((t - k * 0.3f) / 1.2f);
                b[i] = s * Mathf.Clamp01((5f - t) / 1.5f);
            }
            Echo(b, 0.25f, 0.4f, 0.4f);
            return ToClip("victory", b, 0.5f);
        }

        private static AudioClip Battery()
        {
            _rnd = new System.Random(49);
            var b = Buf(0.6f);
            for (int i = 0; i < b.Length; i++)
            {
                float t = (float)i / Rate;
                b[i] = Noise() * Env(t, 0.0005f, 0.01f) + (t > 0.15f ? Mathf.Sin(2 * Mathf.PI * (2000f + t * 3000f) * t) * Env(t - 0.15f, 0.05f, 0.15f) * 0.2f : 0f);
            }
            return ToClip("battery", b, 0.5f);
        }

        /// <summary>Porcelain feet dragged over boards: a short gritty scrape with tiny clicks.</summary>
        private static AudioClip DollScrape(int seed)
        {
            _rnd = new System.Random(300 + seed);
            float len = 0.35f + seed * 0.07f;
            var b = Buf(len);
            var bp = new Svf(2400f + seed * 500f, 3f);
            var hp = new OnePole(900f);
            for (int i = 0; i < b.Length; i++)
            {
                float t = (float)i / Rate;
                float env = Mathf.Sin(Mathf.PI * t / len);
                float grit = bp.Band(hp.High(Noise())) * (0.6f + 0.4f * Mathf.PerlinNoise(t * 60f, seed));
                float click = _rnd.NextDouble() < 0.0009 ? 1f : 0f;
                b[i] = grit * env + click * 0.8f;
            }
            Echo(b, 0.06f, 0.3f, 0.3f);
            return ToClip("doll_scrape", b, 0.7f);
        }

        /// <summary>Glazed porcelain cracking: sharp ticks with a glassy ring.</summary>
        private static AudioClip DollCrack(int seed)
        {
            _rnd = new System.Random(320 + seed);
            var b = Buf(0.9f);
            var hp = new OnePole(1500f);
            float[] at = { 0f, 0.07f + seed * 0.02f, 0.18f };
            foreach (float t0 in at)
            {
                int s0 = (int)(t0 * Rate);
                float ring = 3100f + (float)_rnd.NextDouble() * 1800f;
                for (int i = 0; i < (int)(0.5f * Rate) && s0 + i < b.Length; i++)
                {
                    float t = (float)i / Rate;
                    b[s0 + i] += hp.High(Noise()) * Env(t, 0.0003f, 0.008f) + Mathf.Sin(2 * Mathf.PI * ring * t) * Env(t, 0.0005f, 0.09f) * 0.25f;
                }
            }
            Echo(b, 0.09f, 0.35f, 0.35f);
            return ToClip("doll_crack", b, 0.85f);
        }

        /// <summary>The moment you are grabbed: a low body hit under a distorted, falling shriek.</summary>
        private static AudioClip CatchHit()
        {
            _rnd = new System.Random(330);
            var b = Buf(1.6f);
            var lp = new OnePole(140f);
            for (int i = 0; i < b.Length; i++)
            {
                float t = (float)i / Rate;
                float thump = (Mathf.Sin(2 * Mathf.PI * 48f * t) + lp.Low(Noise()) * 3f) * Env(t, 0.001f, 0.25f);
                float f = 900f * Mathf.Exp(-t * 1.3f) + 140f;
                float shriek = Mathf.Clamp(Mathf.Sin(2 * Mathf.PI * f * t + Mathf.Sin(t * 70f) * 3f) * 4f, -1f, 1f) * Env(t, 0.01f, 0.45f) * 0.45f;
                b[i] = thump + shriek;
            }
            Echo(b, 0.11f, 0.45f, 0.45f);
            return ToClip("catch_hit", b, 1f);
        }

        private static AudioClip Click()
        {
            _rnd = new System.Random(50);
            var b = Buf(0.08f);
            for (int i = 0; i < b.Length; i++)
            {
                float t = (float)i / Rate;
                b[i] = (Noise() * 0.5f + Mathf.Sin(2 * Mathf.PI * 2600f * t)) * Env(t, 0.0003f, 0.006f);
            }
            return ToClip("click", b, 0.4f);
        }

        private static AudioClip Grind()
        {
            _rnd = new System.Random(51);
            var b = Buf(2.2f);
            var lp = new OnePole(400f);
            for (int i = 0; i < b.Length; i++)
            {
                float t = (float)i / Rate;
                float rough = lp.Low(Noise()) * (0.5f + 0.5f * Mathf.PerlinNoise(t * 25f, 3f));
                b[i] = rough * Mathf.Sin(Mathf.PI * t / 2.2f);
            }
            Echo(b, 0.12f, 0.4f, 0.4f);
            return ToClip("grind", b, 0.8f);
        }

        private static AudioClip FarSteps()
        {
            _rnd = new System.Random(52);
            var b = Buf(3.5f);
            var lp = new OnePole(250f);
            for (int k = 0; k < 7; k++)
            {
                int s0 = (int)((0.1f + k * 0.45f) * Rate);
                for (int i = 0; i < (int)(0.2f * Rate) && s0 + i < b.Length; i++)
                {
                    float t = (float)i / Rate;
                    b[s0 + i] += Noise() * Env(t, 0.003f, 0.05f) * (k < 3 ? 0.5f + k * 0.25f : 1.25f - (k - 3) * 0.2f);
                }
            }
            for (int i = 0; i < b.Length; i++) b[i] = lp.Low(b[i]);
            Echo(b, 0.18f, 0.35f, 0.4f);
            return ToClip("footsteps_far", b, 0.7f);
        }
    }
}
