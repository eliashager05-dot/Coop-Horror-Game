using System;
using System.Collections.Generic;
using System.Linq;
using Nachtwache.Core;
using Nachtwache.Core.Lobby;
using Nachtwache.Core.Net;
using NUnit.Framework;

namespace Nachtwache.Tests
{
    public class RejoinAndVoiceTests
    {
        /// <summary>Lobby over a fake transport: inboxes are per connection id.</summary>
        private sealed class FakeNet
        {
            public readonly Dictionary<int, List<NetMessage>> Inbox = new Dictionary<int, List<NetMessage>>();
            public readonly List<int> Kicked = new List<int>();
            public readonly LobbyHost Lobby;

            public FakeNet()
            {
                Lobby = new LobbyHost((conn, m) =>
                {
                    if (!Inbox.ContainsKey(conn)) Inbox[conn] = new List<NetMessage>();
                    Inbox[conn].Add(NetMessage.Decode(m.Encode()));
                }, conn => Kicked.Add(conn), 0);
            }

            public void Connect(int conn, string name, string token)
            {
                Lobby.OnConnected(conn);
                Lobby.Handle(conn, NetMessage.Decode(new HelloMsg { Name = name, Token = token }.Encode()));
            }

            public List<T> All<T>(int conn) where T : NetMessage =>
                Inbox.TryGetValue(conn, out var l) ? l.OfType<T>().ToList() : new List<T>();

            public void Run(float seconds)
            {
                for (float t = 0; t < seconds; t += 0.05f) Lobby.Update(0.05f);
            }
        }

        private static FakeNet StartedMatch()
        {
            var net = new FakeNet();
            net.Connect(0, "Host", "host-token");
            net.Connect(7, "Gast", "guest-token");
            net.Lobby.Handle(7, new LobbyReadyMsg { Ready = true });
            net.Lobby.Handle(0, new LobbyStartMsg());
            Assert.IsTrue(net.Lobby.InGame);
            net.Run(1f);
            return net;
        }

        [Test]
        public void DisconnectedPlayerKeepsSeatAndRejoinsWithState()
        {
            var net = StartedMatch();
            var s = net.Lobby.Session;
            var guest = s.Players[7];
            guest.Inv[0] = new Core.Sim.InvSlot { Id = "item_test", Type = "battery" };
            guest.SetPosition(s.Map, guest.Storey, guest.X + 1f, guest.Z);
            float x = guest.X, z = guest.Z;

            net.Lobby.OnDisconnected(7);
            Assert.IsTrue(net.Lobby.InGame, "match continues");
            Assert.IsFalse(guest.Connected);
            Assert.AreEqual(Core.Net.LifeState.Alive, guest.State, "not killed on disconnect");
            Assert.IsNotNull(guest.Inv[0], "inventory kept while away");
            Assert.IsFalse(net.All<LobbyStateMsg>(0).Last().Players.First(p => p.Id == 7).Online);
            Assert.IsTrue(net.All<EventMsg>(0).Any(e => e.Kind == EventKind.Left && e.Value == 7 && e.Flag));

            net.Run(10f);

            // a stranger cannot take the seat
            net.Connect(20, "Dieb", "wrong-token");
            Assert.Contains(20, net.Kicked);
            Assert.IsFalse(guest.Connected);

            // the real player comes back on a new connection id
            net.Connect(21, "Gast", "guest-token");
            Assert.IsFalse(net.Kicked.Contains(21));
            Assert.AreEqual(7, net.All<WelcomeMsg>(21).Single().Id, "same player id as before");
            var gs = net.All<GameStartMsg>(21).Single();
            Assert.IsTrue(gs.Rejoin);
            Assert.AreEqual(7, gs.You);
            Assert.AreEqual(x, gs.SpawnX, 0.01f);
            Assert.AreEqual(z, gs.SpawnZ, 0.01f);
            Assert.IsTrue(guest.Connected);
            Assert.IsTrue(net.All<EventMsg>(0).Any(e => e.Kind == EventKind.Rejoined && e.Value == 7));

            net.Run(0.5f);
            var snap = net.All<SnapshotMsg>(21).Last();
            Assert.AreEqual("battery", snap.Me.Inventory[0], "inventory restored");
            Assert.IsTrue(net.All<LobbyStateMsg>(0).Last().Players.First(p => p.Id == 7).Online);

            // input from the new connection drives the same investigator
            net.Lobby.Handle(21, new InputMsg { Seq = 1, X = guest.X, Y = guest.Y, Z = guest.Z, Yaw = 1.23f });
            Assert.AreEqual(1.23f, guest.Yaw, 0.001f);
        }

