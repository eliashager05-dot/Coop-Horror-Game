import {
  TICK_DT, INVENTORY_SIZE, INTERACT_RANGE, BATTERY_MAX, BATTERY_DRAIN, BATTERY_ITEM_CHARGE,
  CAPTURE_TIME_LIMIT, RESCUE_TIME, SELF_FREE_TIME_SOLO, SELF_FREE_TIME_COOP, NOISE, ENEMY,
  DIFFICULTY, PLAYER_RADIUS, storeyFromY, PLAYER_COLORS, MAX_PLAYERS,
} from '../shared/constants.js';
import { C2S, S2C, isNum } from '../shared/protocol.js';
import { MapData } from '../shared/map/MapData.js';
import { NavGraph } from '../shared/map/NavGraph.js';
import { getMapDef } from '../shared/map/index.js';
import { Rng } from '../shared/rng.js';
import { ITEMS, FRAGMENTS, itemName } from '../shared/items.js';
import { createMoveState, updateStamina, maxSpeed } from '../shared/movement.js';
import { clamp, dist2D, forwardFromYaw } from '../shared/math.js';
import { World } from './World.js';
import { Enemy, ES } from './ai/Enemy.js';
import { Director } from './ai/Director.js';

const LEVER_WINDOW_SOLO = 15;
const LEVER_WINDOW_COOP = 5;
const RITUAL_RADIUS = 3.4;

class PlayerState {
  constructor(info, spawn, storey, map, lives) {
    this.id = info.id;
    this.name = info.name;
    this.color = info.color;
    this.x = spawn.x;
    this.z = spawn.z;
    this.y = map.heightAt(spawn.x, spawn.z, storey);
    this.storey = storey;
    this.yaw = 0;
    this.pitch = 0;
    this.ms = createMoveState(this.x, this.y, this.z);
    this.crouch = false;
    this.light = false;
    this.battery = BATTERY_MAX;
    this.inv = new Array(INVENTORY_SIZE).fill(null);
    this.sel = 0;
    this.state = 'alive'; // alive | captured | dead | escaped
    this.hidden = null; // prop id of wardrobe
    this.lives = lives;
    this.captureTimer = 0;
    this.freeProgress = 0;
    this.rescueProgress = 0;
    this.rescuedThisTick = false;
    this.hold = null;
    this.noise = 0;
    this.lastInputAt = 0;
    this.moving = false;
    this.sprinting = false;
    this.safeUntil = 0;
    this.connected = true;
    this.stats = { captures: 0, rescues: 0, items: 0 };
  }

  get lightOn() {
    return this.light && this.battery > 0 && !this.hidden && this.state === 'alive';
  }

  freeSlot() {
    return this.inv.findIndex((s) => s === null);
  }

  findItem(type) {
    return this.inv.findIndex((s) => s && s.type === type);
  }
}

/**
 * The authoritative game simulation. Transport-agnostic: it receives client
 * messages via handle() and emits messages through the `send` callback. Runs
 * on the Node server for multiplayer and inside the browser for solo play.
 */
export class GameSession {
  /**
   * @param {object} opts
   * @param {string} opts.mapId
   * @param {number} opts.seed
   * @param {string} [opts.difficulty]
   * @param {{id:string,name:string,color?:string}[]} opts.players
   * @param {(playerId:string, msg:object)=>void} opts.send
   * @param {(result:string, stats:object)=>void} [opts.onEnd]
   */
  constructor({ mapId, seed, difficulty = 'normal', players, send, onEnd = () => {} }) {
    if (!players.length || players.length > MAX_PLAYERS) throw new Error('Invalid player count');
    this.mapId = mapId;
    this.seed = seed >>> 0;
    this.difficulty = DIFFICULTY[difficulty] ? difficulty : 'normal';
    this.diff = DIFFICULTY[this.difficulty];
    this.sendFn = send;
    this.onEnd = onEnd;
    this.map = new MapData(getMapDef(mapId));
    this.nav = new NavGraph(this.map);
    this.rng = new Rng(this.seed);
    this.world = new World(this.map, this.rng);
    this.world.setup();

    this.time = 0;
    this.tickCount = 0;
    this.phase = 'explore'; // explore | ritual | escape | ended
    this.graceUntil = ENEMY.graceTime;
    this.quietTime = 0;
    this.noises = [];
    this.ended = false;
    this.objectiveKey = '';
    this.lastPatchObjective = null;

    const def = this.map.def;
    /** @type {Map<string, PlayerState>} */
    this.players = new Map();
    players.forEach((info, i) => {
      const sp = def.spawn.points[i % def.spawn.points.length];
      const ps = new PlayerState(
        { ...info, color: info.color || PLAYER_COLORS[i % PLAYER_COLORS.length] },
        sp, def.spawn.storey, this.map, this.diff.lives,
      );
      ps.yaw = def.spawn.yaw;
      this.players.set(info.id, ps);
    });

    this.enemy = new Enemy(this, def.enemySpawn);
    this.director = new Director(this);
    this.introDone = false;
  }

  // ================================================================ messaging
  send(id, msg) {
    const p = this.players.get(id);
    if (p && !p.connected) return;
    try {
      this.sendFn(id, msg);
    } catch (err) {
      console.error('[GameSession] send failed', err);
    }
  }

  broadcast(msg) {
    for (const id of this.players.keys()) this.send(id, msg);
  }

