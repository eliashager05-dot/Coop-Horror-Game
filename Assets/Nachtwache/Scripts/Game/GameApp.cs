using System;
using System.Linq;
using Nachtwache.Core;
using Nachtwache.Core.Net;
using Nachtwache.Game.Net;
using Nachtwache.Game.Player;
using Nachtwache.Game.UI;
using UnityEngine;

namespace Nachtwache.Game
{
    /// <summary>Application flow: main menu → (solo | host | join) → lobby → game → result → lobby.</summary>
    public sealed class GameApp : MonoBehaviour
    {
        private enum Screen { Menu, Settings, Controls, Connecting, Lobby, Game, Reconnecting }

        private Screen _screen = Screen.Menu;
        private Screen _settingsReturn = Screen.Menu;
        private Settings _settings;
        private NetSession _net;
        private ClientGame _game;
        private LobbyStateMsg _lobby;
        private int _myId = -1;
        private string _error;
        private float _errorUntil;
        private bool _paused;
        private bool _ready;
        private float _pingAcc;
        private float _pingMs;
        private string _portText = GameConst.DefaultPort.ToString();
        private readonly Hud _hud = new Hud();
        private Tutorial _tutorial;
        private IVoiceChat _voice;
        private float _voiceAcc;

        /// <summary>Identifies this game instance to a host, so a lost connection can rejoin its seat.</summary>
        private static readonly string ClientToken = Guid.NewGuid().ToString("N");
        private string _joinAddr = "127.0.0.1";
        private ushort _joinPort = GameConst.DefaultPort;
        private bool _reconnecting;
        private float _reconnectDeadline;
        private float _nextAttemptAt;
        private int _attempts;
        private Camera _menuCam;
        private float _menuTime;

        private void Awake()
        {
            _settings = Settings.Load();
            _settings.Apply();
            CreateMenuCamera();
            var voiceRoot = new GameObject("Voice").transform;
            voiceRoot.SetParent(transform, false);
            _voice = new ProximityVoiceChat(voiceRoot);
            _voice.FrameReady += f => _net?.Send(f);
            _hud.Voice = _voice;
            Core.Log.Info("[Nachtwache] gestartet");
        }

        private void CreateMenuCamera()
        {
            if (_menuCam != null) return;
            var go = new GameObject("MenuCamera");
            go.transform.SetParent(transform, false);
            _menuCam = go.AddComponent<Camera>();
            _menuCam.clearFlags = CameraClearFlags.SolidColor;
            _menuCam.backgroundColor = new Color(0.01f, 0.008f, 0.01f);
            go.AddComponent<AudioListener>();
        }

        // ------------------------------------------------------------------ session control
        private void StartSolo()
        {
            ResetSession();
            _net = new NetSession();
            _net.Failed += OnNetFailed;
            _net.StartSolo(_settings.PlayerName);
            _screen = Screen.Connecting;
        }

        private void StartHost()
        {
            ResetSession();
            var net = _net = new NetSession();
            net.Failed += OnNetFailed;
            if (!net.StartHost(_settings.PlayerName, ParsePort())) { ShowError(net.FailReason); ResetSession(); return; }
            _screen = Screen.Connecting;
        }

        private void StartJoin()
        {
            ResetSession();
            _reconnecting = false;
            string addr = (_settings.LastAddress ?? "").Trim();
            ushort port = ParsePort();
            int colon = addr.LastIndexOf(':');
            if (colon > 0 && ushort.TryParse(addr.Substring(colon + 1), out var p)) { port = p; addr = addr.Substring(0, colon); }
            if (addr.Length == 0) addr = "127.0.0.1";
            if (addr == "localhost") addr = "127.0.0.1";
            _joinAddr = addr;
            _joinPort = port;
            if (ConnectClient()) _screen = Screen.Connecting;
        }

        /// <summary>Connect to the remembered host. A failure is reported through OnNetFailed.</summary>
        private bool ConnectClient()
        {
            var net = _net = new NetSession();
            net.Failed += OnNetFailed;
            return net.StartClient(_settings.PlayerName, _joinAddr, _joinPort, ClientToken) && _net == net;
        }

        private ushort ParsePort() => ushort.TryParse(_portText, out var p) && p > 0 ? p : GameConst.DefaultPort;

