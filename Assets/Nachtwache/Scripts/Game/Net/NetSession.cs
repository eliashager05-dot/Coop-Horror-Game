using System;
using System.Collections.Generic;
using Nachtwache.Core;
using Nachtwache.Core.Lobby;
using Nachtwache.Core.Net;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

namespace Nachtwache.Game.Net
{
    public enum NetMode { None, Solo, Host, Client }

    /// <summary>
    /// Owns the connection for one play session.
    ///  - Solo:   LobbyHost runs in-process, no sockets at all.
    ///  - Host:   LobbyHost runs in-process; remote clients connect through Netcode for
    ///            GameObjects (Unity Transport, UDP). The host's own player is client 0
    ///            (= NGO ServerClientId) and talks to the LobbyHost directly.
    ///  - Client: connects to a host; every message is a byte[] in an NGO named message.
    /// NGO is used purely as a reliable/unreliable message transport – the game state is
    /// replicated by our own protocol (Nachtwache.Core.Net), so there are no NetworkObjects,
    /// prefabs or scene requirements.
    /// </summary>
    public sealed class NetSession : IDisposable
    {
        private const string Channel = "nw";
        private const float ConnectTimeout = 12f;

        public NetMode Mode { get; private set; } = NetMode.None;
        public LobbyHost Lobby { get; private set; }
        public bool Connected { get; private set; }
        public string FailReason { get; private set; }
        /// <summary>Last error message the host sent us (refused join, wrong version …), or null.</summary>
        public string HostError { get; private set; }
        public int LocalId => 0;

        private readonly Queue<NetMessage> _inbox = new Queue<NetMessage>();
        private readonly List<(int id, float at)> _pendingKicks = new List<(int, float)>();
        private NetworkManager _nm;
        private GameObject _nmGo;
        private string _playerName;
        private string _token;
        private float _connectStarted;
        private bool _helloSent;

        /// <summary>Raised once when the session ends unexpectedly (connection lost, refused …).</summary>
        public event Action<string> Failed;

        // ------------------------------------------------------------------ start
        public void StartSolo(string name)
        {
            Mode = NetMode.Solo;
            Lobby = new LobbyHost(HostSend, id => { }, 0);
            Lobby.OnConnected(0);
            Lobby.Handle(0, new HelloMsg { Name = name });
            Connected = true;
        }

        public bool StartHost(string name, ushort port)
        {
            Mode = NetMode.Host;
            if (!CreateNetworkManager()) return Fail("Netcode konnte nicht initialisiert werden.");
            var utp = _nm.GetComponent<UnityTransport>();
            utp.SetConnectionData("0.0.0.0", port, "0.0.0.0");
            _nm.OnClientConnectedCallback += HostOnClientConnected;
            _nm.OnClientDisconnectCallback += HostOnClientDisconnected;
            _nm.OnTransportFailure += OnTransportFailure;
            bool ok;
            try { ok = _nm.StartHost(); }
            catch (Exception ex) { Debug.LogException(ex); ok = false; }
            if (!ok) return Fail($"Host konnte nicht gestartet werden (Port {port} belegt?).");
            _nm.CustomMessagingManager.RegisterNamedMessageHandler(Channel, HostOnMessage);
            Lobby = new LobbyHost(HostSend, Kick, 0);
            Lobby.OnConnected(0);
            Lobby.Handle(0, new HelloMsg { Name = name });
            Connected = true;
            Log.Info($"[Net] Host läuft auf Port {port}");
            return true;
        }

        /// <param name="token">secret that identifies this player to the host, so a dropped
        /// connection can take its seat in the running match again</param>
        public bool StartClient(string name, string address, ushort port, string token)
        {
            Mode = NetMode.Client;
            _playerName = name;
            _token = token;
            if (!CreateNetworkManager()) return Fail("Netcode konnte nicht initialisiert werden.");
            var utp = _nm.GetComponent<UnityTransport>();
            utp.SetConnectionData(address, port);
            _nm.OnClientConnectedCallback += ClientOnConnected;
            _nm.OnClientDisconnectCallback += ClientOnDisconnected;
            _nm.OnTransportFailure += OnTransportFailure;
            bool ok;
            try { ok = _nm.StartClient(); }
            catch (Exception ex) { Debug.LogException(ex); ok = false; }
            if (!ok) return Fail("Verbindung konnte nicht aufgebaut werden. Adresse prüfen.");
            _nm.CustomMessagingManager.RegisterNamedMessageHandler(Channel, ClientOnMessage);
            _connectStarted = Time.unscaledTime;
            Log.Info($"[Net] Verbinde mit {address}:{port} …");
            return true;
        }

