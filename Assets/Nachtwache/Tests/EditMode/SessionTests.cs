using System.Collections.Generic;
using System.Linq;
using Nachtwache.Core;
using Nachtwache.Core.Net;
using Nachtwache.Core.Sim;
using NUnit.Framework;

namespace Nachtwache.Tests
{
    /// <summary>Headless harness: every message goes through Encode/Decode like on the wire.</summary>
    internal sealed class TestHarness
    {
        public readonly GameSession S;
        public readonly Dictionary<int, List<NetMessage>> Inbox = new Dictionary<int, List<NetMessage>>();
        public GameEndMsg Ended;

        public TestHarness(int players = 2, uint seed = 1234, Difficulty diff = Difficulty.Normal)
        {
            var cfg = new SessionConfig { Seed = seed, Difficulty = diff };
            for (int i = 0; i < players; i++)
            {
                cfg.Players.Add(new PlayerInfo { Id = i, Name = $"Spieler {i}" });
                Inbox[i] = new List<NetMessage>();
            }
            S = new GameSession(cfg, (id, msg) =>
            {
                var decoded = NetMessage.Decode(msg.Encode());
                Assert.IsNotNull(decoded, $"message {msg.Type} failed to round-trip");
                Inbox[id].Add(decoded);
            }, end => Ended = end);
            S.Start();
        }

        public void Run(float seconds)
        {
            int n = (int)System.MathF.Round(seconds / GameConst.TickDt);
            for (int i = 0; i < n && !S.Ended; i++) S.Tick(GameConst.TickDt);
        }

        public PlayerState P(int id) => S.Players[id];

        public void Teleport(PlayerState p, int storey, float x, float z) => p.SetPosition(S.Map, storey, x, z);

        public void StandNear(PlayerState p, int storey, float x, float z)
        {
            var offs = new (float, float)[] { (0, 1), (0, -1), (1, 0), (-1, 0), (1, 1), (-1, 1), (1, -1), (-1, -1), (0, 1.5f), (1.5f, 0), (-1.5f, 0), (0, -1.5f) };
            foreach (var (dx, dz) in offs)
                if (!S.Map.CircleBlocked(storey, x + dx, z + dz))
                {
                    Teleport(p, storey, x + dx, z + dz);
                    return;
                }
            Teleport(p, storey, x, z);
        }

        public void Pickup(PlayerState p, string type)
        {
            var item = S.World.WorldItems.Values.FirstOrDefault(it => it.Type == type);
            Assert.IsNotNull(item, $"item {type} should exist");
            StandNear(p, item.Storey, item.X, item.Z);
            if (p.FreeSlot() < 0) S.Handle(p.Id, new DropMsg());
            S.Handle(p.Id, new InteractMsg { Id = item.Id });
            Assert.GreaterOrEqual(p.FindItem(type), 0, $"{type} should be in inventory");
        }

        public void OpenDoorWithLock(PlayerState p, string lockId)
        {
            var door = S.Map.Doors.First(d => d.Lock == lockId);
            StandNear(p, door.Storey, door.CX, door.CZ);
            S.Handle(p.Id, new InteractMsg { Id = door.Id });
        }
    }

    public class SessionTests
    {
        [Test]
        public void StartSendsGameStartAndSnapshots()
        {
            var h = new TestHarness(2);
            h.Run(1);
            var msgs = h.Inbox[0];
            Assert.IsTrue(msgs.Any(m => m is GameStartMsg));
            var snaps = msgs.OfType<SnapshotMsg>().ToList();
            Assert.GreaterOrEqual(snaps.Count, 15);
            Assert.AreEqual(2, snaps.Last().Players.Count);
            var start = msgs.OfType<GameStartMsg>().First();
            Assert.Greater(start.Items.Count, 10);
            Assert.Greater(start.Notes.Count, 5);
        }

        [Test]
        public void RequiredItemsPlacedForEverySeed()
        {
            for (uint seed = 1; seed < 60; seed++)
            {
                var h = new TestHarness(1, seed);
                var types = h.S.World.WorldItems.Values.Select(i => i.Type).ToList();
                foreach (var t in new[] { Items.KeyLibrary, Items.KeyCellar, Items.KeyAttic, Items.Fuse, Items.FragmentA, Items.FragmentC })
                    Assert.Contains(t, types, $"seed {seed}: {t}");
                Assert.AreEqual(3, h.S.World.Notes.Count(n => n.Symbol != null));
                Assert.AreEqual(3, h.S.World.Code.Distinct().Count());
                var kl = h.S.World.WorldItems.Values.First(i => i.Type == Items.KeyLibrary);
                Assert.AreEqual("base", h.S.Map.RoomAt(kl.Storey, kl.X, kl.Z).Def.Area, $"seed {seed}");
            }
        }