        private void OnNetFailed(string reason)
        {
            var net = _net;
            string hostError = net?.HostError;
            bool lostMidMatch = net != null && net.Mode == NetMode.Client && (_reconnecting || (_game != null && !_game.Ended));
            if (lostMidMatch && hostError == null && (!_reconnecting || Time.unscaledTime < _reconnectDeadline))
            {
                // keep trying to get back into the running match; the host keeps our seat
                if (!_reconnecting)
                {
                    _reconnecting = true;
                    _attempts = 0;
                    _reconnectDeadline = Time.unscaledTime + GameConst.RejoinGrace - 5f;
                    Core.Log.Warn("[Net] Verbindung verloren, versuche wieder beizutreten: " + reason);
                }
                ResetSession();
                _nextAttemptAt = Time.unscaledTime + (_attempts == 0 ? 1f : 3f);
                _screen = Screen.Reconnecting;
                return;
            }
            _reconnecting = false;
            ShowError(hostError ?? reason);
            ResetSession();
            _screen = Screen.Menu;
        }

        private void UpdateReconnect()
        {
            if (!_reconnecting || _net != null || Time.unscaledTime < _nextAttemptAt) return;
            if (Time.unscaledTime > _reconnectDeadline)
            {
                _reconnecting = false;
                ShowError("Wiederverbinden fehlgeschlagen. Der Host ist nicht mehr erreichbar.");
                _screen = Screen.Menu;
                return;
            }
            _attempts++;
            if (!ConnectClient() && _net == null) return; // OnNetFailed already scheduled the next attempt
            _screen = Screen.Reconnecting;
        }

        private void ResetSession()
        {
            DestroyGame();
            if (_net != null)
            {
                _net.Failed -= OnNetFailed;
                _net.Dispose();
                _net = null;
            }
            _lobby = null;
            _myId = -1;
            _ready = false;
            _paused = false;
            _voice.SetTransmitting(false);
            _voice.SetCapture(false);
            _voice.Clear();
        }

        private void DestroyGame()
        {
            _tutorial = null;
            if (_game != null)
            {
                Destroy(_game.gameObject);
                _game = null;
            }
            if (_menuCam != null) _menuCam.gameObject.SetActive(true);
        }

        private void LeaveToMenu()
        {
            _reconnecting = false;
            ResetSession();
            _screen = Screen.Menu;
        }

        private void ShowError(string msg)
        {
            if (string.IsNullOrEmpty(msg)) return;
            _error = msg;
            _errorUntil = Time.unscaledTime + 8f;
        }

        // ------------------------------------------------------------------ loop
        private void Update()
        {
            if (_net != null)
            {
                _net.Update(Time.unscaledDeltaTime);
                int guard = 0;
                while (_net != null && guard++ < 500 && _net.TryReceive(out var msg)) Route(msg);
                if (_net != null && _net.Connected)
                {
                    _pingAcc += Time.unscaledDeltaTime;
                    if (_pingAcc > 2f)
                    {
                        _pingAcc = 0;
                        _net.Send(new PingMsg { ClientTime = Time.realtimeSinceStartupAsDouble });
                    }
                }
            }
            _menuTime += Time.unscaledDeltaTime;
            UpdateReconnect();
            HandleGameInput();
            UpdateVoice(Time.unscaledDeltaTime);
            UpdateCursor();
        }

        private void Route(NetMessage msg)
        {
            switch (msg)
            {
                case WelcomeMsg w:
                    _myId = w.Id;
                    break;
                case ErrorMsg e:
                    ShowError(e.Message);
                    break;
                case PongMsg p:
                    _pingMs = (float)((Time.realtimeSinceStartupAsDouble - p.ClientTime) * 1000.0);
                    break;
                case LobbyStateMsg l:
                    _lobby = l;
                    if (_screen == Screen.Connecting) _screen = Screen.Lobby;
                    if (_reconnecting && !l.InGame)
                    {
                        // the match ended while we were away: we simply joined the lobby again
                        _reconnecting = false;
                        _screen = Screen.Lobby;
                        ShowError("Die Partie ist inzwischen vorbei – du bist wieder in der Lobby.");
                    }
                    if (!l.InGame && _game != null && !_game.Ended)
                    {
                        // the session was aborted by the host (error) – back to the lobby
                        DestroyGame();
                        _screen = Screen.Lobby;
                    }
                    var meL = l.Players.FirstOrDefault(p => p.Id == _myId);
                    if (meL != null) _ready = meL.Ready;
                    break;
                case GameStartMsg gs:
                    BeginGame(gs);
                    break;
                case VoiceDownMsg v:
                    _voice.Receive(v);
                    break;
                default:
                    _game?.Handle(msg);
                    break;
            }
        }

