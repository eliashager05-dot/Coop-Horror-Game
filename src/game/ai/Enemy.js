import { ENEMY, storeyFromY } from '../../shared/constants.js';
import { dist2D, wrapAngle, yawTowards, forwardFromYaw } from '../../shared/math.js';

/** Behaviour states of "Der Hohle". */
export const ES = {
  PASSIVE: 'passive', // roams the house unobtrusively
  OBSERVE: 'observe', // has noticed a player and watches them
  SEARCH: 'search', // investigates noises / suspicious changes
  HUNT: 'hunt', // actively chases one player
  ATTACK: 'attack', // wind-up before grabbing a player
  RETREAT: 'retreat', // phases out and relocates
  STUNNED: 'stunned', // repelled by salt
};

export const ES_CODES = Object.values(ES);

const DEG = Math.PI / 180;

/**
 * Server-side enemy AI. Pure logic (no rendering) – runs inside the
 * authoritative GameSession so every client experiences the same events.
 *
 * Perception inputs: sight (FOV + grid LOS, range depends on flashlight and
 * room lighting), hearing (noise radii measured as *path distance* through the
 * house), flashlights pointed at it, door states that changed, and positions
 * of players (via the Director).
 */
export class Enemy {
  /** @param {import('../GameSession.js').GameSession} game */
  constructor(game, spawn) {
    this.g = game;
    this.x = spawn.x;
    this.z = spawn.z;
    this.y = game.map.heightAt(spawn.x, spawn.z, spawn.storey);
    this.yaw = 0;
    this.state = ES.PASSIVE;
    this.stateTime = 0;
    this.visible = true;
    this.path = [];
    this.goalNode = -1;
    this.waitTimer = 1;
    this.doorWait = 0;
    this.pendingDoor = -1;
    this.phasedDoor = -1;
    this.targetId = null;
    this.lastKnown = null;
    this.lastSeen = -99;
    this.huntStart = 0;
    this.searchUntil = 0;
    this.searchCenter = null;
    this.observeUntil = 0;
    this.retreatUntil = 0;
    this.attackTimer = 0;
    this.sawHideProp = null;
    this.lightExposure = 0;
    this.repathTimer = 0;
    this.hearTimer = 0;
    this.doorMemory = new Map();
    this.speedNow = 0;
    this.checkingProp = null;
    this.checkTimer = 0;
    this.lastHuntEnd = -999;
    this.stats = { hunts: 0, captures: 0 };
  }

  get storey() {
    return storeyFromY(this.y + 0.2);
  }

  setState(s, info = {}) {
    if (this.state === s) return;
    const prev = this.state;
    this.state = s;
    this.stateTime = 0;
    this.path = [];
    this.goalNode = -1;
    this.doorWait = 0;
    this.checkingProp = null;
    if (prev === ES.HUNT) this.lastHuntEnd = this.g.time;
    if (s === ES.HUNT) {
      this.huntStart = this.g.time;
      this.stats.hunts++;
      this.g.emit({ kind: 'hunt_start', target: this.targetId, x: this.x, y: this.y, z: this.z });
    }
    if (prev === ES.HUNT && s !== ES.ATTACK) this.g.emit({ kind: 'hunt_end' });
    if (s === ES.OBSERVE) this.g.emit({ kind: 'observe', target: this.targetId, x: this.x, y: this.y, z: this.z });
    if (s === ES.RETREAT) {
      this.retreatPhase = 0;
      this.retreatUntil = this.g.time + 1.4;
    }
    this.g.onEnemyState?.(s, prev, info);
  }

  // ------------------------------------------------------------ perception
  aggression() {
    return this.g.aggression;
  }

  speedMul() {
    return this.g.diff.enemySpeed;
  }

