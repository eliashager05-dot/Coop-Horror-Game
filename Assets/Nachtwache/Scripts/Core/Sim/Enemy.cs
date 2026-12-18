using System;
using System.Collections.Generic;
using Nachtwache.Core.Map;
using Nachtwache.Core.Net;

namespace Nachtwache.Core.Sim
{
    /// <summary>Behaviour states of "Der Hohle".</summary>
    public enum EnemyState : byte
    {
        Passive = 0, // roams the house unobtrusively
        Observe = 1, // has noticed a player and watches them
        Search = 2, // investigates noises / suspicious changes
        Hunt = 3, // actively chases one player
        Attack = 4, // wind-up before grabbing a player
        Retreat = 5, // phases out and relocates
        Stunned = 6, // repelled by salt
    }

    public struct SearchTarget
    {
        public int Storey;
        public float X, Z;
        public SearchTarget(int storey, float x, float z) { Storey = storey; X = x; Z = z; }
    }

    /// <summary>
    /// Host-side enemy AI. Pure logic, runs inside the authoritative GameSession so all
    /// clients experience identical behaviour.
    /// Perception: sight (FOV + grid LOS; range depends on flashlight and room light),
    /// hearing (noise radius vs. *path distance* through the house), flashlights aimed at it,
    /// doors whose state changed, and player positions (via the Director).
    /// </summary>
    public sealed class Enemy
    {
        private readonly GameSession _g;
        public float X, Y, Z, Yaw;
        public EnemyState State = EnemyState.Passive;
        public float StateTime;
        public bool Visible = true;
        public float SpeedNow;
        public int TargetId = -1;
        public SearchTarget LastKnown;
        public float LastSeen = -99f;
        public float HuntStart;
        public string SawHideProp;
        public int RetreatPhase;
        public float RetreatUntil;
        public int StatHunts, StatCaptures;

        private List<int> _path = new List<int>();
        private float _waitTimer = 1f;
        private float _doorWait;
        private int _pendingDoor = -1;
        private int _phasedDoor = -1;
        private float _observeUntil;
        private float _searchUntil;
        private SearchTarget _searchCenter;
        private bool _searchArrived;
        private float _attackTimer;
        private float _lightExposure;
        private float _repathTimer;
        private float _hearTimer;
        private float _lastHuntEnd = -999f;
        private Prop _checkingProp;
        private float _checkTimer;
        private readonly Dictionary<int, bool> _doorMemory = new Dictionary<int, bool>();
        private readonly Func<Door, float> _doorCost;
        private readonly Func<Door, float> _hearDoorCost;

        public Enemy(GameSession game, SpotDef spawn)
        {
            _g = game;
            X = spawn.X;
            Z = spawn.Z;
            Y = game.Map.HeightAt(spawn.X, spawn.Z, spawn.Storey);
            _doorCost = d =>
            {
                if (d == null || d.IsExit) return float.PositiveInfinity;
                var st = _g.World.Doors[d.Index];
                if (st.Open) return 0f;
                return st.Locked ? 2.5f : 1f;
            };
            _hearDoorCost = d => d != null && !_g.World.Doors[d.Index].Open ? 3f : 0f;
        }

        public int Storey => GameConst.StoreyFromY(Y + 0.2f);
        private int Aggression => _g.Aggression;
        private float SpeedMul => _g.Diff.EnemySpeed;

        public void SetState(EnemyState s)
        {
            if (State == s) return;
            var prev = State;
            State = s;
            StateTime = 0;
            _path.Clear();
            _doorWait = 0;
            _checkingProp = null;
            if (prev == EnemyState.Hunt) _lastHuntEnd = _g.Time;
            if (s == EnemyState.Hunt)
            {
                HuntStart = _g.Time;
                StatHunts++;
                _g.Emit(new EventMsg { Kind = EventKind.HuntStart, Target = TargetId, X = X, Y = Y, Z = Z });
            }
            if (prev == EnemyState.Hunt && s != EnemyState.Attack) _g.Emit(new EventMsg { Kind = EventKind.HuntEnd });
            if (s == EnemyState.Observe) _g.Emit(new EventMsg { Kind = EventKind.Observe, Target = TargetId, X = X, Y = Y, Z = Z });
            if (s == EnemyState.Retreat)
            {
                RetreatPhase = 0;
                RetreatUntil = _g.Time + 1.4f;
            }
        }