        private void BeginGame(GameStartMsg gs)
        {
            DestroyGame();
            var go = new GameObject("ClientGame");
            go.transform.SetParent(transform, false);
            _game = go.AddComponent<ClientGame>();
            try
            {
                _game.Init(_net, _settings, gs);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                ShowError("Die Partie konnte nicht aufgebaut werden: " + ex.Message);
                LeaveToMenu();
                return;
            }
            if (_menuCam != null) _menuCam.gameObject.SetActive(false);
            _screen = Screen.Game;
            _paused = false;
            _hud.CloseModals(_game);
            _tutorial = new Tutorial(_settings, _net != null && _net.Mode != NetMode.Solo, gs.Rejoin);
            if (gs.Rejoin) _game.AddToast(_reconnecting ? "Wieder verbunden. Weiter geht's." : "Du bist der Partie wieder beigetreten.", ToastStyle.Important);
            _reconnecting = false;
        }

        private void HandleGameInput()
        {
            if (_screen != Screen.Game || _game == null) return;
            bool modal = _hud.ModalOpen(_game);
            if (InputAdapter.EscapeDown)
            {
                if (modal) _hud.CloseModals(_game);
                else if (!_game.Ended) _paused = !_paused;
            }
            if (_game.ReadingNote != null && InputAdapter.InteractDown && Time.frameCount != _game.ModalOpenedFrame) _game.ReadingNote = null;
            // dying or getting captured closes any panel
            if (_game.Me.State != LifeState.Alive && modal) _hud.CloseModals(_game);
            modal = _hud.ModalOpen(_game);
            _hud.ShowPlayerList = InputAdapter.TabHeld && !modal && !_paused;
            if (_game.Local != null) _game.Local.InputBlocked = _paused || modal || _game.Ended;
            if (!_game.Ended) _tutorial?.Update(_game, Time.unscaledDeltaTime);
        }

        /// <summary>Proximity voice: microphone while in a lobby or match, playback positioned at teammates.</summary>
        private void UpdateVoice(float dt)
        {
            bool active = _settings.VoiceEnabled && _net != null && _net.Connected && (_screen == Screen.Lobby || _screen == Screen.Game ||
                (_screen == Screen.Settings && (_settingsReturn == Screen.Lobby || _settingsReturn == Screen.Game)));
            _voice.SetCapture(active);
            _voice.Volume = _settings.VoiceVolume;
            bool talk = _settings.VoiceOpenMic ? _voice.InputLevel > 0.08f : InputAdapter.VoiceHeld && !(_screen == Screen.Game && _paused);
            _voice.SetTransmitting(active && talk);

            var game = _screen == Screen.Game ? _game : null;
            if (game != null && game.Local != null)
            {
                _voice.SetWorld(game.Map, game.Local.Camera.transform);
                bool meOut = game.Me.State == LifeState.Dead || game.Me.State == LifeState.Escaped;
                foreach (var av in game.Avatars.Values)
                {
                    bool theyOut = (av.Flags & (PlayerFlags.Dead | PlayerFlags.Escaped)) != 0;
                    _voice.SetPeerAnchor(av.Id, meOut || theyOut || !av.gameObject.activeSelf ? (Vector3?)null : av.HeadPosition);
                }
            }
            else _voice.SetWorld(null, null);
            _voice.Tick(dt);

            // talking makes noise the entity can hear
            if (game != null && game.Me.State == LifeState.Alive && _voice.Transmitting)
            {
                _voiceAcc += dt;
                if (_voiceAcc > 0.2f && _voice.LocalLevel > 0.05f)
                {
                    _voiceAcc = 0;
                    _net?.Send(new VoiceActivityMsg { Level = _voice.LocalLevel });
                }
            }
        }

        private void UpdateCursor()
        {
            bool lockIt = _screen == Screen.Game && _game != null && !_paused && !_hud.ModalOpen(_game) && !_game.Ended && Application.isFocused;
            var want = lockIt ? CursorLockMode.Locked : CursorLockMode.None;
            if (Cursor.lockState != want) Cursor.lockState = want;
            Cursor.visible = !lockIt;
        }

        private void OnApplicationQuit()
        {
            _settings.Save();
            ResetSession();
        }