  /** Can the enemy see this player right now? */
  canSee(p) {
    if (p.state !== 'alive' || p.hidden || this.g.time < p.safeUntil) return false;
    if (storeyFromY(p.y + 0.2) !== this.storey) return false;
    const d = dist2D(this.x, this.z, p.x, p.z);
    const lit = p.lightOn;
    const room = this.g.map.roomAt(p.storey, p.x, p.z);
    const roomLit = room ? this.g.world.roomLit(room.id, this.g.time) : false;
    let range = lit ? ENEMY.viewDistanceLit : roomLit ? 13 : ENEMY.viewDistanceDark;
    if (p.crouch && !lit) range *= 0.65;
    range *= 1 + this.aggression() * 0.08;
    if (d > range) return false;
    if (d > 2.0) {
      const toYaw = yawTowards(this.x, this.z, p.x, p.z);
      if (Math.abs(wrapAngle(toYaw - this.yaw)) > (ENEMY.viewFovDeg / 2) * DEG) return false;
    }
    return this.g.map.lineOfSight(this.storey, this.x, this.z, p.x, p.z);
  }

  /** Closest visible player (or null). */
  closestVisible() {
    let best = null, bestD = Infinity;
    for (const p of this.g.alivePlayers()) {
      if (!this.canSee(p)) continue;
      const d = dist2D(this.x, this.z, p.x, p.z);
      if (d < bestD) {
        best = p;
        bestD = d;
      }
    }
    return best;
  }

  /** Is any player pointing a lit flashlight at the enemy? */
  litByPlayer() {
    if (!this.visible) return null;
    for (const p of this.g.alivePlayers()) {
      if (!p.lightOn || p.hidden) continue;
      if (storeyFromY(p.y + 0.2) !== this.storey) continue;
      const d = dist2D(this.x, this.z, p.x, p.z);
      if (d > 14 || d < 0.5) continue;
      const fwd = forwardFromYaw(p.yaw);
      const dx = (this.x - p.x) / d, dz = (this.z - p.z) / d;
      if (fwd.x * dx + fwd.z * dz < 0.93) continue;
      if (!this.g.map.lineOfSight(this.storey, p.x, p.z, this.x, this.z)) continue;
      return p;
    }
    return null;
  }

  /** Check noises; returns the most relevant heard position or null. */
  listen() {
    const nav = this.g.nav;
    const start = nav.nodeAt(this.storey, this.x, this.z);
    if (start < 0) return null;
    const maxR = 32;
    const field = nav.distanceField(start, maxR, (door) => (door && !this.g.world.doors[door.index].open ? 3 : 0));
    let best = null, bestScore = 0;
    const consider = (storey, x, z, radius, src) => {
      if (radius <= 0) return;
      const n = nav.nodeAt(storey, x, z);
      const d = field.get(n);
      if (d === undefined || d > radius) return;
      const score = radius - d + 0.01;
      if (score > bestScore) {
        bestScore = score;
        best = { storey, x, z, src };
      }
    };
    for (const p of this.g.alivePlayers()) if (!p.hidden) consider(p.storey, p.x, p.z, p.noise, p.id);
    for (const n of this.g.recentNoises()) consider(n.storey, n.x, n.z, n.radius, n.src);
    return best;
  }

  /** Track door changes the enemy can see (open/closed since last visit). */
  noticeDoors() {
    const map = this.g.map;
    for (const door of map.doors) {
      if (door.storey !== this.storey || door.exit) continue;
      const dx = door.x + 0.5 - this.x, dz = door.z + 0.5 - this.z;
      if (dx * dx + dz * dz > 36) continue;
      const open = this.g.world.doors[door.index].open;
      const mem = this.doorMemory.get(door.index);
      this.doorMemory.set(door.index, open);
      if (mem === undefined || mem === open) continue;
      // something changed while it was away -> suspicious
      if (this.state === ES.PASSIVE && this.g.rng.chance(0.6)) {
        this.beginSearch({ storey: door.storey, x: door.x + 0.5, z: door.z + 0.5 }, 9);
        return;
      }
    }
  }

