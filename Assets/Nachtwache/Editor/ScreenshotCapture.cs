using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using Nachtwache.Core;
using Nachtwache.Core.Net;
using Nachtwache.Core.Sim;
using Nachtwache.Game;
using Nachtwache.Game.Net;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Nachtwache.EditorTools
{
    /// <summary>
    /// Automated screenshots from a running solo game. Meant for batch mode:
    ///   Unity.exe -batchmode -projectPath . -executeMethod Nachtwache.EditorTools.ScreenshotCapture.Run -logFile Logs/unity-screenshots.log
    /// (needs a graphics device, so no -nographics). Also available from the menu.
    /// Enters play mode, starts a solo game, freezes the enemy AI and the director, places the
    /// player (and the enemy) on the host and renders the player camera into PNGs under
    /// Screenshots/. Writes Screenshots/report.txt with all errors/exceptions logged during play.
    /// The editor exits afterwards in batch mode (code 0 = all shots taken, no exceptions).
    /// </summary>
    [InitializeOnLoad]
    public static class ScreenshotCapture
    {
        private const string ActiveKey = "Nachtwache.Screenshots.Active";
        private const string ScenePath = "Assets/Nachtwache/Scenes/Main.unity";
        private const int Width = 1920, Height = 1080;
        private const double Timeout = 180;

        private static readonly string OutDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Screenshots"));
        private static readonly List<string> Problems = new List<string>();
        private static readonly List<string> Taken = new List<string>();
        private static int _step;
        private static double _stepAt, _startedAt;
        private static bool _hooked;

        static ScreenshotCapture()
        {
            // play mode entry reloads the domain: pick the run up again afterwards
            if (SessionState.GetBool(ActiveKey, false)) Hook();
        }

        [MenuItem("Nachtwache/Screenshots aufnehmen")]
        public static void Run()
        {
            Directory.CreateDirectory(OutDir);
            if (!File.Exists(ScenePath)) NachtwacheProjectSetup.Run();
            if (File.Exists(ScenePath)) EditorSceneManager.OpenScene(ScenePath);
            SessionState.SetBool(ActiveKey, true);
            Debug.Log("[Screenshots] starte Play Mode …");
            Hook();
            EditorApplication.isPlaying = true;
        }

        private static void Hook()
        {
            if (_hooked) return;
            _hooked = true;
            _step = 0;
            _startedAt = _stepAt = EditorApplication.timeSinceStartup;
            Application.logMessageReceived += OnLog;
            EditorApplication.update += Tick;
        }

        private static void OnLog(string message, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                Problems.Add($"{type}: {message}\n{stack}");
        }

        private static double Since => EditorApplication.timeSinceStartup - _stepAt;

        private static void Next()
        {
            _step++;
            _stepAt = EditorApplication.timeSinceStartup;
        }

        private static void Tick()
        {
            try
            {
                if (EditorApplication.timeSinceStartup - _startedAt > Timeout)
                {
                    Problems.Add($"Timeout in Schritt {_step}");
                    Finish();
                    return;
                }
                if (!EditorApplication.isPlaying) return;
                Step();
            }
            catch (Exception ex)
            {
                Problems.Add("Screenshot-Treiber: " + ex);
                Finish();
            }
        }

        private static void Step()
        {
            var app = UnityEngine.Object.FindFirstObjectByType<GameApp>();
            if (app == null) return;
            var net = Field<NetSession>(app, "_net");
            var game = Field<ClientGame>(app, "_game");
            var session = net?.Lobby?.Session;

            switch (_step)
            {
                case 0: // main menu is up: start a solo session
                    if (Since < 1.0) return;
                    typeof(GameApp).GetMethod("StartSolo", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(app, null);
                    Next();
                    return;
                case 1: // solo lobby: start the game
                    if (net == null || Since < 0.5) return;
                    net.Send(new LobbyStartMsg());
                    Next();
                    return;
                case 2: // wait for the first snapshots, then freeze the AI so the shots are reproducible
                    if (game == null || session == null || game.Local == null || game.LastSnap == null || Since < 3.0) return;
                    session.Enemy.Frozen = true;
                    session.Director.Frozen = true;
                    session.GraceUntil = float.MaxValue;
                    // the enemy starts in the cellar vault – park it far away from the first shots
                    session.Enemy.Teleport(2, 36.5f, 8.5f);
                    session.Enemy.Visible = false;
                    PlacePlayer(session, game, 1, 21.5f, 28.8f, MathF.PI); // entrance hall, looking into the house
                    Next();
                    return;
                case 3:
                    if (Since < 2.0) return;
                    Shoot(game, "01_eingangshalle");
                    PlacePlayer(session, game, 1, 23.5f, 22.0f, 0f); // turned around: towards the portal
                    Next();
                    return;
                case 4:
                    if (Since < 1.5) return;
                    Shoot(game, "02_eingangshalle_portal");
                    // cellar corridor (unpowered – only the flashlight)
                    PlacePlayer(session, game, 0, 2.5f, 11.5f, MathF.PI / 2f);
                    game.Local.FlashlightOn = true;
                    Next();
                    return;
                case 5:
                    if (Since < 2.0) return;
                    Shoot(game, "03_keller_taschenlampe");
                    // the Hollow at the end of the flashlight beam
                    PlaceEnemy(session, 0, 8.5f, 11.5f, -MathF.PI / 2f, EnemyState.Observe);
                    Next();
                    return;
                case 6:
                    if (Since < 2.5) return;
                    Shoot(game, "04_gegner_keller");
                    // and close up in the lit entrance hall, hunting
                    PlacePlayer(session, game, 1, 21.5f, 28.5f, MathF.PI);
                    PlaceEnemy(session, 1, 21.5f, 25.2f, 0f, EnemyState.Hunt);
                    Next();
                    return;
                case 7:
                    if (Since < 2.5) return;
                    Shoot(game, "05_gegner_halle");
                    Finish();
                    return;
            }
        }

        private static void PlacePlayer(GameSession session, ClientGame game, int storey, float x, float z, float yaw)
        {
            var p = session.Players[game.You];
            p.SetPosition(session.Map, storey, x, z);
            p.Yaw = yaw;
            game.Local.Correct(new CorrectMsg { X = p.X, Y = p.Y, Z = p.Z, HasYaw = true, Yaw = yaw });
        }

        private static void PlaceEnemy(GameSession session, int storey, float x, float z, float yaw, EnemyState state)
        {
            var e = session.Enemy;
            e.Teleport(storey, x, z);
            e.Yaw = yaw;
            e.Visible = true;
            e.ForceState(state);
            e.SpeedNow = 0f;
        }

        private static void Shoot(ClientGame game, string name)
        {
            var cam = game.Local.Camera;
            var rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            var prevTarget = cam.targetTexture;
            var prevActive = RenderTexture.active;
            var tex = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            try
            {
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                tex.Apply();
                string path = Path.Combine(OutDir, name + ".png");
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Taken.Add(path);
                var pos = cam.transform.position;
                Debug.Log($"[Screenshots] {name}.png (Kamera {pos.x:0.0}/{pos.y:0.0}/{pos.z:0.0})");
            }
            finally
            {
                cam.targetTexture = prevTarget;
                RenderTexture.active = prevActive;
                UnityEngine.Object.DestroyImmediate(rt);
                UnityEngine.Object.DestroyImmediate(tex);
            }
        }

        private static T Field<T>(object o, string name) where T : class =>
            o.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(o) as T;

        private static void Finish()
        {
            EditorApplication.update -= Tick;
            Application.logMessageReceived -= OnLog;
            SessionState.SetBool(ActiveKey, false);
            _hooked = false;

            var sb = new StringBuilder();
            sb.AppendLine($"Screenshots: {Taken.Count}");
            foreach (var t in Taken) sb.AppendLine("  " + t);
            sb.AppendLine($"Fehler/Exceptions waehrend des Spiels: {Problems.Count}");
            foreach (var p in Problems) sb.AppendLine("---\n" + p);
            Directory.CreateDirectory(OutDir);
            File.WriteAllText(Path.Combine(OutDir, "report.txt"), sb.ToString());
            Debug.Log("[Screenshots] fertig\n" + sb);

            bool ok = Taken.Count == 5 && Problems.Count == 0;
            EditorApplication.isPlaying = false;
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }
    }
}