        // ------------------------------------------------------------------ GUI
        private void OnGUI()
        {
            UiKit.Ensure();
            float s = UiKit.Scale;
            float W = UnityEngine.Screen.width, H = UnityEngine.Screen.height;
            switch (_screen)
            {
                case Screen.Menu: DrawMenu(s, W, H); break;
                case Screen.Settings: DrawSettings(s, W, H); break;
                case Screen.Controls: DrawControls(s, W, H); break;
                case Screen.Connecting: DrawConnecting(s, W, H); break;
                case Screen.Reconnecting: DrawReconnecting(s, W, H); break;
                case Screen.Lobby: DrawLobby(s, W, H); break;
                case Screen.Game:
                    if (_game == null) break;
                    _hud.Draw(_game, _lobby, _pingMs);
                    if (!_game.Ended && !_paused) _tutorial?.Draw(_game);
                    if (_game.Ended) DrawResult(s, W, H);
                    else if (_paused) DrawPause(s, W, H);
                    break;
            }
            if (_error != null && Time.unscaledTime < _errorUntil)
            {
                var r = new Rect(W / 2 - 420 * s, H - 120 * s, 840 * s, 70 * s);
                UiKit.Fill(r, new Color(0.25f, 0.03f, 0.03f, 0.92f));
                GUI.Label(new Rect(r.x + 16 * s, r.y + 8 * s, r.width - 32 * s, r.height - 16 * s), _error, UiKit.Center);
            }
        }

        private void Background(float W, float H)
        {
            UiKit.Fill(new Rect(0, 0, W, H), new Color(0.015f, 0.012f, 0.014f, 1f));
            var old = GUI.color;
            float pulse = 0.5f + 0.5f * Mathf.Sin(_menuTime * 0.7f);
            GUI.color = new Color(0.25f, 0.05f, 0.03f, 0.25f + pulse * 0.1f);
            GUI.DrawTexture(new Rect(-W * 0.2f, -H * 0.2f, W * 1.4f, H * 1.4f), UiKit.Vignette);
            GUI.color = old;
        }

        private void DrawMenu(float s, float W, float H)
        {
            Background(W, H);
            float flick = Mathf.PerlinNoise(_menuTime * 3f, 0) > 0.2f ? 1f : 0.4f;
            UiKit.Shadowed(new Rect(0, 90 * s, W, 90 * s), "NACHTWACHE", UiKit.Title, new Color(0.85f, 0.8f, 0.72f, flick));
            GUI.Label(new Rect(0, 180 * s, W, 30 * s), "Ein kooperatives Horrorspiel für 1–4 Ermittler", UiKit.Center);

            float w = 460 * s, x = W / 2 - w / 2, y = 260 * s;
            GUI.Label(new Rect(x, y, w, 26 * s), "Dein Name", UiKit.Small);
            _settings.PlayerName = GUI.TextField(new Rect(x, y + 26 * s, w, 42 * s), _settings.PlayerName ?? "", LobbyNameLimit, UiKit.Field);
            y += 90 * s;
            if (GUI.Button(new Rect(x, y, w, 56 * s), "Allein spielen", UiKit.BigButton)) { _settings.Save(); StartSolo(); }
            y += 66 * s;
            if (GUI.Button(new Rect(x, y, w, 56 * s), "Partie hosten", UiKit.BigButton)) { _settings.Save(); StartHost(); }
            y += 70 * s;
            GUI.Label(new Rect(x, y, w, 26 * s), "Beitreten – IP-Adresse des Hosts (z. B. 192.168.0.12)", UiKit.Small);
            _settings.LastAddress = GUI.TextField(new Rect(x, y + 26 * s, w * 0.68f, 42 * s), _settings.LastAddress ?? "", 64, UiKit.Field);
            _portText = GUI.TextField(new Rect(x + w * 0.7f, y + 26 * s, w * 0.3f, 42 * s), _portText, 5, UiKit.Field);
            y += 76 * s;
            if (GUI.Button(new Rect(x, y, w, 56 * s), "Beitreten", UiKit.BigButton)) { _settings.Save(); StartJoin(); }
            y += 76 * s;
            if (GUI.Button(new Rect(x, y, w * 0.49f, 46 * s), "Einstellungen", UiKit.Button)) { _settingsReturn = Screen.Menu; _screen = Screen.Settings; }
            if (GUI.Button(new Rect(x + w * 0.51f, y, w * 0.49f, 46 * s), "Steuerung", UiKit.Button)) _screen = Screen.Controls;
            y += 56 * s;
            if (GUI.Button(new Rect(x, y, w, 46 * s), "Beenden", UiKit.Button))
            {
                _settings.Save();
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
            }
            GUI.Label(new Rect(20 * s, H - 36 * s, W, 30 * s), "Prototyp · Unity · Host-autoritativ · Netcode for GameObjects (UDP, Port " + GameConst.DefaultPort + ")", UiKit.Small);
        }

        private const int LobbyNameLimit = Core.Lobby.LobbyHost.MaxNameLength;