  // ------------------------------------------------------------ movement
  doorCost = (door) => {
    if (!door || door.exit) return Infinity;
    const st = this.g.world.doors[door.index];
    if (st.open) return 0;
    return st.locked ? 2.5 : 1.0;
  };

  planTo(storey, x, z) {
    const nav = this.g.nav;
    const start = nav.nodeAt(this.storey, this.x, this.z);
    const goal = nav.nodeAt(storey, x, z);
    if (start < 0 || goal < 0) return false;
    const path = nav.findPath(start, goal, this.doorCost);
    if (!path) return false;
    this.path = path;
    this.goalNode = goal;
    return true;
  }

  /** Move along the current path. Returns true when the path is finished. */
  followPath(speed, dt) {
    const g = this.g;
    if (this.doorWait > 0) {
      this.doorWait -= dt;
      this.speedNow = 0;
      if (this.doorWait <= 0 && this.pendingDoor >= 0) {
        const hunting = this.state === ES.HUNT;
        if (g.world.setDoorOpen(this.pendingDoor, true, g.time)) {
          const d = g.map.doors[this.pendingDoor];
          g.emit({ kind: 'door', id: d.id, open: true, slam: hunting, by: 'enemy', x: d.x + 0.5, y: this.y, z: d.z + 0.5 });
          this.doorMemory.set(this.pendingDoor, true);
        }
        this.pendingDoor = -1;
      }
      return false;
    }
    if (!this.path.length) {
      this.speedNow = 0;
      return true;
    }
    const nav = g.nav;
    const next = this.path[0];
    const np = nav.nodePos(next);
    const door = g.map.doorAt(np.storey, Math.floor(np.x), Math.floor(np.z));
    if (door) {
      const st = g.world.doors[door.index];
      if (!st.open) {
        if (st.locked) {
          if (this.phasedDoor !== door.index) {
            this.phasedDoor = door.index;
            g.emit({ kind: 'phase', x: np.x, y: np.y, z: np.z });
          }
        } else if (this.pendingDoor !== door.index) {
          this.pendingDoor = door.index;
          this.doorWait = this.state === ES.HUNT ? 0.25 : 0.9;
          this.yaw = yawTowards(this.x, this.z, np.x, np.z);
          return false;
        }
      }
    }
    const dx = np.x - this.x, dz = np.z - this.z;
    const d = Math.hypot(dx, dz);
    const step = speed * dt;
    if (d <= step) {
      this.x = np.x;
      this.z = np.z;
      this.path.shift();
      if (this.pendingDoor === door?.index) this.pendingDoor = -1;
    } else {
      this.x += (dx / d) * step;
      this.z += (dz / d) * step;
    }
    this.y = g.map.heightAt(this.x, this.z, storeyFromY(this.y + 0.2));
    if (d > 0.05) {
      const want = yawTowards(0, 0, dx, dz);
      this.yaw += wrapAngle(want - this.yaw) * Math.min(1, dt * 8);
    }
    this.speedNow = speed;
    return !this.path.length;
  }

  faceTowards(x, z, dt, rate = 6) {
    const want = yawTowards(this.x, this.z, x, z);
    this.yaw += wrapAngle(want - this.yaw) * Math.min(1, dt * rate);
  }

  teleport(storey, x, z) {
    this.x = x;
    this.z = z;
    this.y = this.g.map.heightAt(x, z, storey);
    this.path = [];
    this.doorMemory.clear();
  }

  // ------------------------------------------------------------ transitions
  beginHunt(p) {
    if (this.g.time < this.g.graceUntil) {
      this.beginObserve(p);
      return;
    }
    this.targetId = p.id;
    this.lastKnown = { storey: p.storey, x: p.x, z: p.z };
    this.lastSeen = this.g.time;
    this.sawHideProp = null;
    this.setState(ES.HUNT);
  }

  beginObserve(p) {
    this.targetId = p.id;
    this.lastKnown = { storey: p.storey, x: p.x, z: p.z };
    this.lastSeen = this.g.time;
    this.observeUntil = this.g.time + this.g.rng.range(3, 6);
    this.setState(ES.OBSERVE);
  }

