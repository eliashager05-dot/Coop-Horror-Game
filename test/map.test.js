import { test } from 'node:test';
import assert from 'node:assert/strict';
import { MapData, C_DOOR, C_EXIT, C_STAIR } from '../src/shared/map/MapData.js';
import { NavGraph } from '../src/shared/map/NavGraph.js';
import { MAPS } from '../src/shared/map/index.js';
import { floorY } from '../src/shared/constants.js';

for (const def of Object.values(MAPS)) {
  test(`${def.id}: parses without errors`, () => {
    const map = new MapData(def);
    assert.ok(map.doors.length > 5);
    assert.equal(map.stairs.length, def.stairs.length);
  });

  test(`${def.id}: every door sits between two walls and two open cells`, () => {
    const map = new MapData(def);
    for (const d of map.doors) {
      const solid = (dx, dz) => map.isSolidKind(d.storey, d.x + dx, d.z + dz);
      if (d.exit) continue;
      const ns = solid(-1, 0) && solid(1, 0) && !solid(0, -1) && !solid(0, 1);
      const ew = solid(0, -1) && solid(0, 1) && !solid(-1, 0) && !solid(1, 0);
      assert.ok(ns || ew, `door ${d.id} (${d.name}) badly placed`);
    }
  });

  test(`${def.id}: stairs exist on both storeys and have open ends on the right storey`, () => {
    const map = new MapData(def);
    for (const st of map.stairs) {
      assert.equal(st.x0, st.x1, 'stairs must be one cell wide and run along z');
      for (let z = st.z0; z <= st.z1; z++) {
        assert.equal(map.kindAt(st.lower, st.x0, z), C_STAIR, `${st.id} missing on lower storey`);
        assert.equal(map.kindAt(st.upper, st.x0, z), C_STAIR, `${st.id} missing on upper storey`);
      }
      const lowZ = st.lowSide === 'min' ? st.z0 - 1 : st.z1 + 1;
      const highZ = st.lowSide === 'min' ? st.z1 + 1 : st.z0 - 1;
      assert.ok(!map.isSolidKind(st.lower, st.x0, lowZ), `${st.id}: low end blocked on lower storey`);
      assert.ok(map.isSolidKind(st.upper, st.x0, lowZ), `${st.id}: low end must be closed on upper storey`);
      assert.ok(!map.isSolidKind(st.upper, st.x0, highZ), `${st.id}: high end blocked on upper storey`);
      assert.ok(map.isSolidKind(st.lower, st.x0, highZ), `${st.id}: high end must be closed on lower storey`);
    }
  });

  test(`${def.id}: stair height interpolates between storeys`, () => {
    const map = new MapData(def);
    const st = map.stairs[0];
    const lowZ = st.lowSide === 'min' ? st.z0 + 0.01 : st.z1 + 0.99;
    const highZ = st.lowSide === 'min' ? st.z1 + 0.99 : st.z0 + 0.01;
    assert.ok(Math.abs(map.heightAt(st.x0 + 0.5, lowZ, st.lower) - floorY(st.lower)) < 0.05);
    assert.ok(Math.abs(map.heightAt(st.x0 + 0.5, highZ, st.upper) - floorY(st.upper)) < 0.05);
  });

  test(`${def.id}: whole map is connected when all doors are passable`, () => {
    const map = new MapData(def);
    const nav = new NavGraph(map);
    const sp = def.spawn.points[0];
    const start = nav.nodeAt(def.spawn.storey, sp.x, sp.z);
    const all = nav.reachable(start, () => 0);
    for (const room of map.rooms) {
      const [x, z] = room.cells.find(([cx, cz]) => nav.walkable(room.storey, cx, cz));
      assert.ok(all.has(nav.canonical(room.storey, x, z)), `room ${room.id} unreachable`);
    }
  });

  test(`${def.id}: items, notes, spawn and capture spots are on walkable cells`, () => {
    const map = new MapData(def);
    const nav = new NavGraph(map);
    const check = (s, x, z, what, allowBlocked = false) => {
      const cx = Math.floor(x), cz = Math.floor(z);
      const k = map.kindAt(s, cx, cz);
      assert.ok(k !== 0 && k !== 2, `${what} at ${s}/${x},${z} is in a wall`);
      if (!allowBlocked) assert.ok(nav.walkable(s, cx, cz), `${what} at ${s}/${x},${z} not walkable`);
    };
    def.spawn.points.forEach((p) => check(def.spawn.storey, p.x, p.z, 'spawn'));
    def.captureSpots.forEach((p) => check(p.storey, p.x, p.z, 'capture spot'));
    def.itemSpots.forEach((p) => check(p.storey, p.x, p.z, 'item spot', p.h > 0));
    def.fixedNotes.forEach((p) => check(p.storey, p.x, p.z, `note ${p.id}`, p.h > 0));
    def.lamps.forEach((p) => check(p.storey, p.x, p.z, 'lamp', true));
  });

  test(`${def.id}: exit and doors parsed`, () => {
    const map = new MapData(def);
    const exits = map.doors.filter((d) => d.exit);
    assert.equal(exits.length, def.exit.cells.length);
    for (const [x, z] of def.exit.cells) assert.equal(map.kindAt(def.exit.storey, x, z), C_EXIT);
    assert.ok(map.doors.some((d) => map.kindAt(d.storey, d.x, d.z) === C_DOOR));
  });
}