        // ------------------------------------------------------------ perception
        public bool CanSee(PlayerState p)
        {
            if (p.State != LifeState.Alive || p.Hidden != null || _g.Time < p.SafeUntil) return false;
            if (GameConst.StoreyFromY(p.Y + 0.2f) != Storey) return false;
            float d = MathUtil.Dist2D(X, Z, p.X, p.Z);
            bool lit = p.LightOn;
            var room = _g.Map.RoomAt(p.Storey, p.X, p.Z);
            bool roomLit = room != null && _g.World.RoomLit(room.Id, _g.Time);
            float range = lit ? EnemyConst.ViewDistanceLit : roomLit ? 13f : EnemyConst.ViewDistanceDark;
            if (p.Crouch && !lit) range *= 0.65f;
            range *= 1f + Aggression * 0.08f;
            if (d > range) return false;
            if (d > 2f)
            {
                float toYaw = MathUtil.YawTowards(X, Z, p.X, p.Z);
                if (MathF.Abs(MathUtil.WrapAngle(toYaw - Yaw)) > EnemyConst.ViewFovDeg * 0.5f * MathUtil.Deg2Rad) return false;
            }
            return _g.Map.LineOfSight(Storey, X, Z, p.X, p.Z);
        }

        public PlayerState ClosestVisible()
        {
            PlayerState best = null;
            float bestD = float.MaxValue;
            foreach (var p in _g.AlivePlayers())
            {
                if (!CanSee(p)) continue;
                float d = MathUtil.Dist2D(X, Z, p.X, p.Z);
                if (d < bestD) { best = p; bestD = d; }
            }
            return best;
        }

        /// <summary>A player pointing a lit flashlight straight at the enemy, if any.</summary>
        public PlayerState LitByPlayer()
        {
            if (!Visible) return null;
            foreach (var p in _g.AlivePlayers())
            {
                if (!p.LightOn) continue;
                if (GameConst.StoreyFromY(p.Y + 0.2f) != Storey) continue;
                float d = MathUtil.Dist2D(X, Z, p.X, p.Z);
                if (d > 14f || d < 0.5f) continue;
                MathUtil.ForwardFromYaw(p.Yaw, out float fx, out float fz);
                if (fx * (X - p.X) / d + fz * (Z - p.Z) / d < 0.93f) continue;
                if (!_g.Map.LineOfSight(Storey, p.X, p.Z, X, Z)) continue;
                return p;
            }
            return null;
        }

        /// <summary>Most relevant heard noise, or null.</summary>
        private SearchTarget? Listen()
        {
            var nav = _g.Nav;
            int start = nav.NodeAt(Storey, X, Z);
            if (start < 0) return null;
            var field = nav.DistanceField(start, 32f, _hearDoorCost);
            SearchTarget? best = null;
            float bestScore = 0f;
            void Consider(int storey, float x, float z, float radius)
            {
                if (radius <= 0) return;
                int n = nav.NodeAt(storey, x, z);
                if (!field.TryGetValue(n, out float d) || d > radius) return;
                float score = radius - d + 0.01f;
                if (score > bestScore) { bestScore = score; best = new SearchTarget(storey, x, z); }
            }
            foreach (var p in _g.AlivePlayers()) if (p.Hidden == null) Consider(p.Storey, p.X, p.Z, p.Noise);
            foreach (var n in _g.Noises) Consider(n.Storey, n.X, n.Z, n.Radius);
            return best;
        }

        /// <summary>Notice doors whose state changed since the enemy last saw them.</summary>
        private void NoticeDoors()
        {
            foreach (var door in _g.Map.Doors)
            {
                if (door.Storey != Storey || door.IsExit) continue;
                float dx = door.CX - X, dz = door.CZ - Z;
                if (dx * dx + dz * dz > 36f) continue;
                bool open = _g.World.Doors[door.Index].Open;
                bool known = _doorMemory.TryGetValue(door.Index, out bool mem);
                _doorMemory[door.Index] = open;
                if (!known || mem == open) continue;
                if (State == EnemyState.Passive && _g.Rng.Chance(0.6f))
                {
                    BeginSearch(new SearchTarget(door.Storey, door.CX, door.CZ), 9f);
                    return;
                }
            }
        }