  beginSearch(pos, duration = 12) {
    this.searchCenter = { ...pos };
    this.searchUntil = this.g.time + duration;
    this.searchArrived = false;
    if (this.state !== ES.SEARCH) this.setState(ES.SEARCH);
    else this.path = [];
    this.planTo(pos.storey, pos.x, pos.z);
  }

  stun() {
    this.setState(ES.STUNNED);
    this.g.emit({ kind: 'enemy_stunned', x: this.x, y: this.y, z: this.z });
  }

  /** React to a sighting according to aggression and context. */
  reactToSighting(p) {
    const d = dist2D(this.x, this.z, p.x, p.z);
    const aggr = this.aggression();
    const recentHunt = this.g.time - this.lastHuntEnd < 8;
    if (d < 7.5 || aggr >= 2 || p.lightOn && d < 11 || recentHunt || this.g.phase !== 'explore') this.beginHunt(p);
    else this.beginObserve(p);
  }

  // ------------------------------------------------------------ main update
  update(dt) {
    const g = this.g;
    this.stateTime += dt;
    const mul = this.speedMul();
    const aggr = this.aggression();

    // Common perception for "awake" states
    const awake = this.state === ES.PASSIVE || this.state === ES.SEARCH || this.state === ES.OBSERVE;
    let seen = null;
    if (awake && this.visible) {
      seen = this.closestVisible();
      const lighter = this.litByPlayer();
      this.lightExposure = lighter ? this.lightExposure + dt : Math.max(0, this.lightExposure - dt);
      if (lighter && this.lightExposure > (this.state === ES.OBSERVE ? 0.8 : 1.4)) {
        this.lightExposure = 0;
        this.beginHunt(lighter);
        return;
      }
      this.noticeDoors();
    }

    switch (this.state) {
      case ES.PASSIVE: {
        if (seen) {
          this.reactToSighting(seen);
          break;
        }
        if (this.tickHearing(dt)) break;
        if (this.waitTimer > 0) {
          this.waitTimer -= dt;
          this.speedNow = 0;
          break;
        }
        if (!this.path.length) {
          const t = g.director.pickWanderTarget(this);
          if (!t || !this.planTo(t.storey, t.x, t.z)) {
            this.waitTimer = 1;
            break;
          }
        }
        if (this.followPath(ENEMY.passiveSpeed * mul * (1 + aggr * 0.06), dt)) {
          this.waitTimer = g.rng.range(1.5, 4.5);
        }
        break;
      }

      case ES.OBSERVE: {
        const p = g.players.get(this.targetId);
        this.speedNow = 0;
        if (!p || p.state !== 'alive') {
          this.setState(ES.RETREAT);
          break;
        }
        if (seen && seen.id === p.id) {
          this.lastSeen = g.time;
          this.lastKnown = { storey: p.storey, x: p.x, z: p.z };
          this.faceTowards(p.x, p.z, dt, 3);
          const d = dist2D(this.x, this.z, p.x, p.z);
          if (d < 5 && g.time >= g.graceUntil) {
            this.beginHunt(p);
            break;
          }
        } else if (g.time - this.lastSeen > 1.6) {
          this.beginSearch(this.lastKnown, 10);
          break;
        }
        if (g.time > this.observeUntil) this.setState(ES.RETREAT);
        break;
      }

      case ES.SEARCH: {
        if (seen) {
          this.reactToSighting(seen);
          break;
        }
        if (this.tickHearing(dt, true)) break;
        if (g.time > this.searchUntil) {
          this.setState(ES.PASSIVE);
          this.waitTimer = 1.5;
          break;
        }
        if (this.checkingProp) {
          this.speedNow = 0;
          this.checkTimer -= dt;
          if (this.checkTimer <= 0) {
            const occupant = g.hiddenIn(this.checkingProp.id);
            if (occupant) {
              this.targetId = occupant.id;
              g.capturePlayer(occupant, 'pulled');
              this.stats.captures++;
              this.setState(ES.RETREAT);
            } else this.checkingProp = null;
          }
          break;
        }
        const speed = (ENEMY.searchSpeed + aggr * 0.12) * mul * (g.phase === 'escape' ? 1.3 : 1);
        if (this.followPath(speed, dt)) {
          if (!this.searchArrived) {
            this.searchArrived = true;
            this.waitTimer = 1.2;
          }
          if (this.waitTimer > 0) {
            this.waitTimer -= dt;
            break;
          }
          // Check a nearby wardrobe sometimes
          const prop = g.director.nearbyHideSpot(this, 4.5);
          if (prop && g.rng.chance(0.35 + aggr * 0.08)) {
            this.checkingProp = prop;
            this.checkTimer = 1.3;
            this.faceTowards(prop.cx, prop.cz, 1, 1);
            g.emit({ kind: 'wardrobe_check', prop: prop.id, x: prop.cx, y: this.y, z: prop.cz });
            break;
          }
          const t = g.director.searchPoint(this.searchCenter, 6);
          if (!t || !this.planTo(t.storey, t.x, t.z)) this.waitTimer = 1;
          else this.waitTimer = g.rng.range(0.6, 1.8);
        }
        break;
      }

      case ES.HUNT: {
        const p = g.players.get(this.targetId);
        if (!p || p.state !== 'alive') {
          this.setState(ES.RETREAT);
          break;
        }
        // Switch to a much closer visible player
        const vis = this.closestVisible();
        if (vis && vis.id !== p.id) {
          const dNew = dist2D(this.x, this.z, vis.x, vis.z);
          const dOld = dist2D(this.x, this.z, p.x, p.z);
          if (dNew < dOld * 0.5) {
            this.targetId = vis.id;
            this.g.emit({ kind: 'hunt_start', target: vis.id, x: this.x, y: this.y, z: this.z, retarget: true });
            break;
          }
        }
        if (p.hidden) {
          if (this.sawHideProp === p.hidden) {
            const prop = g.map.propById(p.hidden);
            if (dist2D(this.x, this.z, prop.cx, prop.cz) < 1.6) {
              this.g.emit({ kind: 'wardrobe_check', prop: prop.id, x: prop.cx, y: this.y, z: prop.cz });
              g.capturePlayer(p, 'pulled');
              this.stats.captures++;
              this.setState(ES.RETREAT);
              break;
            }
            this.lastKnown = { storey: p.storey, x: prop.cx, z: prop.cz };
          } else {
            this.beginSearch(this.lastKnown, 10);
            break;
          }
        } else if (this.canSee(p) || (dist2D(this.x, this.z, p.x, p.z) < 2.5 && p.storey === this.storey)) {
          this.lastSeen = g.time;
          this.lastKnown = { storey: p.storey, x: p.x, z: p.z };
        }
        const lost = g.time - this.lastSeen;
        if (lost > ENEMY.loseTrackTime && !p.hidden) {
          this.beginSearch(this.lastKnown, 12);
          break;
        }
        if (g.time - this.huntStart > ENEMY.maxHuntTime + aggr * 4 && g.phase === 'explore') {
          this.setState(ES.RETREAT);
          break;
        }
        const d = dist2D(this.x, this.z, p.x, p.z);
        if (d < ENEMY.attackRange && p.storey === this.storey && !p.hidden &&
            g.map.lineOfSight(this.storey, this.x, this.z, p.x, p.z)) {
          this.attackTimer = ENEMY.attackWindup;
          this.setState(ES.ATTACK);
          g.emit({ kind: 'enemy_attack', target: p.id, x: this.x, y: this.y, z: this.z });
          break;
        }
        this.repathTimer -= dt;
        if (this.repathTimer <= 0 || !this.path.length) {
          this.repathTimer = 0.35;
          this.planTo(this.lastKnown.storey, this.lastKnown.x, this.lastKnown.z);
        }
        const speed = (ENEMY.huntSpeed + aggr * ENEMY.huntSpeedPerAggression) * mul * (g.phase === 'escape' ? 1.08 : 1);
        // Final approach: move straight at a visible target in the same cell area
        if (this.path.length <= 1 && lost < 0.2 && d < 2.5) {
          this.faceTowards(p.x, p.z, dt, 10);
          const step = Math.min(d, speed * dt);
          this.x += ((p.x - this.x) / (d || 1)) * step;
          this.z += ((p.z - this.z) / (d || 1)) * step;
          this.speedNow = speed;
        } else this.followPath(speed, dt);
        break;
      }

      case ES.ATTACK: {
        const p = g.players.get(this.targetId);
        this.speedNow = 0;
        if (p) this.faceTowards(p.x, p.z, dt, 12);
        this.attackTimer -= dt;
        if (this.attackTimer <= 0) {
          if (p && p.state === 'alive' && !p.hidden && dist2D(this.x, this.z, p.x, p.z) < ENEMY.attackRange + 0.7 &&
              p.storey === this.storey) {
            g.capturePlayer(p, 'grabbed');
            this.stats.captures++;
            this.setState(ES.RETREAT);
          } else {
            this.setState(ES.HUNT);
            this.huntStart = g.time - 5; // keep hunt budget
          }
        }
        break;
      }

      case ES.STUNNED: {
        this.speedNow = 0;
        if (this.stateTime > 3.5) this.setState(ES.RETREAT);
        break;
      }

      case ES.RETREAT: {
        this.speedNow = 0;
        if (this.retreatPhase === 0) {
          // fade out
          if (g.time > this.retreatUntil) {
            this.visible = false;
            const spot = g.director.retreatSpot();
            if (spot) this.teleport(spot.storey, spot.x, spot.z);
            this.retreatPhase = 1;
            const base = g.rng.range(ENEMY.retreatMinTime, ENEMY.retreatMaxTime);
            this.retreatUntil = g.time + (g.phase === 'explore' ? base * (1 - aggr * 0.12) : 5);
            g.emit({ kind: 'enemy_vanish' });
          }
        } else if (g.time > this.retreatUntil) {
          this.visible = true;
          this.waitTimer = 0.5;
          this.setState(ES.PASSIVE);
          g.emit({ kind: 'enemy_appear', x: this.x, y: this.y, z: this.z });
        }
        break;
      }
    }
  }

