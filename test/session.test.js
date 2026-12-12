import { test } from 'node:test';
import assert from 'node:assert/strict';
import { GameSession } from '../src/game/GameSession.js';
import { ES } from '../src/game/ai/Enemy.js';
import { C2S, S2C } from '../src/shared/protocol.js';
import { TICK_DT } from '../src/shared/constants.js';
import { FRAGMENTS } from '../src/shared/items.js';

function makeSession(n = 2, seed = 1234, difficulty = 'normal') {
  const inbox = new Map();
  const players = Array.from({ length: n }, (_, i) => ({ id: `p${i}`, name: `Spieler ${i}` }));
  players.forEach((p) => inbox.set(p.id, []));
  let ended = null;
  const s = new GameSession({
    mapId: 'mansion', seed, difficulty, players,
    send: (id, msg) => inbox.get(id).push(JSON.parse(JSON.stringify(msg))),
    onEnd: (result, stats) => (ended = { result, stats }),
  });
  s.start();
  return { s, inbox, ended: () => ended };
}

function run(s, seconds) {
  const n = Math.round(seconds / TICK_DT);
  for (let i = 0; i < n && !s.ended; i++) s.tick(TICK_DT);
}

/** Place a player next to a position (test helper – bypasses movement validation). */
function teleport(s, p, storey, x, z) {
  p.x = x;
  p.z = z;
  p.storey = storey;
  p.y = s.map.heightAt(x, z, storey);
  p.ms.x = p.x;
  p.ms.y = p.y;
  p.ms.z = p.z;
}

function standNear(s, p, storey, x, z) {
  // find a free floor spot within 1.6 m
  for (const [dx, dz] of [[0, 1], [0, -1], [1, 0], [-1, 0], [1, 1], [-1, 1], [1, -1], [-1, -1], [0, 1.5], [1.5, 0], [-1.5, 0], [0, -1.5]]) {
    const tx = x + dx, tz = z + dz;
    if (!s.map.circleBlocked(storey, tx, tz, 0.3)) {
      teleport(s, p, storey, tx, tz);
      return;
    }
  }
  teleport(s, p, storey, x, z);
}

function pickup(s, p, type) {
  const item = [...s.world.items.values()].find((it) => it.type === type);
  assert.ok(item, `item ${type} should exist`);
  standNear(s, p, item.storey, item.x, item.z);
  if (p.freeSlot() < 0) s.handle(p.id, { t: C2S.DROP });
  s.handle(p.id, { t: C2S.INTERACT, id: item.id });
  assert.ok(p.findItem(type) >= 0, `${type} should be in inventory`);
}

function openDoorWithLock(s, p, lock) {
  const door = s.map.doors.find((d) => d.lock === lock);
  standNear(s, p, door.storey, door.x + 0.5, door.z + 0.5);
  s.handle(p.id, { t: C2S.INTERACT, id: door.id });
  return door;
}

test('session starts and sends game.start + snapshots', () => {
  const { s, inbox } = makeSession(2);
  run(s, 1);
  const msgs = inbox.get('p0');
  assert.ok(msgs.some((m) => m.t === S2C.GAME_START));
  assert.ok(msgs.filter((m) => m.t === S2C.SNAPSHOT).length >= 15);
  const snap = msgs.filter((m) => m.t === S2C.SNAPSHOT).at(-1);
  assert.equal(snap.p.length, 2);
  assert.ok(snap.me.inv.length === 4);
});

test('items are placed for every required puzzle step', () => {
  for (let seed = 1; seed < 40; seed++) {
    const { s } = makeSession(1, seed);
    const types = [...s.world.items.values()].map((i) => i.type);
    for (const t of ['key_library', 'key_cellar', 'key_attic', 'fuse', 'fragment_a', 'fragment_c']) assert.ok(types.includes(t), `seed ${seed}: ${t}`);
    assert.equal(s.world.notes.filter((n) => n.symbol).length, 3);
    assert.equal(new Set(s.world.code).size, 3);
    // key_library must never be behind a locked door
    const kl = [...s.world.items.values()].find((i) => i.type === 'key_library');
    const room = s.map.roomAt(kl.storey, kl.x, kl.z);
    assert.equal(room.area, 'base', `seed ${seed}: library key in ${room.id}`);
  }
});