        private bool CreateNetworkManager()
        {
            try
            {
                // Created inactive so Awake() sees a complete NetworkConfig.
                _nmGo = new GameObject("NetworkManager");
                _nmGo.SetActive(false);
                UnityEngine.Object.DontDestroyOnLoad(_nmGo);
                var utp = _nmGo.AddComponent<UnityTransport>();
                utp.MaxPayloadSize = 256 * 1024;
                utp.ConnectTimeoutMS = 1000;
                utp.MaxConnectAttempts = 10;
                _nm = _nmGo.AddComponent<NetworkManager>();
                _nm.NetworkConfig = new NetworkConfig
                {
                    NetworkTransport = utp,
                    EnableSceneManagement = false,
                    ConnectionApproval = false,
                    TickRate = 30,
                };
                _nm.RunInBackground = true;
                _nmGo.SetActive(true);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                return false;
            }
        }

        // ------------------------------------------------------------------ sending
        /// <summary>Send a message from the local player to the authority.</summary>
        public void Send(NetMessage msg)
        {
            if (msg == null) return;
            if (Lobby != null)
            {
                // local player: round-trip through the codec so host and remote clients behave identically
                var copy = NetMessage.Decode(msg.Encode());
                if (copy != null) Lobby.Handle(LocalId, copy);
                return;
            }
            if (Mode == NetMode.Client && _nm != null && _nm.IsConnectedClient)
                SendRaw(NetworkManager.ServerClientId, msg);
        }

        private void HostSend(int clientId, NetMessage msg)
        {
            if (clientId == LocalId)
            {
                var copy = NetMessage.Decode(msg.Encode());
                if (copy != null) _inbox.Enqueue(copy);
                return;
            }
            if (_nm != null && _nm.IsListening) SendRaw((ulong)clientId, msg);
        }

        private void SendRaw(ulong target, NetMessage msg)
        {
            byte[] data;
            try { data = msg.Encode(); }
            catch (Exception ex) { Debug.LogException(ex); return; }
            var delivery = msg.Unreliable ? NetworkDelivery.UnreliableSequenced : NetworkDelivery.ReliableFragmentedSequenced;
            if (msg.Unreliable && data.Length > 1100) delivery = NetworkDelivery.ReliableFragmentedSequenced;
            var writer = new FastBufferWriter(data.Length + 8, Allocator.Temp);
            try
            {
                writer.WriteValueSafe(data.Length);
                writer.WriteBytesSafe(data, data.Length);
                _nm.CustomMessagingManager.SendNamedMessage(Channel, target, writer, delivery);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Net] Senden an {target} fehlgeschlagen: {ex.Message}");
            }
            finally
            {
                writer.Dispose();
            }
        }

