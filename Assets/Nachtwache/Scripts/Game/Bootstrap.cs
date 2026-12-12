using UnityEngine;

namespace Nachtwache.Game
{
    /// <summary>
    /// Entry point. Creates the whole game procedurally when Play starts in ANY scene,
    /// so the project needs no hand-authored scenes or prefabs. (Open Assets/Nachtwache/
    /// Scenes/Main.unity or any empty scene and press Play.)
    /// </summary>
    public static class Bootstrap
    {
        private static bool _started;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Init()
        {
            if (_started) return;
            _started = true;

            Core.Log.InfoSink = s => Debug.Log(s);
            Core.Log.WarnSink = s => Debug.LogWarning(s);
            Core.Log.ErrorSink = s => Debug.LogError(s);

            Application.targetFrameRate = 144;
            QualitySettings.vSyncCount = 1;

            // Remove default scene camera/light – the game builds its own
            foreach (var cam in Object.FindObjectsByType<Camera>(FindObjectsSortMode.None)) Object.Destroy(cam.gameObject);
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) Object.Destroy(l.gameObject);

            var root = new GameObject("Nachtwache");
            Object.DontDestroyOnLoad(root);
            root.AddComponent<GameApp>();
        }
    }
}