  /** Emit a game event. Private kinds (whisper/breath/toast with target) go to one player. */
  emit(ev) {
    const msg = { t: S2C.EVENT, tm: Math.round(this.time * 100) / 100, ...ev };
    const privateKinds = ['whisper', 'breath', 'toast', 'pickup', 'battery', 'observe'];
    if (ev.target && privateKinds.includes(ev.kind)) this.send(ev.target, msg);
    else this.broadcast(msg);
  }

  toast(text, target = null, style = 'info') {
    if (target) this.emit({ kind: 'toast', text, target, style });
    else this.broadcast({ t: S2C.EVENT, kind: 'toast', text, style, tm: this.time });
  }

  start() {
    const players = [...this.players.values()].map((p) => ({ id: p.id, name: p.name, color: p.color }));
    for (const p of this.players.values()) {
      this.send(p.id, {
        t: S2C.GAME_START,
        seed: this.seed,
        mapId: this.mapId,
        difficulty: this.difficulty,
        you: p.id,
        players,
        world: this.world.fullState(),
        spawn: { x: p.x, y: p.y, z: p.z, yaw: p.yaw },
        time: this.time,
        lives: p.lives,
      });
    }
    this.updateObjective(true);
  }

  // ================================================================ queries
  *alivePlayers() {
    for (const p of this.players.values()) if (p.state === 'alive' && p.connected) yield p;
  }

  get aggression() {
    const found = Math.max(this.world.collectedFragments.size, this.world.fragmentsPlaced);
    let a = found;
    if (this.phase === 'ritual') a += 1;
    if (this.phase === 'escape') a = 4;
    return Math.min(4, a);
  }

  recentNoises() {
    return this.noises;
  }

  addNoise(storey, x, z, radius, src) {
    this.noises.push({ storey, x, z, radius, src, time: this.time });
  }

  hiddenIn(propId) {
    for (const p of this.players.values()) if (p.hidden === propId && p.state === 'alive') return p;
    return null;
  }

  bodyInCell(storey, cx, cz) {
    const inCell = (x, z, s, r) =>
      s === storey && x + r > cx && x - r < cx + 1 && z + r > cz && z - r < cz + 1;
    for (const p of this.players.values()) {
      if (p.state === 'alive' && !p.hidden && inCell(p.x, p.z, p.storey, PLAYER_RADIUS)) return true;
    }
    const e = this.enemy;
    return e.visible && inCell(e.x, e.z, e.storey, 0.3);
  }

  inRange(p, storey, x, z, range = INTERACT_RANGE + 0.5) {
    return p.storey === storey && dist2D(p.x, p.z, x, z) <= range;
  }

  // ================================================================ input
  handle(playerId, msg) {
    const p = this.players.get(playerId);
    if (!p || this.ended || !msg || typeof msg.t !== 'string') return;
    try {
      switch (msg.t) {
        case C2S.INPUT: return this.onInput(p, msg);
        case C2S.INTERACT: return this.onInteract(p, String(msg.id ?? ''));
        case C2S.SELECT_SLOT: return this.onSelect(p, msg.slot);
        case C2S.DROP: return this.onDrop(p);
        case C2S.USE_ITEM: return this.onUse(p);
        case C2S.SYMBOL_SUBMIT: return this.onSymbols(p, msg.code);
        case C2S.LEAVE_HIDE: return this.unhide(p);
        case C2S.VOICE_ACTIVITY:
          if (p.state === 'alive' && isNum(msg.level)) p.voiceNoise = clamp(msg.level, 0, 1) * NOISE.voice;
          return;
        default:
          return;
      }
    } catch (err) {
      console.error(`[GameSession] error handling ${msg.t} from ${playerId}`, err);
    }
  }

  onInput(p, m) {
    if (!isNum(m.yaw) || !isNum(m.pitch)) return;
    p.yaw = m.yaw;
    p.pitch = clamp(m.pitch, -1.55, 1.55);
    p.hold = typeof m.hold === 'string' ? m.hold.slice(0, 40) : null;
    p.light = !!m.light;
    const dtIn = clamp(this.time - p.lastInputAt, TICK_DT * 0.5, 0.5);
    p.lastInputAt = this.time;
    if (p.state !== 'alive' || p.hidden) {
      p.noise = 0;
      p.moving = false;
      return;
    }
    if (!isNum(m.x) || !isNum(m.y) || !isNum(m.z)) return;
    p.crouch = !!m.crouch;
    const claimed = dist2D(p.x, p.z, m.x, m.z);
    const sprinting = updateStamina(p.ms, !!m.sprint && claimed > 0.02 && !p.crouch, dtIn);
    const allowed = maxSpeed(sprinting || !!m.sprint, p.crouch) * dtIn * 1.4 + 0.3;
    const newStorey = storeyFromY(m.y + 0.2);
    let ok = claimed <= allowed;
    if (ok && Math.abs(newStorey - p.storey) > 1) ok = false;
    if (ok && this.map.circleBlocked(newStorey, m.x, m.z, PLAYER_RADIUS * 0.8)) ok = false;
    if (ok) {
      const expectY = this.map.heightAt(m.x, m.z, newStorey);
      if (Math.abs(expectY - m.y) > 0.6) ok = false;
    }
    if (ok && claimed > 0.3) {
      // sample along the segment so nobody walks through walls in one packet
      const n = Math.ceil(claimed / 0.25);
      for (let i = 1; i < n && ok; i++) {
        const t = i / n;
        if (this.map.circleBlocked(newStorey, p.x + (m.x - p.x) * t, p.z + (m.z - p.z) * t, 0.08)) ok = false;
      }
    }
    if (!ok) {
      this.send(p.id, { t: S2C.CORRECT, x: p.x, y: p.y, z: p.z, seq: m.seq });
      return;
    }
    const speed = claimed / dtIn;
    p.x = m.x;
    p.y = m.y;
    p.z = m.z;
    p.storey = newStorey;
    p.moving = speed > 0.3;
    p.sprinting = sprinting && speed > 3.4;
    p.noise = !p.moving ? 0 : p.crouch ? NOISE.crouch : speed > 3.4 ? NOISE.sprint : speed > 0.8 ? NOISE.walk : NOISE.crouch;
    if (p.voiceNoise) p.noise = Math.max(p.noise, p.voiceNoise);
  }