        private static NetMessage ReadPayload(FastBufferReader reader)
        {
            try
            {
                reader.ReadValueSafe(out int len);
                if (len <= 0 || len > 512 * 1024) return null;
                var buf = new byte[len];
                reader.ReadBytesSafe(ref buf, len);
                return NetMessage.Decode(buf);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Net] Ungültiges Paket verworfen: {ex.Message}");
                return null;
            }
        }

        private void Kick(int clientId)
        {
            // give the error message a moment to arrive before cutting the connection
            _pendingKicks.Add((clientId, Time.unscaledTime + 0.5f));
        }

        // ------------------------------------------------------------------ host callbacks
        private void HostOnClientConnected(ulong id)
        {
            if (id == NetworkManager.ServerClientId) return;
            Log.Info($"[Net] Client {id} verbunden");
            Lobby?.OnConnected((int)id);
        }

        private void HostOnClientDisconnected(ulong id)
        {
            if (id == NetworkManager.ServerClientId) return;
            Log.Info($"[Net] Client {id} getrennt");
            Lobby?.OnDisconnected((int)id);
        }

        private void HostOnMessage(ulong sender, FastBufferReader reader)
        {
            if (sender == NetworkManager.ServerClientId) return;
            var msg = ReadPayload(reader);
            if (msg == null) return;
            try { Lobby?.Handle((int)sender, msg); }
            catch (Exception ex) { Debug.LogException(ex); }
        }

        // ------------------------------------------------------------------ client callbacks
        private void ClientOnConnected(ulong id)
        {
            if (_nm == null || id != _nm.LocalClientId || _helloSent) return;
            Connected = true;
            _helloSent = true;
            SendRaw(NetworkManager.ServerClientId, new HelloMsg { Name = _playerName, Token = _token });
            Log.Info("[Net] Verbunden, Anmeldung gesendet");
        }

        private void ClientOnDisconnected(ulong id)
        {
            if (_nm == null) return;
            string reason = _nm.DisconnectReason;
            Fail(!Connected
                ? "Keine Verbindung zum Host möglich." + (string.IsNullOrEmpty(reason) ? "" : " " + reason)
                : "Die Verbindung zum Host wurde getrennt." + (string.IsNullOrEmpty(reason) ? "" : " " + reason));
        }

        private void ClientOnMessage(ulong sender, FastBufferReader reader)
        {
            var msg = ReadPayload(reader);
            if (msg == null) return;
            if (msg is ErrorMsg err) HostError = err.Message;
            _inbox.Enqueue(msg);
        }

        private void OnTransportFailure() => Fail("Netzwerkfehler (Transport).");

        // ------------------------------------------------------------------ loop
        public bool TryReceive(out NetMessage msg)
        {
            if (_inbox.Count > 0)
            {
                msg = _inbox.Dequeue();
                return true;
            }
            msg = null;
            return false;
        }

        public void Update(float realDt)
        {
            if (Mode == NetMode.Client && !Connected && FailReason == null && Time.unscaledTime - _connectStarted > ConnectTimeout)
                Fail("Zeitüberschreitung beim Verbinden.");
            if (Lobby != null)
            {
                try { Lobby.Update(realDt); }
                catch (Exception ex) { Debug.LogException(ex); }
            }
            for (int i = _pendingKicks.Count - 1; i >= 0; i--)
            {
                if (Time.unscaledTime < _pendingKicks[i].at) continue;
                int id = _pendingKicks[i].id;
                _pendingKicks.RemoveAt(i);
                if (_nm != null && _nm.IsListening && id != LocalId)
                {
                    try { _nm.DisconnectClient((ulong)id); }
                    catch (Exception ex) { Debug.LogWarning(ex.Message); }
                }
            }
        }

        private bool Fail(string reason)
        {
            if (FailReason != null) return false;
            FailReason = reason;
            Log.Warn("[Net] " + reason);
            Failed?.Invoke(reason);
            return false;
        }

        public void Dispose()
        {
            if (_nm != null)
            {
                try
                {
                    _nm.OnClientConnectedCallback -= HostOnClientConnected;
                    _nm.OnClientDisconnectCallback -= HostOnClientDisconnected;
                    _nm.OnClientConnectedCallback -= ClientOnConnected;
                    _nm.OnClientDisconnectCallback -= ClientOnDisconnected;
                    _nm.OnTransportFailure -= OnTransportFailure;
                    if (_nm.CustomMessagingManager != null) _nm.CustomMessagingManager.UnregisterNamedMessageHandler(Channel);
                    if (_nm.IsListening) _nm.Shutdown();
                }
                catch (Exception ex) { Debug.LogWarning(ex.Message); }
            }
            if (_nmGo != null) UnityEngine.Object.Destroy(_nmGo);
            _nm = null;
            _nmGo = null;
            Lobby = null;
            Mode = NetMode.None;
            Connected = false;
            _inbox.Clear();
        }
    }
}