test('collision: body cannot walk through walls and slides along them', () => {
  const map = new MapData(MAPS.mansion);
  // Eingangshalle west wall is x=13; walk west from x=15
  let pos = { x: 15, y: 0, z: 23.5 };
  for (let i = 0; i < 40; i++) pos = map.moveBody(pos, -0.2, 0.05);
  assert.ok(pos.x >= 14 + 0.29, `went into wall: ${pos.x}`);
  assert.ok(pos.z > 23.5, 'should slide along wall');
});

test('collision: closed doors block, open doors pass', () => {
  const map = new MapData(MAPS.mansion);
  const door = map.doorAt(1, 13, 25); // Eingangshalle <-> Esszimmer
  assert.ok(door);
  let pos = { x: 15, y: 0, z: 25.5 };
  for (let i = 0; i < 30; i++) pos = map.moveBody(pos, -0.2, 0);
  assert.ok(pos.x > 14, 'closed door should block');
  map.setDoorOpen(door.index, true);
  for (let i = 0; i < 30; i++) pos = map.moveBody(pos, -0.2, 0);
  assert.ok(pos.x < 12, `open door should pass, x=${pos.x}`);
});

test('collision: walking up the attic stairs raises y to the attic floor', () => {
  const map = new MapData(MAPS.mansion);
  const door = map.doorAt(1, 17, 18);
  map.setDoorOpen(door.index, true);
  let pos = { x: 17.5, y: 0, z: 19.5 };
  for (let i = 0; i < 60; i++) pos = map.moveBody(pos, 0, -0.15);
  assert.ok(Math.abs(pos.y - floorY(2)) < 0.01, `y=${pos.y}`);
  assert.ok(pos.z < 13, `z=${pos.z}`);
});

test('line of sight blocked by walls, free in open rooms', () => {
  const map = new MapData(MAPS.mansion);
  assert.ok(map.lineOfSight(1, 15.5, 22.5, 28.5, 29.5));
  assert.ok(!map.lineOfSight(1, 15.5, 22.5, 5.5, 22.5));
});

test('pathfinding finds a route from entrance to attic and cellar', () => {
  const map = new MapData(MAPS.mansion);
  const nav = new NavGraph(map);
  const a = nav.nodeAt(1, 21.5, 27.5);
  const attic = nav.nodeAt(2, 23.5, 17.5);
  const cellar = nav.nodeAt(0, 33.5, 21.5);
  const p1 = nav.findPath(a, attic, () => 0.5);
  const p2 = nav.findPath(a, cellar, () => 0.5);
  assert.ok(p1 && p1.length > 10);
  assert.ok(p2 && p2.length > 10);
  // Stair nodes canonicalised to lower storey
  const stairNode = p1.find((n) => nav.decode(n).x === 17 && nav.decode(n).z === 15);
  assert.ok(stairNode !== undefined);
  assert.equal(nav.decode(stairNode).storey, 1);
});