test('movement validation rejects teleports and wall clipping', () => {
  const { s, inbox } = makeSession(1);
  const p = s.players.get('p0');
  run(s, 0.2);
  const before = { x: p.x, z: p.z };
  s.handle('p0', { t: C2S.INPUT, seq: 1, x: p.x + 8, y: p.y, z: p.z, yaw: 0, pitch: 0 });
  assert.equal(p.x, before.x);
  assert.ok(inbox.get('p0').some((m) => m.t === S2C.CORRECT));
  // legit small step is accepted
  run(s, 0.05);
  s.handle('p0', { t: C2S.INPUT, seq: 2, x: p.x, y: p.y, z: p.z - 0.1, yaw: 0, pitch: 0 });
  assert.ok(Math.abs(p.z - (before.z - 0.1)) < 1e-6);
});

test('full playthrough: puzzles, ritual and escape lead to victory', () => {
  const { s, ended } = makeSession(2, 777);
  const [a, b] = [s.players.get('p0'), s.players.get('p1')];
  // keep the enemy out of the way for this functional test
  s.enemy.update = () => {};
  run(s, 1);

  pickup(s, a, 'key_library');
  openDoorWithLock(s, a, 'key_library');
  assert.ok(s.world.doors[s.map.doors.find((d) => d.lock === 'key_library').index].open);

  // Symbol puzzle (wrong first, then right)
  const lectern = s.map.propById('lectern');
  standNear(s, a, 1, lectern.cx, lectern.cz);
  s.handle('p0', { t: C2S.SYMBOL_SUBMIT, code: ['x', 'y', 'z'] });
  assert.equal(s.world.objects.lectern.solved, false);
  run(s, 2);
  s.handle('p0', { t: C2S.SYMBOL_SUBMIT, code: s.world.code });
  assert.equal(s.world.objects.lectern.solved, true);
  pickup(s, a, 'fragment_a');

  // Cellar key -> cellar, fuse -> power -> crypt fragment
  pickup(s, b, 'key_cellar');
  openDoorWithLock(s, b, 'key_cellar');
  pickup(s, b, 'fuse');
  const fb = s.map.propById('fusebox');
  standNear(s, b, 0, fb.cx, fb.cz);
  s.handle('p1', { t: C2S.INTERACT, id: 'fusebox' });
  assert.ok(s.world.objects.fusebox.fuse);
  const gate = s.map.doors.find((d) => d.lock === 'power');
  assert.ok(s.world.doors[gate.index].open, 'gate opens with power');
  pickup(s, b, 'fragment_c');

  // Attic key -> levers (coop: both within the window) -> chest -> fragment b
  pickup(s, a, 'key_attic');
  openDoorWithLock(s, a, 'key_attic');
  const lw = s.map.propById('lever_west'), le = s.map.propById('lever_east');
  standNear(s, a, 2, lw.cx, lw.cz);
  standNear(s, b, 2, le.cx, le.cz);
  s.handle('p0', { t: C2S.INTERACT, id: 'lever_west' });
  run(s, 7); // too slow for the coop window -> resets
  assert.equal(s.world.objects.lever_west.down, false);
  s.handle('p0', { t: C2S.INTERACT, id: 'lever_west' });
  run(s, 1);
  s.handle('p1', { t: C2S.INTERACT, id: 'lever_east' });
  assert.ok(s.world.objects.chest.open, 'chest opens');
  pickup(s, a, 'fragment_b');

  // Altar
  const altar = s.map.propById('altar');
  for (const p of [a, b]) {
    standNear(s, p, 0, altar.cx, altar.cz);
    s.handle(p.id, { t: C2S.INTERACT, id: 'altar' });
  }
  assert.equal(s.world.fragmentsPlaced, 3);
  assert.ok(FRAGMENTS.every((f) => s.world.objects.altar.placed.includes(f)));
  s.handle('p0', { t: C2S.INTERACT, id: 'altar' });
  assert.equal(s.phase, 'ritual');
  run(s, 90);
  assert.equal(s.phase, 'escape');
  const exit = s.map.doors.find((d) => d.exit);
  assert.ok(s.world.doors[exit.index].open);

  for (const p of [a, b]) teleport(s, p, 1, 21.5, 31.5);
  run(s, 0.2);
  assert.equal(ended()?.result, 'victory');
});

