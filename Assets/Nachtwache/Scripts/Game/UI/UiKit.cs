using System.Collections.Generic;
using UnityEngine;

namespace Nachtwache.Game.UI
{
    /// <summary>IMGUI styles, procedurally drawn icons and drawing helpers (resolution independent: 1080p reference).</summary>
    public static class UiKit
    {
        public static float Scale => Mathf.Max(0.6f, Screen.height / 1080f);
        public static GUIStyle Title, Header, Label, Small, Button, BigButton, Field, Panel, Toast, Hint, Center, Paper, PaperTitle;
        public static Texture2D White, Vignette, Dark, Slit;
        private static readonly Dictionary<string, Texture2D> Glyphs = new Dictionary<string, Texture2D>();
        private static float _builtScale;

        public static readonly Color Accent = new Color(0.78f, 0.62f, 0.4f);
        public static readonly Color Danger = new Color(0.9f, 0.25f, 0.2f);
        public static readonly Color Muted = new Color(0.65f, 0.63f, 0.6f);

        public static void Ensure()
        {
            if (White != null && Mathf.Approximately(_builtScale, Scale)) return;
            _builtScale = Scale;
            if (White == null)
            {
                White = Solid(Color.white);
                Dark = Solid(new Color(0.03f, 0.03f, 0.04f, 0.88f));
                Vignette = MakeVignette();
            }
            float s = Scale;
            Title = new GUIStyle(GUI.skin.label) { fontSize = (int)(64 * s), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            Title.normal.textColor = new Color(0.85f, 0.8f, 0.72f);
            Header = new GUIStyle(GUI.skin.label) { fontSize = (int)(28 * s), fontStyle = FontStyle.Bold };
            Header.normal.textColor = Accent;
            Label = new GUIStyle(GUI.skin.label) { fontSize = (int)(20 * s), wordWrap = true, richText = true };
            Label.normal.textColor = new Color(0.86f, 0.84f, 0.8f);
            Small = new GUIStyle(Label) { fontSize = (int)(16 * s) };
            Small.normal.textColor = Muted;
            Center = new GUIStyle(Label) { alignment = TextAnchor.MiddleCenter };
            Hint = new GUIStyle(Label) { alignment = TextAnchor.MiddleCenter, fontSize = (int)(22 * s) };
            Hint.normal.textColor = new Color(0.95f, 0.92f, 0.85f);
            Toast = new GUIStyle(Label) { alignment = TextAnchor.MiddleCenter, fontSize = (int)(21 * s) };
            Button = new GUIStyle(GUI.skin.button) { fontSize = (int)(20 * s), padding = new RectOffset((int)(14 * s), (int)(14 * s), (int)(8 * s), (int)(8 * s)) };
            Button.normal.background = Solid(new Color(0.12f, 0.1f, 0.09f, 0.95f));
            Button.hover.background = Solid(new Color(0.25f, 0.18f, 0.12f, 0.95f));
            Button.active.background = Solid(new Color(0.4f, 0.26f, 0.14f, 0.95f));
            Button.normal.textColor = new Color(0.88f, 0.84f, 0.78f);
            Button.hover.textColor = Color.white;
            Button.active.textColor = Color.white;
            BigButton = new GUIStyle(Button) { fontSize = (int)(26 * s), fixedHeight = 56 * s };
            Field = new GUIStyle(GUI.skin.textField) { fontSize = (int)(22 * s), padding = new RectOffset((int)(8 * s), (int)(8 * s), (int)(6 * s), (int)(6 * s)) };
            Field.normal.background = Solid(new Color(0.08f, 0.08f, 0.09f, 1f));
            Field.focused.background = Solid(new Color(0.13f, 0.12f, 0.12f, 1f));
            Field.normal.textColor = Field.focused.textColor = Color.white;
            Panel = new GUIStyle(GUI.skin.box) { padding = new RectOffset((int)(20 * s), (int)(20 * s), (int)(16 * s), (int)(16 * s)) };
            Panel.normal.background = Dark;
            Paper = new GUIStyle(Label) { fontSize = (int)(22 * s), fontStyle = FontStyle.Italic };
            Paper.normal.textColor = new Color(0.16f, 0.12f, 0.08f);
            PaperTitle = new GUIStyle(Paper) { fontSize = (int)(30 * s), fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperCenter };
        }

        public static Texture2D Solid(Color c)
        {
            var t = new Texture2D(2, 2) { hideFlags = HideFlags.HideAndDontSave };
            t.SetPixels(new[] { c, c, c, c });
            t.Apply();
            return t;
        }

        private static Texture2D MakeVignette()
        {
            const int n = 128;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x - n / 2f) / (n / 2f), dy = (y - n / 2f) / (n / 2f);
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01((r - 0.45f) / 0.75f);
                    px[y * n + x] = new Color(1, 1, 1, a * a);
                }
            t.SetPixels(px);
            t.Apply();
            return t;
        }

        public static Rect R(float x, float y, float w, float h) { float s = Scale; return new Rect(x * s, y * s, w * s, h * s); }

