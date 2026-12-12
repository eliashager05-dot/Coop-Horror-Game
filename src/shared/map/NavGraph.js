import { C_DOOR, C_EXIT, C_FLOOR, C_STAIR } from './MapData.js';
import { floorY } from '../constants.js';

/**
 * Navigation graph over grid cells of all storeys (used by the enemy AI and
 * for noise propagation). Stair cells exist on two storeys; they are
 * canonicalised to the stair's lower storey so a staircase is one corridor.
 *
 * Node id = storey * W * D + z * W + x.
 */
export class NavGraph {
  /** @param {import('./MapData.js').MapData} map */
  constructor(map) {
    this.map = map;
    this.W = map.W;
    this.D = map.D;
    this.layer = map.W * map.D;
    this.size = this.layer * map.storeyCount;
    // scratch buffers reused between searches (avoid GC churn)
    this._g = new Float32Array(this.size);
    this._came = new Int32Array(this.size);
    this._stamp = new Uint32Array(this.size);
    this._closed = new Uint32Array(this.size);
    this._gen = 1;
  }

  id(storey, x, z) {
    return storey * this.layer + z * this.W + x;
  }

  decode(id) {
    const storey = Math.floor(id / this.layer);
    const r = id - storey * this.layer;
    return { storey, x: r % this.W, z: Math.floor(r / this.W) };
  }

  /** Walkable for navigation (doors count as walkable regardless of state). */
  walkable(storey, x, z) {
    const k = this.map.kindAt(storey, x, z);
    if (k === C_FLOOR) return !this.map.propBlock[storey][z * this.W + x];
    return k === C_DOOR || k === C_STAIR;
  }

  /** Canonical node for a body standing at a position on a storey. */
  nodeAt(storey, wx, wz) {
    const x = Math.floor(wx), z = Math.floor(wz);
    const st = this.map.stairAt(x, z);
    if (st && (storey === st.lower || storey === st.upper)) return this.id(st.lower, x, z);
    if (!this.walkable(storey, x, z)) {
      // nearest walkable neighbour (bodies may overlap a blocked cell slightly)
      for (const [dx, dz] of [[1, 0], [-1, 0], [0, 1], [0, -1], [1, 1], [-1, -1], [1, -1], [-1, 1]]) {
        if (this.walkable(storey, x + dx, z + dz)) return this.canonical(storey, x + dx, z + dz);
      }
      return -1;
    }
    return this.canonical(storey, x, z);
  }

  canonical(storey, x, z) {
    const st = this.map.stairAt(x, z);
    if (st && this.map.kindAt(storey, x, z) === C_STAIR) return this.id(st.lower, x, z);
    return this.id(storey, x, z);
  }

  /** World position of a node's centre (y on stairs interpolated). */
  nodePos(id) {
    const { storey, x, z } = this.decode(id);
    const wx = x + 0.5, wz = z + 0.5;
    return { x: wx, y: this.map.heightAt(wx, wz, storey), z: wz, storey };
  }

  /**
   * Neighbours of a node: [id, cost][]
   * @param {number} id
   * @param {(door:any)=>number} doorCost extra cost for door cells (Infinity = impassable)
   */
  neighbors(id, doorCost) {
    const { storey, x, z } = this.decode(id);
    const out = [];
    const st = this.map.stairAt(x, z);
    const onStair = st && this.map.kindAt(storey, x, z) === C_STAIR;
    const storeys = onStair ? [st.lower, st.upper] : [storey];
    for (const s of storeys) {
      for (let dz = -1; dz <= 1; dz++)
        for (let dx = -1; dx <= 1; dx++) {
          if (!dx && !dz) continue;
          const nx = x + dx, nz = z + dz;
          if (!this.walkable(s, nx, nz)) continue;
          const diag = dx !== 0 && dz !== 0;
          const nk = this.map.kindAt(s, nx, nz);
          if (diag) {
            if (onStair || nk === C_STAIR || nk === C_DOOR) continue;
            if (this.map.kindAt(s, x, z) === C_DOOR) continue;
            if (!this.walkable(s, x + dx, z) || !this.walkable(s, x, z + dz)) continue;
            if (this.map.kindAt(s, x + dx, z) === C_DOOR || this.map.kindAt(s, x, z + dz) === C_DOOR) continue;
          }
          let cost = diag ? Math.SQRT2 : 1;
          if (nk === C_DOOR) {
            const extra = doorCost ? doorCost(this.map.doorAt(s, nx, nz)) : 0;
            if (extra === Infinity) continue;
            cost += extra;
          }
          const nid = this.canonical(s, nx, nz);
          if (nid !== id) out.push([nid, cost]);
        }
    }
    return out;
  }

