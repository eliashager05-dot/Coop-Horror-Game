using Nachtwache.Core;
using Nachtwache.Core.Map;
using UnityEngine;

namespace Nachtwache.Game.View
{
    /// <summary>
    /// A room lamp. On/off comes from the host (power, LightsOut events); flicker is cosmetic and
    /// intensifies when the enemy is close – the classic "the lights know" cue.
    /// </summary>
    public sealed class LampView : MonoBehaviour
    {
        public int Id;
        public LampDef Def;
        public Light Light;
        public bool On = true;          // powered and not broken (host)
        public float OutUntil;          // host time until which it is out
        public float EnemyProximity;    // 0..1, set by the client game each frame
        public bool Culled;

        private Material _bulb;
        private Color _bulbColor;
        private float _base;
        private float _seed;
        private float _level;
        private float _burst;

        public static LampView Create(int id, LampDef def, Transform parent)
        {
            var go = new GameObject($"lamp_{id}_{def.Type}");
            go.transform.SetParent(parent, false);
            float y0 = GameConst.FloorY(def.Storey), y1 = y0 + GameConst.WallHeight;
            var v = go.AddComponent<LampView>();
            v.Id = id;
            v.Def = def;
            v.On = def.Powered;
            v._seed = id * 13.37f;
            Color col = new Color(1f, 0.72f, 0.42f);
            float lightY = y1 - 0.8f, range = 7f;
            v._base = 1.3f;
            var chain = Gfx.Lit("lamp_chain", new Color(0.15f, 0.14f, 0.13f), null, 0.5f);
            var brass = Gfx.Lit("lamp_brass", new Color(0.88f, 0.66f, 0.34f), Gfx.Brass(), 0.6f);
            switch (def.Type)
            {
                case "chandelier":
                    lightY = y1 - 1.05f; range = 8.5f; v._base = 1.5f;
                    v._bulbColor = new Color(1f, 0.65f, 0.3f) * 2.2f;
                    v._bulb = Gfx.GlowInstance("lamp_flame", new Color(1f, 0.7f, 0.4f), v._bulbColor);
                    Shapes.Cyl(go.transform, chain, new Vector3(def.X, y1 - 0.85f, def.Z), 0.02f, 0.85f);
                    // an open wheel, not a disc: the light has to get down to the floor. The light sits
                    // in the middle of it, so none of the parts may cast (huge, band-like) shadows.
                    var wheel = new GameObject("wheel").transform;
                    wheel.SetParent(go.transform, false);
                    wheel.position = new Vector3(def.X, y1 - 1.15f, def.Z);
                    const int rim = 18;
                    for (int i = 0; i < rim; i++)
                    {
                        float a = i / (float)rim * Mathf.PI * 2f;
                        Shapes.Box(wheel, brass, new Vector3(Mathf.Cos(a) * 0.42f, 0, Mathf.Sin(a) * 0.42f), new Vector3(0.035f, 0.045f, 0.152f), new Vector3(0, -a * Mathf.Rad2Deg, 0));
                    }
                    for (int i = 0; i < 3; i++)
                        Shapes.Box(wheel, brass, new Vector3(0, 0.01f, 0), new Vector3(0.82f, 0.02f, 0.025f), new Vector3(0, i * 60f, 0));
                    Shapes.Cyl(wheel, brass, new Vector3(0, -0.02f, 0), 0.09f, 0.34f);
                    for (int i = 0; i < 6; i++)
                    {
                        float a = i / 6f * Mathf.PI * 2f;
                        var p = new Vector3(Mathf.Cos(a) * 0.42f, 0.03f, Mathf.Sin(a) * 0.42f);
                        Shapes.Cyl(wheel, brass, p, 0.085f, 0.025f);
                        Shapes.Cyl(wheel, Gfx.Lit("p_wax", new Color(0.85f, 0.8f, 0.68f), null, 0.3f), p, 0.045f, 0.14f);
                        Shapes.Part(wheel, Shapes.SphereMesh, v._bulb, p + new Vector3(0, 0.17f, 0), new Vector3(0.026f, 0.06f, 0.026f), default, "flame");
                    }
                    foreach (var part in wheel.GetComponentsInChildren<MeshRenderer>()) part.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    break;
                case "hanging":
                    lightY = y1 - 0.95f; range = 7f;
                    v._bulbColor = new Color(1f, 0.7f, 0.4f) * 1.8f;
                    v._bulb = Gfx.GlowInstance("lamp_glass", new Color(1f, 0.8f, 0.5f), v._bulbColor);
                    Shapes.Cyl(go.transform, chain, new Vector3(def.X, y1 - 0.7f, def.Z), 0.02f, 0.7f);
                    Shapes.Cyl(go.transform, brass, new Vector3(def.X, y1 - 0.78f, def.Z), 0.5f, 0.08f);
                    Shapes.Ball(go.transform, v._bulb, new Vector3(def.X, y1 - 0.92f, def.Z), 0.22f).GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    break;
                case "bulb":
                    lightY = y1 - 0.6f; range = 6f; v._base = 1.1f;
                    col = new Color(1f, 0.82f, 0.55f);
                    v._bulbColor = new Color(1f, 0.85f, 0.6f) * 2.5f;
                    v._bulb = Gfx.GlowInstance("lamp_bulb", new Color(1f, 0.9f, 0.7f), v._bulbColor);
                    Shapes.Cyl(go.transform, chain, new Vector3(def.X, y1 - 0.5f, def.Z), 0.015f, 0.5f);
                    Shapes.Ball(go.transform, v._bulb, new Vector3(def.X, y1 - 0.58f, def.Z), 0.1f).GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    break;
                case "candle":
                case "lantern":
                    lightY = y0 + (def.Type == "candle" ? 1.0f : 1.2f); range = 4.5f; v._base = 0.9f;
                    v._bulbColor = new Color(1f, 0.55f, 0.2f) * 2f;
                    v._bulb = Gfx.GlowInstance("lamp_candle", new Color(1f, 0.7f, 0.4f), v._bulbColor);
                    Shapes.Cyl(go.transform, def.Type == "lantern" ? brass : Gfx.Lit("p_wax", new Color(0.85f, 0.8f, 0.68f), null, 0.3f),
                        new Vector3(def.X, lightY - 0.35f, def.Z), def.Type == "lantern" ? 0.18f : 0.06f, 0.3f);
                    Shapes.Ball(go.transform, v._bulb, new Vector3(def.X, lightY - 0.02f, def.Z), def.Type == "lantern" ? 0.1f : 0.04f);
                    break;
                case "ritual":
                    lightY = y0 + 1.0f; range = 9f; v._base = 1.2f;
                    col = new Color(1f, 0.25f, 0.12f);
                    v._bulbColor = new Color(1f, 0.25f, 0.08f) * 2f;
                    v._bulb = Gfx.GlowInstance("lamp_brazier", new Color(0.6f, 0.1f, 0.05f), v._bulbColor);
                    Shapes.Cyl(go.transform, Gfx.Lit("brazier", new Color(0.32f, 0.30f, 0.30f), Gfx.Metal()), new Vector3(def.X, y0, def.Z), 0.12f, 0.7f);
                    Shapes.Cyl(go.transform, Gfx.Lit("brazier", new Color(0.32f, 0.30f, 0.30f), Gfx.Metal()), new Vector3(def.X, y0 + 0.7f, def.Z), 0.5f, 0.15f);
                    Shapes.Ball(go.transform, v._bulb, new Vector3(def.X, y0 + 0.88f, def.Z), 0.3f);
                    break;
            }
            // bright enough to pass the bloom threshold (ScreenFx) so the bulbs get a halo
            v._bulbColor *= 2.4f;
            if (v._bulb != null) v._bulb.SetColor("_EmissionColor", Gfx.HdrForShader(v._bulbColor));
            v._base *= 1.08f;
            range *= 1.3f;
            var lgo = new GameObject("light");
            lgo.transform.SetParent(go.transform, false);
            lgo.transform.position = new Vector3(def.X, lightY, def.Z);
            var l = lgo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = col;
            l.range = range;
            l.intensity = v._base;
            l.shadows = LightShadows.Soft;
            l.shadowStrength = 0.9f;
            l.shadowBias = 0.05f;
            l.shadowNormalBias = 0.4f;
            v.Light = l;
            return v;
        }