        private void DrawSettings(float s, float W, float H)
        {
            if (_settingsReturn == Screen.Menu) Background(W, H);
            else UiKit.Fill(new Rect(0, 0, W, H), new Color(0, 0, 0, 0.75f));
            float w = 620 * s, x = W / 2 - w / 2, y = 90 * s;
            GUI.Label(new Rect(x, y, w, 40 * s), "Einstellungen", UiKit.Header);
            y += 56 * s;
            _settings.MouseSensitivity = Slider(ref y, x, w, s, $"Mausempfindlichkeit: {_settings.MouseSensitivity:0.00}", _settings.MouseSensitivity, 0.2f, 3f);
            _settings.Fov = Slider(ref y, x, w, s, $"Sichtfeld: {_settings.Fov:0}°", _settings.Fov, 60f, 100f);
            _settings.Brightness = Slider(ref y, x, w, s, $"Helligkeit: {_settings.Brightness:0.00}", _settings.Brightness, 0.5f, 2f);
            _settings.MasterVolume = Slider(ref y, x, w, s, $"Gesamtlautstärke: {_settings.MasterVolume * 100:0}%", _settings.MasterVolume, 0f, 1f);
            _settings.MusicVolume = Slider(ref y, x, w, s, $"Musik/Atmosphäre: {_settings.MusicVolume * 100:0}%", _settings.MusicVolume, 0f, 1f);
            _settings.SfxVolume = Slider(ref y, x, w, s, $"Effekte: {_settings.SfxVolume * 100:0}%", _settings.SfxVolume, 0f, 1f);
            _settings.InvertY = GUI.Toggle(new Rect(x, y, w, 30 * s), _settings.InvertY, "  Maus-Y invertieren", UiKit.Label);
            y += 36 * s;
            _settings.VoiceVolume = Slider(ref y, x, w, s, $"Stimmen der Mitspieler: {_settings.VoiceVolume * 100:0}%", _settings.VoiceVolume, 0f, 2f);
            _settings.VoiceEnabled = GUI.Toggle(new Rect(x, y, w * 0.5f, 30 * s), _settings.VoiceEnabled, "  Sprachchat (Nähe)", UiKit.Label);
            GUI.enabled = _settings.VoiceEnabled;
            _settings.VoiceOpenMic = GUI.Toggle(new Rect(x + w * 0.5f, y, w * 0.5f, 30 * s), _settings.VoiceOpenMic, "  Sprachaktivierung statt [V]", UiKit.Label);
            GUI.enabled = true;
            y += 32 * s;
            string micInfo = !_voice.IsAvailable ? "Kein Mikrofon gefunden." : _settings.VoiceOpenMic ? "Offenes Mikrofon – wer spricht, ist zu hören. Und der Hohle hört mit." : "[V] halten zum Sprechen. Der Hohle hört mit.";
            GUI.Label(new Rect(x, y, w * 0.7f, 24 * s), micInfo, UiKit.Small);
            if (_voice.IsAvailable && _settings.VoiceEnabled)
                UiKit.Bar(new Rect(x + w * 0.72f, y + 9 * s, w * 0.28f, 8 * s), _voice.InputLevel, _voice.Transmitting ? UiKit.Accent : UiKit.Muted, new Color(0, 0, 0, 0.6f));
            y += 30 * s;
            _settings.ScreenEffects = GUI.Toggle(new Rect(x, y, w * 0.6f, 30 * s), _settings.ScreenEffects, "  Bildeffekte (Leuchten, Filmkorn, Vignette)", UiKit.Label);
            bool tut = GUI.Toggle(new Rect(x + w * 0.6f, y, w * 0.4f, 30 * s), _settings.Tutorial, "  Einsteiger-Tipps", UiKit.Label);
            if (tut && !_settings.Tutorial) _settings.TutorialBasicsDone = false; // switched back on: show the basics again
            _settings.Tutorial = tut;
            if (_game != null && _game.Local != null && _game.Local.Fx != null) _game.Local.Fx.enabled = _settings.ScreenEffects;
            y += 44 * s;
            GUI.Label(new Rect(x, y, w, 28 * s), "Grafik (Schatten, Kantenglättung)", UiKit.Small);
            y += 28 * s;
            string[] q = { "Aus", "Niedrig", "Hoch" };
            for (int i = 0; i < 3; i++)
                if (GUI.Toggle(new Rect(x + i * (w / 3f), y, w / 3f - 6 * s, 40 * s), _settings.ShadowQuality == i, q[i], UiKit.Button)) _settings.ShadowQuality = i;
            y += 60 * s;
            _settings.Apply();
            if (_game != null && _game.Audio != null)
            {
                _game.Audio.SfxVolume = _settings.SfxVolume;
                _game.Audio.MusicVolume = _settings.MusicVolume;
            }
            if (GUI.Button(new Rect(x, y, w, 50 * s), "Zurück", UiKit.BigButton))
            {
                _settings.Save();
                _screen = _settingsReturn;
            }
        }