        // ------------------------------------------------------------ movement
        public bool PlanTo(int storey, float x, float z)
        {
            var nav = _g.Nav;
            int start = nav.NodeAt(Storey, X, Z), goal = nav.NodeAt(storey, x, z);
            if (start < 0 || goal < 0) return false;
            var path = nav.FindPath(start, goal, _doorCost);
            if (path == null) return false;
            _path = path;
            return true;
        }

        /// <summary>Follow the current path. Returns true when finished.</summary>
        private bool FollowPath(float speed, float dt)
        {
            var g = _g;
            if (_doorWait > 0)
            {
                _doorWait -= dt;
                SpeedNow = 0;
                if (_doorWait <= 0 && _pendingDoor >= 0)
                {
                    bool hunting = State == EnemyState.Hunt;
                    if (g.World.SetDoorOpen(_pendingDoor, true, g.Time))
                    {
                        var d = g.Map.Doors[_pendingDoor];
                        g.Emit(new EventMsg { Kind = EventKind.Door, Ref = d.Id, Flag = true, Flag2 = hunting, X = d.CX, Y = Y + 1.2f, Z = d.CZ });
                        _doorMemory[_pendingDoor] = true;
                    }
                    _pendingDoor = -1;
                }
                return false;
            }
            if (_path.Count == 0)
            {
                SpeedNow = 0;
                return true;
            }
            int next = _path[0];
            g.Nav.NodePos(next, out float nx, out float ny, out float nz, out int ns);
            var door = g.Map.DoorAt(ns, (int)MathF.Floor(nx), (int)MathF.Floor(nz));
            if (door != null)
            {
                var st = g.World.Doors[door.Index];
                if (!st.Open)
                {
                    if (st.Locked)
                    {
                        if (_phasedDoor != door.Index)
                        {
                            _phasedDoor = door.Index;
                            g.Emit(new EventMsg { Kind = EventKind.Phase, X = nx, Y = ny + 1.2f, Z = nz });
                        }
                    }
                    else if (_pendingDoor != door.Index)
                    {
                        _pendingDoor = door.Index;
                        _doorWait = State == EnemyState.Hunt ? 0.25f : 0.9f;
                        Yaw = MathUtil.YawTowards(X, Z, nx, nz);
                        return false;
                    }
                }
            }
            float dx = nx - X, dz = nz - Z;
            float dist = MathF.Sqrt(dx * dx + dz * dz);
            float step = speed * dt;
            if (dist <= step)
            {
                X = nx;
                Z = nz;
                _path.RemoveAt(0);
                if (door != null && _pendingDoor == door.Index) _pendingDoor = -1;
            }
            else
            {
                X += dx / dist * step;
                Z += dz / dist * step;
            }
            Y = g.Map.HeightAt(X, Z, GameConst.StoreyFromY(Y + 0.2f));
            if (dist > 0.05f)
            {
                float want = MathUtil.YawTowards(0, 0, dx, dz);
                Yaw += MathUtil.WrapAngle(want - Yaw) * MathF.Min(1f, dt * 8f);
            }
            SpeedNow = speed;
            return _path.Count == 0;
        }

        public void FaceTowards(float x, float z, float dt, float rate = 6f)
        {
            float want = MathUtil.YawTowards(X, Z, x, z);
            Yaw += MathUtil.WrapAngle(want - Yaw) * MathF.Min(1f, dt * rate);
        }

        public void Teleport(int storey, float x, float z)
        {
            X = x;
            Z = z;
            Y = _g.Map.HeightAt(x, z, storey);
            _path.Clear();
            _doorMemory.Clear();
        }

        // ------------------------------------------------------------ transitions
        public void BeginHunt(PlayerState p)
        {
            if (_g.Time < _g.GraceUntil)
            {
                BeginObserve(p);
                return;
            }
            TargetId = p.Id;
            LastKnown = new SearchTarget(p.Storey, p.X, p.Z);
            LastSeen = _g.Time;
            SawHideProp = null;
            SetState(EnemyState.Hunt);
        }

        public void BeginObserve(PlayerState p)
        {
            TargetId = p.Id;
            LastKnown = new SearchTarget(p.Storey, p.X, p.Z);
            LastSeen = _g.Time;
            _observeUntil = _g.Time + _g.Rng.Range(3f, 6f);
            SetState(EnemyState.Observe);
        }