  onSelect(p, slot) {
    if (!Number.isInteger(slot)) return;
    p.sel = clamp(slot, 0, INVENTORY_SIZE - 1);
  }

  // ================================================================ interactions
  onInteract(p, id) {
    if (p.state !== 'alive') return;
    if (p.hidden) {
      if (id === p.hidden) this.unhide(p);
      return;
    }
    if (id.startsWith('door_')) return this.interactDoor(p, id);
    if (id.startsWith('item_')) return this.interactItem(p, id);
    if (id.startsWith('player_')) return this.interactPlayer(p, id.slice(7));
    const prop = this.map.propById(id);
    if (!prop) return;
    if (!this.inRange(p, prop.storey, prop.cx, prop.cz, INTERACT_RANGE + 0.9)) return;
    if (prop.hide) return this.hide(p, prop);
    switch (id) {
      case 'fusebox': return this.interactFusebox(p, prop);
      case 'lever_west':
      case 'lever_east': return this.interactLever(p, id, prop);
      case 'chest': return this.interactChest(p);
      case 'altar': return this.interactAltar(p, prop);
      default:
    }
  }

  interactDoor(p, id) {
    const door = this.world.doorById(id);
    if (!door) return;
    if (!this.inRange(p, door.storey, door.x + 0.5, door.z + 0.5)) return;
    const st = this.world.doors[door.index];
    const pos = { x: door.x + 0.5, y: p.y + 1.2, z: door.z + 0.5 };
    if (st.locked) {
      if (door.lock && door.lock.startsWith('key_')) {
        const slot = p.findItem(door.lock);
        if (slot >= 0) {
          p.inv[slot] = null;
          this.world.unlockDoor(door.index);
          this.world.setDoorOpen(door.index, true, this.time);
          this.emit({ kind: 'unlock', id: door.id, ...pos });
          this.emit({ kind: 'door', id: door.id, open: true, by: p.id, ...pos });
          this.addNoise(door.storey, pos.x, pos.z, NOISE.door, p.id);
          this.toast(`${p.name} hat die ${door.name} aufgeschlossen.`);
          return;
        }
      }
      this.emit({ kind: 'door_rattle', id: door.id, ...pos });
      this.addNoise(door.storey, pos.x, pos.z, 4, p.id);
      this.toast(door.exit ? 'Das Portal ist versiegelt. Solange der Fluch besteht, öffnet es sich nicht.' : door.lockedHint, p.id);
      return;
    }
    const open = !st.open;
    if (!open && this.bodyInCell(door.storey, door.x, door.z)) {
      this.toast('Etwas blockiert die Tür.', p.id);
      return;
    }
    if (door.secret && open && st.changedAt === 0) {
      this.emit({ kind: 'secret_open', id: door.id, ...pos });
      this.toast(door.style === 'panel' ? 'Die Vertäfelung gibt nach – dahinter führt eine Treppe hinab!' : 'Das Regal gleitet zur Seite.', null, 'important');
    }
    this.world.setDoorOpen(door.index, open, this.time);
    this.emit({ kind: 'door', id: door.id, open, by: p.id, ...pos });
    this.addNoise(door.storey, pos.x, pos.z, p.crouch ? NOISE.door * 0.5 : NOISE.door, p.id);
  }

  interactItem(p, id) {
    const item = this.world.items.get(id);
    if (!item) return;
    if (!this.inRange(p, item.storey, item.x, item.z)) return;
    const slot = p.inv[p.sel] === null ? p.sel : p.freeSlot();
    if (slot < 0) {
      this.toast('Dein Inventar ist voll. Lege etwas ab [G].', p.id);
      return;
    }
    this.world.removeItem(id);
    p.inv[slot] = { id: item.id, type: item.type };
    p.stats.items++;
    this.emit({ kind: 'pickup', target: p.id, item: item.type });
    if (ITEMS[item.type]?.kind === 'fragment' && !this.world.collectedFragments.has(item.type)) {
      this.world.collectedFragments.add(item.type);
      this.toast(`${p.name} hat ein Siegelfragment gefunden. Etwas im Haus wird unruhig …`, null, 'important');
      this.emit({ kind: 'distant_scream', x: p.x + 20, y: p.y, z: p.z });
    } else if (ITEMS[item.type]?.kind === 'key' || item.type === 'fuse') {
      this.toast(`${itemName(item.type)} aufgenommen.`, p.id);
    }
  }

