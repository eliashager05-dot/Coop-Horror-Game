using System;
using System.Collections.Generic;
using Nachtwache.Core.Map;
using Nachtwache.Core.Net;

namespace Nachtwache.Core.Sim
{
    /// <summary>
    /// "Die Puppe" – the second entity: a life-size porcelain doll from the nursery.
    /// It wakes once the first seal fragment is taken and only ever moves while no investigator
    /// is looking at it. Watched, it is a statue. Unwatched, it glides towards the nearest
    /// investigator and drags them away on contact.
    ///
    /// Counterplay: keep your eyes (and light) on it, cover each other, close doors behind you
    /// (it cannot open doors), shine the flashlight straight at its face long enough to make it
    /// withdraw, or throw blessed salt.
    /// Runs on the host only, like <see cref="Enemy"/>.
    /// </summary>
    public sealed class Stalker
    {
        private readonly GameSession _g;
        private List<int> _path = new List<int>();
        private float _repath;
        private float _stuck;
        private float _litTime;
        private float _goneUntil;
        private float _activeSince;

        public float X, Y, Z, Yaw;
        /// <summary>Present in the house (otherwise dormant or withdrawn).</summary>
        public bool Active;
        /// <summary>Someone is looking at it right now (it cannot move).</summary>
        public bool Watched;
        public bool Moving;
        public int TargetId = -1;
        public int StatCaptures;
        /// <summary>Tests: switch the doll off entirely.</summary>
        public bool Frozen;

        public Stalker(GameSession game)
        {
            _g = game;
            _goneUntil = StalkerConst.FirstDelay;
        }

        public int Storey => GameConst.StoreyFromY(Y + 0.2f);

        /// <summary>Wakes after the first fragment (Leicht: the second), or after a long while anyway.</summary>
        public bool Awake
        {
            get
            {
                int need = _g.Config.Difficulty == Difficulty.Leicht ? 2 : 1;
                return _g.Aggression >= need || _g.Time > StalkerConst.WakeAnywayAfter;
            }
        }

        private float Speed
        {
            get
            {
                float s = StalkerConst.Speed * _g.Diff.EnemySpeed;
                if (_g.Phase == GamePhase.Ritual || _g.Phase == GamePhase.Escape) s *= 1.15f;
                return s;
            }
        }

        // ------------------------------------------------------------ perception (the other way round)
        /// <summary>Does <paramref name="p"/> have the doll (at the given spot) in view?</summary>
        public bool SeenBy(PlayerState p, int storey, float x, float z)
        {
            if (p.State != LifeState.Alive || !p.Connected || p.Hidden != null) return false;
            if (p.Storey != storey) return false;
            float d = MathUtil.Dist2D(p.X, p.Z, x, z);
            if (d < 0.4f) return true;
            MathUtil.ForwardFromYaw(p.Yaw, out float fx, out float fz);
            float dot = (fx * (x - p.X) + fz * (z - p.Z)) / d;
            if (dot < StalkerConst.ViewDot) return false;
            float range;
            if (p.LightOn && dot >= StalkerConst.BeamDot) range = StalkerConst.SeeInBeam;
            else
            {
                var room = _g.Map.RoomAt(storey, x, z);
                range = room != null && _g.World.RoomLit(room.Id, _g.Time) ? StalkerConst.SeeLitRoom : StalkerConst.SeeDark;
            }
            if (d > range) return false;
            return _g.Map.LineOfSight(storey, p.X, p.Z, x, z);
        }

        private bool SeenByAnyone(int storey, float x, float z)
        {
            foreach (var p in _g.Players.Values)
                if (SeenBy(p, storey, x, z)) return true;
            return false;
        }