        [Test]
        public void MovementValidationRejectsTeleports()
        {
            var h = new TestHarness(1);
            var p = h.P(0);
            h.Run(0.2f);
            float bx = p.X, bz = p.Z;
            h.S.Handle(0, new InputMsg { Seq = 1, X = p.X + 8, Y = p.Y, Z = p.Z });
            Assert.AreEqual(bx, p.X);
            Assert.IsTrue(h.Inbox[0].Any(m => m is CorrectMsg));
            h.Run(0.05f);
            h.S.Handle(0, new InputMsg { Seq = 2, X = p.X, Y = p.Y, Z = p.Z - 0.1f });
            Assert.AreEqual(bz - 0.1f, p.Z, 1e-4f);
        }

        [Test]
        public void FullPlaythroughLeadsToVictory()
        {
            var h = new TestHarness(2, 777);
            var s = h.S;
            var a = h.P(0);
            var b = h.P(1);
            s.Enemy.Frozen = true;
            s.Stalker.Frozen = true;
            h.Run(1);

            h.Pickup(a, Items.KeyLibrary);
            h.OpenDoorWithLock(a, Items.KeyLibrary);
            Assert.IsTrue(s.World.Doors[s.Map.Doors.First(d => d.Lock == Items.KeyLibrary).Index].Open);

            var lectern = s.Map.PropById("lectern");
            h.StandNear(a, 1, lectern.CX, lectern.CZ);
            s.Handle(0, new SymbolSubmitMsg { Code = new[] { "x", "y", "z" } });
            Assert.IsFalse(s.World.LecternSolved);
            h.Run(2);
            s.Handle(0, new SymbolSubmitMsg { Code = s.World.Code.ToArray() });
            Assert.IsTrue(s.World.LecternSolved);
            h.Pickup(a, Items.FragmentA);

            h.Pickup(b, Items.KeyCellar);
            h.OpenDoorWithLock(b, Items.KeyCellar);
            h.Pickup(b, Items.Fuse);
            var fb = s.Map.PropById("fusebox");
            h.StandNear(b, 0, fb.CX, fb.CZ);
            s.Handle(1, new InteractMsg { Id = "fusebox" });
            Assert.IsTrue(s.World.Fuse);
            Assert.IsTrue(s.World.Doors[s.Map.Doors.First(d => d.Lock == "power").Index].Open, "gate opens with power");
            h.Pickup(b, Items.FragmentC);

            h.Pickup(a, Items.KeyAttic);
            h.OpenDoorWithLock(a, Items.KeyAttic);
            var lw = s.Map.PropById("lever_west");
            var le = s.Map.PropById("lever_east");
            h.StandNear(a, 2, lw.CX, lw.CZ);
            h.StandNear(b, 2, le.CX, le.CZ);
            s.Handle(0, new InteractMsg { Id = "lever_west" });
            h.Run(7); // too slow for the coop window -> springs back
            Assert.IsFalse(s.World.LeverWest.Down);
            s.Handle(0, new InteractMsg { Id = "lever_west" });
            h.Run(1);
            s.Handle(1, new InteractMsg { Id = "lever_east" });
            Assert.IsTrue(s.World.ChestOpen, "chest opens");
            h.Pickup(a, Items.FragmentB);

            var altar = s.Map.PropById("altar");
            foreach (var p in new[] { a, b })
            {
                h.StandNear(p, 0, altar.CX, altar.CZ);
                s.Handle(p.Id, new InteractMsg { Id = "altar" });
            }
            Assert.AreEqual(3, s.World.FragmentsPlaced);
            s.Handle(0, new InteractMsg { Id = "altar" });
            Assert.AreEqual(GamePhase.Ritual, s.Phase);
            h.Run(90);
            Assert.AreEqual(GamePhase.Escape, s.Phase);
            Assert.IsTrue(s.World.Doors[s.Map.Doors.First(d => d.IsExit).Index].Open);

            foreach (var p in new[] { a, b }) h.Teleport(p, 1, 21.5f, 31.5f);
            h.Run(0.2f);
            Assert.IsNotNull(h.Ended);
            Assert.AreEqual("victory", h.Ended.Result);
            Assert.IsTrue(h.Inbox[0].Any(m => m is GameEndMsg ge && ge.Result == "victory"));
        }

        [Test]
        public void CaptureSelfFreeAndDeath()
        {
            var h = new TestHarness(1, 99, Difficulty.Albtraum); // 2 lives
            var p = h.P(0);
            h.Run(1);
            h.S.CapturePlayer(p, "grabbed");
            Assert.AreEqual(LifeState.Captured, p.State);
            for (int i = 0; i < 20 * 13 && p.State == LifeState.Captured; i++)
            {
                p.Hold = "self";
                h.S.Tick(GameConst.TickDt);
            }
            Assert.AreEqual(LifeState.Alive, p.State);
            h.Run(5);
            h.S.CapturePlayer(p, "grabbed");
            Assert.AreEqual(LifeState.Dead, p.State);
            h.Run(0.1f);
            Assert.AreEqual("defeat", h.Ended?.Result);
        }

