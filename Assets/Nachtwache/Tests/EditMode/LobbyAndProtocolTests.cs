using System.Collections.Generic;
using System.Linq;
using Nachtwache.Core;
using Nachtwache.Core.Lobby;
using Nachtwache.Core.Net;
using NUnit.Framework;

namespace Nachtwache.Tests
{
    public class LobbyAndProtocolTests
    {
        private sealed class FakeNet
        {
            public readonly Dictionary<int, List<NetMessage>> Inbox = new Dictionary<int, List<NetMessage>>();
            public readonly List<int> Kicked = new List<int>();
            public LobbyHost Lobby;

            public FakeNet()
            {
                Lobby = new LobbyHost((id, m) =>
                {
                    if (!Inbox.ContainsKey(id)) Inbox[id] = new List<NetMessage>();
                    Inbox[id].Add(NetMessage.Decode(m.Encode()));
                }, id => Kicked.Add(id), 0);
            }

            public void Connect(int id, string name)
            {
                Lobby.OnConnected(id);
                Lobby.Handle(id, NetMessage.Decode(new HelloMsg { Name = name }.Encode()));
            }

            public T Last<T>(int id) where T : NetMessage => Inbox[id].OfType<T>().Last();
        }

        [Test]
        public void JoinReadyStartAndPlay()
        {
            var net = new FakeNet();
            net.Connect(0, "Host");
            net.Connect(7, "Gast<script>");
            var st = net.Last<LobbyStateMsg>(7);
            Assert.AreEqual(2, st.Players.Count);
            Assert.AreEqual("Gastscript", st.Players[1].Name, "names are sanitised");
            Assert.AreNotEqual(st.Players[0].Color, st.Players[1].Color);

            net.Lobby.Handle(7, new LobbyReadyMsg { Ready = true });
            Assert.IsTrue(net.Last<LobbyStateMsg>(0).Players.First(p => p.Id == 7).Ready);

            net.Lobby.Handle(7, new LobbyStartMsg());
            Assert.IsFalse(net.Lobby.InGame, "only the host may start");
            net.Lobby.Handle(0, new LobbySettingsMsg { Difficulty = Difficulty.Albtraum });
            net.Lobby.Handle(0, new LobbyStartMsg());
            Assert.IsTrue(net.Lobby.InGame);
            Assert.AreEqual(Difficulty.Albtraum, net.Last<GameStartMsg>(7).Difficulty);

            for (int i = 0; i < 40; i++) net.Lobby.Update(0.05f);
            Assert.IsTrue(net.Inbox[7].OfType<SnapshotMsg>().Any());

            // late joiner is refused while the match runs
            net.Connect(9, "Spät");
            Assert.Contains(9, net.Kicked);

            // host leaves -> lobby rights migrate, game continues for the guest
            net.Lobby.OnDisconnected(0);
            Assert.AreEqual(7, net.Lobby.HostId);
            Assert.IsTrue(net.Lobby.InGame);
        }

        [Test]
        public void LobbyRefusesFifthPlayerAndWrongVersion()
        {
            var net = new FakeNet();
            for (int i = 0; i < 4; i++) net.Connect(i, $"P{i}");
            net.Connect(4, "Zuviel");
            Assert.Contains(4, net.Kicked);
            net.Lobby.OnConnected(5);
            net.Lobby.Handle(5, new HelloMsg { Name = "Alt", Version = 999 });
            Assert.Contains(5, net.Kicked);
        }

        [Test]
        public void GameEndReturnsToLobby()
        {
            var net = new FakeNet();
            net.Connect(0, "Solo");
            net.Lobby.Handle(0, new LobbyStartMsg());
            net.Lobby.Session.End("defeat");
            net.Lobby.Update(0.05f);
            Assert.IsFalse(net.Lobby.InGame);
            Assert.IsFalse(net.Last<LobbyStateMsg>(0).InGame);
        }

        [Test]
        public void MalformedPacketsAreRejected()
        {
            Assert.IsNull(NetMessage.Decode(null));
            Assert.IsNull(NetMessage.Decode(new byte[0]));
            Assert.IsNull(NetMessage.Decode(new byte[] { 250, 1, 2 }));
            var bytes = new InputMsg { X = 1, Y = 2, Z = 3 }.Encode();
            Assert.IsNull(NetMessage.Decode(bytes.Take(bytes.Length - 3).ToArray()), "truncated");
            // NaN positions must not get through
            var w = new PacketWriter();
            w.Byte((byte)MsgType.Input); w.Int(1); w.Float(float.NaN);
            Assert.IsNull(NetMessage.Decode(w.ToArray()));
        }

        [Test]
        public void EventRoundTrip()
        {
            var ev = new EventMsg { Kind = EventKind.Door, Target = 3, X = 1.5f, Y = 2, Z = -4, Ref = "door_1_13_25", Text = "Ä Ö Ü ß", Flag = true, Value = 42, Style = ToastStyle.Danger };
            var back = (EventMsg)NetMessage.Decode(ev.Encode());
            Assert.AreEqual(ev.Kind, back.Kind);
            Assert.AreEqual(ev.Ref, back.Ref);
            Assert.AreEqual(ev.Text, back.Text);
            Assert.IsTrue(back.Flag);
            Assert.IsFalse(back.Flag2);
            Assert.AreEqual(42, back.Value);
            Assert.AreEqual(ToastStyle.Danger, back.Style);
        }
    }
}