        private static float Slider(ref float y, float x, float w, float s, string label, float v, float min, float max)
        {
            GUI.Label(new Rect(x, y, w, 26 * s), label, UiKit.Small);
            v = GUI.HorizontalSlider(new Rect(x, y + 28 * s, w, 20 * s), v, min, max);
            y += 58 * s;
            return v;
        }

        private void DrawControls(float s, float W, float H)
        {
            Background(W, H);
            float w = 760 * s, x = W / 2 - w / 2, y = 80 * s;
            GUI.Label(new Rect(x, y, w, 40 * s), "Steuerung", UiKit.Header);
            y += 56 * s;
            string[,] rows =
            {
                { "W A S D", "Bewegen" }, { "Maus", "Umsehen" }, { "Shift", "Sprinten (verbraucht Ausdauer, laut)" },
                { "Strg / C", "Schleichen (leise)" }, { "E", "Interagieren · gedrückt halten: Mitspieler befreien" },
                { "F", "Taschenlampe an/aus (Batterie!)" }, { "1–4 / Mausrad", "Inventarplatz wählen" },
                { "R / Linksklick", "Gegenstand benutzen (Batterie, Salz)" }, { "G", "Gegenstand ablegen" },
                { "E auf Mitspieler", "Ausgewählten Gegenstand übergeben" }, { "Tab", "Spielerliste" },
                { "V", "Push-to-Talk: Sprachchat in der Nähe (der Hohle hört mit)" },
                { "Linksklick (zuschauen)", "Nächsten Mitspieler beobachten" }, { "Esc", "Pause / Fenster schließen" },
            };
            for (int i = 0; i < rows.GetLength(0); i++)
            {
                GUI.Label(new Rect(x, y, 230 * s, 30 * s), $"<b>{rows[i, 0]}</b>", UiKit.Label);
                GUI.Label(new Rect(x + 240 * s, y, w - 240 * s, 30 * s), rows[i, 1], UiKit.Label);
                y += 34 * s;
            }
            y += 10 * s;
            GUI.Label(new Rect(x, y, w, 120 * s),
                "Tipps: Der Hohle reagiert auf Lärm und auf Licht, das ihm ins Gesicht scheint. Schränke verstecken dich – " +
                "aber nicht, wenn er gesehen hat, wie du hineinkletterst. Geweihtes Salz treibt ihn kurz zurück. " +
                "Die Puppe bewegt sich nur, wenn niemand hinsieht: behaltet sie im Blick und schließt Türen hinter euch. Bleibt zusammen.", UiKit.Small);
            y += 120 * s;
            if (GUI.Button(new Rect(x, y, w, 50 * s), "Zurück", UiKit.BigButton)) _screen = Screen.Menu;
        }

        private void DrawConnecting(float s, float W, float H)
        {
            Background(W, H);
            string dots = new string('.', 1 + (int)(_menuTime * 2f) % 3);
            GUI.Label(new Rect(0, H / 2 - 40 * s, W, 40 * s), "Verbinde" + dots, new GUIStyle(UiKit.Header) { alignment = TextAnchor.MiddleCenter });
            if (GUI.Button(new Rect(W / 2 - 120 * s, H / 2 + 20 * s, 240 * s, 46 * s), "Abbrechen", UiKit.Button)) LeaveToMenu();
        }

        private void DrawReconnecting(float s, float W, float H)
        {
            Background(W, H);
            string dots = new string('.', 1 + (int)(_menuTime * 2f) % 3);
            GUI.Label(new Rect(0, H / 2 - 90 * s, W, 44 * s), "Verbindung verloren", new GUIStyle(UiKit.Header) { alignment = TextAnchor.MiddleCenter });
            int left = Mathf.Max(0, Mathf.CeilToInt(_reconnectDeadline - Time.unscaledTime));
            GUI.Label(new Rect(0, H / 2 - 36 * s, W, 30 * s), $"Verbinde erneut mit dem Host{dots}  (Versuch {Mathf.Max(1, _attempts)} · noch {left} s)", UiKit.Center);
            GUI.Label(new Rect(0, H / 2 - 4 * s, W, 30 * s), "Dein Ermittler wartet im Haus. Der Hohle lässt ihn so lange in Ruhe.", UiKit.Center);
            if (GUI.Button(new Rect(W / 2 - 120 * s, H / 2 + 40 * s, 240 * s, 46 * s), "Abbrechen", UiKit.Button)) LeaveToMenu();
        }