  interactPlayer(p, targetId) {
    const t = this.players.get(targetId);
    if (!t || t === p || t.state !== 'alive' || t.hidden) return;
    if (!this.inRange(p, t.storey, t.x, t.z, 2.6)) return;
    const item = p.inv[p.sel];
    if (!item) {
      this.toast('Wähle zuerst einen Gegenstand aus, um ihn zu übergeben.', p.id);
      return;
    }
    const slot = t.freeSlot();
    if (slot < 0) {
      this.toast(`${t.name} hat keinen Platz mehr.`, p.id);
      return;
    }
    p.inv[p.sel] = null;
    t.inv[slot] = item;
    this.toast(`Du hast ${t.name} ${itemName(item.type)} gegeben.`, p.id);
    this.toast(`${p.name} hat dir ${itemName(item.type)} gegeben.`, t.id);
    this.emit({ kind: 'pickup', target: t.id, item: item.type });
  }

  hide(p, prop) {
    const occ = this.hiddenIn(prop.id);
    if (occ) {
      this.toast('Hier versteckt sich schon jemand.', p.id);
      return;
    }
    // Did the hunter watch the player slip in?
    const e = this.enemy;
    if (e.state === ES.HUNT && e.targetId === p.id && e.canSee(p) && dist2D(e.x, e.z, p.x, p.z) < 12) {
      e.sawHideProp = prop.id;
    }
    p.hidden = prop.id;
    p.preHide = { x: p.x, y: p.y, z: p.z };
    p.x = prop.cx;
    p.z = prop.cz;
    p.noise = 0;
    this.emit({ kind: 'hide', prop: prop.id, player: p.id, x: prop.cx, y: p.y + 1, z: prop.cz });
    this.addNoise(prop.storey, prop.cx, prop.cz, 3, p.id);
  }

  unhide(p) {
    if (!p.hidden) return;
    const prop = this.map.propById(p.hidden);
    p.hidden = null;
    const dirs = { s: [0, 1], n: [0, -1], e: [1, 0], w: [-1, 0] };
    const [fx, fz] = dirs[prop.face] || [0, 1];
    let x = prop.cx + fx * 0.9, z = prop.cz + fz * 0.9;
    const res = this.map.resolveCircle(prop.storey, x, z, PLAYER_RADIUS);
    if (!this.map.circleBlocked(prop.storey, res.x, res.z)) {
      x = res.x;
      z = res.z;
    } else if (p.preHide) {
      x = p.preHide.x;
      z = p.preHide.z;
    }
    p.x = x;
    p.z = z;
    p.y = this.map.heightAt(x, z, prop.storey);
    p.ms.x = x;
    p.ms.z = z;
    this.send(p.id, { t: S2C.CORRECT, x: p.x, y: p.y, z: p.z, yaw: Math.atan2(-fx, -fz) });
    this.emit({ kind: 'hide', prop: prop.id, player: p.id, out: true, x: prop.cx, y: p.y + 1, z: prop.cz });
  }

  interactFusebox(p, prop) {
    const fb = this.world.objects.fusebox;
    if (fb.fuse) {
      this.toast('Der Sicherungskasten summt leise.', p.id);
      return;
    }
    const slot = p.findItem('fuse');
    if (slot < 0) {
      this.toast('Im Sicherungskasten fehlt eine Sicherung.', p.id);
      return;
    }
    p.inv[slot] = null;
    fb.fuse = true;
    this.world.setPower(true);
    const gate = this.map.doors.find((d) => d.lock === 'power');
    if (gate) {
      this.world.unlockDoor(gate.index);
      this.world.setDoorOpen(gate.index, true, this.time);
      this.emit({ kind: 'door', id: gate.id, open: true, by: 'power', x: gate.x + 0.5, y: -2, z: gate.z + 0.5 });
    }
    this.world.markObjects();
    this.emit({ kind: 'power_on', x: prop.cx, y: prop.storey === 0 ? -1.8 : 1.4, z: prop.cz });
    this.addNoise(prop.storey, prop.cx, prop.cz, NOISE.machine, p.id);
    this.toast('Der Strom ist zurück. Irgendwo im Keller rastet ein Gitter aus.', null, 'important');
  }

  leverWindow() {
    let alive = 0;
    for (const _ of this.alivePlayers()) alive++;
    return alive <= 1 ? LEVER_WINDOW_SOLO : LEVER_WINDOW_COOP;
  }

  interactLever(p, id, prop) {
    const o = this.world.objects;
    const lever = o[id];
    if (o.chest.open) {
      this.toast('Der Hebel ist eingerastet.', p.id);
      return;
    }
    if (lever.down) return;
    lever.down = true;
    lever.pulledAt = this.time;
    this.world.markObjects();
    this.emit({ kind: 'lever', id, x: prop.cx, y: prop.storey * 3.2 - 3.2 + 1.2, z: prop.cz });
    this.addNoise(prop.storey, prop.cx, prop.cz, NOISE.lever, p.id);
    const other = o[id === 'lever_west' ? 'lever_east' : 'lever_west'];
    if (other.down && Math.abs(this.time - other.pulledAt) <= this.leverWindow()) {
      o.chest.open = true;
      const chest = this.map.propById('chest');
      this.world.spawnItem('fragment_b', chest.storey, chest.cx, chest.cz, 0.75);
      this.emit({ kind: 'chest_open', x: chest.cx, y: 4, z: chest.cz });
      this.toast('Ein Mechanismus rastet ein – die Truhe auf dem Dachboden springt auf!', null, 'important');
    } else {
      this.toast(`Der Hebel ist unten … er beginnt bereits zurückzufedern (${Math.round(this.leverWindow())} s).`, p.id);
    }
  }