        public void BeginSearch(SearchTarget pos, float duration = 12f)
        {
            _searchCenter = pos;
            _searchUntil = _g.Time + duration;
            _searchArrived = false;
            if (State != EnemyState.Search) SetState(EnemyState.Search);
            else _path.Clear();
            PlanTo(pos.Storey, pos.X, pos.Z);
        }

        public void Stun()
        {
            SetState(EnemyState.Stunned);
            _g.Emit(new EventMsg { Kind = EventKind.EnemyStunned, X = X, Y = Y + 1.5f, Z = Z });
        }

        public void HurryBack(float within)
        {
            if (State == EnemyState.Retreat) RetreatUntil = MathF.Min(RetreatUntil, _g.Time + within);
        }

        private void ReactToSighting(PlayerState p)
        {
            float d = MathUtil.Dist2D(X, Z, p.X, p.Z);
            bool recentHunt = _g.Time - _lastHuntEnd < 8f;
            if (d < 7.5f || Aggression >= 2 || (p.LightOn && d < 11f) || recentHunt || _g.Phase != GamePhase.Explore) BeginHunt(p);
            else BeginObserve(p);
        }

        private void Capture(PlayerState p, string how)
        {
            _g.CapturePlayer(p, how);
            StatCaptures++;
            SetState(EnemyState.Retreat);
        }

