using System;
using System.Collections.Generic;
using System.Linq;
using Nachtwache.Core.Map;
using Nachtwache.Core.Net;

namespace Nachtwache.Core.Sim
{
    /// <summary>
    /// The Director shapes pacing: steers where the enemy wanders, stages "observation"
    /// moments, triggers synchronised random ambient events and applies pressure in the
    /// ritual and escape phases. It deliberately leaves quiet stretches – tension comes
    /// from anticipation, not constant attacks.
    /// </summary>
    public sealed class Director
    {
        private readonly GameSession _g;
        private float _nextEvent = 18f;
        private float _nextStage = 75f;
        private float _nextPressure;
        private EventKind? _lastEvent;
        private readonly List<Prop> _hideProps;
        public bool Frozen;

        public Director(GameSession game)
        {
            _g = game;
            _hideProps = game.Map.Props.Where(p => p.Hide).ToList();
        }

        // ------------------------------------------------------------ AI helpers
        public SearchTarget? RandomCellInRoom(Room room)
        {
            var nav = _g.Nav;
            var cells = room.Cells.Where(c => nav.Walkable(room.Storey, c.x, c.z) && _g.Map.StairAt(c.x, c.z) == null).ToList();
            if (cells.Count == 0) return null;
            var (x, z) = _g.Rng.Pick(cells);
            return new SearchTarget(room.Storey, x + 0.5f, z + 0.5f);
        }

        /// <summary>Where the enemy wanders next – biased towards players over time.</summary>
        public SearchTarget? PickWanderTarget(Enemy enemy)
        {
            var g = _g;
            var rng = g.Rng;
            var players = g.AlivePlayers().ToList();
            var rooms = g.Map.Rooms.Where(r => r.Id != "geheimgang").ToList();
            bool grace = g.Time < g.GraceUntil;
            float bias = grace ? 0.1f : 0.3f + g.Aggression * 0.12f + MathF.Min(0.25f, g.QuietTime / 240f);
            if (players.Count > 0 && rng.Chance(bias))
            {
                var p = rng.Pick(players);
                var own = g.Map.RoomAt(p.Storey, p.X, p.Z);
                var same = rooms.Where(r => r.Storey == p.Storey).ToList();
                var room = own != null && rng.Chance(0.25f + g.Aggression * 0.1f) ? own : rng.Pick(same.Count > 0 ? same : rooms);
                return RandomCellInRoom(room);
            }
            var sameStorey = rooms.Where(r => r.Storey == enemy.Storey).ToList();
            var pool = rng.Chance(0.6f) && sameStorey.Count > 0 ? sameStorey : rooms;
            return RandomCellInRoom(rng.Pick(pool));
        }

        /// <summary>Random reachable point within a path radius of center.</summary>
        public SearchTarget? SearchPoint(SearchTarget center, float radius)
        {
            var nav = _g.Nav;
            int start = nav.NodeAt(center.Storey, center.X, center.Z);
            if (start < 0) return null;
            var nodes = nav.DistanceField(start, radius, _ => 1f).Keys.ToList();
            if (nodes.Count == 0) return null;
            nav.NodePos(_g.Rng.Pick(nodes), out float x, out float y, out float z, out _);
            return new SearchTarget(GameConst.StoreyFromY(y + 0.2f), x, z);
        }

        public Prop NearbyHideSpot(Enemy enemy, float radius)
        {
            var cands = _hideProps.Where(p => p.Storey == enemy.Storey && MathUtil.Dist2D(p.CX, p.CZ, enemy.X, enemy.Z) < radius).ToList();
            return cands.Count > 0 ? _g.Rng.Pick(cands) : null;
        }

        /// <summary>A spot far away from all players (enemy relocation).</summary>
        public SearchTarget? RetreatSpot()
        {
            var players = _g.AlivePlayers().ToList();
            var scored = new List<(SearchTarget c, float d)>();
            foreach (var room in _g.Map.Rooms)
            {
                if (room.Id == "geheimgang") continue;
                var c = RandomCellInRoom(room);
                if (c == null) continue;
                float minD = float.MaxValue;
                foreach (var p in players)
                    minD = MathF.Min(minD, MathUtil.Dist2D(c.Value.X, c.Value.Z, p.X, p.Z) + Math.Abs(p.Storey - c.Value.Storey) * 12f);
                scored.Add((c.Value, minD));
            }
            if (scored.Count == 0) return null;
            scored.Sort((a, b) => b.d.CompareTo(a.d));
            var top = scored.Take(Math.Max(1, (scored.Count + 2) / 3)).ToList();
            return _g.Rng.Pick(top).c;
        }