  /** Hearing check (4 Hz). Returns true if it changed state. */
  tickHearing(dt, searching = false) {
    this.hearTimer -= dt;
    if (this.hearTimer > 0) return false;
    this.hearTimer = 0.25;
    const heard = this.listen();
    if (!heard) return false;
    const jitter = searching ? 0.8 : 1.6;
    const pos = {
      storey: heard.storey,
      x: heard.x + this.g.rng.range(-jitter, jitter),
      z: heard.z + this.g.rng.range(-jitter, jitter),
    };
    if (!this.g.nav.walkable(pos.storey, Math.floor(pos.x), Math.floor(pos.z))) {
      pos.x = heard.x;
      pos.z = heard.z;
    }
    if (searching && this.searchCenter && dist2D(pos.x, pos.z, this.searchCenter.x, this.searchCenter.z) < 2) {
      this.searchUntil = Math.max(this.searchUntil, this.g.time + 6);
      return false;
    }
    this.beginSearch(pos, 10 + this.aggression() * 2);
    this.g.emit({ kind: 'enemy_heard', x: this.x, y: this.y, z: this.z });
    return true;
  }

  /** Compact network representation. */
  snapshot() {
    return {
      x: Math.round(this.x * 100) / 100,
      y: Math.round(this.y * 100) / 100,
      z: Math.round(this.z * 100) / 100,
      yaw: Math.round(this.yaw * 100) / 100,
      s: ES_CODES.indexOf(this.state),
      v: this.visible ? 1 : 0,
      sp: Math.round(this.speedNow * 10) / 10,
    };
  }
}