        public static void Fill(Rect r, Color c)
        {
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, White);
            GUI.color = old;
        }

        public static void Bar(Rect r, float v, Color fill, Color back)
        {
            Fill(r, back);
            Fill(new Rect(r.x, r.y, r.width * Mathf.Clamp01(v), r.height), fill);
        }

        public static void Shadowed(Rect r, string text, GUIStyle style, Color? color = null)
        {
            var c = style.normal.textColor;
            style.normal.textColor = new Color(0, 0, 0, 0.85f);
            GUI.Label(new Rect(r.x + 2, r.y + 2, r.width, r.height), text, style);
            style.normal.textColor = color ?? c;
            GUI.Label(r, text, style);
            style.normal.textColor = c;
        }

        // ------------------------------------------------------------------ symbol glyphs
        public static Texture2D Glyph(string symbol)
        {
            if (symbol == null) return null;
            if (Glyphs.TryGetValue(symbol, out var t)) return t;
            const int n = 96;
            t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    // u,v in -1..1, v up
                    float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
                    float d = GlyphDistance(symbol, u, v);
                    float a = Mathf.Clamp01(0.5f - d * n * 0.5f);
                    px[y * n + x] = new Color(1, 1, 1, a);
                }
            t.SetPixels(px);
            t.Apply();
            Glyphs[symbol] = t;
            return t;
        }

        private static float Circle(float u, float v, float cx, float cy, float r) => Mathf.Sqrt((u - cx) * (u - cx) + (v - cy) * (v - cy)) - r;
        private static float Ring(float u, float v, float cx, float cy, float r, float w) => Mathf.Abs(Circle(u, v, cx, cy, r)) - w;

        private static float Segment(float u, float v, float ax, float ay, float bx, float by, float w)
        {
            float px = u - ax, py = v - ay, dx = bx - ax, dy = by - ay;
            float h = Mathf.Clamp01((px * dx + py * dy) / (dx * dx + dy * dy));
            float ex = px - dx * h, ey = py - dy * h;
            return Mathf.Sqrt(ex * ex + ey * ey) - w;
        }

        /// <summary>Signed distance (negative = inside the stroke) of each occult symbol.</summary>
        private static float GlyphDistance(string s, float u, float v)
        {
            const float w = 0.07f;
            switch (s)
            {
                case "mond":
                    return Mathf.Max(Circle(u, v, 0, 0, 0.72f), -Circle(u, v, 0.32f, 0.12f, 0.6f));
                case "auge":
                {
                    float lens = Mathf.Max(Circle(u, v, 0, -0.55f, 0.95f), Circle(u, v, 0, 0.55f, 0.95f));
                    float outline = Mathf.Abs(lens) - w * 0.7f;
                    return Mathf.Min(outline, Circle(u, v, 0, 0, 0.18f));
                }
                case "sonne":
                {
                    float d = Ring(u, v, 0, 0, 0.36f, w);
                    for (int i = 0; i < 8; i++)
                    {
                        float a = i * Mathf.PI / 4f;
                        d = Mathf.Min(d, Segment(u, v, Mathf.Cos(a) * 0.52f, Mathf.Sin(a) * 0.52f, Mathf.Cos(a) * 0.85f, Mathf.Sin(a) * 0.85f, w * 0.8f));
                    }
                    return d;
                }
                case "spirale":
                {
                    float r = Mathf.Sqrt(u * u + v * v);
                    float ang = Mathf.Atan2(v, u);
                    float best = 9f;
                    for (int k = 0; k < 4; k++)
                    {
                        float target = 0.06f + (ang + Mathf.PI + k * 2f * Mathf.PI) / (2f * Mathf.PI) * 0.22f;
                        if (target > 0.85f) continue;
                        best = Mathf.Min(best, Mathf.Abs(r - target));
                    }
                    return best - w * 0.8f;
                }
                case "dreieck":
                {
                    float d = Segment(u, v, -0.75f, -0.55f, 0.75f, -0.55f, w);
                    d = Mathf.Min(d, Segment(u, v, 0.75f, -0.55f, 0f, 0.75f, w));
                    d = Mathf.Min(d, Segment(u, v, 0f, 0.75f, -0.75f, -0.55f, w));
                    return Mathf.Min(d, Circle(u, v, 0, -0.08f, 0.1f));
                }
                case "schlange":
                {
                    float best = 9f;
                    float px = -0.8f, py = 0f;
                    for (int i = 1; i <= 40; i++)
                    {
                        float x = -0.8f + i * 0.04f;
                        float y = Mathf.Sin(x * 4.5f) * 0.35f;
                        best = Mathf.Min(best, Segment(u, v, px, py, x, y, w * (0.6f + i / 80f)));
                        px = x;
                        py = y;
                    }
                    return Mathf.Min(best, Circle(u, v, px + 0.05f, py, 0.13f));
                }
            }
            return Circle(u, v, 0, 0, 0.5f);
        }
    }
}
