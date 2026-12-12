import { ES } from './Enemy.js';
import { dist2D } from '../../shared/math.js';
import { storeyFromY, NOISE } from '../../shared/constants.js';

/**
 * The Director shapes pacing: it steers where the enemy wanders, stages
 * "observation" moments, triggers random ambient events (synchronised for
 * all players) and applies pressure in the ritual and escape phases.
 *
 * It deliberately creates quiet stretches – tension comes from anticipation,
 * not constant attacks.
 */
export class Director {
  /** @param {import('../GameSession.js').GameSession} game */
  constructor(game) {
    this.g = game;
    this.nextEvent = 18;
    this.nextStage = 75;
    this.nextPressure = 0;
    this.lastEventKind = null;
    this.hideProps = game.map.props.filter((p) => p.hide);
  }

  // ------------------------------------------------------------ AI helpers
  randomCellInRoom(room) {
    const nav = this.g.nav;
    const cells = room.cells.filter(([x, z]) => nav.walkable(room.storey, x, z) && !this.g.map.stairAt(x, z));
    if (!cells.length) return null;
    const [x, z] = this.g.rng.pick(cells);
    return { storey: room.storey, x: x + 0.5, z: z + 0.5 };
  }

  /** Where the enemy should wander next (biased towards players over time). */
  pickWanderTarget(enemy) {
    const g = this.g;
    const rng = g.rng;
    const players = [...g.alivePlayers()];
    const rooms = g.map.rooms.filter((r) => r.id !== 'geheimgang');
    const grace = g.time < g.graceUntil;
    const bias = grace ? 0.1 : 0.3 + g.aggression * 0.12 + Math.min(0.25, g.quietTime / 240);
    if (players.length && rng.chance(bias)) {
      const p = rng.pick(players);
      const own = g.map.roomAt(p.storey, p.x, p.z);
      const sameStorey = rooms.filter((r) => r.storey === p.storey);
      const room = own && rng.chance(0.25 + g.aggression * 0.1) ? own : rng.pick(sameStorey.length ? sameStorey : rooms);
      return this.randomCellInRoom(room);
    }
    const sameStorey = rooms.filter((r) => r.storey === enemy.storey);
    const pool = rng.chance(0.6) && sameStorey.length ? sameStorey : rooms;
    return this.randomCellInRoom(rng.pick(pool));
  }

  /** A random reachable point within `radius` of center (path distance). */
  searchPoint(center, radius) {
    const nav = this.g.nav;
    const start = nav.nodeAt(center.storey, center.x, center.z);
    if (start < 0) return null;
    const field = nav.distanceField(start, radius, () => 1);
    const nodes = [...field.keys()];
    if (!nodes.length) return null;
    const n = this.g.rng.pick(nodes);
    const pos = nav.nodePos(n);
    return { storey: storeyFromY(pos.y + 0.2), x: pos.x, z: pos.z };
  }

  nearbyHideSpot(enemy, radius) {
    const cands = this.hideProps.filter(
      (p) => p.storey === enemy.storey && dist2D(p.cx, p.cz, enemy.x, enemy.z) < radius,
    );
    return cands.length ? this.g.rng.pick(cands) : null;
  }

  /** A spot far away from every player (enemy relocation). */
  retreatSpot() {
    const g = this.g;
    const players = [...g.alivePlayers()];
    const scored = [];
    for (const room of g.map.rooms) {
      if (room.id === 'geheimgang') continue;
      const c = this.randomCellInRoom(room);
      if (!c) continue;
      let minD = Infinity;
      for (const p of players) minD = Math.min(minD, dist2D(c.x, c.z, p.x, p.z) + Math.abs(p.storey - c.storey) * 12);
      scored.push({ c, minD });
    }
    scored.sort((a, b) => b.minD - a.minD);
    const top = scored.slice(0, Math.max(1, Math.ceil(scored.length / 3)));
    return g.rng.pick(top).c;
  }

  /**
   * Find a place where the enemy can silently appear and watch a player:
   * same storey, 9–16 m away, with line of sight.
   */
  observationSpot(p) {
    const g = this.g;
    const map = g.map;
    const cands = [];
    for (let i = 0; i < 160; i++) {
      const x = Math.floor(p.x + g.rng.range(-16, 16));
      const z = Math.floor(p.z + g.rng.range(-16, 16));
      if (!map.isFreeFloor(p.storey, x, z)) continue;
      const d = dist2D(x + 0.5, z + 0.5, p.x, p.z);
      if (d < 9 || d > 16) continue;
      if (!map.lineOfSight(p.storey, x + 0.5, z + 0.5, p.x, p.z)) continue;
      cands.push({ storey: p.storey, x: x + 0.5, z: z + 0.5 });
      if (cands.length > 6) break;
    }
    return cands.length ? g.rng.pick(cands) : null;
  }

  enemySeenByAnyone() {
    const e = this.g.enemy;
    for (const p of this.g.alivePlayers()) {
      if (storeyFromY(p.y + 0.2) !== e.storey) continue;
      if (dist2D(p.x, p.z, e.x, e.z) > 22) continue;
      if (this.g.map.lineOfSight(e.storey, p.x, p.z, e.x, e.z)) return true;
    }
    return false;
  }