  interactChest(p) {
    if (this.world.objects.chest.open) return;
    this.toast('Die Truhe ist durch einen Mechanismus verriegelt. Zwei Drahtseile führen zu den Enden des Dachbodens.', p.id);
  }

  interactAltar(p, prop) {
    const a = this.world.objects.altar;
    if (a.ritualDone) return;
    if (a.ritualActive) {
      this.toast('Das Ritual läuft – bleibt im Kreis!', p.id);
      return;
    }
    let placed = 0;
    for (let i = 0; i < p.inv.length; i++) {
      const it = p.inv[i];
      if (it && FRAGMENTS.includes(it.type) && !a.placed.includes(it.type)) {
        a.placed.push(it.type);
        this.world.collectedFragments.add(it.type);
        p.inv[i] = null;
        placed++;
      }
    }
    if (placed) {
      this.world.markObjects();
      this.emit({ kind: 'fragment_placed', count: a.placed.length, x: prop.cx, y: -2.2, z: prop.cz });
      this.addNoise(prop.storey, prop.cx, prop.cz, 10, p.id);
      const left = FRAGMENTS.length - a.placed.length;
      this.toast(
        left ? `Ein Fragment liegt auf dem Altar. Noch ${left}.` : 'Das Siegel ist vollständig. Beginnt das Ritual am Altar!',
        null, 'important',
      );
      return;
    }
    if (!this.world.allFragmentsPlaced) {
      this.toast(`Auf dem Altar fehlen noch ${FRAGMENTS.length - a.placed.length} Siegelfragmente.`, p.id);
      return;
    }
    this.startRitual(p);
  }

  startRitual(p) {
    const a = this.world.objects.altar;
    a.ritualActive = true;
    a.ritualProgress = 0;
    this.phase = 'ritual';
    this.world.markObjects();
    const altar = this.map.propById('altar');
    this.emit({ kind: 'ritual_start', by: p.id, x: altar.cx, y: -2, z: altar.cz });
    this.toast('Das Ritual hat begonnen. Er weiß es. Haltet den Kreis!', null, 'danger');
    this.addNoise(altar.storey, altar.cx, altar.cz, NOISE.ritual, 'ritual');
    const e = this.enemy;
    if (e.state === ES.RETREAT) e.retreatUntil = Math.min(e.retreatUntil, this.time + 3);
  }

  onDrop(p) {
    if (p.state !== 'alive' || p.hidden) return;
    const it = p.inv[p.sel];
    if (!it) return;
    p.inv[p.sel] = null;
    const f = forwardFromYaw(p.yaw);
    let x = p.x + f.x * 0.55, z = p.z + f.z * 0.55;
    if (this.map.circleBlocked(p.storey, x, z, 0.1)) {
      x = p.x;
      z = p.z;
    }
    this.world.placeItem(it.id, it.type, p.storey, x, this.map.heightAt(x, z, p.storey), z);
    this.addNoise(p.storey, x, z, NOISE.drop, p.id);
    this.emit({ kind: 'drop', x, y: p.y, z });
  }

  onUse(p) {
    if (p.state !== 'alive' || p.hidden) return;
    const it = p.inv[p.sel];
    if (!it) return;
    const def = ITEMS[it.type];
    if (def.kind === 'battery') {
      if (p.battery >= BATTERY_MAX - 1) {
        this.toast('Die Taschenlampe ist voll geladen.', p.id);
        return;
      }
      p.battery = Math.min(BATTERY_MAX, p.battery + BATTERY_ITEM_CHARGE);
      p.inv[p.sel] = null;
      this.emit({ kind: 'battery', target: p.id });
      return;
    }
    if (def.kind === 'salt') {
      const e = this.enemy;
      const near = e.visible && e.storey === p.storey && dist2D(e.x, e.z, p.x, p.z) < 5.5 &&
        this.map.lineOfSight(p.storey, p.x, p.z, e.x, e.z) &&
        [ES.HUNT, ES.ATTACK, ES.SEARCH, ES.OBSERVE, ES.PASSIVE].includes(e.state);
      if (!near) {
        this.toast('Das Salz ist kostbar. Streue es, wenn er dir nahe ist.', p.id);
        return;
      }
      p.inv[p.sel] = null;
      e.stun();
      this.addNoise(p.storey, p.x, p.z, NOISE.salt, p.id);
      this.emit({ kind: 'salt', x: p.x, y: p.y + 1, z: p.z, by: p.id });
      this.toast(`${p.name} hat den Hohlen mit Salz zurückgetrieben!`, null, 'important');
      return;
    }
    this.toast(def.kind === 'key' ? 'Benutze den Schlüssel an der passenden Tür [E].' : `${def.name}: Bringe es an den richtigen Ort.`, p.id);
  }