        private void DrawLobby(float s, float W, float H)
        {
            Background(W, H);
            if (_lobby == null) return;
            bool isHost = _lobby.HostId == _myId;
            float w = 760 * s, x = W / 2 - w / 2, y = 70 * s;
            string title = _net != null && _net.Mode == NetMode.Solo ? "Allein – Vorbereitung" : "Lobby";
            GUI.Label(new Rect(x, y, w, 44 * s), title, UiKit.Header);
            y += 50 * s;
            if (_net != null && _net.Mode == NetMode.Host)
            {
                GUI.Label(new Rect(x, y, w, 50 * s), $"Mitspieler verbinden sich mit deiner IP-Adresse, Port {ParsePort()} (UDP). Lokale Adressen: {LocalAddresses()}", UiKit.Small);
                y += 56 * s;
            }
            UiKit.Fill(new Rect(x, y, w, (20 + GameConst.MaxPlayers * 48) * s), new Color(0, 0, 0, 0.5f));
            y += 10 * s;
            for (int i = 0; i < GameConst.MaxPlayers; i++)
            {
                var r = new Rect(x + 16 * s, y + i * 48 * s, w - 32 * s, 44 * s);
                if (i < _lobby.Players.Count)
                {
                    var p = _lobby.Players[i];
                    UiKit.Fill(new Rect(r.x, r.y + 12 * s, 20 * s, 20 * s), View.Gfx.Hex(p.Color, Color.gray));
                    bool talking = p.Id == _myId ? _voice.Transmitting : _voice.IsSpeaking(p.Id);
                    GUI.Label(new Rect(r.x + 34 * s, r.y + 6 * s, 380 * s, 32 * s), p.Name + (p.Id == _myId ? "  (du)" : "") + (talking ? "  · spricht" : "") + (p.Online ? "" : "  · getrennt"), UiKit.Label);
                    string tag = p.Host ? "Host" : p.Ready ? "bereit" : "nicht bereit";
                    GUI.Label(new Rect(r.xMax - 180 * s, r.y + 6 * s, 180 * s, 32 * s), tag, new GUIStyle(UiKit.Label) { alignment = TextAnchor.MiddleRight, normal = { textColor = p.Host ? UiKit.Accent : p.Ready ? new Color(0.5f, 0.9f, 0.5f) : UiKit.Muted } });
                }
                else GUI.Label(new Rect(r.x + 34 * s, r.y + 6 * s, 380 * s, 32 * s), "— freier Platz —", UiKit.Small);
            }
            y += (20 + GameConst.MaxPlayers * 48) * s + 16 * s;

            GUI.Label(new Rect(x, y, w, 28 * s), "Schwierigkeit" + (isHost ? "" : " (legt der Host fest)"), UiKit.Small);
            y += 30 * s;
            var diffs = (Difficulty[])Enum.GetValues(typeof(Difficulty));
            for (int i = 0; i < diffs.Length; i++)
            {
                bool on = _lobby.Difficulty == diffs[i];
                GUI.enabled = isHost;
                if (GUI.Toggle(new Rect(x + i * (w / diffs.Length), y, w / diffs.Length - 8 * s, 42 * s), on, DifficultySettings.Label(diffs[i]), UiKit.Button) && !on)
                    _net.Send(new LobbySettingsMsg { Difficulty = diffs[i] });
                GUI.enabled = true;
            }
            y += 58 * s;
            GUI.Label(new Rect(x, y, w, 60 * s), DifficultyText(_lobby.Difficulty), UiKit.Small);
            y += 64 * s;

            if (isHost)
            {
                bool allReady = _lobby.Players.Where(p => !p.Host).All(p => p.Ready);
                GUI.enabled = allReady;
                if (GUI.Button(new Rect(x, y, w, 56 * s), allReady ? "Partie starten" : "Warte, bis alle bereit sind …", UiKit.BigButton)) _net.Send(new LobbyStartMsg());
                GUI.enabled = true;
            }
            else
            {
                if (GUI.Button(new Rect(x, y, w, 56 * s), _ready ? "Nicht mehr bereit" : "Bereit", UiKit.BigButton))
                {
                    _ready = !_ready;
                    _net.Send(new LobbyReadyMsg { Ready = _ready });
                }
            }
            y += 70 * s;
            if (GUI.Button(new Rect(x, y, w * 0.49f, 44 * s), "Einstellungen", UiKit.Button)) { _settingsReturn = Screen.Lobby; _screen = Screen.Settings; }
            if (GUI.Button(new Rect(x + w * 0.51f, y, w * 0.49f, 44 * s), "Lobby verlassen", UiKit.Button)) LeaveToMenu();
        }

