import { CELL, floorY, storeyFromY, PLAYER_RADIUS } from '../constants.js';
import { clamp } from '../math.js';

/**
 * Furniture definitions. block = cells become impassable, tall = blocks line
 * of sight, h = approximate height (used for item placement / rendering).
 */
export const PROP_DEFS = {
  bookshelf: { block: true, tall: true, h: 2.4 },
  lectern: { block: true, tall: false, h: 1.1 },
  table: { block: true, tall: false, h: 0.8 },
  armchair: { block: true, tall: false, h: 1.0 },
  clock: { block: true, tall: true, h: 2.2 },
  pedestal: { block: true, tall: false, h: 1.0 },
  crate: { block: true, tall: false, h: 1.0 },
  candles: { block: false, tall: false, h: 0.3 },
  shelf: { block: true, tall: true, h: 2.0 },
  barrel: { block: true, tall: false, h: 1.0 },
  bench: { block: true, tall: false, h: 0.5 },
  sidetable: { block: true, tall: false, h: 0.8 },
  counter: { block: true, tall: false, h: 0.95 },
  stove: { block: true, tall: false, h: 1.0 },
  cupboard: { block: true, tall: true, h: 2.1 },
  fireplace: { block: true, tall: false, h: 1.4 },
  sofa: { block: true, tall: false, h: 0.9 },
  coffeetable: { block: true, tall: false, h: 0.5 },
  rockingchair: { block: true, tall: false, h: 1.1 },
  piano: { block: true, tall: false, h: 1.15 },
  wardrobe: { block: true, tall: true, h: 2.2 },
  bed: { block: true, tall: false, h: 0.55 },
  dresser: { block: true, tall: false, h: 0.85 },
  mirror: { block: false, tall: false, h: 1.8 },
  statue: { block: true, tall: true, h: 2.0 },
  desk: { block: true, tall: false, h: 0.8 },
  cradle: { block: true, tall: false, h: 0.7 },
  winerack: { block: true, tall: true, h: 2.2 },
  boiler: { block: true, tall: true, h: 2.3 },
  fusebox: { block: false, tall: false, h: 1.4 },
  altar: { block: true, tall: false, h: 1.0 },
  sarcophagus: { block: true, tall: false, h: 0.9 },
  pillar: { block: true, tall: true, h: 3.2 },
  chest: { block: true, tall: false, h: 0.7 },
  sheet: { block: true, tall: false, h: 1.2 },
  lever: { block: false, tall: false, h: 1.2 },
  mannequin: { block: true, tall: true, h: 1.8 },
  crib: { block: true, tall: false, h: 0.9 },
  rockinghorse: { block: true, tall: false, h: 0.8 },
  smallbed: { block: true, tall: false, h: 0.5 },
};

// Cell kinds in the parsed grid
export const C_VOID = 0;
export const C_FLOOR = 1;
export const C_WALL = 2;
export const C_DOOR = 3;
export const C_STAIR = 4;
export const C_EXIT = 5;

const FACE_YAW = { s: Math.PI, n: 0, e: -Math.PI / 2, w: Math.PI / 2 };

/**
 * Parsed, query-able representation of a map definition. Holds the static
 * grid plus the *dynamic* door-open flags, so the same collision code works on
 * server (authoritative) and client (prediction).
 */