        /// <summary>A place 9–16 m from the player with line of sight, for a silent appearance.</summary>
        public SearchTarget? ObservationSpot(PlayerState p)
        {
            var map = _g.Map;
            var cands = new List<SearchTarget>();
            for (int i = 0; i < 160 && cands.Count < 7; i++)
            {
                int x = (int)MathF.Floor(p.X + _g.Rng.Range(-16f, 16f));
                int z = (int)MathF.Floor(p.Z + _g.Rng.Range(-16f, 16f));
                if (!map.IsFreeFloor(p.Storey, x, z)) continue;
                float d = MathUtil.Dist2D(x + 0.5f, z + 0.5f, p.X, p.Z);
                if (d < 9f || d > 16f) continue;
                if (!map.LineOfSight(p.Storey, x + 0.5f, z + 0.5f, p.X, p.Z)) continue;
                cands.Add(new SearchTarget(p.Storey, x + 0.5f, z + 0.5f));
            }
            return cands.Count > 0 ? _g.Rng.Pick(cands) : (SearchTarget?)null;
        }

        public bool EnemySeenByAnyone()
        {
            var e = _g.Enemy;
            foreach (var p in _g.AlivePlayers())
            {
                if (GameConst.StoreyFromY(p.Y + 0.2f) != e.Storey) continue;
                if (MathUtil.Dist2D(p.X, p.Z, e.X, e.Z) > 22f) continue;
                if (_g.Map.LineOfSight(e.Storey, p.X, p.Z, e.X, e.Z)) return true;
            }
            return false;
        }

        // ------------------------------------------------------------ update
        public void Update(float dt)
        {
            if (Frozen) return;
            var g = _g;
            var e = g.Enemy;

            _nextEvent -= dt;
            if (_nextEvent <= 0)
            {
                _nextEvent = g.Rng.Range(16f, 38f) * (g.Phase == GamePhase.Explore ? 1f : 0.6f);
                RandomEvent();
            }

            // Staged observation: the figure silently appears at the end of a corridor
            _nextStage -= dt;
            if (_nextStage <= 0 && g.Phase == GamePhase.Explore)
            {
                _nextStage = g.Rng.Range(55f, 110f);
                bool idle = e.State == EnemyState.Passive || (e.State == EnemyState.Retreat && e.RetreatPhase == 1);
                if (idle && !EnemySeenByAnyone())
                {
                    var players = g.AlivePlayers().Where(p => p.Hidden == null).ToList();
                    if (players.Count > 0)
                    {
                        var p = g.Rng.Pick(players);
                        var spot = ObservationSpot(p);
                        if (spot != null)
                        {
                            e.Teleport(spot.Value.Storey, spot.Value.X, spot.Value.Z);
                            e.Visible = true;
                            e.FaceTowards(p.X, p.Z, 1f, 1f);
                            e.BeginObserve(p);
                        }
                    }
                }
            }

            _nextPressure -= dt;
            if (_nextPressure <= 0)
            {
                if (g.Phase == GamePhase.Ritual)
                {
                    _nextPressure = 4f;
                    var altar = g.Map.PropById("altar");
                    g.AddNoise(altar.Storey, altar.CX, altar.CZ + 1.5f, Noise.Ritual);
                    e.HurryBack(4f);
                }
                else if (g.Phase == GamePhase.Escape)
                {
                    // it senses the nearest survivor
                    _nextPressure = 7f;
                    PlayerState best = null;
                    float bestD = float.MaxValue;
                    foreach (var p in g.AlivePlayers())
                    {
                        if (p.Hidden != null) continue;
                        float d = MathUtil.Dist2D(p.X, p.Z, e.X, e.Z) + Math.Abs(p.Storey - e.Storey) * 10f;
                        if (d < bestD) { bestD = d; best = p; }
                    }
                    if (best != null && (e.State == EnemyState.Passive || e.State == EnemyState.Search))
                        e.BeginSearch(new SearchTarget(best.Storey, best.X, best.Z), 10f);
                }
                else _nextPressure = 5f;
            }
        }

        private static readonly (EventKind kind, float weight)[] EventWeights =
        {
            (EventKind.DistantScream, 1f), (EventKind.Door, 1.4f), (EventKind.Knock, 1.2f), (EventKind.Whisper, 1.3f),
            (EventKind.LightsOut, 1.1f), (EventKind.Footsteps, 1.2f), (EventKind.MusicBox, 0.6f), (EventKind.ClockChime, 0.6f),
            (EventKind.RockingChair, 0.6f), (EventKind.ObjectFall, 1.2f), (EventKind.Breath, 0.35f),
        };

