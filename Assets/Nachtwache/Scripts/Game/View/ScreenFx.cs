using UnityEngine;

namespace Nachtwache.Game.View
{
    /// <summary>
    /// Image effect on the player camera (Built-in pipeline): ambient occlusion, exposure and
    /// filmic tone mapping, bloom around lamps and glowing things, grain, vignette, chromatic
    /// fringes and a cold, desaturated grade
    /// (see Resources/Nachtwache/ScreenFx.shader).
    /// <see cref="Fear"/> is driven by the game (Hollow nearby / hunting) and intensifies it.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class ScreenFx : MonoBehaviour
    {
        /// <summary>0 = calm, 1 = the Hollow is right here.</summary>
        public float Fear;

        private Material _mat;
        private float _fearShown;
        private static readonly int GrainId = Shader.PropertyToID("_Grain");
        private static readonly int VignetteId = Shader.PropertyToID("_Vignette");
        private static readonly int AberrationId = Shader.PropertyToID("_Aberration");
        private static readonly int DesatId = Shader.PropertyToID("_Desat");
        private static readonly int ContrastId = Shader.PropertyToID("_Contrast");
        private static readonly int LiftId = Shader.PropertyToID("_Lift");
        private static readonly int SeedId = Shader.PropertyToID("_Seed");
        private static readonly int FearId = Shader.PropertyToID("_Fear");
        private static readonly int PulseId = Shader.PropertyToID("_Pulse");
        private static readonly int ShadowTintId = Shader.PropertyToID("_ShadowTint");
        private static readonly int HighTintId = Shader.PropertyToID("_HighTint");
        private static readonly int BloomId = Shader.PropertyToID("_Bloom");
        private static readonly int BloomTexId = Shader.PropertyToID("_BloomTex");
        private static readonly int BaseTexId = Shader.PropertyToID("_BaseTex");
        private static readonly int ThresholdId = Shader.PropertyToID("_Threshold");
        private static readonly int KneeId = Shader.PropertyToID("_Knee");

        private static readonly int ExposureId = Shader.PropertyToID("_Exposure");
        private static readonly int AOAmountId = Shader.PropertyToID("_AOAmount");
        private static readonly int AOTexId = Shader.PropertyToID("_AOTex");
        private static readonly int AORadiusId = Shader.PropertyToID("_AORadius");
        private static readonly int AOIntensityId = Shader.PropertyToID("_AOIntensity");
        private static readonly int AOFadeId = Shader.PropertyToID("_AOFade");
        private static readonly int AOSizeId = Shader.PropertyToID("_AOSize");
        private static readonly int BlurDirId = Shader.PropertyToID("_BlurDir");

        /// <summary>Overall brightness before the tone curve (linear colour space only).</summary>
        public float Exposure = 1.0f;
        /// <summary>Ambient occlusion on/off (needs the camera's depth+normals pass).</summary>
        public bool AmbientOcclusion = true;

        private const int PassFinal = 0, PassPrefilter = 1, PassDown = 2, PassUp = 3, PassAO = 4, PassAOBlur = 5;
        private Camera _cam;
        private const int MaxBloomLevels = 6;
        private readonly RenderTexture[] _down = new RenderTexture[MaxBloomLevels];
        private readonly RenderTexture[] _up = new RenderTexture[MaxBloomLevels];

        private void Awake()
        {
            var shader = Resources.Load<Shader>("Nachtwache/ScreenFx");
            if (shader == null || !shader.isSupported)
            {
                Debug.LogWarning("[ScreenFx] Shader nicht verfügbar – Bildeffekte aus.");
                enabled = false;
                return;
            }
            _mat = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            _cam = GetComponent<Camera>();
        }

        private void OnEnable()
        {
            if (_cam == null) _cam = GetComponent<Camera>();
            if (_cam != null && AmbientOcclusion) _cam.depthTextureMode |= DepthTextureMode.DepthNormals;
        }

        private void OnDisable()
        {
            if (_cam != null) _cam.depthTextureMode &= ~DepthTextureMode.DepthNormals;
        }

        private void OnDestroy()
        {
            if (_mat != null) Destroy(_mat);
        }

        private void OnRenderImage(RenderTexture src, RenderTexture dst)
        {
            if (_mat == null)
            {
                Graphics.Blit(src, dst);
                return;
            }
            _fearShown = Mathf.MoveTowards(_fearShown, Mathf.Clamp01(Fear), Time.unscaledDeltaTime * 1.5f);
            float t = Time.unscaledTime;
            // grain changes at ~24 fps like film, not every frame
            float seed = Mathf.Floor(t * 24f) * 17.31f % 1000f;
            // heartbeat-like double pulse (~70 bpm)
            float beat = (t * 1.15f) % 1f;
            float pulse = Mathf.Exp(-beat * 18f) + 0.6f * Mathf.Exp(-Mathf.Abs(beat - 0.22f) * 18f);

            _mat.SetFloat(GrainId, 0.085f);
            _mat.SetFloat(VignetteId, 1.35f);
            _mat.SetFloat(AberrationId, 0.022f);
            _mat.SetFloat(DesatId, 0.32f);
            _mat.SetFloat(ContrastId, 1.12f);
            _mat.SetFloat(LiftId, 0.018f);
            _mat.SetFloat(SeedId, seed);
            _mat.SetFloat(FearId, _fearShown);
            _mat.SetFloat(PulseId, pulse);
            // vectors, not colours: the grade works on display values and must not be converted
            _mat.SetVector(ShadowTintId, new Vector4(0.86f, 0.97f, 1.05f, 1f));
            _mat.SetVector(HighTintId, new Vector4(1.06f, 1.0f, 0.9f, 1f));
            _mat.SetFloat(ExposureId, Exposure);

            var ao = AmbientOcclusion ? BuildAO(src) : null;
            _mat.SetTexture(AOTexId, ao != null ? (Texture)ao : Texture2D.whiteTexture);
            _mat.SetFloat(AOAmountId, ao != null ? 1f : 0f);

            var bloom = BuildBloom(src, out int levels);
            if (bloom != null)
            {
                _mat.SetTexture(BloomTexId, bloom);
                // the upsample chain adds every level, so scale by how many there are
                _mat.SetFloat(BloomId, (0.9f + _fearShown * 0.4f) / levels);
            }
            else
            {
                _mat.SetTexture(BloomTexId, Texture2D.blackTexture);
                _mat.SetFloat(BloomId, 0f);
            }
            Graphics.Blit(src, dst, _mat, PassFinal);
            ReleaseBloom();
            if (ao != null) RenderTexture.ReleaseTemporary(ao);
        }

        /// <summary>
        /// Contact shadows: corners, the gap under furniture, where a wall meets the floor. Estimated
        /// at half resolution from the depth+normals texture, then blurred without crossing edges.
        /// </summary>
        private RenderTexture BuildAO(RenderTexture src)
        {
            if (_cam == null || (_cam.depthTextureMode & DepthTextureMode.DepthNormals) == 0)
            {
                if (_cam != null) _cam.depthTextureMode |= DepthTextureMode.DepthNormals; // from next frame
                return null;
            }
            int w = Mathf.Max(16, src.width / 2), h = Mathf.Max(16, src.height / 2);
            var fmt = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.R8) ? RenderTextureFormat.R8 : RenderTextureFormat.ARGB32;
            var a = RenderTexture.GetTemporary(w, h, 0, fmt, RenderTextureReadWrite.Linear);
            var b = RenderTexture.GetTemporary(w, h, 0, fmt, RenderTextureReadWrite.Linear);
            a.filterMode = b.filterMode = FilterMode.Bilinear;
            _mat.SetFloat(AORadiusId, 0.45f);
            _mat.SetFloat(AOIntensityId, 1.1f);
            _mat.SetFloat(AOFadeId, 22f);
            _mat.SetVector(AOSizeId, new Vector4(w, h, 0, 0));
            Graphics.Blit(src, a, _mat, PassAO);
            _mat.SetVector(BlurDirId, new Vector4(1f / w, 0, 0, 0));
            Graphics.Blit(a, b, _mat, PassAOBlur);
            _mat.SetVector(BlurDirId, new Vector4(0, 1f / h, 0, 0));
            Graphics.Blit(b, a, _mat, PassAOBlur);
            RenderTexture.ReleaseTemporary(b);
            return a;
        }

