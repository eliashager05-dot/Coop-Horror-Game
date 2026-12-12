using UnityEngine;

namespace Nachtwache.Game.View
{
    /// <summary>
    /// Image effect on the player camera (Built-in pipeline): grain, vignette, chromatic
    /// fringes and a cold, desaturated grade (see Resources/Nachtwache/ScreenFx.shader).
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
            _mat.SetColor(ShadowTintId, new Color(0.86f, 0.97f, 1.05f));
            _mat.SetColor(HighTintId, new Color(1.06f, 1.0f, 0.9f));
            Graphics.Blit(src, dst, _mat);
        }
    }
}