        // ------------------------------------------------------------ main update
        public void Update(float dt)
        {
            var g = _g;
            StateTime += dt;
            float mul = SpeedMul;
            int aggr = Aggression;

            bool awake = State == EnemyState.Passive || State == EnemyState.Search || State == EnemyState.Observe;
            PlayerState seen = null;
            if (awake && Visible)
            {
                seen = ClosestVisible();
                var lighter = LitByPlayer();
                _lightExposure = lighter != null ? _lightExposure + dt : MathF.Max(0, _lightExposure - dt);
                if (lighter != null && _lightExposure > (State == EnemyState.Observe ? 0.8f : 1.4f))
                {
                    _lightExposure = 0;
                    BeginHunt(lighter);
                    return;
                }
                NoticeDoors();
            }

            switch (State)
            {
                case EnemyState.Passive:
                {
                    if (seen != null) { ReactToSighting(seen); break; }
                    if (TickHearing(dt, false)) break;
                    if (_waitTimer > 0) { _waitTimer -= dt; SpeedNow = 0; break; }
                    if (_path.Count == 0)
                    {
                        var t = g.Director.PickWanderTarget(this);
                        if (t == null || !PlanTo(t.Value.Storey, t.Value.X, t.Value.Z)) { _waitTimer = 1f; break; }
                    }
                    if (FollowPath(EnemyConst.PassiveSpeed * mul * (1f + aggr * 0.06f), dt)) _waitTimer = g.Rng.Range(1.5f, 4.5f);
                    break;
                }

                case EnemyState.Observe:
                {
                    SpeedNow = 0;
                    if (!g.Players.TryGetValue(TargetId, out var p) || p.State != LifeState.Alive || !p.Connected) { SetState(EnemyState.Retreat); break; }
                    if (seen != null && seen.Id == p.Id)
                    {
                        LastSeen = g.Time;
                        LastKnown = new SearchTarget(p.Storey, p.X, p.Z);
                        FaceTowards(p.X, p.Z, dt, 3f);
                        if (MathUtil.Dist2D(X, Z, p.X, p.Z) < 5f && g.Time >= g.GraceUntil) { BeginHunt(p); break; }
                    }
                    else if (g.Time - LastSeen > 1.6f) { BeginSearch(LastKnown, 10f); break; }
                    if (g.Time > _observeUntil) SetState(EnemyState.Retreat);
                    break;
                }

                case EnemyState.Search:
                {
                    if (seen != null) { ReactToSighting(seen); break; }
                    if (TickHearing(dt, true)) break;
                    if (g.Time > _searchUntil) { SetState(EnemyState.Passive); _waitTimer = 1.5f; break; }
                    if (_checkingProp != null)
                    {
                        SpeedNow = 0;
                        _checkTimer -= dt;
                        if (_checkTimer <= 0)
                        {
                            var occupant = g.HiddenIn(_checkingProp.Id);
                            if (occupant != null) { TargetId = occupant.Id; Capture(occupant, "pulled"); }
                            else _checkingProp = null;
                        }
                        break;
                    }
                    float speed = (EnemyConst.SearchSpeed + aggr * 0.12f) * mul * (g.Phase == GamePhase.Escape ? 1.3f : 1f);
                    if (FollowPath(speed, dt))
                    {
                        if (!_searchArrived) { _searchArrived = true; _waitTimer = 1.2f; }
                        if (_waitTimer > 0) { _waitTimer -= dt; break; }
                        var prop = g.Director.NearbyHideSpot(this, 4.5f);
                        if (prop != null && g.Rng.Chance(0.35f + aggr * 0.08f))
                        {
                            _checkingProp = prop;
                            _checkTimer = 1.3f;
                            FaceTowards(prop.CX, prop.CZ, 1f, 1f);
                            g.Emit(new EventMsg { Kind = EventKind.WardrobeCheck, Ref = prop.Id, X = prop.CX, Y = Y + 1f, Z = prop.CZ });
                            break;
                        }
                        var t = g.Director.SearchPoint(_searchCenter, 6f);
                        if (t == null || !PlanTo(t.Value.Storey, t.Value.X, t.Value.Z)) _waitTimer = 1f;
                        else _waitTimer = g.Rng.Range(0.6f, 1.8f);
                    }
                    break;
                }

                case EnemyState.Hunt:
                    UpdateHunt(dt, aggr, mul);
                    break;

                case EnemyState.Attack:
                {
                    SpeedNow = 0;
                    g.Players.TryGetValue(TargetId, out var p);
                    if (p != null) FaceTowards(p.X, p.Z, dt, 12f);
                    _attackTimer -= dt;
                    if (_attackTimer <= 0)
                    {
                        if (p != null && p.Connected && p.State == LifeState.Alive && p.Hidden == null && p.Storey == Storey &&
                            MathUtil.Dist2D(X, Z, p.X, p.Z) < EnemyConst.AttackRange + 0.7f)
                            Capture(p, "grabbed");
                        else
                        {
                            SetState(EnemyState.Hunt);
                            HuntStart = g.Time - 5f; // keep the hunt budget
                        }
                    }
                    break;
                }

                case EnemyState.Stunned:
                    SpeedNow = 0;
                    if (StateTime > 3.5f) SetState(EnemyState.Retreat);
                    break;

                case EnemyState.Retreat:
                    SpeedNow = 0;
                    if (RetreatPhase == 0)
                    {
                        if (g.Time > RetreatUntil)
                        {
                            Visible = false;
                            var spot = g.Director.RetreatSpot();
                            if (spot != null) Teleport(spot.Value.Storey, spot.Value.X, spot.Value.Z);
                            RetreatPhase = 1;
                            float baseT = g.Rng.Range(EnemyConst.RetreatMinTime, EnemyConst.RetreatMaxTime);
                            RetreatUntil = g.Time + (g.Phase == GamePhase.Explore ? baseT * (1f - aggr * 0.12f) : 5f);
                            g.Emit(new EventMsg { Kind = EventKind.EnemyVanish });
                        }
                    }
                    else if (g.Time > RetreatUntil)
                    {
                        Visible = true;
                        _waitTimer = 0.5f;
                        SetState(EnemyState.Passive);
                        g.Emit(new EventMsg { Kind = EventKind.EnemyAppear, X = X, Y = Y, Z = Z });
                    }
                    break;
            }
        }