        [Test]
        public void PlayerWhoDoesNotReturnIsRemovedAfterGrace()
        {
            var net = StartedMatch();
            var s = net.Lobby.Session;
            var guest = s.Players[7];
            guest.Inv[0] = new Core.Sim.InvSlot { Id = "item_test2", Type = "battery" };
            net.Lobby.OnDisconnected(7);
            net.Run(GameConst.RejoinGrace + 1f);
            Assert.AreEqual(Core.Net.LifeState.Dead, guest.State);
            Assert.IsNull(guest.Inv[0], "items dropped into the house");
            Assert.IsTrue(s.World.WorldItems.ContainsKey("item_test2"));
            Assert.IsFalse(s.CanRejoin(7));

            net.Connect(30, "Gast", "guest-token");
            Assert.Contains(30, net.Kicked, "too late");
        }

        [Test]
        public void MatchWaitsForAwayPlayerInsteadOfEndingEarly()
        {
            var net = StartedMatch();
            var s = net.Lobby.Session;
            net.Lobby.OnDisconnected(7);
            // the host is the only one connected and gets lost
            s.Players[0].State = Core.Net.LifeState.Dead;
            net.Run(1f);
            Assert.IsFalse(s.Ended, "the away player could still win it");
            net.Run(GameConst.RejoinGrace + 1f);
            Assert.IsTrue(s.Ended);
        }

        [Test]
        public void SeatOfAbsentPlayerIsFreedAfterTheMatch()
        {
            var net = StartedMatch();
            net.Lobby.OnDisconnected(7);
            net.Lobby.Session.End("defeat");
            net.Run(0.1f);
            Assert.IsFalse(net.Lobby.InGame);
            Assert.AreEqual(1, net.All<LobbyStateMsg>(0).Last().Players.Count);
        }

        [Test]
        public void EnemyIgnoresDisconnectedPlayer()
        {
            var net = StartedMatch();
            var s = net.Lobby.Session;
            net.Lobby.OnDisconnected(7);
            Assert.IsFalse(s.AlivePlayers().Any(p => p.Id == 7));
            s.CapturePlayer(s.Players[0], "test"); // still works for connected ones
            Assert.AreEqual(Core.Net.LifeState.Captured, s.Players[0].State);
        }

        [Test]
        public void VoiceCodecRoundTripKeepsTheSignal()
        {
            const int n = GameConst.VoiceFrameSamples;
            var pcm = new float[n];
            for (int i = 0; i < n; i++)
                pcm[i] = 0.5f * (float)Math.Sin(2 * Math.PI * 220 * i / GameConst.VoiceSampleRate) +
                         0.2f * (float)Math.Sin(2 * Math.PI * 1300 * i / GameConst.VoiceSampleRate);
            var enc = VoiceCodec.Encode(pcm, 0, n);
            Assert.AreEqual(VoiceCodec.EncodedSize(n), enc.Length);
            Assert.Less(enc.Length, 1100, "fits an unreliable packet");
            var dec = new float[n];
            Assert.AreEqual(n, VoiceCodec.Decode(enc, dec));
            double sig = 0, err = 0;
            for (int i = 0; i < n; i++) { sig += pcm[i] * pcm[i]; err += (pcm[i] - dec[i]) * (pcm[i] - dec[i]); }
            double snr = 10 * Math.Log10(sig / err);
            Assert.Greater(snr, 18.0, $"SNR {snr:0.0} dB");

            Assert.AreEqual(0, VoiceCodec.Decode(null, dec));
            Assert.AreEqual(0, VoiceCodec.Decode(new byte[] { 1, 2 }, dec));
            Assert.AreEqual(0, VoiceCodec.Decode(new byte[] { 0, 0, 200, 0, 1 }, dec), "bad step index");
            Assert.AreEqual(0, VoiceCodec.Decode(enc, new float[10]), "output too small");
        }