        private static string DifficultyText(Difficulty d) => d switch
        {
            Difficulty.Leicht => "4 Leben, der Hohle ist langsamer, Batterien halten länger, kürzeres Ritual. Für den ersten Besuch.",
            Difficulty.Albtraum => "2 Leben, der Hohle ist schneller, Batterien leeren sich rascher, das Ritual dauert länger.",
            _ => "3 Leben. Das Haus, wie es gedacht ist.",
        };

        private static string LocalAddresses()
        {
            try
            {
                var addrs = System.Net.Dns.GetHostAddresses(System.Net.Dns.GetHostName())
                    .Where(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !System.Net.IPAddress.IsLoopback(a))
                    .Select(a => a.ToString()).Distinct().Take(3).ToArray();
                return addrs.Length > 0 ? string.Join(", ", addrs) : "unbekannt";
            }
            catch
            {
                return "unbekannt";
            }
        }

        private void DrawPause(float s, float W, float H)
        {
            UiKit.Fill(new Rect(0, 0, W, H), new Color(0, 0, 0, 0.7f));
            float w = 420 * s, x = W / 2 - w / 2, y = H / 2 - 170 * s;
            GUI.Label(new Rect(x, y, w, 44 * s), "Pause", new GUIStyle(UiKit.Header) { alignment = TextAnchor.MiddleCenter });
            GUI.Label(new Rect(x, y + 44 * s, w, 30 * s), _net != null && _net.Mode != NetMode.Solo ? "Das Spiel läuft weiter!" : "Das Haus wartet …", UiKit.Center);
            y += 90 * s;
            if (GUI.Button(new Rect(x, y, w, 52 * s), "Weiter", UiKit.BigButton)) _paused = false;
            y += 62 * s;
            if (GUI.Button(new Rect(x, y, w, 52 * s), "Einstellungen", UiKit.BigButton)) { _settingsReturn = Screen.Game; _screen = Screen.Settings; }
            y += 62 * s;
            if (GUI.Button(new Rect(x, y, w, 52 * s), "Partie verlassen", UiKit.BigButton)) LeaveToMenu();
        }

        private void DrawResult(float s, float W, float H)
        {
            var r = _game.EndResult;
            UiKit.Fill(new Rect(0, 0, W, H), new Color(0, 0, 0, 0.78f));
            bool win = r.Result == "victory";
            float w = 760 * s, x = W / 2 - w / 2, y = 90 * s;
            string title = win ? "DER FLUCH IST GEBROCHEN" : r.Result == "abandoned" ? "PARTIE ABGEBROCHEN" : "DAS HAUS HAT EUCH BEHALTEN";
            UiKit.Shadowed(new Rect(0, y, W, 70 * s), title, new GUIStyle(UiKit.Title) { fontSize = (int)(48 * s) }, win ? new Color(0.85f, 0.9f, 1f) : UiKit.Danger);
            y += 90 * s;
            int min = (int)(r.Time / 60f), sec = (int)(r.Time % 60f);
            GUI.Label(new Rect(x, y, w, 30 * s), $"Zeit: {min}:{sec:00}   ·   Fragmente: {r.Fragments}/3   ·   Ritual: {(r.RitualDone ? "vollendet" : "nicht vollendet")}   ·   Jagden: {r.Hunts}   ·   Verschleppungen: {r.EnemyCaptures}", UiKit.Center);
            y += 50 * s;
            foreach (var p in r.Players)
            {
                UiKit.Fill(new Rect(x, y + 10 * s, 16 * s, 16 * s), View.Gfx.Hex(p.Color, Color.gray));
                string st = p.State == LifeState.Escaped ? "entkommen" : p.State == LifeState.Dead ? "verloren" : p.State == LifeState.Captured ? "gefangen" : "im Haus";
                GUI.Label(new Rect(x + 28 * s, y, 300 * s, 34 * s), p.Name, UiKit.Label);
                GUI.Label(new Rect(x + 300 * s, y, w - 300 * s, 34 * s), $"{st}  ·  {p.Items} Gegenstände  ·  {p.Rescues} befreit  ·  {p.Captures}× gefangen", UiKit.Small);
                y += 38 * s;
            }
            y += 30 * s;
            if (GUI.Button(new Rect(x, y, w * 0.49f, 54 * s), "Zurück zur Lobby", UiKit.BigButton))
            {
                DestroyGame();
                _screen = _lobby != null ? Screen.Lobby : Screen.Menu;
            }
            if (GUI.Button(new Rect(x + w * 0.51f, y, w * 0.49f, 54 * s), "Hauptmenü", UiKit.BigButton)) LeaveToMenu();
        }
    }
}