  // ------------------------------------------------------------ update
  update(dt) {
    const g = this.g;
    const e = g.enemy;

    // --- Random ambient events
    this.nextEvent -= dt;
    if (this.nextEvent <= 0) {
      this.nextEvent = g.rng.range(16, 38) * (g.phase === 'explore' ? 1 : 0.6);
      this.randomEvent();
    }

    // --- Staged observation: the figure appears at the end of a corridor
    this.nextStage -= dt;
    if (this.nextStage <= 0 && g.phase === 'explore') {
      this.nextStage = g.rng.range(55, 110);
      if ((e.state === ES.PASSIVE || (e.state === ES.RETREAT && e.retreatPhase === 1)) && !this.enemySeenByAnyone()) {
        const players = [...g.alivePlayers()].filter((p) => !p.hidden);
        if (players.length) {
          const p = g.rng.pick(players);
          const spot = this.observationSpot(p);
          if (spot) {
            e.teleport(spot.storey, spot.x, spot.z);
            e.visible = true;
            e.faceTowards(p.x, p.z, 1, 1);
            e.beginObserve(p);
          }
        }
      }
    }

    // --- Ritual: the enemy is drawn to the altar
    this.nextPressure -= dt;
    if (this.nextPressure <= 0) {
      if (g.phase === 'ritual') {
        this.nextPressure = 4;
        const altar = g.map.propById('altar');
        g.addNoise(altar.storey, altar.cx, altar.cz + 1.5, NOISE.ritual, 'ritual');
        if (e.state === ES.RETREAT && e.retreatPhase === 1) e.retreatUntil = Math.min(e.retreatUntil, g.time + 4);
      } else if (g.phase === 'escape') {
        // it senses the nearest survivor
        this.nextPressure = 7;
        let best = null, bestD = Infinity;
        for (const p of g.alivePlayers()) {
          if (p.hidden) continue;
          const d = dist2D(p.x, p.z, e.x, e.z) + Math.abs(p.storey - e.storey) * 10;
          if (d < bestD) {
            bestD = d;
            best = p;
          }
        }
        if (best && (e.state === ES.PASSIVE || e.state === ES.SEARCH)) e.beginSearch({ storey: best.storey, x: best.x, z: best.z }, 10);
      } else this.nextPressure = 5;
    }
  }

  randomEvent() {
    const g = this.g;
    const rng = g.rng;
    const players = [...g.alivePlayers()];
    if (!players.length) return;
    const p = rng.pick(players);
    const kinds = ['distant_scream', 'door_slam', 'knock', 'whisper', 'lights_out', 'footsteps', 'music_box',
      'clock_chime', 'rocking_chair', 'object_fall', 'breath'];
    const weights = [1, 1.4, 1.2, 1.3, 1.1, 1.2, 0.6, 0.6, 0.6, 1.2, 0.35];
    let kind;
    for (let tries = 0; tries < 4; tries++) {
      let r = rng.next() * weights.reduce((a, b) => a + b, 0);
      kind = kinds[0];
      for (let i = 0; i < kinds.length; i++) {
        r -= weights[i];
        if (r <= 0) {
          kind = kinds[i];
          break;
        }
      }
      if (kind !== this.lastEventKind) break;
    }
    this.lastEventKind = kind;
    const near = (minD, maxD) => {
      const a = rng.range(0, Math.PI * 2), d = rng.range(minD, maxD);
      return { x: p.x + Math.cos(a) * d, y: p.y + 1.2, z: p.z + Math.sin(a) * d };
    };
    switch (kind) {
      case 'distant_scream': {
        const pos = near(18, 30);
        g.emit({ kind, ...pos });
        break;
      }
      case 'door_slam': {
        // close an open door nobody stands in, somewhat away from players
        const cands = g.map.doors.filter((d) => {
          if (d.exit || d.secret) return false;
          if (!g.world.doors[d.index].open) return false;
          const dd = Math.min(...players.map((q) => dist2D(q.x, q.z, d.x + 0.5, d.z + 0.5) + Math.abs(q.storey - d.storey) * 10));
          return dd > 5 && dd < 22 && !g.bodyInCell(d.storey, d.x, d.z);
        });
        if (cands.length) {
          const d = rng.pick(cands);
          g.world.setDoorOpen(d.index, false, g.time);
          g.emit({ kind: 'door', id: d.id, open: false, slam: true, by: 'ghost', x: d.x + 0.5, y: p.y + 1, z: d.z + 0.5 });
        } else g.emit({ kind: 'knock', ...near(4, 8) });
        break;
      }
      case 'lights_out': {
        const room = g.map.roomAt(p.storey, p.x, p.z);
        if (room && g.world.roomLit(room.id, g.time)) {
          g.world.lampsOut(room.id, g.time + rng.range(8, 16));
          g.emit({ kind: 'lights_out', room: room.id, x: p.x, y: p.y + 2.5, z: p.z });
        } else g.emit({ kind: 'whisper', target: p.id, ...near(1.5, 3) });
        break;
      }
      case 'whisper':
      case 'breath':
        g.emit({ kind, target: p.id, ...near(kind === 'breath' ? 0.8 : 1.5, kind === 'breath' ? 1.2 : 4) });
        break;
      case 'footsteps': {
        const pos = near(3, 7);
        if (p.storey < 2) pos.y += 3.2; // steps from the storey above
        g.emit({ kind, ...pos });
        break;
      }
      case 'rocking_chair': {
        const prop = g.map.propById('rockingchair');
        g.emit({ kind, prop: prop.id, x: prop.cx, y: 0.5, z: prop.cz });
        break;
      }
      case 'music_box': {
        const spots = [{ x: 27.5, y: 4, z: 19.5 }, { x: 32.5, y: 0.6, z: 29.5 }];
        g.emit({ kind, ...rng.pick(spots) });
        break;
      }
      case 'clock_chime': {
        const clocks = g.map.props.filter((q) => q.type === 'clock');
        const c = rng.pick(clocks);
        g.emit({ kind, x: c.cx, y: 1.8, z: c.cz });
        break;
      }
      default:
        g.emit({ kind, ...near(3, 9) });
    }
  }
}
