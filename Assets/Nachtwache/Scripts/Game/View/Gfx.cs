using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Nachtwache.Game.View
{
    /// <summary>
    /// Textures and material factory. Every surface is a full PBR set (colour, normal map, and a
    /// mask with ambient occlusion in G and smoothness in A). Where a photo-scanned CC0 texture set
    /// has been downloaded into Resources/Nachtwache/Photo (menu "Nachtwache/Fotorealistische
    /// Texturen laden", see Editor/PhotoTextures.cs) it replaces the procedural texture of the same
    /// kind; otherwise everything is generated at runtime. Works with the Built-in pipeline
    /// (Standard shader) and falls back to URP/Lit when a URP asset is active.
    /// </summary>
    public static class Gfx
    {
        private static Shader _lit;
        private static bool _urp;
        private static readonly Dictionary<string, Material> Cache = new Dictionary<string, Material>();
        private static readonly Dictionary<string, Texture2D> TexCache = new Dictionary<string, Texture2D>();
        private static readonly Dictionary<Texture2D, Texture2D> NormalCache = new Dictionary<Texture2D, Texture2D>();
        private static readonly Dictionary<Texture2D, Texture2D> MaskCache = new Dictionary<Texture2D, Texture2D>();
        private static readonly Dictionary<Texture2D, Color> AverageColor = new Dictionary<Texture2D, Color>();
        private static readonly Dictionary<Texture2D, string> TexKind = new Dictionary<Texture2D, string>();
        private static readonly Dictionary<string, PhotoSet> PhotoCache = new Dictionary<string, PhotoSet>();

        /// <summary>A downloaded photo texture set (see Editor/PhotoTextures.cs).</summary>
        private sealed class PhotoSet
        {
            public Texture2D Color, Normal, Mask;
            /// <summary>Real size of one texture tile in metres.</summary>
            public float TileMetres;
            /// <summary>Average brightness of the colour map, used to keep each material's brightness.</summary>
            public float Luminance;
        }

        /// <summary>
        /// Which photo set replaces which procedural texture, and how many metres one tile of the
        /// procedural texture covers at tiling 1 (so the photo is scaled to its real size).
        /// Must match the names in Editor/PhotoTextures.cs.
        /// </summary>
        private static readonly Dictionary<string, (string set, float procMetres, float photoMetres, float lum)> PhotoFor =
            new Dictionary<string, (string, float, float, float)>
            {
                { "floorboards", ("WoodFloor", 2f, 2f, 0.32f) },
                { "stone", ("Bricks", 2f, 2f, 0.3f) },
                { "roughstone", ("Rock", 2f, 2f, 0.3f) },
                { "plaster", ("Plaster", 2f, 2f, 0.6f) },
                { "tiles", ("Tiles", 2f, 1f, 0.45f) },
                { "wood", ("Wood", 2f, 1f, 0.35f) },
                { "fabric", ("Fabric", 1f, 1f, 0.4f) },
                { "metal", ("Rust", 1f, 1f, 0.3f) },
            };

        /// <summary>
        /// How strongly each surface texture is turned into relief (normal map). The brightness of
        /// the texture is read as height: dark mortar, grout, plank gaps and cracks become grooves,
        /// so the flashlight rakes across real-looking bumps instead of flat paint.
        /// Textures not listed here get no normal map.
        /// </summary>
        private static readonly Dictionary<string, float> Relief = new Dictionary<string, float>
        {
            // fine, high-contrast patterns (cracks, twill, damask, stains) are kept low: as bumps they
            // turn into hard embossed outlines or moire stripes under the flashlight
            { "floorboards", 4f }, { "wallpaper", 0.3f }, { "stone", 6f }, { "roughstone", 4.5f },
            { "tiles", 1.4f }, { "plaster", 0.6f }, { "wood", 1.8f }, { "flesh", 1.0f },
            { "workwear", 0.35f }, { "skin", 0.4f }, { "hair", 0.8f }, { "fabric", 0.5f },
            { "metal", 1.5f }, { "paper", 0.3f },
        };

        public static bool IsUrp { get { EnsureShader(); return _urp; } }

        private static void EnsureShader()
        {
            if (_lit != null) return;
            _urp = GraphicsSettings.defaultRenderPipeline != null || QualitySettings.renderPipeline != null;
            var baseMat = Resources.Load<Material>("Nachtwache/NW_Lit");
            if (!_urp && baseMat != null) _lit = baseMat.shader;
            if (_lit == null && _urp) _lit = Shader.Find("Universal Render Pipeline/Lit");
            if (_lit == null) _lit = Shader.Find("Standard");
            if (_lit == null) _lit = Shader.Find("Diffuse");
            if (_lit == null) Debug.LogError("[Gfx] Kein Lit-Shader gefunden.");
        }

        // ------------------------------------------------------------------ materials
        public static Material Lit(string key, Color color, Texture2D tex = null, float tiling = 1f, float smoothness = 0.08f)
        {
            string k = $"lit|{key}|{ColorUtility.ToHtmlStringRGBA(color)}|{tiling}";
            if (Cache.TryGetValue(k, out var m)) return m;
            EnsureShader();
            m = new Material(_lit) { name = key, color = color };
            if (tex != null)
            {
                var photo = Photo(tex);
                Texture2D albedo = tex, normal = null, mask = null;
                float glossScale = smoothness;
                if (photo != null)
                {
                    albedo = photo.Color;
                    normal = photo.Normal;
                    mask = photo.Mask;
                    var (_, procMetres, _, _) = PhotoFor[TexKind[tex]];
                    tiling *= procMetres / photo.TileMetres;
                    // the photo already has its own colours: keep only the brightness the old
                    // procedural tint gave this material (dark vs. light wood) and a hint of its hue
                    float target = Luma(color) * Luma(AverageColor.TryGetValue(tex, out var avg) ? avg : Color.gray) / Mathf.Max(0.05f, photo.Luminance);
                    var grey = new Color(target, target, target, 1f);
                    var hue = Luma(color) > 0.001f ? color * (target / Luma(color)) : grey;
                    var tint = Color.Lerp(grey, hue, 0.25f);
                    tint.a = color.a;
                    m.color = tint;
                    // photo smoothness maps are already realistic: the old per-material number now
                    // only nudges them (wet stone vs. dusty plaster)
                    glossScale = Mathf.Clamp(0.65f + smoothness, 0.6f, 1f);
                }
                else
                {
                    NormalCache.TryGetValue(tex, out normal);
                    MaskCache.TryGetValue(tex, out mask);
                    if (mask != null) glossScale = Mathf.Clamp01(smoothness * 1.6f + 0.05f);
                }
                m.mainTexture = albedo;
                m.mainTextureScale = new Vector2(tiling, tiling);
                if (normal != null && m.HasProperty("_BumpMap"))
                {
                    // Built-in Standard and URP/Lit share these names; the base texture's tiling
                    // is used for all maps
                    m.SetTexture("_BumpMap", normal);
                    if (m.HasProperty("_BumpScale")) m.SetFloat("_BumpScale", 1f);
                    m.EnableKeyword("_NORMALMAP");
                }
                if (mask != null && !_urp && m.HasProperty("_MetallicGlossMap"))
                {
                    // Standard shader: metallic in R, smoothness in A; occlusion from G of the same map
                    m.SetTexture("_MetallicGlossMap", mask);
                    m.EnableKeyword("_METALLICGLOSSMAP");
                    m.SetFloat("_GlossMapScale", glossScale);
                    m.SetFloat("_SmoothnessTextureChannel", 0f);
                    m.SetTexture("_OcclusionMap", mask);
                    m.SetFloat("_OcclusionStrength", 1f);
                }
            }
            SetSmooth(m, smoothness);
            m.enableInstancing = true;
            Cache[k] = m;
            return m;
        }

        private static float Luma(Color c) => c.r * 0.299f + c.g * 0.587f + c.b * 0.114f;

        /// <summary>The downloaded photo set that replaces this procedural texture, if there is one.</summary>
        private static PhotoSet Photo(Texture2D proc)
        {
            if (_urp || !TexKind.TryGetValue(proc, out var kind) || !PhotoFor.TryGetValue(kind, out var info)) return null;
            if (PhotoCache.TryGetValue(info.set, out var cached)) return cached;
            PhotoSet set = null;
            var col = Resources.Load<Texture2D>($"Nachtwache/Photo/{info.set}_Color");
            if (col != null)
            {
                set = new PhotoSet
                {
                    Color = col,
                    Normal = Resources.Load<Texture2D>($"Nachtwache/Photo/{info.set}_Normal"),
                    Mask = Resources.Load<Texture2D>($"Nachtwache/Photo/{info.set}_Mask"),
                    TileMetres = info.photoMetres,
                    Luminance = info.lum,
                };
            }
            PhotoCache[info.set] = set;
            return set;
        }

        /// <summary>Self-illuminated material (lamp bulbs, eyes, glowing items).</summary>
        public static Material Glow(string key, Color baseColor, Color emission)
        {
            string k = $"glow|{key}|{ColorUtility.ToHtmlStringRGBA(baseColor)}|{ColorUtility.ToHtmlStringRGBA(emission)}";
            if (Cache.TryGetValue(k, out var m)) return m;
            EnsureShader();
            m = new Material(_lit) { name = key, color = baseColor };
            SetEmission(m, emission);
            SetSmooth(m, 0.4f);
            Cache[k] = m;
            return m;
        }

        /// <summary>A unique (non-cached) emissive material that can be animated.</summary>
        public static Material GlowInstance(string key, Color baseColor, Color emission)
        {
            EnsureShader();
            var m = new Material(_lit) { name = key, color = baseColor };
            SetEmission(m, emission);
            return m;
        }

        public static void SetEmission(Material m, Color emission)
        {
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            m.SetColor("_EmissionColor", HdrForShader(emission));
        }

        /// <summary>
        /// Emission colours in this project are written as "colour × intensity" (e.g. orange × 2.2).
        /// In linear colour space Unity converts the whole value from gamma, which would turn 2.2
        /// into 5.7. Convert only the colour part, like the editor's HDR colour picker does.
        /// </summary>
        public static Color HdrForShader(Color e)
        {
            if (QualitySettings.activeColorSpace != ColorSpace.Linear) return e;
            float k = Mathf.Max(1f, Mathf.Max(e.r, Mathf.Max(e.g, e.b)));
            var lin = (new Color(e.r / k, e.g / k, e.b / k, 1f)).linear * k;
            // Material.SetColor converts gamma -> linear, so hand it the gamma form of what we want
            return new Color(Mathf.LinearToGammaSpace(lin.r), Mathf.LinearToGammaSpace(lin.g), Mathf.LinearToGammaSpace(lin.b), e.a);
        }

        private static void SetSmooth(Material m, float s)
        {
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", s);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", s);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
        }

        /// <summary>Alpha-blended material (dust motes, fog sheets, glow sprites).</summary>
        public static Material Fade(string key, Color color, Texture2D tex = null, bool additive = false)
        {
            string k = $"fade|{key}|{ColorUtility.ToHtmlStringRGBA(color)}|{additive}";
            if (Cache.TryGetValue(k, out var m)) return m;
            EnsureShader();
            var res = Resources.Load<Material>("Nachtwache/NW_Fade");
            m = res != null && !_urp ? new Material(res) : new Material(_lit);
            m.name = key;
            m.color = color;
            if (tex != null) m.mainTexture = tex;
            if (_urp)
            {
                m.SetFloat("_Surface", 1f);
                m.SetFloat("_Blend", additive ? 2f : 0f);
                m.SetOverrideTag("RenderType", "Transparent");
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            }
            else
            {
                m.SetFloat("_Mode", 2f);
                m.SetOverrideTag("RenderType", "Transparent");
                m.EnableKeyword("_ALPHABLEND_ON");
                m.DisableKeyword("_ALPHATEST_ON");
                m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            }
            m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", additive ? (int)BlendMode.One : (int)BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.renderQueue = (int)RenderQueue.Transparent;
            if (additive)
            {
                SetEmission(m, color);
            }
            SetSmooth(m, 0f);
            Cache[k] = m;
            return m;
        }

        // ------------------------------------------------------------------ noise
        private static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 2246822519);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xffffff) / 16777215f;
            }
        }

        /// <summary>Tileable value noise, period in cells.</summary>
        private static float ValueNoise(float x, float y, int period, int seed)
        {
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3 - 2 * fx);
            fy = fy * fy * (3 - 2 * fy);
            int ax = ((x0 % period) + period) % period, ay = ((y0 % period) + period) % period;
            int bx = (ax + 1) % period, by = (ay + 1) % period;
            float a = Hash(ax, ay, seed), b = Hash(bx, ay, seed), c = Hash(ax, by, seed), d = Hash(bx, by, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        /// <summary>Fractal tileable noise over a texture of given size (u,v in pixels).</summary>
        private static float Fbm(float u, float v, int size, int baseCells, int octaves, int seed)
        {
            float sum = 0, amp = 0.5f, norm = 0;
            int cells = baseCells;
            for (int o = 0; o < octaves; o++)
            {
                sum += ValueNoise(u / size * cells, v / size * cells, cells, seed + o * 31) * amp;
                norm += amp;
                amp *= 0.5f;
                cells *= 2;
            }
            return sum / norm;
        }

        private static Texture2D NewTex(string name, int size)
        {
            return new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                name = name, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4,
            };
        }

        private delegate Color PixelFn(int x, int y, int size);

        private static Texture2D Make(string name, int size, PixelFn fn)
        {
            if (TexCache.TryGetValue(name, out var cached)) return cached;
            var t = NewTex(name, size);
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    px[y * size + x] = fn(x, y, size);
            t.SetPixels32(px);
            t.Apply(true, true);
            TexCache[name] = t;
            TexKind[t] = name;
            AverageColor[t] = Average(px);
            if (Relief.TryGetValue(name, out float relief))
            {
                NormalCache[t] = MakeNormalMap(name + "_n", px, size, relief);
                MaskCache[t] = MakeMask(name + "_m", px, size);
            }
            return t;
        }

        /// <summary>
        /// Tangent-space normal map from the brightness of a tileable texture (Sobel filter,
        /// wrapping at the edges so the result tiles too). Packed so that both Unity decoders work:
        /// RGB = xyz for platforms without DXT5nm, and A = 1 so the "x in alpha" path reads x from R.
        /// </summary>
        private static Color Average(Color32[] px)
        {
            double r = 0, g = 0, b = 0;
            foreach (var p in px) { r += p.r; g += p.g; b += p.b; }
            double n = px.Length * 255.0;
            return new Color((float)(r / n), (float)(g / n), (float)(b / n), 1f);
        }

        /// <summary>
        /// PBR mask for a procedural texture, laid out for the Standard shader: R = metallic (0),
        /// G = ambient occlusion (crevices that sit lower than their surroundings get darker),
        /// A = smoothness (dark grooves, dirt and mortar are rougher than the worn tops).
        /// </summary>
        private static Texture2D MakeMask(string name, Color32[] src, int size)
        {
            var h = new float[size * size];
            for (int i = 0; i < h.Length; i++)
                h[i] = (src[i].r * 0.299f + src[i].g * 0.587f + src[i].b * 0.114f) / 255f;
            var fine = (float[])h.Clone();
            BoxBlur(fine, size, 1);
            var wide = (float[])h.Clone();
            BoxBlur(wide, size, 4);
            BoxBlur(wide, size, 4);
            float min = 1f, max = 0f;
            foreach (var v in fine) { if (v < min) min = v; if (v > max) max = v; }
            float range = Mathf.Max(0.05f, max - min);
            var px = new Color32[size * size];
            for (int i = 0; i < px.Length; i++)
            {
                float cavity = Mathf.Clamp01((wide[i] - fine[i]) * 4f);
                float ao = Mathf.Clamp(1f - cavity, 0.35f, 1f);
                float height = (fine[i] - min) / range;
                float smooth = Mathf.Lerp(0.45f, 1f, height) * Mathf.Lerp(1f, 0.6f, cavity);
                px[i] = new Color32(0, (byte)(ao * 255f), 0, (byte)(Mathf.Clamp01(smooth) * 255f));
            }
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true, true)
            {
                name = name, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4,
            };
            t.SetPixels32(px);
            t.Apply(true, true);
            return t;
        }

        private static void BoxBlur(float[] h, int size, int r)
        {
            var tmp = new float[h.Length];
            float inv = 1f / (2 * r + 1);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float sum = 0;
                    for (int i = -r; i <= r; i++) sum += h[y * size + ((x + i + size) % size)];
                    tmp[y * size + x] = sum * inv;
                }
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float sum = 0;
                    for (int i = -r; i <= r; i++) sum += tmp[((y + i + size) % size) * size + x];
                    h[y * size + x] = sum * inv;
                }
        }

        private static Texture2D MakeNormalMap(string name, Color32[] src, int size, float strength)
        {
            var h = new float[size * size];
            for (int i = 0; i < h.Length; i++)
                h[i] = (src[i].r * 0.299f + src[i].g * 0.587f + src[i].b * 0.114f) / 255f;
            // soften the height first (wrapping box blur, radius 2): hard steps in the texture would
            // otherwise become jagged, stair-stepped ridges, and single-pixel patterns would shimmer
            BoxBlur(h, size, 2);
            BoxBlur(h, size, 2);
            float H(int x, int y) => h[((y + size) % size) * size + ((x + size) % size)];

            var px = new Color32[size * size];
            // the filters below are written for 256 px textures; keep the relief similar on 128 px ones
            float k = strength * (size / 256f) * 2f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (H(x + 1, y - 1) + 2f * H(x + 1, y) + H(x + 1, y + 1))
                             - (H(x - 1, y - 1) + 2f * H(x - 1, y) + H(x - 1, y + 1));
                    float dy = (H(x - 1, y + 1) + 2f * H(x, y + 1) + H(x + 1, y + 1))
                             - (H(x - 1, y - 1) + 2f * H(x, y - 1) + H(x + 1, y - 1));
                    var n = new Vector3(-dx * k, -dy * k, 1f).normalized;
                    px[y * size + x] = new Color32(
                        (byte)Mathf.RoundToInt((n.x * 0.5f + 0.5f) * 255f),
                        (byte)Mathf.RoundToInt((n.y * 0.5f + 0.5f) * 255f),
                        (byte)Mathf.RoundToInt((n.z * 0.5f + 0.5f) * 255f),
                        255);
                }
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true, true)
            {
                name = name, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4,
            };
            t.SetPixels32(px);
            t.Apply(true, true);
            return t;
        }

        // ------------------------------------------------------------------ textures (grayscale-ish, tinted by material colour)
        public static Texture2D FloorBoards() => Make("floorboards", 256, (x, y, s) =>
        {
            const int plank = 32;
            int row = y / plank;
            float offset = Hash(row, 0, 7) * s;
            float u = (x + offset) % s;
            int seg = (int)(u / 128f);
            float grain = Fbm(u * 0.25f, y * 4f, s, 4, 3, 11 + row) * 0.5f + Fbm(u, y, s, 16, 2, 3) * 0.5f;
            float tone = 0.62f + Hash(row, seg, 9) * 0.28f;
            float v = tone * (0.75f + grain * 0.4f);
            if (y % plank < 2 || (u % 128f) < 1.5f) v *= 0.35f;
            float wear = Fbm(x, y, s, 3, 3, 99);
            v *= 0.85f + wear * 0.25f;
            return new Color(v, v * 0.82f, v * 0.64f);
        });

        public static Texture2D Wallpaper() => Make("wallpaper", 256, (x, y, s) =>
        {
            // damask: a mirrored leaf/medallion motif on a half-drop repeat, thin pinstripes between
            int cell = 64;
            int col = x / cell;
            float yy = (y + (col % 2) * cell / 2) % cell;
            float px = Mathf.Abs((x % cell) - cell / 2f) / (cell / 2f), py = (yy - cell / 2f) / (cell / 2f);
            float petal = Mathf.Abs(Mathf.Sin(py * 4.2f + px * 2.4f)) * (1f - px) - Mathf.Abs(py) * 0.55f;
            float medallion = 1f - Mathf.Clamp01(Mathf.Abs(Mathf.Sqrt(px * px + py * py * 1.6f) - 0.38f) * 14f);
            float motif = Mathf.Max(petal > 0.38f ? 1f : 0f, medallion);
            float pin = (x % cell) == 0 || (x % cell) == 1 ? 1f : 0f;
            float v = (1f - motif * 0.17f - pin * 0.12f) * (0.92f + Fbm(x, y, s, 32, 2, 5) * 0.08f);

            // damp: blotches plus streaks running down
            float stain = Fbm(x, y, s, 3, 4, 41);
            float damp = Mathf.Clamp01((stain - 0.55f) * 3f);
            float streak = Fbm(x * 6f, y * 0.25f, s, 8, 3, 43);
            damp = Mathf.Max(damp, Mathf.Clamp01((streak - 0.66f) * 4f) * 0.8f);
            v *= 1f - damp * 0.45f;
            // peeling: patches where the paper is gone, a dark lip around them
            float peel = Fbm(x, y, s, 5, 4, 47);
            if (peel > 0.7f) v = 0.62f + Fbm(x, y, s, 16, 2, 48) * 0.12f;
            else if (peel > 0.675f) v *= 0.55f;
            if (y < 10) v *= 0.6f; // skirting shadow
            return new Color(v, v * 0.96f, v * 0.9f);
        });

        public static Texture2D Stone() => Make("stone", 256, (x, y, s) =>
        {
            const int bh = 32, bw = 64;
            int row = y / bh;
            int ox = row % 2 == 0 ? 0 : bw / 2;
            int bx = (x + ox) % s / bw;
            bool mortar = y % bh < 3 || (x + ox) % bw < 3;
            float tone = 0.55f + Hash(bx, row, 17) * 0.3f;
            float n = Fbm(x, y, s, 8, 4, 23);
            float v = mortar ? 0.25f + n * 0.1f : tone * (0.7f + n * 0.5f);
            return new Color(v, v * 0.97f, v * 0.92f);
        });

        public static Texture2D RoughStone() => Make("roughstone", 256, (x, y, s) =>
        {
            float n = Fbm(x, y, s, 6, 5, 61);
            float c = Fbm(x, y, s, 24, 2, 62);
            float v = 0.35f + n * 0.5f + (c > 0.7f ? -0.15f : 0);
            return new Color(v, v * 0.98f, v * 0.95f);
        });

        public static Texture2D Tiles() => Make("tiles", 256, (x, y, s) =>
        {
            const int t = 32;
            bool grout = x % t < 2 || y % t < 2;
            bool dark = ((x / t) + (y / t)) % 2 == 0;
            float n = Fbm(x, y, s, 8, 3, 71);
            float v = grout ? 0.3f : (dark ? 0.35f : 0.85f) * (0.85f + n * 0.25f);
            float dirt = Fbm(x, y, s, 4, 3, 72);
            v *= 0.8f + dirt * 0.25f;
            return new Color(v, v, v * 0.95f);
        });

        public static Texture2D Plaster() => Make("plaster", 128, (x, y, s) =>
        {
            float n = Fbm(x, y, s, 8, 4, 81);
            float crack = Mathf.Abs(Fbm(x, y, s, 4, 3, 82) - 0.5f) < 0.012f ? 0.6f : 1f;
            float v = (0.7f + n * 0.3f) * crack;
            return new Color(v, v, v * 0.96f);
        });

        public static Texture2D Wood() => Make("wood", 128, (x, y, s) =>
        {
            float g = Fbm(x * 0.3f, y * 3f, s, 4, 3, 91);
            float ring = Mathf.Sin((x + g * 40f) * 0.35f) * 0.5f + 0.5f;
            float v = 0.55f + ring * 0.15f + g * 0.3f;
            return new Color(v, v * 0.8f, v * 0.62f);
        });

        /// <summary>Pale, mottled dead skin with thin dark veins and grime (the Hollow).</summary>
        public static Texture2D Flesh() => Make("flesh", 256, (x, y, s) =>
        {
            float mottle = Fbm(x, y, s, 6, 4, 41);
            float veinA = 1f - Mathf.Clamp01(Mathf.Abs(Fbm(x, y, s, 5, 3, 57) - 0.5f) * 26f);
            float veinB = 1f - Mathf.Clamp01(Mathf.Abs(Fbm(x, y, s, 9, 2, 61) - 0.5f) * 34f);
            float vein = Mathf.Max(veinA, veinB * 0.6f);
            float grime = Mathf.Clamp01((Fbm(x, y, s, 3, 4, 73) - 0.52f) * 3.2f);
            float pores = Hash(x, y, 83) < 0.04f ? 0.06f : 0f;
            float v = 0.8f + (mottle - 0.5f) * 0.38f - pores;
            float r = v - vein * 0.26f - grime * 0.42f;
            float g = v * 0.97f - vein * 0.2f - grime * 0.46f;
            float b = v * 0.94f - vein * 0.07f - grime * 0.5f;
            return new Color(r, g, b, 1f);
        });

        /// <summary>Sturdy work fabric: twill, panel seams with stitching, rubbed and dirty patches.</summary>
        public static Texture2D Workwear() => Make("workwear", 256, (x, y, s) =>
        {
            float twill = ((x + y) % 6 < 3) ? 1f : 0.93f;
            float n = Fbm(x, y, s, 16, 3, 151);
            float v = twill * (0.8f + n * 0.22f);
            int sx = x % 128, sy = y % 128;
            if (sx < 2 || sy < 2) v *= 0.62f; // seam
            else if ((sx == 5 || sy == 5) && ((x + y) / 4) % 2 == 0) v *= 0.8f; // stitching
            float wear = Fbm(x, y, s, 4, 4, 153);
            if (wear > 0.62f) v *= 1.08f; // rubbed lighter
            float dirt = Mathf.Clamp01((Fbm(x, y, s, 6, 3, 157) - 0.58f) * 3f);
            v *= 1f - dirt * 0.3f;
            return new Color(v, v, v * 0.97f);
        });

        /// <summary>Subtle skin variation (tinted by the material colour).</summary>
        public static Texture2D Skin() => Make("skin", 128, (x, y, s) =>
        {
            float n = Fbm(x, y, s, 8, 4, 161);
            float v = 0.92f + n * 0.1f;
            return new Color(v, v * 0.98f, v * 0.97f);
        });

        /// <summary>Hair strands running along the texture's v axis.</summary>
        public static Texture2D Hair() => Make("hair", 128, (x, y, s) =>
        {
            const int rows = 4;
            int row = y * rows / s;
            float f = (y * rows % s) / (float)s;
            f = f * f * (3 - 2 * f);
            float strand = Mathf.Lerp(Hash(x / 2, row, 171), Hash(x / 2, (row + 1) % rows, 171), f);
            float fine = Hash(x, 0, 173);
            float v = 0.7f + strand * 0.35f + fine * 0.12f;
            return new Color(v, v, v);
        });

        public static Texture2D Fabric() => Make("fabric", 128, (x, y, s) =>
        {
            float weave = ((x % 4 < 2) ^ (y % 4 < 2)) ? 0.92f : 1f;
            float n = Fbm(x, y, s, 8, 3, 101);
            float v = weave * (0.75f + n * 0.3f);
            return new Color(v, v, v);
        });

        public static Texture2D Metal() => Make("metal", 128, (x, y, s) =>
        {
            float n = Fbm(x, y, s, 8, 4, 111);
            float rust = Mathf.Clamp01((Fbm(x, y, s, 4, 3, 112) - 0.5f) * 3f);
            float v = 0.55f + n * 0.3f;
            return new Color(v * (1f + rust * 0.4f), v * (1f - rust * 0.2f), v * (1f - rust * 0.45f));
        });

        public static Texture2D Paper() => Make("paper", 128, (x, y, s) =>
        {
            float n = Fbm(x, y, s, 8, 3, 121);
            float line = y % 12 == 0 && x > 10 && x < 118 ? 0.8f : 1f;
            float scribble = y % 12 > 3 && y % 12 < 8 && x > 12 && x < 112 && Hash(x / 5, y / 12, 3) > 0.35f ? 0.45f : 1f;
            float v = (0.88f + n * 0.12f) * line * scribble;
            return new Color(v, v * 0.95f, v * 0.82f);
        });

        public static Texture2D SoftDot() => Make("softdot", 64, (x, y, s) =>
        {
            float dx = (x - s / 2f + 0.5f) / (s / 2f), dy = (y - s / 2f + 0.5f) / (s / 2f);
            float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
            return new Color(1, 1, 1, a * a);
        });

        public static Texture2D Smoke() => Make("smoke", 128, (x, y, s) =>
        {
            float dx = (x - s / 2f + 0.5f) / (s / 2f), dy = (y - s / 2f + 0.5f) / (s / 2f);
            float r = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
            float n = Fbm(x, y, s, 4, 4, 131);
            return new Color(1, 1, 1, Mathf.Clamp01(r * r * (n * 1.6f - 0.2f)));
        });

        /// <summary>Cookie texture for the flashlight: bright core, faint ring, dirty lens.</summary>
        public static Texture2D FlashlightCookie()
        {
            if (TexCache.TryGetValue("cookie", out var c)) return c;
            const int s = 128;
            var t = new Texture2D(s, s, TextureFormat.RGBA32, false) { name = "cookie", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[s * s];
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float dx = (x - s / 2f + 0.5f) / (s / 2f), dy = (y - s / 2f + 0.5f) / (s / 2f);
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    // a wide, even disc with a hot centre, a soft edge and a faint outer ring
                    float disc = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.42f, 0.9f, r));
                    float hot = Mathf.Pow(Mathf.Clamp01(1f - r * 2.2f), 2f) * 0.35f;
                    float ring = Mathf.Exp(-Mathf.Pow((r - 0.62f) * 10f, 2)) * 0.18f;
                    float dirt = 0.86f + Fbm(x, y, s, 6, 3, 141) * 0.14f;
                    float v = Mathf.Clamp01((disc * 0.78f + hot + ring) * dirt);
                    if (r > 0.98f) v = 0;
                    byte b = (byte)(v * 255);
                    px[y * s + x] = new Color32(b, b, b, b);
                }
            t.SetPixels32(px);
            t.Apply(false, true);
            TexCache["cookie"] = t;
            return t;
        }

        public static Color Hex(string hex, Color fallback)
        {
            if (hex != null && ColorUtility.TryParseHtmlString(hex, out var c)) return c;
            return fallback;
        }
    }
}