  onSymbols(p, code) {
    if (p.state !== 'alive' || !Array.isArray(code) || code.length !== 3) return;
    const lectern = this.map.propById('lectern');
    if (!this.inRange(p, lectern.storey, lectern.cx, lectern.cz, 3.5)) return;
    const lo = this.world.objects.lectern;
    if (lo.solved || this.time - lo.lastFail < 1.5) return;
    const ok = code.every((c, i) => c === this.world.code[i]);
    if (ok) {
      lo.solved = true;
      this.world.markObjects();
      const shelf = this.map.doors.find((d) => d.lock === 'puzzle_symbols');
      this.world.unlockDoor(shelf.index);
      this.world.setDoorOpen(shelf.index, true, this.time);
      this.emit({ kind: 'secret_open', id: shelf.id, x: shelf.x + 0.5, y: 1.2, z: shelf.z + 0.5 });
      this.emit({ kind: 'door', id: shelf.id, open: true, by: p.id, x: shelf.x + 0.5, y: 1.2, z: shelf.z + 0.5 });
      this.addNoise(shelf.storey, shelf.x + 0.5, shelf.z + 0.5, 9, p.id);
      this.toast('Klick. Irgendwo in der Bibliothek schiebt sich ein Regal zur Seite.', null, 'important');
      this.send(p.id, { t: S2C.EVENT, kind: 'symbols_result', ok: true });
    } else {
      lo.lastFail = this.time;
      this.addNoise(lectern.storey, lectern.cx, lectern.cz, NOISE.lockFail, p.id);
      this.emit({ kind: 'lock_fail', x: lectern.cx, y: 1.2, z: lectern.cz });
      this.send(p.id, { t: S2C.EVENT, kind: 'symbols_result', ok: false });
      this.toast('Falsche Reihenfolge. Ein Glockenton hallt durch das Haus …', p.id, 'danger');
    }
  }

  // ================================================================ capture
  capturePlayer(p, how) {
    if (p.state !== 'alive' || this.time < p.safeUntil) return;
    p.lives--;
    p.stats.captures++;
    p.hidden = null;
    p.hold = null;
    const from = { x: p.x, y: p.y, z: p.z };
    this.emit({ kind: 'capture', target: p.id, how, ...from });
    this.quietTime = 0;
    if (p.lives <= 0) {
      this.killPlayer(p, 'Der Hohle hat dich für immer behalten.');
      return;
    }
    const spot = this.pickCaptureSpot(p);
    p.state = 'captured';
    p.captureTimer = CAPTURE_TIME_LIMIT;
    p.freeProgress = 0;
    p.rescueProgress = 0;
    p.x = spot.x;
    p.z = spot.z;
    p.storey = spot.storey;
    p.y = this.map.heightAt(spot.x, spot.z, spot.storey);
    p.ms.x = p.x;
    p.ms.y = p.y;
    p.ms.z = p.z;
    p.noise = 0;
    this.send(p.id, { t: S2C.CORRECT, x: p.x, y: p.y, z: p.z });
    const room = this.map.roomAt(p.storey, p.x, p.z);
    this.toast(`${p.name} wurde verschleppt! (${room ? room.name : 'irgendwo'}) Befreit ${p.name} [E halten].`, null, 'danger');
  }

  pickCaptureSpot(p) {
    const def = this.map.def;
    const sp = def.spawn.points[0];
    const start = this.nav.nodeAt(def.spawn.storey, sp.x, sp.z);
    const reach = this.nav.reachable(start, (door) => {
      if (!door || door.exit) return Infinity;
      return this.world.doors[door.index].locked ? Infinity : 0;
    });
    const others = [...this.alivePlayers()].filter((q) => q !== p);
    const cands = def.captureSpots.filter((c) => reach.has(this.nav.nodeAt(c.storey, c.x, c.z)) &&
      ![...this.players.values()].some((q) => q.state === 'captured' && dist2D(q.x, q.z, c.x, c.z) < 1 && q.storey === c.storey));
    const pool = cands.length ? cands : def.captureSpots;
    const scored = pool.map((c) => {
      let d = dist2D(c.x, c.z, p.x, p.z) + Math.abs(c.storey - p.storey) * 10;
      for (const q of others) d = Math.min(d, dist2D(c.x, c.z, q.x, q.z) + Math.abs(c.storey - q.storey) * 10);
      return { c, d: d + this.rng.range(0, 6) };
    });
    scored.sort((a, b) => b.d - a.d);
    return scored[0].c;
  }

  killPlayer(p, reason) {
    p.state = 'dead';
    p.hidden = null;
    this.dropAll(p);
    this.emit({ kind: 'death', target: p.id, reason, x: p.x, y: p.y, z: p.z });
    this.toast(`${p.name} ist verloren.`, null, 'danger');
  }

  dropAll(p) {
    p.inv.forEach((it, i) => {
      if (!it) return;
      const a = (i / p.inv.length) * Math.PI * 2;
      let x = p.x + Math.cos(a) * 0.35, z = p.z + Math.sin(a) * 0.35;
      if (this.map.circleBlocked(p.storey, x, z, 0.05)) {
        x = p.x;
        z = p.z;
      }
      this.world.placeItem(it.id, it.type, p.storey, x, this.map.heightAt(x, z, p.storey), z);
      p.inv[i] = null;
    });
  }

  freePlayer(p, by) {
    p.state = 'alive';
    p.captureTimer = 0;
    p.freeProgress = 0;
    p.rescueProgress = 0;
    p.safeUntil = this.time + 4;
    p.ms.stamina = Math.max(p.ms.stamina, 60);
    p.ms.exhausted = false;
    this.emit({ kind: 'freed', target: p.id, by: by ? by.id : null, x: p.x, y: p.y, z: p.z });
    if (by) {
      by.stats.rescues++;
      this.toast(`${by.name} hat ${p.name} befreit!`, null, 'important');
    } else this.toast(`${p.name} hat sich selbst befreit.`, null, 'important');
  }