export class MapData {
  /** @param {any} def map definition (see maps/mansion.js) */
  constructor(def) {
    this.def = def;
    this.id = def.id;
    this.name = def.name;
    this.W = def.width;
    this.D = def.depth;
    this.storeyCount = def.storeys.length;
    const N = this.W * this.D;

    /** @type {Uint8Array[]} cell kind per storey */
    this.kind = [];
    /** @type {Uint8Array[]} 1 = blocked by furniture */
    this.propBlock = [];
    /** @type {Uint8Array[]} 1 = blocks sight (tall furniture) */
    this.propTall = [];
    /** @type {Int16Array[]} door index or -1 */
    this.doorIndex = [];
    /** @type {Int16Array[]} room index or -1 */
    this.roomIndex = [];
    /** doors: dynamic open flag lives in `doorOpen` */
    this.doors = [];
    this.doorOpen = [];
    this.stairs = def.stairs.map((s) => ({ ...s }));
    this.stairIndex = new Int16Array(N).fill(-1);
    this.rooms = def.rooms.map((r, i) => ({ ...r, index: i, cells: [] }));
    this.props = [];

    for (let s = 0; s < this.storeyCount; s++) {
      const rows = def.storeys[s].rows;
      if (rows.length !== this.D) throw new Error(`Map ${def.id}: storey ${s} has ${rows.length} rows, expected ${this.D}`);
      const kind = new Uint8Array(N);
      const di = new Int16Array(N).fill(-1);
      for (let z = 0; z < this.D; z++) {
        const row = rows[z];
        if (row.length !== this.W) throw new Error(`Map ${def.id}: storey ${s} row ${z} has length ${row.length}`);
        for (let x = 0; x < this.W; x++) {
          const ch = row[x];
          const i = z * this.W + x;
          if (ch === '#') kind[i] = C_WALL;
          else if (ch === '.') kind[i] = C_FLOOR;
          else if (ch === 'S') kind[i] = C_STAIR;
          else if (ch === ' ') kind[i] = C_VOID;
          else if (ch === 'D' || ch === 'E' || (ch >= '1' && ch <= '9')) {
            kind[i] = ch === 'E' ? C_EXIT : C_DOOR;
            const cfg = ch === 'D' ? {} : ch === 'E' ? { name: 'Hauptportal', lock: 'curse', style: 'portal' } : def.specialDoors?.[s]?.[ch];
            if (!cfg) throw new Error(`Map ${def.id}: no config for door '${ch}' on storey ${s}`);
            const door = {
              index: this.doors.length,
              id: `door_${s}_${x}_${z}`,
              storey: s,
              x,
              z,
              char: ch,
              exit: ch === 'E',
              name: cfg.name ?? 'Tür',
              lock: cfg.lock ?? null,
              lockedHint: cfg.lockedHint ?? 'Verschlossen.',
              style: cfg.style ?? 'door',
              secret: !!cfg.secret,
              orient: 'ns',
            };
            di[i] = door.index;
            this.doors.push(door);
            this.doorOpen.push(0);
          } else throw new Error(`Map ${def.id}: unknown char '${ch}' at storey ${s} (${x},${z})`);
        }
      }
      this.kind.push(kind);
      this.doorIndex.push(di);
      this.propBlock.push(new Uint8Array(N));
      this.propTall.push(new Uint8Array(N));
      this.roomIndex.push(new Int16Array(N).fill(-1));
    }

    // Door orientation: walls left/right (x±1) -> passage runs along z ('ns').
    for (const d of this.doors) {
      const wl = this.isSolidKind(d.storey, d.x - 1, d.z);
      const wr = this.isSolidKind(d.storey, d.x + 1, d.z);
      d.orient = wl && wr ? 'ns' : 'ew';
      if (d.exit) d.orient = 'ns';
    }

    // Stairs
    this.stairs.forEach((st, i) => {
      for (let z = st.z0; z <= st.z1; z++)
        for (let x = st.x0; x <= st.x1; x++) this.stairIndex[z * this.W + x] = i;
      st.index = i;
    });

    // Rooms
    this.rooms.forEach((room) => {
      for (const [x0, z0, x1, z1] of room.rects)
        for (let z = z0; z <= z1; z++)
          for (let x = x0; x <= x1; x++) {
            this.roomIndex[room.storey][z * this.W + x] = room.index;
            room.cells.push([x, z]);
          }
    });

    // Props
    (def.props || []).forEach((p, i) => {
      const pdef = PROP_DEFS[p.type];
      if (!pdef) throw new Error(`Map ${def.id}: unknown prop type ${p.type}`);
      const block = p.block ?? pdef.block;
      const prop = {
        ...p,
        index: i,
        id: p.id ?? `prop_${i}`,
        block,
        tall: pdef.tall,
        h: pdef.h,
        cx: p.x + p.w / 2,
        cz: p.z + p.d / 2,
        yaw: FACE_YAW[p.face] ?? 0,
      };
      this.props.push(prop);
      if (block) {
        for (let z = p.z; z < p.z + p.d; z++)
          for (let x = p.x; x < p.x + p.w; x++) {
            const k = this.kindAt(p.storey, x, z);
            if (k !== C_FLOOR) throw new Error(`Map ${def.id}: prop ${p.type} #${i} overlaps non-floor cell (${x},${z})`);
            this.propBlock[p.storey][z * this.W + x] = 1;
            if (pdef.tall) this.propTall[p.storey][z * this.W + x] = 1;
          }
      }
    });
  }