        public void RandomEvent()
        {
            var g = _g;
            var rng = g.Rng;
            var players = g.AlivePlayers().ToList();
            if (players.Count == 0) return;
            var p = rng.Pick(players);
            float total = EventWeights.Sum(w => w.weight);
            EventKind kind = EventWeights[0].kind;
            for (int tries = 0; tries < 4; tries++)
            {
                float r = rng.Next() * total;
                foreach (var (k, w) in EventWeights)
                {
                    r -= w;
                    if (r <= 0) { kind = k; break; }
                }
                if (kind != _lastEvent) break;
            }
            _lastEvent = kind;

            EventMsg Near(EventKind k, float minD, float maxD)
            {
                float a = rng.Range(0, MathF.PI * 2f), d = rng.Range(minD, maxD);
                return new EventMsg { Kind = k, X = p.X + MathF.Cos(a) * d, Y = p.Y + 1.2f, Z = p.Z + MathF.Sin(a) * d };
            }

            switch (kind)
            {
                case EventKind.DistantScream:
                    g.Emit(Near(kind, 18f, 30f));
                    break;
                case EventKind.Door:
                {
                    // slam an open door nobody stands in, away from but not too far from players
                    var cands = g.Map.Doors.Where(d =>
                    {
                        if (d.IsExit || d.Secret || !g.World.Doors[d.Index].Open) return false;
                        float dd = players.Min(q => MathUtil.Dist2D(q.X, q.Z, d.CX, d.CZ) + Math.Abs(q.Storey - d.Storey) * 10f);
                        return dd > 5f && dd < 22f && !g.BodyInCell(d.Storey, d.X, d.Z);
                    }).ToList();
                    if (cands.Count > 0)
                    {
                        var d = rng.Pick(cands);
                        g.World.SetDoorOpen(d.Index, false, g.Time);
                        g.Emit(new EventMsg { Kind = EventKind.Door, Ref = d.Id, Flag = false, Flag2 = true, X = d.CX, Y = GameConst.FloorY(d.Storey) + 1.2f, Z = d.CZ });
                    }
                    else g.Emit(Near(EventKind.Knock, 4f, 8f));
                    break;
                }
                case EventKind.LightsOut:
                {
                    var room = g.Map.RoomAt(p.Storey, p.X, p.Z);
                    if (room != null && g.World.RoomLit(room.Id, g.Time))
                    {
                        g.World.LampsOut(room.Id, g.Time + rng.Range(8f, 16f));
                        g.Emit(new EventMsg { Kind = kind, Ref = room.Id, X = p.X, Y = p.Y + 2.5f, Z = p.Z });
                    }
                    else
                    {
                        var w = Near(EventKind.Whisper, 1.5f, 3f);
                        w.Target = p.Id;
                        g.Emit(w);
                    }
                    break;
                }
                case EventKind.Whisper:
                case EventKind.Breath:
                {
                    var w = kind == EventKind.Breath ? Near(kind, 0.8f, 1.2f) : Near(kind, 1.5f, 4f);
                    w.Target = p.Id;
                    g.Emit(w);
                    break;
                }
                case EventKind.Footsteps:
                {
                    var ev = Near(kind, 3f, 7f);
                    if (p.Storey < 2) ev.Y += GameConst.FloorHeight; // steps from the storey above
                    g.Emit(ev);
                    break;
                }
                case EventKind.RockingChair:
                {
                    var prop = g.Map.PropById("rockingchair");
                    if (prop != null) g.Emit(new EventMsg { Kind = kind, Ref = prop.Id, X = prop.CX, Y = GameConst.FloorY(prop.Storey) + 0.5f, Z = prop.CZ });
                    break;
                }
                case EventKind.MusicBox:
                {
                    var spots = g.Map.Def.MusicBoxSpots;
                    if (spots == null || spots.Length == 0) break;
                    var s = rng.Pick(spots);
                    g.Emit(new EventMsg { Kind = kind, X = s.X, Y = GameConst.FloorY(s.Storey) + s.H, Z = s.Z });
                    break;
                }
                case EventKind.ClockChime:
                {
                    var clocks = g.Map.Props.Where(q => q.Type == "clock").ToList();
                    if (clocks.Count == 0) break;
                    var c = rng.Pick(clocks);
                    g.Emit(new EventMsg { Kind = kind, X = c.CX, Y = GameConst.FloorY(c.Storey) + 1.8f, Z = c.CZ });
                    break;
                }
                default:
                    g.Emit(Near(kind, 3f, 9f));
                    break;
            }
        }
    }
}
