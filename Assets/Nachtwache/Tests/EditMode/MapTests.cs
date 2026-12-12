using System.Linq;
using Nachtwache.Core;
using Nachtwache.Core.Map;
using NUnit.Framework;

namespace Nachtwache.Tests
{
    public class MapTests
    {
        private static MapData NewMap() => new MapData(Maps.Get(Maps.Default));

        [Test]
        public void ParsesWithoutErrors()
        {
            foreach (var id in Maps.Ids)
            {
                var map = new MapData(Maps.Get(id));
                Assert.Greater(map.Doors.Count, 5);
                Assert.AreEqual(map.Def.Stairs.Length, map.Stairs.Length);
            }
        }

        [Test]
        public void EveryDoorSitsBetweenTwoWalls()
        {
            var map = NewMap();
            foreach (var d in map.Doors.Where(d => !d.IsExit))
            {
                bool S(int dx, int dz) => map.IsSolid(d.Storey, d.X + dx, d.Z + dz);
                bool alongZ = S(-1, 0) && S(1, 0) && !S(0, -1) && !S(0, 1);
                bool alongX = S(0, -1) && S(0, 1) && !S(-1, 0) && !S(1, 0);
                Assert.IsTrue(alongZ || alongX, $"door {d.Id} ({d.Name}) badly placed");
            }
        }

        [Test]
        public void StairsExistOnBothStoreysWithCorrectOpenEnds()
        {
            var map = NewMap();
            foreach (var st in map.Stairs)
            {
                Assert.AreEqual(st.X0, st.X1, "stairs must be one cell wide and run along z");
                for (int z = st.Z0; z <= st.Z1; z++)
                {
                    Assert.AreEqual(CellKind.Stair, map.KindAt(st.Lower, st.X0, z), $"{st.Id} missing on lower storey");
                    Assert.AreEqual(CellKind.Stair, map.KindAt(st.Upper, st.X0, z), $"{st.Id} missing on upper storey");
                }
                int lowZ = st.LowAtMinZ ? st.Z0 - 1 : st.Z1 + 1;
                int highZ = st.LowAtMinZ ? st.Z1 + 1 : st.Z0 - 1;
                Assert.IsFalse(map.IsSolid(st.Lower, st.X0, lowZ), $"{st.Id}: low end blocked on lower storey");
                Assert.IsTrue(map.IsSolid(st.Upper, st.X0, lowZ), $"{st.Id}: low end must be closed on upper storey");
                Assert.IsFalse(map.IsSolid(st.Upper, st.X0, highZ), $"{st.Id}: high end blocked on upper storey");
                Assert.IsTrue(map.IsSolid(st.Lower, st.X0, highZ), $"{st.Id}: high end must be closed on lower storey");
            }
        }

        [Test]
        public void StairHeightInterpolates()
        {
            var map = NewMap();
            var st = map.Stairs[0];
            float lowZ = st.LowAtMinZ ? st.Z0 + 0.01f : st.Z1 + 0.99f;
            float highZ = st.LowAtMinZ ? st.Z1 + 0.99f : st.Z0 + 0.01f;
            Assert.AreEqual(GameConst.FloorY(st.Lower), map.HeightAt(st.X0 + 0.5f, lowZ, st.Lower), 0.05f);
            Assert.AreEqual(GameConst.FloorY(st.Upper), map.HeightAt(st.X0 + 0.5f, highZ, st.Upper), 0.05f);
        }

        [Test]
        public void WholeMapConnectedWhenDoorsPassable()
        {
            var map = NewMap();
            var nav = new NavGraph(map);
            var sp = map.Def.Spawn.Points[0];
            var all = nav.Reachable(nav.NodeAt(map.Def.Spawn.Storey, sp.X, sp.Z), _ => 0f);
            foreach (var room in map.Rooms)
            {
                var (x, z) = room.Cells.First(c => nav.Walkable(room.Storey, c.x, c.z));
                Assert.IsTrue(all.Contains(nav.Canonical(room.Storey, x, z)), $"room {room.Id} unreachable");
            }
        }

