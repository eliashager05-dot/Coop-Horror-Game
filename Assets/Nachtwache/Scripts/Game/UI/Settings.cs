using UnityEngine;

namespace Nachtwache.Game.UI
{
    /// <summary>Player settings persisted in PlayerPrefs.</summary>
    public sealed class Settings
    {
        public string PlayerName = "Ermittler";
        public string LastAddress = "127.0.0.1";
        public float MouseSensitivity = 1f;
        public bool InvertY;
        public float MasterVolume = 0.9f;
        public float MusicVolume = 0.7f;
        public float SfxVolume = 1f;
        public float Brightness = 1f;
        public float Fov = 75f;
        public int ShadowQuality = 2; // 0 off, 1 low, 2 high
        public bool VoiceEnabled = true;
        /// <summary>false: push-to-talk [V]; true: voice activation (open microphone).</summary>
        public bool VoiceOpenMic;
        public float VoiceVolume = 1f;
        public bool ScreenEffects = true; // grain, vignette, grading
        /// <summary>Beginner tips (first-minute tutorial + one-time hints).</summary>
        public bool Tutorial = true;
        /// <summary>The basic steps were completed once; afterwards only situational hints appear.</summary>
        public bool TutorialBasicsDone;

        public static Settings Load()
        {
            var s = new Settings
            {
                PlayerName = PlayerPrefs.GetString("nw.name", "Ermittler"),
                LastAddress = PlayerPrefs.GetString("nw.addr", "127.0.0.1"),
                MouseSensitivity = PlayerPrefs.GetFloat("nw.sens", 1f),
                InvertY = PlayerPrefs.GetInt("nw.invy", 0) == 1,
                MasterVolume = PlayerPrefs.GetFloat("nw.vol", 0.9f),
                MusicVolume = PlayerPrefs.GetFloat("nw.music", 0.7f),
                SfxVolume = PlayerPrefs.GetFloat("nw.sfx", 1f),
                Brightness = PlayerPrefs.GetFloat("nw.bright", 1f),
                Fov = PlayerPrefs.GetFloat("nw.fov", 75f),
                ShadowQuality = PlayerPrefs.GetInt("nw.shadow", 2),
                VoiceEnabled = PlayerPrefs.GetInt("nw.voice2", 1) == 1,
                VoiceOpenMic = PlayerPrefs.GetInt("nw.openmic", 0) == 1,
                VoiceVolume = PlayerPrefs.GetFloat("nw.voicevol", 1f),
                ScreenEffects = PlayerPrefs.GetInt("nw.fx", 1) == 1,
                Tutorial = PlayerPrefs.GetInt("nw.tut", 1) == 1,
                TutorialBasicsDone = PlayerPrefs.GetInt("nw.tutdone", 0) == 1,
            };
            return s;
        }

        public void Save()
        {
            PlayerPrefs.SetString("nw.name", PlayerName);
            PlayerPrefs.SetString("nw.addr", LastAddress);
            PlayerPrefs.SetFloat("nw.sens", MouseSensitivity);
            PlayerPrefs.SetInt("nw.invy", InvertY ? 1 : 0);
            PlayerPrefs.SetFloat("nw.vol", MasterVolume);
            PlayerPrefs.SetFloat("nw.music", MusicVolume);
            PlayerPrefs.SetFloat("nw.sfx", SfxVolume);
            PlayerPrefs.SetFloat("nw.bright", Brightness);
            PlayerPrefs.SetFloat("nw.fov", Fov);
            PlayerPrefs.SetInt("nw.shadow", ShadowQuality);
            PlayerPrefs.SetInt("nw.voice2", VoiceEnabled ? 1 : 0);
            PlayerPrefs.SetInt("nw.openmic", VoiceOpenMic ? 1 : 0);
            PlayerPrefs.SetFloat("nw.voicevol", VoiceVolume);
            PlayerPrefs.SetInt("nw.fx", ScreenEffects ? 1 : 0);
            PlayerPrefs.SetInt("nw.tut", Tutorial ? 1 : 0);
            PlayerPrefs.SetInt("nw.tutdone", TutorialBasicsDone ? 1 : 0);
            PlayerPrefs.Save();
        }

        public void Apply()
        {
            AudioListener.volume = MasterVolume;
            QualitySettings.shadows = ShadowQuality == 0 ? UnityEngine.ShadowQuality.Disable : UnityEngine.ShadowQuality.All;
            QualitySettings.shadowResolution = ShadowQuality >= 2 ? ShadowResolution.VeryHigh : ShadowResolution.Medium;
            QualitySettings.shadowDistance = 30f;
            // the quality slider also smooths jagged edges (MSAA) and keeps floors sharp at
            // grazing angles (anisotropic filtering)
            // (only on change: Apply runs every frame while the settings menu is open)
            int msaa = ShadowQuality >= 2 ? 4 : ShadowQuality == 1 ? 2 : 0;
            if (QualitySettings.antiAliasing != msaa) QualitySettings.antiAliasing = msaa;
            var aniso = ShadowQuality == 0 ? AnisotropicFiltering.Enable : AnisotropicFiltering.ForceEnable;
            if (QualitySettings.anisotropicFiltering != aniso) QualitySettings.anisotropicFiltering = aniso;
        }
    }
}
