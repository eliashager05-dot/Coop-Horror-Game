/**
 * Network protocol. All messages are JSON objects with a `t` (type) field.
 * The same messages are used over WebSocket (multiplayer) and the in-memory
 * LocalTransport (solo), so the simulation never knows which one it talks to.
 *
 * C2S = client -> server, S2C = server -> client.
 */
export const C2S = {
  HELLO: 'hello', // {name, version}
  LOBBY_CREATE: 'lobby.create', // {isPrivate, difficulty}
  LOBBY_JOIN: 'lobby.join', // {code}
  LOBBY_LIST: 'lobby.list',
  LOBBY_LEAVE: 'lobby.leave',
  LOBBY_READY: 'lobby.ready', // {ready}
  LOBBY_SETTINGS: 'lobby.settings', // {difficulty}
  LOBBY_START: 'lobby.start',
  INPUT: 'input', // {seq, x,y,z, yaw, pitch, sprint, crouch, moving, light, hold}
  INTERACT: 'interact', // {id}
  SELECT_SLOT: 'slot', // {slot}
  DROP: 'drop',
  USE_ITEM: 'use',
  GIVE: 'give', // {to}
  SYMBOL_SUBMIT: 'symbols', // {code:[..3]}
  LEAVE_HIDE: 'unhide',
  VOICE_SIGNAL: 'voice.signal', // {to, data}
  VOICE_ACTIVITY: 'voice.activity', // {level}
  BACK_TO_LOBBY: 'lobby.return',
  PING: 'ping', // {c}
};

export const S2C = {
  WELCOME: 'welcome', // {id}
  ERROR: 'error', // {message}
  LOBBY_STATE: 'lobby.state', // {code, hostId, players, settings, phase}
  LOBBY_LIST: 'lobby.list', // {lobbies}
  LOBBY_LEFT: 'lobby.left',
  GAME_START: 'game.start', // {seed, mapId, you, world, players}
  SNAPSHOT: 'snap', // {tick, players, enemy, me}
  PATCH: 'patch', // {doors, items, notes, lamps, objects, objective}
  EVENT: 'event', // {kind, ...}
  CORRECT: 'correct', // {x,y,z}
  GAME_END: 'game.end', // {result, stats}
  VOICE_SIGNAL: 'voice.signal', // {from, data}
  PONG: 'pong', // {c, s}
};

export const MAX_NAME_LENGTH = 18;
export const MAX_MESSAGE_BYTES = 16 * 1024;

/** Sanitize a player-chosen display name. */
export function sanitizeName(name) {
  const clean = String(name ?? '')
    .replace(/[\u0000-\u001f<>]/g, '')
    .trim()
    .slice(0, MAX_NAME_LENGTH);
  return clean || 'Ermittler';
}

/** Basic structural validation of incoming client messages. */
export function isValidMessage(msg) {
  return msg && typeof msg === 'object' && typeof msg.t === 'string' && msg.t.length < 32;
}

export const isNum = (v) => typeof v === 'number' && Number.isFinite(v);