  inBounds(x, z) {
    return x >= 0 && z >= 0 && x < this.W && z < this.D;
  }

  kindAt(storey, x, z) {
    if (storey < 0 || storey >= this.storeyCount || !this.inBounds(x, z)) return C_VOID;
    return this.kind[storey][z * this.W + x];
  }

  isSolidKind(storey, x, z) {
    const k = this.kindAt(storey, x, z);
    return k === C_WALL || k === C_VOID;
  }

  doorAt(storey, x, z) {
    if (!this.inBounds(x, z) || storey < 0 || storey >= this.storeyCount) return null;
    const i = this.doorIndex[storey][z * this.W + x];
    return i >= 0 ? this.doors[i] : null;
  }

  stairAt(x, z) {
    if (!this.inBounds(x, z)) return null;
    const i = this.stairIndex[z * this.W + x];
    return i >= 0 ? this.stairs[i] : null;
  }

  roomAt(storey, x, z) {
    const cx = Math.floor(x / CELL);
    const cz = Math.floor(z / CELL);
    if (!this.inBounds(cx, cz) || storey < 0 || storey >= this.storeyCount) return null;
    const i = this.roomIndex[storey][cz * this.W + cx];
    return i >= 0 ? this.rooms[i] : null;
  }

  setDoorOpen(index, open) {
    this.doorOpen[index] = open ? 1 : 0;
  }

  /** Whether a cell blocks movement of a body (players). */
  cellBlocked(storey, cx, cz) {
    const k = this.kindAt(storey, cx, cz);
    if (k === C_WALL || k === C_VOID) return true;
    const i = cz * this.W + cx;
    if (k === C_DOOR || k === C_EXIT) return !this.doorOpen[this.doorIndex[storey][i]];
    return this.propBlock[storey][i] === 1;
  }

  /** Whether a cell blocks line of sight. */
  cellOpaque(storey, cx, cz) {
    const k = this.kindAt(storey, cx, cz);
    if (k === C_WALL || k === C_VOID) return true;
    const i = cz * this.W + cx;
    if (k === C_DOOR || k === C_EXIT) return !this.doorOpen[this.doorIndex[storey][i]];
    return this.propTall[storey][i] === 1;
  }

  /** Stair parameter t in [0,1] from low edge to high edge. */
  stairT(st, x, z) {
    // All stairs run along z (validated by tests).
    const lowEdge = st.lowSide === 'min' ? st.z0 : st.z1 + 1;
    const highEdge = st.lowSide === 'min' ? st.z1 + 1 : st.z0;
    return clamp((z - lowEdge) / (highEdge - lowEdge), 0, 1);
  }

  /** Floor height at a position, given the storey the body is currently on. */
  heightAt(x, z, storey) {
    const st = this.stairAt(Math.floor(x), Math.floor(z));
    if (st && (storey === st.lower || storey === st.upper)) {
      const t = this.stairT(st, x, z);
      return floorY(st.lower) + t * (floorY(st.upper) - floorY(st.lower));
    }
    return floorY(storey);
  }

  /** True if a circle at (x,z) on `storey` overlaps a blocked cell. */
  circleBlocked(storey, x, z, r = PLAYER_RADIUS) {
    const x0 = Math.floor(x - r), x1 = Math.floor(x + r);
    const z0 = Math.floor(z - r), z1 = Math.floor(z + r);
    for (let cz = z0; cz <= z1; cz++)
      for (let cx = x0; cx <= x1; cx++) {
        if (!this.cellBlocked(storey, cx, cz)) continue;
        const px = clamp(x, cx, cx + 1), pz = clamp(z, cz, cz + 1);
        const dx = x - px, dz = z - pz;
        if (dx * dx + dz * dz < r * r - 1e-6) return true;
      }
    return false;
  }