        [Test]
        public void SpotsAreOnValidCells()
        {
            var map = NewMap();
            var nav = new NavGraph(map);
            var def = map.Def;
            void Check(int s, float x, float z, string what, bool allowBlocked)
            {
                int cx = (int)System.MathF.Floor(x), cz = (int)System.MathF.Floor(z);
                Assert.IsFalse(map.IsSolid(s, cx, cz), $"{what} at {s}/{x},{z} is in a wall");
                if (!allowBlocked) Assert.IsTrue(nav.Walkable(s, cx, cz), $"{what} at {s}/{x},{z} not walkable");
            }
            foreach (var p in def.Spawn.Points) Check(def.Spawn.Storey, p.X, p.Z, "spawn", false);
            foreach (var p in def.CaptureSpots) Check(p.Storey, p.X, p.Z, "capture spot", false);
            foreach (var p in def.ItemSpots) Check(p.Storey, p.X, p.Z, "item spot", p.H > 0);
            foreach (var p in def.FixedNotes) Check(p.Storey, p.X, p.Z, $"note {p.Id}", p.H > 0);
            foreach (var p in def.Lamps) Check(p.Storey, p.X, p.Z, "lamp", true);
        }

        [Test]
        public void CollisionBlocksWallsAndSlides()
        {
            var map = NewMap();
            float x = 15, y = 0, z = 23.5f;
            for (int i = 0; i < 40; i++) map.MoveBody(ref x, ref y, ref z, -0.2f, 0.05f);
            Assert.GreaterOrEqual(x, 14.29f, "went into wall");
            Assert.Greater(z, 23.5f, "should slide along the wall");
        }

        [Test]
        public void ClosedDoorsBlockOpenDoorsPass()
        {
            var map = NewMap();
            var door = map.DoorAt(1, 13, 25);
            Assert.IsNotNull(door);
            float x = 15, y = 0, z = 25.5f;
            for (int i = 0; i < 30; i++) map.MoveBody(ref x, ref y, ref z, -0.2f, 0);
            Assert.Greater(x, 14f, "closed door should block");
            map.SetDoorOpen(door.Index, true);
            for (int i = 0; i < 30; i++) map.MoveBody(ref x, ref y, ref z, -0.2f, 0);
            Assert.Less(x, 12f, "open door should pass");
        }

        [Test]
        public void WalkingUpAtticStairsReachesAtticFloor()
        {
            var map = NewMap();
            map.SetDoorOpen(map.DoorAt(1, 17, 18).Index, true);
            float x = 17.5f, y = 0, z = 19.5f;
            for (int i = 0; i < 60; i++) map.MoveBody(ref x, ref y, ref z, 0, -0.15f);
            Assert.AreEqual(GameConst.FloorY(2), y, 0.01f);
            Assert.Less(z, 13f);
        }

        [Test]
        public void LineOfSight()
        {
            var map = NewMap();
            Assert.IsTrue(map.LineOfSight(1, 15.5f, 22.5f, 28.5f, 29.5f));
            Assert.IsFalse(map.LineOfSight(1, 15.5f, 22.5f, 5.5f, 22.5f));
        }

        [Test]
        public void PathfindingReachesAtticAndCellar()
        {
            var map = NewMap();
            var nav = new NavGraph(map);
            int a = nav.NodeAt(1, 21.5f, 27.5f);
            var p1 = nav.FindPath(a, nav.NodeAt(2, 23.5f, 17.5f), _ => 0.5f);
            var p2 = nav.FindPath(a, nav.NodeAt(0, 33.5f, 21.5f), _ => 0.5f);
            Assert.IsNotNull(p1);
            Assert.IsNotNull(p2);
            Assert.Greater(p1.Count, 10);
            Assert.Greater(p2.Count, 10);
            int stairNode = p1.First(n => { nav.Decode(n, out _, out int x, out int z); return x == 17 && z == 15; });
            nav.Decode(stairNode, out int s, out _, out _);
            Assert.AreEqual(1, s, "stair nodes are canonicalised to the lower storey");
        }

        [Test]
        public void MovementUsesUnityYawConvention()
        {
            var map = NewMap();
            var ms = new MoveState { X = 21.5f, Y = 0, Z = 26.5f };
            // yaw = PI looks towards -Z (north, into the house)
            for (int i = 0; i < 10; i++) Movement.Step(map, ms, new MoveInput { Forward = 1, Yaw = System.MathF.PI }, 0.05f);
            Assert.Less(ms.Z, 26f);
            Assert.AreEqual(21.5f, ms.X, 0.01f);
        }
    }
}
