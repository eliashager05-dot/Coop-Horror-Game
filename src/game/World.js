import { FRAGMENTS } from '../shared/items.js';
import { SYMBOLS, SYMBOL_NAMES, SYMBOL_ARTICLES, ORDINALS } from '../shared/symbols.js';
import { floorY } from '../shared/constants.js';

/**
 * Authoritative, synchronisable world state: doors, items, notes, lamps and
 * puzzle objects. Changes are tracked in dirty sets and shipped to clients as
 * compact patches (see takePatch()).
 */
export class World {
  /**
   * @param {import('../shared/map/MapData.js').MapData} map
   * @param {import('../shared/rng.js').Rng} rng
   */
  constructor(map, rng) {
    this.map = map;
    this.def = map.def;
    this.rng = rng;
    this.nextItemId = 1;

    /** doors[i] = { open, locked } mirrors map.doors[i] */
    this.doors = map.doors.map((d) => ({ open: false, locked: !!d.lock, changedAt: 0 }));
    /** @type {Map<string, {id:string,type:string,storey:number,x:number,y:number,z:number}>} */
    this.items = new Map();
    this.notes = [];
    this.lamps = this.def.lamps.map((l, i) => ({
      id: i,
      ...l,
      powered: l.powered !== false,
      broken: false,
      outUntil: 0,
    }));
    this.objects = {
      lectern: { solved: false, lastFail: -10 },
      fusebox: { fuse: false },
      lever_west: { down: false, pulledAt: -100 },
      lever_east: { down: false, pulledAt: -100 },
      chest: { open: false },
      altar: { placed: [], ritualActive: false, ritualProgress: 0, ritualDone: false },
    };
    this.code = [];
    this.collectedFragments = new Set();

    this.dirty = { doors: new Set(), items: new Set(), lamps: new Set(), notes: false, objects: false };
  }

  // ---------------------------------------------------------------- setup
  /** Randomise item/note placement while guaranteeing solvability. */
  setup() {
    const rng = this.rng;
    const def = this.def;
    const free = def.itemSpots.map((s, i) => ({ ...s, i }));
    const used = new Set();
    const take = (areas) => {
      const cands = free.filter((s) => !used.has(s.i) && areas.includes(s.area));
      if (!cands.length) return null;
      const s = rng.pick(cands);
      used.add(s.i);
      return s;
    };

    // Key items in dependency order (rules only reference areas unlocked earlier)
    for (const type of ['key_library', 'key_cellar', 'key_attic', 'fuse']) {
      const spot = take(def.itemRules[type]);
      if (!spot) throw new Error(`No spot for ${type}`);
      this.spawnItem(type, spot.storey, spot.x, spot.z, spot.h);
    }

    // Combination code + three clue notes in distinct areas when possible
    this.code = rng.shuffle(SYMBOLS).slice(0, 3);
    const areas = rng.shuffle(def.itemRules.symbolNote);
    for (let k = 0; k < 3; k++) {
      const spot = take([areas[k % areas.length]]) || take(def.itemRules.symbolNote);
      if (!spot) throw new Error('No spot for symbol note');
      const sym = this.code[k];
      this.notes.push({
        id: `note_sym_${k}`,
        storey: spot.storey,
        x: spot.x,
        y: floorY(spot.storey) + spot.h,
        z: spot.z,
        title: 'Zerrissene Tagebuchseite',
        text:
          `… das ${ORDINALS[k]} Zeichen ist ${SYMBOL_ARTICLES[sym]} ${SYMBOL_NAMES[sym]}. ` +
          'Vergiss die Reihenfolge nicht, sonst hört er dich …',
        symbol: sym,
        ordinal: k,
      });
    }

    for (const n of def.fixedNotes) {
      this.notes.push({ id: n.id, storey: n.storey, x: n.x, y: floorY(n.storey) + n.h, z: n.z, title: n.title, text: n.text });
    }

    for (const f of def.fixedItems) this.spawnItem(f.type, f.storey, f.x, f.z, f.h);

    for (const [type, count] of Object.entries(def.extraItems)) {
      for (let k = 0; k < count; k++) {
        const spot = take(def.itemRules[type]);
        if (!spot) break;
        this.spawnItem(type, spot.storey, spot.x, spot.z, spot.h);
      }
    }

    // Some lamps are broken this run – each run feels different
    for (const l of this.lamps) {
      if (l.type !== 'ritual' && l.room !== 'eingangshalle' && rng.chance(0.18)) l.broken = true;
    }
  }