  /** Remove a disconnected player from the running game. */
  removePlayer(id) {
    const p = this.players.get(id);
    if (!p) return;
    if (p.state === 'alive' || p.state === 'captured') this.dropAll(p);
    p.connected = false;
    p.state = p.state === 'escaped' ? 'escaped' : 'dead';
    p.hidden = null;
    this.toast(`${p.name} hat die Verbindung verloren.`);
    this.emit({ kind: 'left', target: p.id });
    if (![...this.players.values()].some((q) => q.connected)) this.end('abandoned');
  }

  // ================================================================ tick
  tick(dt = TICK_DT) {
    if (this.ended) return;
    this.time += dt;
    this.tickCount++;

    if (!this.introDone && this.time > 2.5) {
      this.introDone = true;
      const ex = this.map.doors.find((d) => d.exit);
      this.emit({ kind: 'intro_slam', x: ex.x + 1, y: 1.5, z: ex.z + 0.5 });
    }

    this.updatePlayers(dt);
    this.director.update(dt);
    this.enemy.update(dt);
    if (this.enemy.state === ES.HUNT) this.quietTime = 0;
    else this.quietTime += dt;
    this.updatePuzzles(dt);

    this.noises = this.noises.filter((n) => this.time - n.time < 0.35);

    this.checkEnd();
    this.updateObjective();

    const patch = this.world.takePatch();
    if (patch) this.broadcast({ t: S2C.PATCH, ...patch });
    this.sendSnapshots();
  }

  updatePlayers(dt) {
    const solo = [...this.players.values()].filter((p) => p.connected && p.state !== 'dead' && p.state !== 'escaped').length <= 1;
    for (const p of this.players.values()) p.rescuedThisTick = false;
    for (const p of this.players.values()) {
      if (!p.connected) continue;
      if (p.state === 'alive') {
        if (p.lightOn) p.battery = Math.max(0, p.battery - BATTERY_DRAIN * this.diff.batteryDrain * dt);
        if (this.time - p.lastInputAt > 0.3) {
          p.noise = 0;
          p.moving = false;
          // regenerate stamina even when no input arrives (e.g. standing still)
          updateStamina(p.ms, false, dt);
        }
        if (p.voiceNoise) p.voiceNoise = Math.max(0, p.voiceNoise - dt * 20);
        // rescue a teammate by holding E
        if (p.hold && p.hold.startsWith('player_') && !p.hidden) {
          const t = this.players.get(p.hold.slice(7));
          if (t && t.state === 'captured' && t.storey === p.storey && dist2D(t.x, t.z, p.x, p.z) < 2.2) {
            t.rescueProgress += dt;
            t.rescuedThisTick = true;
            if (t.rescueProgress >= RESCUE_TIME) this.freePlayer(t, p);
          }
        }
        // escape through the opened portal
        if (this.phase === 'escape' && p.storey === this.map.def.exit.storey) {
          const cx = Math.floor(p.x), cz = Math.floor(p.z);
          if (this.map.def.exit.cells.some(([x, z]) => x === cx && z === cz) || p.z > this.map.D - 0.6) {
            p.state = 'escaped';
            this.emit({ kind: 'escaped', target: p.id });
            this.toast(`${p.name} ist entkommen!`, null, 'important');
          }
        }
      } else if (p.state === 'captured') {
        p.captureTimer -= dt;
        if (p.hold === 'self') {
          p.freeProgress += dt;
          const need = solo ? SELF_FREE_TIME_SOLO : SELF_FREE_TIME_COOP;
          if (p.freeProgress >= need) this.freePlayer(p, null);
        }
        if (p.state === 'captured' && p.captureTimer <= 0) this.killPlayer(p, 'Niemand kam rechtzeitig.');
      }
    }
    // rescue progress fades when nobody keeps holding E
    for (const p of this.players.values()) {
      if (p.state === 'captured' && !p.rescuedThisTick) p.rescueProgress = Math.max(0, p.rescueProgress - dt * 0.5);
    }
  }

  updatePuzzles(dt) {
    const o = this.world.objects;
    // Levers spring back if not solved in time
    const win = this.leverWindow();
    for (const id of ['lever_west', 'lever_east']) {
      const l = o[id];
      if (l.down && !o.chest.open && this.time - l.pulledAt > win) {
        l.down = false;
        this.world.markObjects();
        const prop = this.map.propById(id);
        this.emit({ kind: 'lever_reset', id, x: prop.cx, y: 4.4, z: prop.cz });
      }
    }
    // Lamps returning after a "lights out" event
    for (const l of this.world.lamps) {
      if (l.outUntil > 0 && this.time >= l.outUntil) {
        l.outUntil = 0;
        this.world.dirty.lamps.add(l.id);
      }
    }
    // Ritual progress while someone holds the circle
    const a = o.altar;
    if (a.ritualActive && !a.ritualDone) {
      const altar = this.map.propById('altar');
      let inside = 0;
      for (const p of this.alivePlayers()) {
        if (p.storey === altar.storey && dist2D(p.x, p.z, altar.cx, altar.cz) < RITUAL_RADIUS) inside++;
      }
      if (inside) {
        // more people in the circle speed it up slightly
        a.ritualProgress += (dt / this.diff.ritualTime) * (1 + (inside - 1) * 0.15);
        if (Math.floor(a.ritualProgress * 20) !== Math.floor((a.ritualProgress - dt / this.diff.ritualTime) * 20)) this.world.markObjects();
      }
      if (a.ritualProgress >= 1) this.completeRitual();
    }
  }