        private bool InBeam(PlayerState p)
        {
            if (!p.LightOn || !p.Connected || p.Hidden != null || p.Storey != Storey) return false;
            float d = MathUtil.Dist2D(p.X, p.Z, X, Z);
            if (d > StalkerConst.BanishRange || d < 0.3f) return false;
            MathUtil.ForwardFromYaw(p.Yaw, out float fx, out float fz);
            if ((fx * (X - p.X) + fz * (Z - p.Z)) / d < StalkerConst.BeamDot) return false;
            return _g.Map.LineOfSight(Storey, p.X, p.Z, X, Z);
        }

        // ------------------------------------------------------------ update
        public void Update(float dt)
        {
            Moving = false;
            Watched = false;
            if (Frozen || !Awake) return;
            if (!Active)
            {
                if (_g.Time >= _goneUntil) TrySpawn();
                return;
            }

            Watched = SeenByAnyone(Storey, X, Z);

            // a beam held on its face makes it withdraw
            bool lit = false;
            foreach (var p in _g.Players.Values)
                if (p.State == LifeState.Alive && InBeam(p)) { lit = true; break; }
            _litTime = lit ? _litTime + dt : MathF.Max(0f, _litTime - dt * 0.5f);
            if (_litTime >= StalkerConst.StareToBanish)
            {
                Withdraw(_g.Rng.Range(StalkerConst.BanishMin, StalkerConst.BanishMax), "light");
                return;
            }
            if (Watched) return;
            // it does not haunt forever: after a while it withdraws (unseen) and returns later
            if (_g.Time - _activeSince > StalkerConst.MaxActiveTime)
            {
                Withdraw(_g.Rng.Range(StalkerConst.BanishMin, StalkerConst.BanishMax), "rest");
                return;
            }

            var target = PickTarget();
            if (target == null) return;
            TargetId = target.Id;

            // grab
            float dist = MathUtil.Dist2D(X, Z, target.X, target.Z);
            if (dist < StalkerConst.GrabRange && target.Storey == Storey && _g.Time >= target.SafeUntil)
            {
                Yaw = MathUtil.YawTowards(X, Z, target.X, target.Z);
                _g.CapturePlayer(target, "stalker");
                StatCaptures++;
                Withdraw(_g.Rng.Range(StalkerConst.AfterCaptureMin, StalkerConst.AfterCaptureMax), "capture");
                return;
            }

            _repath -= dt;
            if (_repath <= 0 || _path.Count == 0)
            {
                _repath = 0.5f;
                if (!PlanTo(target.Storey, target.X, target.Z)) _path.Clear();
            }
            if (_path.Count == 0)
            {
                // shut out (closed doors) – it will turn up somewhere else
                _stuck += dt;
                if (_stuck > StalkerConst.StuckRelocate) Withdraw(_g.Rng.Range(4f, 9f), "relocate");
                return;
            }
            _stuck = 0;
            Step(dt);
        }

        private PlayerState PickTarget()
        {
            PlayerState best = null;
            float bestD = float.MaxValue;
            foreach (var p in _g.AlivePlayers())
            {
                if (p.Hidden != null) continue;
                float d = MathUtil.Dist2D(X, Z, p.X, p.Z) + Math.Abs(p.Storey - Storey) * 12f;
                if (d < bestD) { bestD = d; best = p; }
            }
            return best;
        }

        private float DoorCost(Door d)
        {
            if (d == null || d.IsExit) return float.PositiveInfinity;
            return _g.World.Doors[d.Index].Open ? 0f : float.PositiveInfinity; // it cannot open doors
        }

        private bool PlanTo(int storey, float x, float z)
        {
            var nav = _g.Nav;
            int start = nav.NodeAt(Storey, X, Z), goal = nav.NodeAt(storey, x, z);
            if (start < 0 || goal < 0) return false;
            var path = nav.FindPath(start, goal, DoorCost, 3000);
            if (path == null) return false;
            _path = path;
            return true;
        }