        [Test]
        public void VoiceIsRelayedByProximityAndLifeState()
        {
            var net = new FakeNet();
            net.Connect(0, "A", "a");
            net.Connect(1, "B", "b");
            net.Connect(2, "C", "c");
            var frame = VoiceCodec.Encode(new float[GameConst.VoiceFrameSamples], 0, GameConst.VoiceFrameSamples);

            // lobby: everyone hears everyone, nobody hears themselves
            net.Lobby.Handle(1, new VoiceUpMsg { Seq = 1, Data = frame });
            Assert.AreEqual(1, net.All<VoiceDownMsg>(0).Count);
            Assert.AreEqual(1, net.All<VoiceDownMsg>(2).Count);
            Assert.AreEqual(0, net.All<VoiceDownMsg>(1).Count);
            Assert.AreEqual(1, net.All<VoiceDownMsg>(0)[0].Speaker);

            net.Lobby.Handle(1, new LobbyReadyMsg { Ready = true });
            net.Lobby.Handle(2, new LobbyReadyMsg { Ready = true });
            net.Lobby.Handle(0, new LobbyStartMsg());
            var s = net.Lobby.Session;
            var a = s.Players[0];
            var b = s.Players[1];
            var c = s.Players[2];
            // A and B together, C far away
            b.SetPosition(s.Map, a.Storey, a.X, a.Z);
            c.Storey = a.Storey;
            c.X = a.X + GameConst.VoiceRange + 5f;
            c.Z = a.Z;
            foreach (var k in net.Inbox.Keys.ToList()) net.Inbox[k].Clear();

            net.Lobby.Handle(1, new VoiceUpMsg { Seq = 2, Data = frame });
            Assert.AreEqual(1, net.All<VoiceDownMsg>(0).Count, "near teammate hears");
            Assert.AreEqual(0, net.All<VoiceDownMsg>(2).Count, "far teammate does not");

            // the lost can listen to everyone but only talk among themselves
            c.State = Core.Net.LifeState.Dead;
            net.Lobby.Handle(1, new VoiceUpMsg { Seq = 3, Data = frame });
            Assert.AreEqual(1, net.All<VoiceDownMsg>(2).Count, "spectator listens in");
            net.Lobby.Handle(2, new VoiceUpMsg { Seq = 1, Data = frame });
            Assert.AreEqual(2, net.All<VoiceDownMsg>(0).Count, "living do not hear the dead (count unchanged from B's frames)");

            // junk is dropped
            net.Lobby.Handle(1, new VoiceUpMsg { Seq = 4, Data = new byte[3] });
            net.Lobby.Handle(1, new VoiceUpMsg { Seq = 5, Data = new byte[GameConst.MaxVoiceFrameBytes + 1] });
            Assert.AreEqual(2, net.All<VoiceDownMsg>(0).Count);
        }

        [Test]
        public void NewMessagesRoundTrip()
        {
            var up = (VoiceUpMsg)NetMessage.Decode(new VoiceUpMsg { Seq = 9, Data = new byte[] { 1, 2, 3, 4, 5 } }.Encode());
            Assert.AreEqual(9, up.Seq);
            CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 4, 5 }, up.Data);
            var down = (VoiceDownMsg)NetMessage.Decode(new VoiceDownMsg { Speaker = 3, Seq = 4, Data = new byte[0] }.Encode());
            Assert.AreEqual(3, down.Speaker);
            Assert.AreEqual(0, down.Data.Length);
            var hello = (HelloMsg)NetMessage.Decode(new HelloMsg { Name = "X", Token = "tok" }.Encode());
            Assert.AreEqual("tok", hello.Token);
            var old = (HelloMsg)NetMessage.Decode(new HelloMsg { Name = "X", Version = 1 }.Encode());
            Assert.AreEqual(1, old.Version, "wrong version still decodes so the host can answer");
            var gs = (GameStartMsg)NetMessage.Decode(new GameStartMsg { MapId = "m", Rejoin = true }.Encode());
            Assert.IsTrue(gs.Rejoin);
        }
    }
}