        /// <summary>
        /// Bright pass at half resolution, then a chain of ever smaller blurred copies that are
        /// added back together on the way up. Lamp bulbs, candle flames, glowing eyes and seals
        /// get a soft halo; the surfaces lit by the flashlight stay below the threshold.
        /// </summary>
        private RenderTexture BuildBloom(RenderTexture src, out int levels)
        {
            levels = 0;
            int w = src.width / 2, h = src.height / 2;
            if (w < 16 || h < 16) return null;
            var fmt = src.format;
            // high enough that the flashlight's shiny highlights on skin or cloth right in front of
            // the player do not glow; lamps and other emissive parts are made bright enough to pass it
            bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
            _mat.SetFloat(ThresholdId, linear ? 3.0f : 2.0f);
            _mat.SetFloat(KneeId, linear ? 1.0f : 0.4f);

            for (int i = 0; i < MaxBloomLevels && w >= 8 && h >= 8; i++)
            {
                _down[i] = RenderTexture.GetTemporary(w, h, 0, fmt);
                _down[i].filterMode = FilterMode.Bilinear;
                Graphics.Blit(i == 0 ? src : _down[i - 1], _down[i], _mat, i == 0 ? PassPrefilter : PassDown);
                levels++;
                w /= 2;
                h /= 2;
            }
            var last = _down[levels - 1];
            for (int i = levels - 2; i >= 0; i--)
            {
                _up[i] = RenderTexture.GetTemporary(_down[i].width, _down[i].height, 0, fmt);
                _up[i].filterMode = FilterMode.Bilinear;
                _mat.SetTexture(BaseTexId, _down[i]);
                Graphics.Blit(last, _up[i], _mat, PassUp);
                last = _up[i];
            }
            return last;
        }

        private void ReleaseBloom()
        {
            for (int i = 0; i < MaxBloomLevels; i++)
            {
                if (_down[i] != null) RenderTexture.ReleaseTemporary(_down[i]);
                if (_up[i] != null) RenderTexture.ReleaseTemporary(_up[i]);
                _down[i] = null;
                _up[i] = null;
            }
        }
    }
}