        [Test]
        public void TeammateRescueByHoldingE()
        {
            var h = new TestHarness(2, 5);
            var a = h.P(0);
            var b = h.P(1);
            h.S.Enemy.Frozen = true;
            h.S.Stalker.Frozen = true;
            h.Run(1);
            h.S.CapturePlayer(a, "grabbed");
            Assert.AreEqual(LifeState.Captured, a.State);
            h.StandNear(b, a.Storey, a.X, a.Z);
            for (int i = 0; i < 20 * 4 && a.State == LifeState.Captured; i++)
            {
                h.S.Handle(1, new InputMsg { Seq = i, X = b.X, Y = b.Y, Z = b.Z, Hold = "player_0" });
                h.S.Tick(GameConst.TickDt);
            }
            Assert.AreEqual(LifeState.Alive, a.State);
            Assert.AreEqual(1, b.StatRescues);
        }

        [Test]
        public void EnemyObservesDuringGraceHuntsLitPlayerAndHearsSprinting()
        {
            var h = new TestHarness(1, 42);
            var s = h.S;
            var p = h.P(0);
            var e = s.Enemy;
            s.Director.Frozen = true;
            h.Run(1);
            e.Teleport(1, 21.5f, 22.5f);
            e.ForceState(EnemyState.Passive);
            e.Yaw = 0; // facing +Z (south) towards the player
            h.Teleport(p, 1, 21.5f, 28.5f);
            p.Light = true;
            s.Time = 10; // grace period -> observe instead of hunt
            e.Update(GameConst.TickDt);
            Assert.AreEqual(EnemyState.Observe, e.State);

            e.ForceState(EnemyState.Passive);
            s.Time = 100;
            e.Update(GameConst.TickDt);
            Assert.AreEqual(EnemyState.Hunt, e.State, "lit player at 6 m should trigger a hunt");

            e.SetState(EnemyState.Passive);
            e.Teleport(1, 36.5f, 15.5f); // Schlafzimmer
            e.Yaw = System.MathF.PI; // looking north, player is to the west
            h.Teleport(p, 1, 27.5f, 16.5f); // Treppenhalle
            p.Light = false;
            s.World.SetDoorOpen(s.Map.DoorAt(1, 30, 16).Index, true, s.Time);
            p.Noise = Noise.Sprint;
            e.ResetHearing();
            e.Update(GameConst.TickDt);
            Assert.AreEqual(EnemyState.Search, e.State);
        }

        [Test]
        public void HidingUnseenMakesHunterLoseTarget()
        {
            var h = new TestHarness(1, 8);
            var s = h.S;
            var p = h.P(0);
            var e = s.Enemy;
            s.Director.Frozen = true;
            h.Run(1);
            s.Time = 100;
            var wardrobe = s.Map.Props.First(q => q.Hide && q.Storey == 1);
            h.StandNear(p, 1, wardrobe.CX, wardrobe.CZ);
            s.Handle(0, new InteractMsg { Id = wardrobe.Id });
            Assert.AreEqual(wardrobe.Id, p.Hidden);
            e.Teleport(1, 21.5f, 25.5f);
            e.TargetId = p.Id;
            e.LastKnown = new SearchTarget(1, p.X, p.Z);
            e.ForceState(EnemyState.Hunt);
            e.LastSeen = s.Time;
            for (int i = 0; i < 20; i++) e.Update(GameConst.TickDt);
            Assert.AreEqual(EnemyState.Search, e.State, "hunter loses the target");
            s.Handle(0, new InteractMsg { Id = wardrobe.Id });
            Assert.IsNull(p.Hidden);
            Assert.IsFalse(s.Map.CircleBlocked(1, p.X, p.Z), "player placed on free floor after leaving");
        }

        [Test]
        public void LongSimulationIsStable()
        {
            var h = new TestHarness(4, 3);
            h.Run(300);
            Assert.IsTrue(float.IsFinite(h.S.Enemy.X) && float.IsFinite(h.S.Enemy.Z));
            Assert.IsTrue(float.IsFinite(h.S.Stalker.X) && float.IsFinite(h.S.Stalker.Z));
            Assert.Greater(h.S.TickCount, 5000);
        }

        [Test]
        public void IdlePlayersGetHuntedEventually()
        {
            // Players standing with lights on in the entrance should be found by the AI within 10 minutes
            int found = 0;
            for (uint seed = 1; seed <= 5; seed++)
            {
                var h = new TestHarness(1, seed);
                h.P(0).Light = true;
                h.P(0).Battery = 1e9f;
                h.Run(600);
                if (h.S.Enemy.StatHunts > 0 || h.P(0).StatCaptures > 0) found++;
            }
            Assert.GreaterOrEqual(found, 3, "enemy should find careless players");
        }
    }
}