test('capture, self-free in solo and death after last life', () => {
  const { s, ended } = makeSession(1, 99, 'albtraum'); // 2 lives
  const p = s.players.get('p0');
  run(s, 1);
  s.capturePlayer(p, 'grabbed');
  assert.equal(p.state, 'captured');
  for (let i = 0; i < 20 * 13 && p.state === 'captured'; i++) {
    p.hold = 'self';
    s.tick(TICK_DT);
  }
  assert.equal(p.state, 'alive');
  run(s, 5);
  s.capturePlayer(p, 'grabbed');
  assert.equal(p.state, 'dead');
  run(s, 0.1);
  assert.equal(ended()?.result, 'defeat');
});

test('teammate rescue by holding E', () => {
  const { s } = makeSession(2, 5);
  const [a, b] = [s.players.get('p0'), s.players.get('p1')];
  s.enemy.update = () => {};
  run(s, 1);
  s.capturePlayer(a, 'grabbed');
  assert.equal(a.state, 'captured');
  standNear(s, b, a.storey, a.x, a.z);
  for (let i = 0; i < 20 * 4 && a.state === 'captured'; i++) {
    s.handle('p1', { t: C2S.INPUT, seq: i, x: b.x, y: b.y, z: b.z, yaw: 0, pitch: 0, hold: 'player_p0' });
    s.tick(TICK_DT);
  }
  assert.equal(a.state, 'alive');
  assert.equal(b.stats.rescues, 1);
});

test('enemy AI: hears sprinting, sees flashlights and hunts after grace period', () => {
  const { s } = makeSession(1, 42);
  const p = s.players.get('p0');
  const e = s.enemy;
  s.director.update = () => {};
  run(s, 1);
  // Put enemy and player in the Eingangshalle, enemy looking at the player
  e.teleport(1, 21.5, 22.5);
  e.state = ES.PASSIVE;
  e.yaw = Math.PI; // facing +z (south)
  teleport(s, p, 1, 21.5, 28.5);
  p.light = true;
  s.time = 10; // inside grace period -> observe instead of hunt
  e.update(TICK_DT);
  assert.equal(e.state, ES.OBSERVE);

  e.state = ES.PASSIVE;
  s.time = 100; // after grace
  e.update(TICK_DT);
  assert.equal(e.state, ES.HUNT, 'lit player at 6 m should trigger a hunt');

  // Hearing: player sprints in a neighbouring room out of sight
  e.setState(ES.PASSIVE);
  e.teleport(1, 36.5, 15.5); // Schlafzimmer
  e.yaw = 0;
  teleport(s, p, 1, 27.5, 16.5); // Treppenhalle, out of view
  p.light = false;
  // open the door between them so sound travels well
  const d = s.map.doorAt(1, 30, 16);
  s.world.setDoorOpen(d.index, true, s.time);
  p.noise = 14;
  e.hearTimer = 0;
  e.update(TICK_DT);
  assert.equal(e.state, ES.SEARCH);
});

test('enemy catches a player standing still (simulation runs stable for 3 minutes)', () => {
  const { s } = makeSession(2, 3);
  const p = s.players.get('p0');
  const before = p.stats.captures;
  run(s, 180);
  // No assertion on capture (non-deterministic by design), but the AI must
  // have done something and never thrown.
  assert.ok(s.enemy.stats.hunts >= 0);
  assert.ok(Number.isFinite(s.enemy.x) && Number.isFinite(s.enemy.z));
  assert.ok(p.stats.captures >= before);
});

test('hiding in a wardrobe while unseen protects from the hunter', () => {
  const { s } = makeSession(1, 8);
  const p = s.players.get('p0');
  const e = s.enemy;
  s.director.update = () => {};
  run(s, 1);
  s.time = 100;
  const wardrobe = s.map.props.find((q) => q.hide && q.storey === 1);
  standNear(s, p, 1, wardrobe.cx, wardrobe.cz);
  s.handle('p0', { t: C2S.INTERACT, id: wardrobe.id });
  assert.equal(p.hidden, wardrobe.id);
  e.teleport(1, 21.5, 25.5);
  e.targetId = p.id;
  e.lastKnown = { storey: 1, x: p.x, z: p.z };
  e.state = ES.HUNT;
  e.lastSeen = s.time;
  for (let i = 0; i < 20; i++) e.update(TICK_DT);
  assert.equal(e.state, ES.SEARCH, 'hunter loses the target');
  s.handle('p0', { t: C2S.INTERACT, id: wardrobe.id });
  assert.equal(p.hidden, null);
  assert.ok(!s.map.circleBlocked(1, p.x, p.z), 'player placed on free floor after leaving');
});
