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
        public const int MaxTokenLength = 64;

        /// <summary>
        /// A player. <see cref="Id"/> is stable for the whole lobby (it is the player id inside the
        /// GameSession); <see cref="Conn"/> is the transport connection, which changes on a rejoin.
        /// </summary>
        private sealed class Member
        {
            public int Id;
            public int Conn;
            public string Name;
            public string Color;
            public string Token;
            public bool Ready;
            public bool Greeted;
            public bool Online = true;
        }

        private readonly Action<int, NetMessage> _send;
        private readonly Action<int> _kick;
        private readonly Dictionary<int, Member> _members = new Dictionary<int, Member>();
        private readonly Dictionary<int, int> _connToMember = new Dictionary<int, int>();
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

        /// <param name="send">deliver a message to one transport connection</param>
        /// <param name="kick">ask the transport to disconnect a connection (after an error)</param>
        /// <param name="hostClientId">connection id of the hosting player (lobby owner)</param>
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

        private static string SanitizeToken(string token) =>
            string.IsNullOrEmpty(token) || token.Length > MaxTokenLength ? null : token;

        /// <summary>Member id for a connection, or -1.</summary>
        public int MemberOf(int conn) => _connToMember.TryGetValue(conn, out int id) ? id : -1;

        public bool IsOnline(int memberId) => _members.TryGetValue(memberId, out var m) && m.Online;

        public void OnConnected(int conn)
        {
            if (_connToMember.ContainsKey(conn)) return;
            int id = conn;
            if (_members.ContainsKey(id)) id = _members.Keys.Max() + 1; // never reuse an id of someone who may rejoin
            _members[id] = new Member { Id = id, Conn = conn };
            _connToMember[conn] = id;
        }

        public void OnDisconnected(int conn)
        {
            if (!_connToMember.TryGetValue(conn, out int id)) return;
            _connToMember.Remove(conn);
            var m = _members[id];
            if (!m.Greeted)
            {
                _members.Remove(id);
                return;
            }
            if (Session != null && Session.Players.ContainsKey(id) && !Session.Ended)
            {
                // keep the seat during the match: the player may come back
                m.Online = false;
                m.Ready = false;
                Session.DisconnectPlayer(id);
            }
            else
            {
                _members.Remove(id);
                _order.Remove(id);
            }
            if (id == HostId) // host migration of lobby rights
            {
                var next = _order.Where(o => o != id && _members[o].Online).Select(o => (int?)o).FirstOrDefault();
                if (next.HasValue) HostId = next.Value;
            }
            BroadcastState();
        }

        private void Error(int conn, string text, bool kick)
        {
            _send(conn, new ErrorMsg { Message = text });
            if (kick) _kick?.Invoke(conn);
        }

        private void SendTo(int memberId, NetMessage msg)
        {
            if (_members.TryGetValue(memberId, out var m) && m.Online && m.Greeted) _send(m.Conn, msg);
        }

        private string FreeColor()
        {
            var used = new HashSet<string>(_members.Values.Where(m => m.Greeted).Select(m => m.Color));
            return GameConst.PlayerColors.FirstOrDefault(c => !used.Contains(c)) ?? GameConst.PlayerColors[0];
        }

        public void Handle(int conn, NetMessage msg)
        {
            if (msg == null) return;
            if (!_connToMember.TryGetValue(conn, out int id) || !_members.TryGetValue(id, out var m)) return;
            switch (msg)
            {
                case HelloMsg h:
                    OnHello(conn, m, h);
                    return;
                case PingMsg p:
                    _send(conn, new PongMsg { ClientTime = p.ClientTime });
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
                    if (m.Id != HostId || InGame) return;
                    Difficulty = s.Difficulty;
                    BroadcastState();
                    return;
                case LobbyStartMsg _:
                    if (m.Id != HostId) { Error(conn, "Nur der Host kann die Partie starten.", false); return; }
                    if (!InGame) StartGame(Rng.RandomSeed());
                    return;
                case VoiceUpMsg v:
                    RelayVoice(m, v);
                    return;
                default:
                    Session?.Handle(m.Id, msg);
                    return;
            }
        }

        private void OnHello(int conn, Member m, HelloMsg h)
        {
            if (h.Version != GameConst.ProtocolVersion)
            {
                Error(conn, "Version passt nicht zum Host. Bitte dieselbe Spielversion verwenden.", true);
                return;
            }
            string token = SanitizeToken(h.Token);
            if (InGame && !m.Greeted)
            {
                // the only way into a running match: take back your own seat after a lost connection
                var seat = token == null ? null : _members.Values.FirstOrDefault(x => x.Greeted && !x.Online && x.Token == token);
                if (seat == null || !Session.CanRejoin(seat.Id))
                {
                    Error(conn, "Diese Partie läuft bereits. Beitritt ist nur in der Lobby möglich.", true);
                    return;
                }
                _members.Remove(m.Id);
                _connToMember[conn] = seat.Id;
                seat.Conn = conn;
                seat.Online = true;
                _send(conn, new WelcomeMsg { Id = seat.Id });
                BroadcastState();
                Session.RejoinPlayer(seat.Id);
                Log.Info($"[Lobby] {seat.Name} ist der laufenden Partie wieder beigetreten");
                return;
            }
            if (!m.Greeted && MemberCount >= GameConst.MaxPlayers)
            {
                Error(conn, "Die Lobby ist voll (max. 4 Spieler).", true);
                return;
            }
            m.Name = SanitizeName(h.Name);
            if (!m.Greeted)
            {
                m.Greeted = true;
                m.Token = token;
                m.Color = FreeColor();
                _order.Add(m.Id);
            }
            _send(conn, new WelcomeMsg { Id = m.Id });
            BroadcastState();
        }

        /// <summary>
        /// Forward a voice frame to everyone who should hear it: in the lobby everybody, in a match
        /// only teammates in range (see <see cref="GameSession.CanHear"/>).
        /// </summary>
        private void RelayVoice(Member speaker, VoiceUpMsg v)
        {
            if (v.Data == null || v.Data.Length <= VoiceCodec.HeaderBytes || v.Data.Length > GameConst.MaxVoiceFrameBytes) return;
            var down = new VoiceDownMsg { Speaker = speaker.Id, Seq = v.Seq, Data = v.Data };
            foreach (int id in _order)
            {
                if (id == speaker.Id) continue;
                if (Session != null && !Session.Ended && Session.Players.ContainsKey(speaker.Id))
                {
                    if (!Session.CanHear(speaker.Id, id)) continue;
                }
                SendTo(id, down);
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
                Session = new GameSession(cfg, SendTo, OnSessionEnded);
            }
            catch (Exception ex)
            {
                Log.Error($"[Lobby] failed to start session: {ex}");
                foreach (int id in _order) SendTo(id, new ErrorMsg { Message = "Partie konnte nicht gestartet werden." });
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
                DropOfflineMembers();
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
                    foreach (int id in _order) SendTo(id, new ErrorMsg { Message = "Interner Fehler in der Spielsitzung. Zurück zur Lobby." });
                    Session = null;
                    DropOfflineMembers();
                    BroadcastState();
                    return;
                }
                if (Session == null || _endPending) break;
            }
        }

        /// <summary>After a match, seats of players who never came back are freed.</summary>
        private void DropOfflineMembers()
        {
            foreach (var mem in _members.Values.Where(x => x.Greeted && !x.Online).ToList())
            {
                _members.Remove(mem.Id);
                _order.Remove(mem.Id);
            }
        }

        public LobbyStateMsg BuildState() => new LobbyStateMsg
        {
            InGame = InGame,
            HostId = HostId,
            Difficulty = Difficulty,
            Players = _order.Select(id => _members[id]).Select(mem => new LobbyPlayer
            {
                Id = mem.Id, Name = mem.Name, Color = mem.Color, Ready = mem.Ready, Host = mem.Id == HostId, Online = mem.Online,
            }).ToList(),
        };

        private void BroadcastState()
        {
            var st = BuildState();
            foreach (int id in _order) SendTo(id, st);
        }
    }
}