        private void UpdateHunt(float dt, int aggr, float mul)
        {
            var g = _g;
            if (!g.Players.TryGetValue(TargetId, out var p) || p.State != LifeState.Alive || !p.Connected) { SetState(EnemyState.Retreat); return; }

            // Switch to a much closer visible player
            var vis = ClosestVisible();
            if (vis != null && vis.Id != p.Id &&
                MathUtil.Dist2D(X, Z, vis.X, vis.Z) < MathUtil.Dist2D(X, Z, p.X, p.Z) * 0.5f)
            {
                TargetId = vis.Id;
                g.Emit(new EventMsg { Kind = EventKind.HuntStart, Target = vis.Id, X = X, Y = Y, Z = Z, Flag = true });
                return;
            }

            if (p.Hidden != null)
            {
                if (SawHideProp == p.Hidden)
                {
                    var prop = g.Map.PropById(p.Hidden);
                    if (MathUtil.Dist2D(X, Z, prop.CX, prop.CZ) < 1.6f)
                    {
                        g.Emit(new EventMsg { Kind = EventKind.WardrobeCheck, Ref = prop.Id, X = prop.CX, Y = Y + 1f, Z = prop.CZ });
                        Capture(p, "pulled");
                        return;
                    }
                    LastKnown = new SearchTarget(p.Storey, prop.CX, prop.CZ);
                }
                else
                {
                    BeginSearch(LastKnown, 10f);
                    return;
                }
            }
            else if (CanSee(p) || (MathUtil.Dist2D(X, Z, p.X, p.Z) < 2.5f && p.Storey == Storey))
            {
                LastSeen = g.Time;
                LastKnown = new SearchTarget(p.Storey, p.X, p.Z);
            }

            float lost = g.Time - LastSeen;
            if (lost > EnemyConst.LoseTrackTime && p.Hidden == null) { BeginSearch(LastKnown, 12f); return; }
            if (g.Time - HuntStart > EnemyConst.MaxHuntTime + aggr * 4f && g.Phase == GamePhase.Explore) { SetState(EnemyState.Retreat); return; }

            float d = MathUtil.Dist2D(X, Z, p.X, p.Z);
            if (d < EnemyConst.AttackRange && p.Storey == Storey && p.Hidden == null && g.Map.LineOfSight(Storey, X, Z, p.X, p.Z))
            {
                _attackTimer = EnemyConst.AttackWindup;
                SetState(EnemyState.Attack);
                g.Emit(new EventMsg { Kind = EventKind.EnemyAttack, Target = p.Id, X = X, Y = Y + 1.5f, Z = Z });
                return;
            }

            _repathTimer -= dt;
            if (_repathTimer <= 0 || _path.Count == 0)
            {
                _repathTimer = 0.35f;
                PlanTo(LastKnown.Storey, LastKnown.X, LastKnown.Z);
            }
            float speed = (EnemyConst.HuntSpeed + aggr * EnemyConst.HuntSpeedPerAggression) * mul * (g.Phase == GamePhase.Escape ? 1.08f : 1f);
            if (_path.Count <= 1 && lost < 0.2f && d < 2.5f)
            {
                // final approach straight at a visible target
                FaceTowards(p.X, p.Z, dt, 10f);
                float step = MathF.Min(d, speed * dt);
                if (d > 0.001f)
                {
                    X += (p.X - X) / d * step;
                    Z += (p.Z - Z) / d * step;
                }
                SpeedNow = speed;
            }
            else FollowPath(speed, dt);
        }

        /// <summary>Hearing check at 4 Hz. Returns true if the state changed.</summary>
        private bool TickHearing(float dt, bool searching)
        {
            _hearTimer -= dt;
            if (_hearTimer > 0) return false;
            _hearTimer = 0.25f;
            var heard = Listen();
            if (heard == null) return false;
            var h = heard.Value;
            float jitter = searching ? 0.8f : 1.6f;
            var pos = new SearchTarget(h.Storey, h.X + _g.Rng.Range(-jitter, jitter), h.Z + _g.Rng.Range(-jitter, jitter));
            if (!_g.Nav.Walkable(pos.Storey, (int)MathF.Floor(pos.X), (int)MathF.Floor(pos.Z))) pos = h;
            if (searching && MathUtil.Dist2D(pos.X, pos.Z, _searchCenter.X, _searchCenter.Z) < 2f)
            {
                _searchUntil = MathF.Max(_searchUntil, _g.Time + 6f);
                return false;
            }
            BeginSearch(pos, 10f + Aggression * 2f);
            _g.Emit(new EventMsg { Kind = EventKind.EnemyHeard, X = X, Y = Y + 1.8f, Z = Z });
            return true;
        }

        public EnemySnap Snapshot() => new EnemySnap
        {
            X = MathUtil.Round2(X), Y = MathUtil.Round2(Y), Z = MathUtil.Round2(Z), Yaw = MathUtil.Round2(Yaw),
            State = (byte)State, Visible = Visible, Speed = MathF.Round(SpeedNow * 10f) / 10f,
        };

        // test hooks
        public void ForceState(EnemyState s) { State = s; StateTime = 0; _path.Clear(); }
        public void ResetHearing() => _hearTimer = 0;
        public bool Frozen;
    }
}