  /** Push a circle out of blocked cells. Returns corrected {x,z}. */
  resolveCircle(storey, x, z, r = PLAYER_RADIUS) {
    for (let iter = 0; iter < 3; iter++) {
      let moved = false;
      const x0 = Math.floor(x - r), x1 = Math.floor(x + r);
      const z0 = Math.floor(z - r), z1 = Math.floor(z + r);
      for (let cz = z0; cz <= z1; cz++)
        for (let cx = x0; cx <= x1; cx++) {
          if (!this.cellBlocked(storey, cx, cz)) continue;
          const px = clamp(x, cx, cx + 1), pz = clamp(z, cz, cz + 1);
          let dx = x - px, dz = z - pz;
          const d2 = dx * dx + dz * dz;
          if (d2 >= r * r) continue;
          if (d2 > 1e-9) {
            const d = Math.sqrt(d2);
            x += (dx / d) * (r - d);
            z += (dz / d) * (r - d);
          } else {
            // centre inside the cell: push out along the smallest penetration
            const pen = [
              [x - cx + r, -1, 0],
              [cx + 1 - x + r, 1, 0],
              [z - cz + r, 0, -1],
              [cz + 1 - z + r, 0, 1],
            ].sort((a, b) => a[0] - b[0])[0];
            x += pen[1] * pen[0];
            z += pen[2] * pen[0];
          }
          moved = true;
        }
      if (!moved) break;
    }
    return { x, z };
  }

  /**
   * Move a body with collision and sliding. Handles stairs by updating y.
   * @returns {{x:number,y:number,z:number}}
   */
  moveBody(pos, dx, dz, r = PLAYER_RADIUS) {
    let { x, y, z } = pos;
    const len = Math.hypot(dx, dz);
    const steps = Math.max(1, Math.ceil(len / 0.2));
    const sx = dx / steps, sz = dz / steps;
    for (let i = 0; i < steps; i++) {
      const storey = storeyFromY(y);
      const res = this.resolveCircle(storey, x + sx, z + sz, r);
      x = res.x;
      z = res.z;
      y = this.heightAt(x, z, storey);
    }
    return { x, y, z };
  }

  /**
   * Grid line of sight (Amanatides & Woo DDA) on one storey. Start and end
   * cells are ignored so bodies standing in doorways still see/are seen.
   */
  lineOfSight(storey, ax, az, bx, bz) {
    let cx = Math.floor(ax), cz = Math.floor(az);
    const ex = Math.floor(bx), ez = Math.floor(bz);
    const dx = bx - ax, dz = bz - az;
    const stepX = dx > 0 ? 1 : -1, stepZ = dz > 0 ? 1 : -1;
    const tDeltaX = dx !== 0 ? Math.abs(1 / dx) : Infinity;
    const tDeltaZ = dz !== 0 ? Math.abs(1 / dz) : Infinity;
    let tMaxX = dx !== 0 ? (dx > 0 ? cx + 1 - ax : ax - cx) * tDeltaX : Infinity;
    let tMaxZ = dz !== 0 ? (dz > 0 ? cz + 1 - az : az - cz) * tDeltaZ : Infinity;
    let guard = 0;
    while ((cx !== ex || cz !== ez) && guard++ < 256) {
      if (tMaxX < tMaxZ) {
        tMaxX += tDeltaX;
        cx += stepX;
      } else {
        tMaxZ += tDeltaZ;
        cz += stepZ;
      }
      if (cx === ex && cz === ez) break;
      if (this.cellOpaque(storey, cx, cz)) return false;
    }
    return true;
  }

  /** Centre of a cell in world coordinates. */
  cellCenter(x, z) {
    return { x: (x + 0.5) * CELL, z: (z + 0.5) * CELL };
  }

  /** Is the cell free floor (used for spawn/validation). */
  isFreeFloor(storey, x, z) {
    const k = this.kindAt(storey, x, z);
    return k === C_FLOOR && !this.propBlock[storey][z * this.W + x];
  }

  propById(id) {
    return this.props.find((p) => p.id === id) || null;
  }
}