  spawnItem(type, storey, x, z, h = 0) {
    const id = `item_${this.nextItemId++}`;
    const item = { id, type, storey, x, y: floorY(storey) + h, z };
    this.items.set(id, item);
    this.dirty.items.add(id);
    return item;
  }

  removeItem(id) {
    const item = this.items.get(id);
    if (!item) return null;
    this.items.delete(id);
    this.dirty.items.add(id);
    return item;
  }

  /** Put an existing item (from an inventory) back into the world. */
  placeItem(id, type, storey, x, y, z) {
    const item = { id, type, storey, x, y, z };
    this.items.set(id, item);
    this.dirty.items.add(id);
    return item;
  }

  // ---------------------------------------------------------------- doors
  setDoorOpen(index, open, time = 0) {
    const d = this.doors[index];
    if (d.open === open) return false;
    d.open = open;
    d.changedAt = time;
    this.map.setDoorOpen(index, open);
    this.dirty.doors.add(index);
    return true;
  }

  unlockDoor(index) {
    const d = this.doors[index];
    if (!d.locked) return;
    d.locked = false;
    this.dirty.doors.add(index);
  }

  doorById(id) {
    const door = this.map.doors.find((d) => d.id === id);
    return door || null;
  }

  // ---------------------------------------------------------------- lamps
  setPower(on) {
    for (const l of this.lamps) {
      if (l.storey === 0 && l.type === 'bulb') {
        l.powered = on;
        this.dirty.lamps.add(l.id);
      }
    }
  }

  lampOn(l, time) {
    return l.powered && !l.broken && time >= l.outUntil;
  }

  /** Is any lamp in the given room currently lit? */
  roomLit(roomId, time) {
    for (const l of this.lamps) if (l.room === roomId && l.type !== 'candle' && this.lampOn(l, time)) return true;
    return false;
  }

  lampsOut(roomId, until) {
    for (const l of this.lamps) {
      if (l.room === roomId) {
        l.outUntil = until;
        this.dirty.lamps.add(l.id);
      }
    }
  }

  // ---------------------------------------------------------------- serialisation
  serializeDoor(i) {
    const d = this.doors[i];
    return [d.open ? 1 : 0, d.locked ? 1 : 0];
  }

  serializeLamp(l) {
    return { on: l.powered && !l.broken ? 1 : 0, out: l.outUntil };
  }

  serializeObjects() {
    const o = this.objects;
    return {
      lectern: { solved: o.lectern.solved },
      fusebox: { fuse: o.fusebox.fuse },
      lever_west: { down: o.lever_west.down },
      lever_east: { down: o.lever_east.down },
      chest: { open: o.chest.open },
      altar: {
        placed: o.altar.placed.slice(),
        ritualActive: o.altar.ritualActive,
        ritualProgress: o.altar.ritualProgress,
        ritualDone: o.altar.ritualDone,
      },
    };
  }

  fullState() {
    const doors = {};
    this.doors.forEach((_, i) => (doors[i] = this.serializeDoor(i)));
    const lamps = {};
    this.lamps.forEach((l) => (lamps[l.id] = this.serializeLamp(l)));
    return {
      doors,
      items: Object.fromEntries([...this.items.values()].map((it) => [it.id, it])),
      notes: this.notes,
      lamps,
      objects: this.serializeObjects(),
    };
  }

  /** Collect and clear pending changes. Returns null when nothing changed. */
  takePatch() {
    const dt = this.dirty;
    if (!dt.doors.size && !dt.items.size && !dt.lamps.size && !dt.objects && !dt.notes) return null;
    const patch = {};
    if (dt.doors.size) {
      patch.doors = {};
      for (const i of dt.doors) patch.doors[i] = this.serializeDoor(i);
    }
    if (dt.items.size) {
      patch.items = {};
      for (const id of dt.items) patch.items[id] = this.items.get(id) ?? null;
    }
    if (dt.lamps.size) {
      patch.lamps = {};
      for (const id of dt.lamps) patch.lamps[id] = this.serializeLamp(this.lamps[id]);
    }
    if (dt.objects) patch.objects = this.serializeObjects();
    dt.doors.clear();
    dt.items.clear();
    dt.lamps.clear();
    dt.objects = false;
    dt.notes = false;
    return patch;
  }

  markObjects() {
    this.dirty.objects = true;
  }

  get fragmentsPlaced() {
    return this.objects.altar.placed.length;
  }

  get allFragmentsPlaced() {
    return FRAGMENTS.every((f) => this.objects.altar.placed.includes(f));
  }
}
