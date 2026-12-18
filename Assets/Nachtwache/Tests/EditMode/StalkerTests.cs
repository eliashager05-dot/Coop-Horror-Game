using System.Linq;
using Nachtwache.Core;
using Nachtwache.Core.Net;
using Nachtwache.Core.Sim;
using NUnit.Framework;

namespace Nachtwache.Tests
{
    /// <summary>"Die Puppe": moves only while nobody looks.</summary>
    public class StalkerTests
    {
        private static TestHarness Setup(out PlayerState p, out float dollX, out float dollZ, float wantDist = 4.5f)
        {
            var h = new TestHarness(1, 21);
            var s = h.S;
            s.Enemy.Frozen = true;
            s.Director.Frozen = true;
            s.Time = StalkerConst.WakeAnywayAfter + 1f; // awake
            p = h.P(0);
            p.Light = false;
            p.SafeUntil = 0;
            // find a free floor spot at about wantDist in plain sight, reachable on foot
            int storey = p.Storey;
            float bx = 0, bz = 0, best = float.MaxValue;
            for (int x = 0; x < s.Map.W; x++)
                for (int z = 0; z < s.Map.D; z++)
                {
                    float cx = x + 0.5f, cz = z + 0.5f;
                    float d = MathUtil.Dist2D(p.X, p.Z, cx, cz);
                    if (System.Math.Abs(d - wantDist) > 0.6f) continue;
                    if (s.Map.CircleBlocked(storey, cx, cz, 0.3f) || !s.Map.LineOfSight(storey, p.X, p.Z, cx, cz)) continue;
                    if (s.Map.DoorAt(storey, x, z) != null) continue;
                    var path = s.Nav.FindPath(s.Nav.NodeAt(storey, cx, cz), s.Nav.NodeAt(storey, p.X, p.Z), null);
                    if (path == null || path.Count > wantDist * 2f) continue;
                    float score = System.Math.Abs(d - wantDist);
                    if (score < best) { best = score; bx = cx; bz = cz; }
                }
            Assert.Less(best, float.MaxValue, "test map needs an open spot");
            dollX = bx;
            dollZ = bz;
            s.Stalker.PlaceAt(storey, bx, bz, 0f);
            return h;
        }

        private static void Face(PlayerState p, float x, float z, bool away)
        {
            p.Yaw = MathUtil.YawTowards(p.X, p.Z, x, z) + (away ? System.MathF.PI : 0f);
        }

        [Test]
        public void DoesNotMoveWhileWatched()
        {
            var h = Setup(out var p, out float x, out float z);
            Face(p, x, z, false);
            h.Run(3f);
            var doll = h.S.Stalker;
            Assert.IsTrue(doll.Active);
            Assert.AreEqual(x, doll.X, 0.001f);
            Assert.AreEqual(z, doll.Z, 0.001f);
            Assert.AreEqual(LifeState.Alive, p.State);
        }

        [Test]
        public void ApproachesAndGrabsWhenNobodyLooks()
        {
            var h = Setup(out var p, out float x, out float z);
            Face(p, x, z, true);
            h.Run(0.5f);
            Assert.Less(MathUtil.Dist2D(h.S.Stalker.X, h.S.Stalker.Z, p.X, p.Z), MathUtil.Dist2D(x, z, p.X, p.Z), "it moved closer");
            h.Run(8f);
            Assert.AreEqual(LifeState.Captured, p.State);
            Assert.IsFalse(h.S.Stalker.Active, "withdraws after a capture");
            Assert.AreEqual(1, h.S.Stalker.StatCaptures);
            var ev = h.Inbox[0].OfType<EventMsg>().ToList();
            Assert.IsTrue(ev.Any(e => e.Kind == EventKind.Capture && e.Ref == "stalker"));
            Assert.IsTrue(ev.Any(e => e.Kind == EventKind.StalkerVanish && e.Ref == "capture"));
        }

        [Test]
        public void FreezesWhenYouTurnAround()
        {
            var h = Setup(out var p, out float x, out float z, 7f);
            Face(p, x, z, true);
            h.Run(0.6f);
            Face(p, h.S.Stalker.X, h.S.Stalker.Z, false);
            h.Run(0.1f);
            float fx = h.S.Stalker.X, fz = h.S.Stalker.Z;
            h.Run(2f);
            Assert.AreEqual(fx, h.S.Stalker.X, 0.001f);
            Assert.AreEqual(fz, h.S.Stalker.Z, 0.001f);
            Assert.AreEqual(LifeState.Alive, p.State);
        }

        [Test]
        public void FlashlightOnItsFaceMakesItWithdraw()
        {
            var h = Setup(out var p, out float x, out float z, 6f);
            p.Light = true;
            p.Battery = 1e6f;
            Face(p, x, z, false);
            h.Run(StalkerConst.StareToBanish + 0.5f);
            Assert.IsFalse(h.S.Stalker.Active);
            Assert.IsTrue(h.Inbox[0].OfType<EventMsg>().Any(e => e.Kind == EventKind.StalkerVanish && e.Ref == "light"));
        }

        [Test]
        public void SaltDrivesItAway()
        {
            var h = Setup(out var p, out float x, out float z, 3f);
            Face(p, x, z, false);
            p.Inv[0] = new InvSlot { Id = "item_salt_test", Type = Items.Salt };
            p.Sel = 0;
            h.S.Handle(p.Id, new UseItemMsg());
            Assert.IsFalse(h.S.Stalker.Active);
            Assert.IsNull(p.Inv[0], "salt used up");
        }

        [Test]
        public void SleepsUntilTheFirstFragmentAndAppearsOutOfSight()
        {
            var h = new TestHarness(2, 4);
            h.S.Enemy.Frozen = true;
            h.S.Director.Frozen = true;
            h.Run(60f);
            Assert.IsFalse(h.S.Stalker.Active, "dormant before any fragment");

            h.S.World.CollectedFragments.Add(Items.FragmentA);
            for (int i = 0; i < 2400 && !h.S.Stalker.Active; i++) h.S.Tick();
            var doll = h.S.Stalker;
            Assert.IsTrue(doll.Active, "wakes after the first fragment");
            foreach (var p in h.S.Players.Values)
            {
                Assert.IsFalse(doll.SeenBy(p, doll.Storey, doll.X, doll.Z), "never appears in view");
                Assert.GreaterOrEqual(MathUtil.Dist2D(p.X, p.Z, doll.X, doll.Z) + System.Math.Abs(p.Storey - doll.Storey) * 10f, StalkerConst.SpawnMinDistance - 0.01f);
            }
            Assert.IsTrue(h.Inbox[0].OfType<EventMsg>().Any(e => e.Kind == EventKind.StalkerAppear));
            var snap = h.Inbox[0].OfType<SnapshotMsg>().Last();
            Assert.IsTrue(snap.Stalker.Active, "replicated in snapshots");
        }

        [Test]
        public void IgnoresDisconnectedAndHiddenPlayers()
        {
            var h = Setup(out var p, out float x, out float z);
            Face(p, x, z, true);
            p.Connected = false;
            p.AwaySince = h.S.Time;
            h.Run(3f);
            Assert.AreEqual(LifeState.Alive, p.State);
        }
    }
}
