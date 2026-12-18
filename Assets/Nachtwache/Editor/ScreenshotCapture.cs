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
using Nachtwache.Game.View;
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
            DriveMate();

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
                    game.Local.FlashlightOn = true;
                    Shots[0].Setup(session, game);
                    Next();
                    return;
                default: // one shot per step: wait, capture, set up the next one
                {
                    int idx = _step - 3;
                    if (Since < Shots[idx].Wait) return;
                    Shoot(game, Shots[idx].Name);
                    if (idx + 1 < Shots.Length)
                    {
                        Shots[idx + 1].Setup(session, game);
                        Next();
                    }
                    else Finish();
                    return;
                }
            }
        }

        private struct Shot
        {
            public string Name;
            public double Wait;
            public Action<GameSession, ClientGame> Setup;

            public Shot(string name, double wait, Action<GameSession, ClientGame> setup)
            {
                Name = name;
                Wait = wait;
                Setup = setup;
            }
        }

        private const float East = MathF.PI / 2f, West = -MathF.PI / 2f, North = MathF.PI, South = 0f;

        private static readonly Shot[] Shots =
        {
            // the house (the enemy parked out of sight in the attic)
            new Shot("01_eingangshalle", 2.0, (s, g) =>
            {
                HideEnemy(s);
                PlacePlayer(s, g, 1, 21.5f, 28.8f, North);
            }),
            new Shot("02_eingangshalle_portal", 1.5, (s, g) => PlacePlayer(s, g, 1, 23.5f, 22.0f, South)),
            new Shot("03_keller_taschenlampe", 2.0, (s, g) => PlacePlayer(s, g, 0, 2.5f, 11.5f, East)),
            // the Hollow
            new Shot("04_gegner_keller", 3.0, (s, g) => PlaceEnemy(s, 0, 8.5f, 11.5f, West, EnemyState.Observe, 0f)),
            new Shot("05_gegner_halle_jagd", 2.5, (s, g) =>
            {
                PlacePlayer(s, g, 1, 21.5f, 28.5f, North);
                PlaceEnemy(s, 1, 21.5f, 25.2f, South, EnemyState.Hunt, 3.5f);
            }),
            new Shot("06_gegner_beobachtet_nah", 3.5, (s, g) =>
            {
                PlacePlayer(s, g, 0, 2.5f, 11.5f, East);
                PlaceEnemy(s, 0, 4.8f, 11.5f, West, EnemyState.Observe, 0f);
            }),
            new Shot("07_gegner_jagd_keller", 2.0, (s, g) => PlaceEnemy(s, 0, 6.2f, 11.5f, West, EnemyState.Hunt, 4f)),
            new Shot("08_gegner_angriff", 2.0, (s, g) =>
            {
                PlacePlayer(s, g, 1, 21.5f, 28.5f, North);
                PlaceEnemy(s, 1, 21.5f, 26.9f, South, EnemyState.Attack, 0f);
            }),
            new Shot("09_gegner_profil", 2.5, (s, g) => PlaceEnemy(s, 1, 22.0f, 25.6f, East, EnemyState.Passive, 1.2f)),
            // a teammate (stand-in avatar, driven by this script)
            new Shot("10_mitspieler_halle", 2.6, (s, g) =>
            {
                HideEnemy(s);
                PlacePlayer(s, g, 1, 21.5f, 28.6f, North);
                g.Local.FlashlightOn = true;
                SpawnMate(g, 1, new Vector3(21.1f, 0, 21.6f), new Vector3(0, 0, 1.3f), South, -0.12f, PlayerFlags.Light | PlayerFlags.Moving);
            }),
            new Shot("11_mitspieler_keller_duckt", 2.0, (s, g) =>
            {
                PlacePlayer(s, g, 0, 2.5f, 11.5f, East);
                g.Local.FlashlightOn = true;
                SpawnMate(g, 0, new Vector3(5.4f, 0, 11.2f), Vector3.zero, West, 0.05f, PlayerFlags.Light | PlayerFlags.Crouch);
            }),
            new Shot("12_mitspieler_seite", 2.6, (s, g) =>
            {
                PlacePlayer(s, g, 1, 21.5f, 28.6f, North);
                SpawnMate(g, 1, new Vector3(19.4f, 0, 25.6f), new Vector3(1.5f, 0, 0), East, -0.25f, PlayerFlags.Light | PlayerFlags.Moving);
            }),
            new Shot("13_mitspieler_gruppe", 2.0, (s, g) =>
            {
                PlacePlayer(s, g, 1, 21.5f, 28.6f, North);
                g.Local.FlashlightOn = true;
                SpawnMate(g, 1, 1, new Vector3(20.55f, 0, 26.3f), Vector3.zero, South + 0.35f, -0.45f, PlayerFlags.Light, true);
                SpawnMate(g, 1, 2, new Vector3(21.5f, 0, 25.9f), Vector3.zero, South, -0.5f, PlayerFlags.Light, false);
                SpawnMate(g, 1, 3, new Vector3(22.45f, 0, 26.3f), Vector3.zero, South - 0.35f, -0.45f, PlayerFlags.Light, false);
            }),
            new Shot("14_mitspieler_gesicht", 2.0, (s, g) =>
            {
                PlacePlayer(s, g, 1, 21.5f, 28.6f, North);
                SpawnMate(g, 1, 2, new Vector3(21.5f, 0, 27.55f), Vector3.zero, South, -0.12f, PlayerFlags.None, true);
            }),
        };

        // ---- stand-in teammates
        private sealed class Mate
        {
            public AvatarView View;
            public Vector3 From, Vel;
            public float Yaw, Pitch, T0;
        }

        private static readonly List<Mate> Mates = new List<Mate>();
        private static readonly Color[] MateColours = { new Color(0.62f, 0.28f, 0.22f), new Color(0.26f, 0.4f, 0.62f), new Color(0.36f, 0.5f, 0.3f), new Color(0.62f, 0.55f, 0.3f) };

        private static void SpawnMate(ClientGame g, int storey, int id, Vector3 from, Vector3 vel, float yaw, float pitch, PlayerFlags flags, bool clear)
        {
            if (clear)
            {
                foreach (var old in Mates) UnityEngine.Object.Destroy(old.View.gameObject);
                Mates.Clear();
            }
            var m = new Mate
            {
                View = AvatarView.Create(id, "Mitspieler" + id, MateColours[id % MateColours.Length], g.transform),
                From = new Vector3(from.x, GameConst.FloorY(storey), from.z),
                Vel = vel,
                Yaw = yaw,
                Pitch = pitch,
                T0 = Time.time,
            };
            m.View.Flags = flags;
            Mates.Add(m);
        }

        private static void SpawnMate(ClientGame g, int storey, Vector3 from, Vector3 vel, float yaw, float pitch, PlayerFlags flags) =>
            SpawnMate(g, storey, 0, from, vel, yaw, pitch, flags, true);

        private static void DriveMate()
        {
            float t = Time.time;
            foreach (var m in Mates)
            {
                if (m.View == null) continue;
                m.View.Buffer.Add(t, m.From + m.Vel * (t - m.T0), m.Yaw, m.Pitch);
                m.View.Render(t, Time.deltaTime);
            }
        }

        private static void HideEnemy(GameSession session)
        {
            session.Enemy.Teleport(2, 36.5f, 8.5f);
            session.Enemy.Visible = false;
        }

        private static void PlacePlayer(GameSession session, ClientGame game, int storey, float x, float z, float yaw)
        {
            var p = session.Players[game.You];
            p.SetPosition(session.Map, storey, x, z);
            p.Yaw = yaw;
            game.Local.Correct(new CorrectMsg { X = p.X, Y = p.Y, Z = p.Z, HasYaw = true, Yaw = yaw });
        }

        /// <summary>Places the (frozen) enemy; a speed &gt; 0 makes the client animate its gait in place.</summary>
        private static void PlaceEnemy(GameSession session, int storey, float x, float z, float yaw, EnemyState state, float speed)
        {
            var e = session.Enemy;
            e.Teleport(storey, x, z);
            e.Yaw = yaw;
            e.Visible = true;
            e.ForceState(state);
            e.SpeedNow = speed;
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

            bool ok = Taken.Count == Shots.Length && Problems.Count == 0;
            EditorApplication.isPlaying = false;
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }
    }
}