  completeRitual() {
    const a = this.world.objects.altar;
    a.ritualProgress = 1;
    a.ritualActive = false;
    a.ritualDone = true;
    this.phase = 'escape';
    this.world.markObjects();
    for (const d of this.map.doors) {
      if (d.exit) {
        this.world.unlockDoor(d.index);
        this.world.setDoorOpen(d.index, true, this.time);
      }
    }
    const altar = this.map.propById('altar');
    this.emit({ kind: 'curse_broken', x: altar.cx, y: -2, z: altar.cz });
    this.toast('Das Siegel ist erneuert! Das Portal ist offen – FLIEHT!', null, 'danger');
    const e = this.enemy;
    if (e.state === ES.RETREAT) e.retreatUntil = Math.min(e.retreatUntil, this.time + 2);
  }

  checkEnd() {
    let alive = 0, captured = 0, escaped = 0;
    for (const p of this.players.values()) {
      if (!p.connected) {
        if (p.state === 'escaped') escaped++;
        continue;
      }
      if (p.state === 'alive') alive++;
      else if (p.state === 'captured') captured++;
      else if (p.state === 'escaped') escaped++;
    }
    if (alive === 0 && captured === 0) this.end(escaped > 0 ? 'victory' : 'defeat');
  }

  end(result) {
    if (this.ended) return;
    this.ended = true;
    this.phase = 'ended';
    const stats = {
      result,
      time: Math.round(this.time),
      fragments: this.world.fragmentsPlaced,
      ritualDone: this.world.objects.altar.ritualDone,
      enemy: this.enemy.stats,
      players: [...this.players.values()].map((p) => ({
        id: p.id, name: p.name, color: p.color, state: p.state, ...p.stats,
      })),
    };
    this.broadcast({ t: S2C.GAME_END, result, stats });
    this.onEnd(result, stats);
  }

  // ================================================================ objective
  computeObjective() {
    const w = this.world;
    const a = w.objects.altar;
    const lines = [];
    if (this.phase === 'explore') {
      const found = Math.max(w.collectedFragments.size, a.placed.length);
      lines.push({ text: `Findet die Siegelfragmente (${found}/3)`, done: found >= 3 });
      lines.push({ text: `Legt sie auf den Altar im Keller (${a.placed.length}/3)`, done: a.placed.length >= 3 });
      if (a.placed.length >= 3) lines.push({ text: 'Beginnt das Ritual am Altar', done: false });
    } else if (this.phase === 'ritual') {
      lines.push({ text: `Haltet den Ritualkreis (${Math.floor(a.ritualProgress * 100)} %)`, done: false });
      lines.push({ text: 'Überlebt, bis das Siegel erneuert ist', done: false });
    } else if (this.phase === 'escape') {
      lines.push({ text: 'Flieht durch das Hauptportal!', done: false });
    }
    return { phase: this.phase, lines };
  }

  updateObjective(force = false) {
    const obj = this.computeObjective();
    const key = JSON.stringify(obj);
    if (!force && key === this.objectiveKey) return;
    this.objectiveKey = key;
    this.broadcast({ t: S2C.PATCH, objective: obj });
  }

  // ================================================================ snapshots
  sendSnapshots() {
    const r2 = (v) => Math.round(v * 100) / 100;
    const plist = [];
    for (const p of this.players.values()) {
      if (!p.connected) continue;
      const flags =
        (p.crouch ? 1 : 0) | (p.lightOn ? 2 : 0) | (p.moving ? 4 : 0) | (p.sprinting ? 8 : 0) |
        (p.state === 'captured' ? 16 : 0) | (p.hidden ? 32 : 0) | (p.state === 'dead' ? 64 : 0) |
        (p.state === 'escaped' ? 128 : 0);
      plist.push([p.id, r2(p.x), r2(p.y), r2(p.z), r2(p.yaw), r2(p.pitch), flags,
        p.state === 'captured' ? Math.round((p.rescueProgress / RESCUE_TIME) * 100) / 100 : 0]);
    }
    const enemy = this.enemy.snapshot();
    const solo = [...this.players.values()].filter((p) => p.connected && p.state !== 'dead' && p.state !== 'escaped').length <= 1;
    for (const p of this.players.values()) {
      if (!p.connected) continue;
      this.send(p.id, {
        t: S2C.SNAPSHOT,
        k: this.tickCount,
        tm: r2(this.time),
        p: plist,
        e: enemy,
        me: {
          st: Math.round(p.ms.stamina),
          ex: p.ms.exhausted ? 1 : 0,
          bat: Math.round(p.battery * 10) / 10,
          inv: p.inv.map((s) => (s ? s.type : null)),
          sel: p.sel,
          state: p.state,
          lives: p.lives,
          cap: Math.max(0, Math.round(p.captureTimer)),
          fp: p.state === 'captured' ? r2(p.freeProgress / (solo ? SELF_FREE_TIME_SOLO : SELF_FREE_TIME_COOP)) : 0,
          rp: r2(p.rescueProgress / RESCUE_TIME),
          hid: p.hidden,
        },
      });
    }
  }
}