        public bool IsLit(float serverTime) => On && serverTime >= OutUntil;

        /// <summary>Short burst of violent flicker (events, enemy appearing).</summary>
        public void Burst(float seconds = 1.2f) => _burst = Mathf.Max(_burst, seconds);

        public void Tick(float serverTime, float dt)
        {
            bool lit = IsLit(serverTime);
            float t = Time.time + _seed;
            float flicker = 1f;
            // gentle candle/bulb shimmer
            flicker *= 0.93f + Mathf.PerlinNoise(t * 3f, _seed) * 0.12f;
            float violent = Mathf.Max(EnemyProximity, _burst > 0 ? 1f : 0f);
            if (violent > 0.05f)
            {
                float n = Mathf.PerlinNoise(t * 18f, _seed + 3f);
                if (n < 0.25f + violent * 0.35f) flicker *= 0.05f + n;
            }
            if (_burst > 0) _burst -= dt;
            float target = lit ? flicker : 0f;
            _level = Mathf.MoveTowards(_level, target, dt * (lit ? 8f : 14f));
            if (Light != null)
            {
                Light.intensity = _base * _level;
                Light.enabled = !Culled && _level > 0.01f;
            }
            if (_bulb != null) _bulb.SetColor("_EmissionColor", Gfx.HdrForShader(_bulbColor * Mathf.Max(0.02f, _level)));
        }
    }
}