  heuristic(a, b) {
    const A = this.decode(a), B = this.decode(b);
    const dx = Math.abs(A.x - B.x), dz = Math.abs(A.z - B.z);
    return Math.max(dx, dz) + (Math.SQRT2 - 1) * Math.min(dx, dz) + Math.abs(A.storey - B.storey) * 4;
  }

  /**
   * A* search. Returns array of node ids from start (exclusive) to goal
   * (inclusive), or null if unreachable.
   */
  findPath(start, goal, doorCost, maxExpand = 6000) {
    if (start < 0 || goal < 0) return null;
    if (start === goal) return [];
    const gen = ++this._gen;
    const g = this._g, came = this._came, stamp = this._stamp, closed = this._closed;
    const heap = new MinHeap();
    stamp[start] = gen;
    g[start] = 0;
    came[start] = -1;
    heap.push(start, this.heuristic(start, goal));
    let expanded = 0;
    while (heap.size) {
      const cur = heap.pop();
      if (cur === goal) {
        const path = [];
        let n = goal;
        while (n !== start && n !== -1) {
          path.push(n);
          n = came[n];
        }
        return path.reverse();
      }
      if (closed[cur] === gen) continue;
      closed[cur] = gen;
      if (++expanded > maxExpand) return null;
      for (const [nb, cost] of this.neighbors(cur, doorCost)) {
        const ng = g[cur] + cost;
        if (stamp[nb] !== gen || ng < g[nb]) {
          stamp[nb] = gen;
          g[nb] = ng;
          came[nb] = cur;
          heap.push(nb, ng + this.heuristic(nb, goal));
        }
      }
    }
    return null;
  }

  /**
   * Dijkstra distance field from a start node up to maxDist.
   * Returns Map<nodeId, distance>.
   */
  distanceField(start, maxDist, doorCost) {
    const dist = new Map();
    if (start < 0) return dist;
    const heap = new MinHeap();
    dist.set(start, 0);
    heap.push(start, 0);
    while (heap.size) {
      const d0 = heap.peekPriority();
      const cur = heap.pop();
      if (d0 > dist.get(cur)) continue;
      for (const [nb, cost] of this.neighbors(cur, doorCost)) {
        const nd = d0 + cost;
        if (nd > maxDist) continue;
        const old = dist.get(nb);
        if (old === undefined || nd < old) {
          dist.set(nb, nd);
          heap.push(nb, nd);
        }
      }
    }
    return dist;
  }

  /** All nodes reachable from start, treating doors via doorCost. */
  reachable(start, doorCost) {
    const seen = new Set([start]);
    const queue = [start];
    while (queue.length) {
      const cur = queue.pop();
      for (const [nb] of this.neighbors(cur, doorCost)) {
        if (!seen.has(nb)) {
          seen.add(nb);
          queue.push(nb);
        }
      }
    }
    return seen;
  }

  /** Storey-aware y for a storey index (convenience). */
  storeyY(s) {
    return floorY(s);
  }
}

/** Binary min-heap of (value, priority). */
export class MinHeap {
  constructor() {
    this.v = [];
    this.p = [];
  }
  get size() {
    return this.v.length;
  }
  peekPriority() {
    return this.p[0];
  }
  push(value, prio) {
    const v = this.v, p = this.p;
    v.push(value);
    p.push(prio);
    let i = v.length - 1;
    while (i > 0) {
      const parent = (i - 1) >> 1;
      if (p[parent] <= p[i]) break;
      [v[i], v[parent]] = [v[parent], v[i]];
      [p[i], p[parent]] = [p[parent], p[i]];
      i = parent;
    }
  }
  pop() {
    const v = this.v, p = this.p;
    const top = v[0];
    const lastV = v.pop(), lastP = p.pop();
    if (v.length) {
      v[0] = lastV;
      p[0] = lastP;
      let i = 0;
      const n = v.length;
      for (;;) {
        const l = 2 * i + 1, r = l + 1;
        let m = i;
        if (l < n && p[l] < p[m]) m = l;
        if (r < n && p[r] < p[m]) m = r;
        if (m === i) break;
        [v[i], v[m]] = [v[m], v[i]];
        [p[i], p[m]] = [p[m], p[i]];
        i = m;
      }
    }
    return top;
  }
}

// exported for tests / exit-door awareness
export const NAV_EXCLUDED_KINDS = [C_EXIT];
