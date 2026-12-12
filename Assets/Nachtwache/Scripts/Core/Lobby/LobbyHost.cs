using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Nachtwache.Core.Map;
using Nachtwache.Core.Net;
using Nachtwache.Core.Sim;

namespace Nachtwache.Core.Lobby
{
    /// <summary>
    /// Host-side lobby + game routing. Transport-independent: the transport reports
    /// connects/disconnects and delivers decoded messages; the lobby answers through the
    /// send callback. Owns the authoritative GameSession while a match runs.
    /// </summary>
    public sealed class LobbyHost
    {
        public const int MaxNameLength = 18;

        private sealed class Member
        {
            public int Id;
            public string Name;
            public string Color;
            public bool Ready;
            public bool Greeted;
        }

        private readonly Action<int, NetMessage> _send;
        private readonly Action<int> _kick;
        private readonly Dictionary<int, Member> _members = new Dictionary<int, Member>();
        private readonly List<int> _order = new List<int>();
        private float _acc;
        private bool _endPending;

        public int HostId { get; private set; }
        public Difficulty Difficulty { get; private set; } = Difficulty.Normal;
        public string MapId { get; private set; } = Maps.Default;
        public GameSession Session { get; private set; }
        public bool InGame => Session != null;
        public int MemberCount => _members.Values.Count(m => m.Greeted);
        public event Action<GameEndMsg> GameEnded;

        /// <param name="send">deliver a message to one client</param>
        /// <param name="kick">ask the transport to disconnect a client (after an error)</param>
        /// <param name="hostClientId">client id of the hosting player (lobby owner)</param>
        public LobbyHost(Action<int, NetMessage> send, Action<int> kick, int hostClientId)
        {
            _send = send;
            _kick = kick;
            HostId = hostClientId;
        }

        public static string SanitizeName(string name)
        {
            var sb = new StringBuilder();
            foreach (char c in name ?? "")
                if (!char.IsControl(c) && c != '<' && c != '>') sb.Append(c);
            string s = sb.ToString().Trim();
            if (s.Length > MaxNameLength) s = s.Substring(0, MaxNameLength);
            return s.Length > 0 ? s : "Ermittler";
        }

        public void OnConnected(int clientId)
        {
            if (!_members.ContainsKey(clientId)) _members[clientId] = new Member { Id = clientId };
        }

        public void OnDisconnected(int clientId)
        {
            if (!_members.Remove(clientId)) return;
            _order.Remove(clientId);
            Session?.RemovePlayer(clientId);
            if (clientId == HostId && _order.Count > 0) HostId = _order[0]; // host migration of lobby rights
            BroadcastState();
        }

        private void Error(int clientId, string text, bool kick)
        {
            _send(clientId, new ErrorMsg { Message = text });
            if (kick) _kick?.Invoke(clientId);
        }

        private string FreeColor()
        {
            var used = new HashSet<string>(_members.Values.Where(m => m.Greeted).Select(m => m.Color));
            return GameConst.PlayerColors.FirstOrDefault(c => !used.Contains(c)) ?? GameConst.PlayerColors[0];
        }

        public void Handle(int clientId, NetMessage msg)
        {
            if (msg == null) return;
            if (!_members.TryGetValue(clientId, out var m)) return;
            switch (msg)
            {
                case HelloMsg h:
                    if (h.Version != GameConst.ProtocolVersion)
                    {
                        Error(clientId, "Version passt nicht zum Host. Bitte dieselbe Spielversion verwenden.", true);
                        return;
                    }
                    if (InGame)
                    {
                        Error(clientId, "Diese Partie läuft bereits. Beitritt ist nur in der Lobby möglich.", true);
                        return;
                    }
                    if (!m.Greeted && MemberCount >= GameConst.MaxPlayers)
                    {
                        Error(clientId, "Die Lobby ist voll (max. 4 Spieler).", true);
                        return;
                    }
                    m.Name = SanitizeName(h.Name);
                    if (!m.Greeted)
                    {
                        m.Greeted = true;
                        m.Color = FreeColor();
                        _order.Add(clientId);
                    }
                    _send(clientId, new WelcomeMsg { Id = clientId });
                    BroadcastState();
                    return;
                case PingMsg p:
                    _send(clientId, new PongMsg { ClientTime = p.ClientTime });
                    return;
            }
            if (!m.Greeted) return;
            switch (msg)
            {
                case LobbyReadyMsg r:
                    if (InGame) return;
                    m.Ready = r.Ready;
                    BroadcastState();
                    return;
                case LobbySettingsMsg s:
                    if (clientId != HostId || InGame) return;
                    Difficulty = s.Difficulty;
                    BroadcastState();
                    return;
                case LobbyStartMsg _:
                    if (clientId != HostId) { Error(clientId, "Nur der Host kann die Partie starten.", false); return; }
                    if (!InGame) StartGame(Rng.RandomSeed());
                    return;
                default:
                    Session?.Handle(clientId, msg);
                    return;
            }
        }

        public void StartGame(uint seed)
        {
            var cfg = new SessionConfig { MapId = MapId, Seed = seed, Difficulty = Difficulty };
            foreach (int id in _order)
            {
                var mem = _members[id];
                cfg.Players.Add(new PlayerInfo { Id = id, Name = mem.Name, Color = mem.Color });
            }
            if (cfg.Players.Count == 0) return;
            try
            {
                Session = new GameSession(cfg, _send, OnSessionEnded);
            }
            catch (Exception ex)
            {
                Log.Error($"[Lobby] failed to start session: {ex}");
                foreach (int id in _order) Error(id, "Partie konnte nicht gestartet werden.", false);
                Session = null;
                return;
            }
            BroadcastState();
            Session.Start();
            Log.Info($"[Lobby] game started with {cfg.Players.Count} player(s), seed {seed}");
        }

        private void OnSessionEnded(GameEndMsg end)
        {
            _endPending = true;
            GameEnded?.Invoke(end);
        }

        /// <summary>Call every frame with real elapsed time – runs the fixed 20 Hz simulation.</summary>
        public void Update(float realDt)
        {
            if (_endPending)
            {
                _endPending = false;
                Session = null;
                foreach (var mem in _members.Values) mem.Ready = false;
                _acc = 0;
                BroadcastState();
            }
            if (Session == null) return;
            _acc += MathF.Min(0.25f, realDt);
            int n = 0;
            while (_acc >= GameConst.TickDt && n++ < 5)
            {
                _acc -= GameConst.TickDt;
                try
                {
                    Session.Tick(GameConst.TickDt);
                }
                catch (Exception ex)
                {
                    Log.Error($"[Lobby] session crashed: {ex}");
                    foreach (int id in _order) Error(id, "Interner Fehler in der Spielsitzung. Zurück zur Lobby.", false);
                    Session = null;
                    BroadcastState();
                    return;
                }
                if (Session == null || _endPending) break;
            }
        }

        public LobbyStateMsg BuildState() => new LobbyStateMsg
        {
            InGame = InGame,
            HostId = HostId,
            Difficulty = Difficulty,
            Players = _order.Select(id => _members[id]).Select(mem => new LobbyPlayer
            {
                Id = mem.Id, Name = mem.Name, Color = mem.Color, Ready = mem.Ready, Host = mem.Id == HostId,
            }).ToList(),
        };

        private void BroadcastState()
        {
            var st = BuildState();
            foreach (int id in _order) _send(id, st);
        }
    }
}