        private void Step(float dt)
        {
            float budget = Speed * dt;
            while (budget > 0 && _path.Count > 0)
            {
                _g.Nav.NodePos(_path[0], out float nx, out _, out float nz, out int ns);
                var door = _g.Map.DoorAt(ns, (int)MathF.Floor(nx), (int)MathF.Floor(nz));
                if (door != null && !_g.World.Doors[door.Index].Open)
                {
                    _path.Clear(); // closed in its face
                    return;
                }
                // never step into someone's view: it stops at the edge of sight
                float dx = nx - X, dz = nz - Z;
                float d = MathF.Sqrt(dx * dx + dz * dz);
                float step = MathF.Min(budget, d);
                float tx = d > 0.0001f ? X + dx / d * step : nx, tz = d > 0.0001f ? Z + dz / d * step : nz;
                if (SeenByAnyone(ns, tx, tz)) return;
                if (d > 0.05f) Yaw = MathUtil.YawTowards(0, 0, dx, dz);
                X = tx;
                Z = tz;
                Y = _g.Map.HeightAt(X, Z, ns);
                budget -= step;
                Moving = true;
                if (step >= d - 0.0001f) _path.RemoveAt(0);
            }
        }

        // ------------------------------------------------------------ appear / withdraw
        private void TrySpawn()
        {
            var alive = new List<PlayerState>(_g.AlivePlayers());
            if (alive.Count == 0) return;
            var nav = _g.Nav;
            for (int attempt = 0; attempt < 60; attempt++)
            {
                int id = _g.Rng.Int(0, nav.Size - 1);
                nav.Decode(id, out int s, out int cx, out int cz);
                if (!nav.Walkable(s, cx, cz) || _g.Map.DoorAt(s, cx, cz) != null || _g.Map.KindAt(s, cx, cz) != CellKind.Floor) continue;
                float x = cx + 0.5f, z = cz + 0.5f;
                bool ok = true;
                float nearest = float.MaxValue;
                foreach (var p in alive)
                {
                    float d = MathUtil.Dist2D(p.X, p.Z, x, z) + Math.Abs(p.Storey - s) * 10f;
                    nearest = MathF.Min(nearest, d);
                    if (d < StalkerConst.SpawnMinDistance) { ok = false; break; }
                }
                if (!ok || nearest > StalkerConst.SpawnMaxDistance || SeenByAnyone(s, x, z)) continue;
                X = x;
                Z = z;
                Y = _g.Map.HeightAt(x, z, s);
                var near = alive[0];
                foreach (var p in alive) if (MathUtil.Dist2D(p.X, p.Z, x, z) < MathUtil.Dist2D(near.X, near.Z, x, z)) near = p;
                Yaw = MathUtil.YawTowards(x, z, near.X, near.Z);
                Active = true;
                _activeSince = _g.Time;
                _path.Clear();
                _litTime = 0;
                _stuck = 0;
                _g.Emit(new EventMsg { Kind = EventKind.StalkerAppear, X = X, Y = Y + 1f, Z = Z });
                return;
            }
            _goneUntil = _g.Time + 2f; // nowhere unseen right now – try again shortly
        }

        public void Withdraw(float seconds, string why)
        {
            if (!Active) return;
            Active = false;
            Moving = false;
            Watched = false;
            _path.Clear();
            _litTime = 0;
            _stuck = 0;
            _goneUntil = _g.Time + seconds;
            _g.Emit(new EventMsg { Kind = EventKind.StalkerVanish, Ref = why, X = X, Y = Y + 1f, Z = Z });
        }

        /// <summary>Place it explicitly (tests, scripted moments).</summary>
        public void PlaceAt(int storey, float x, float z, float yaw)
        {
            X = x;
            Z = z;
            Y = _g.Map.HeightAt(x, z, storey);
            Yaw = yaw;
            Active = true;
            _activeSince = _g.Time;
            _path.Clear();
        }

        public StalkerSnap Snapshot() => new StalkerSnap
        {
            X = MathUtil.Round2(X), Y = MathUtil.Round2(Y), Z = MathUtil.Round2(Z), Yaw = MathUtil.Round2(Yaw),
            Active = Active, Moving = Moving,
        };
    }
}
