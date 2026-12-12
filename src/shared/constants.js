/**
 * Shared gameplay constants. Used by the authoritative simulation (server or
 * local solo session) AND by the client for prediction, so both sides agree.
 */

export const PROTOCOL_VERSION = 1;

export const TICK_RATE = 20; // simulation ticks per second
export const TICK_DT = 1 / TICK_RATE;

export const MAX_PLAYERS = 4;

// --- World geometry ---------------------------------------------------------
export const CELL = 1.0; // metres per grid cell
export const FLOOR_HEIGHT = 3.2; // vertical distance between storeys
export const WALL_HEIGHT = 3.2;
export const DOOR_HEIGHT = 2.3;

// --- Player -----------------------------------------------------------------
export const PLAYER_RADIUS = 0.3;
export const EYE_HEIGHT = 1.62;
export const CROUCH_EYE_HEIGHT = 0.95;

export const WALK_SPEED = 2.6;
export const SPRINT_SPEED = 4.6;
export const CROUCH_SPEED = 1.25;

export const STAMINA_MAX = 100;
export const STAMINA_DRAIN = 22; // per second while sprinting
export const STAMINA_REGEN = 14; // per second
export const STAMINA_REGEN_DELAY = 1.0; // seconds after last sprint
export const STAMINA_MIN_TO_SPRINT = 12; // must recover this much after exhaustion

export const BATTERY_MAX = 100;
export const BATTERY_DRAIN = 0.55; // per second while flashlight is on
export const BATTERY_ITEM_CHARGE = 55;

export const INVENTORY_SIZE = 4;
export const INTERACT_RANGE = 2.3;

// --- Capture / rescue ----------------------------------------------------------
export const CAPTURE_TIME_LIMIT = 90; // seconds until a captured player is lost
export const RESCUE_TIME = 3.0; // hold E seconds (teammate)
export const SELF_FREE_TIME_SOLO = 12; // struggle seconds when playing alone
export const SELF_FREE_TIME_COOP = 25; // struggle seconds when teammates exist
export const LIVES = 3; // captures until a player is dead for good

// --- Noise radii (metres of path distance) ----------------------------------
export const NOISE = {
  crouch: 1.5,
  walk: 5.5,
  sprint: 14,
  door: 10,
  doorSlam: 16,
  drop: 7,
  lever: 14,
  lockFail: 18,
  machine: 12,
  salt: 6,
  voice: 8,
  ritual: 30,
};

// --- Enemy --------------------------------------------------------------------
export const ENEMY = {
  radius: 0.35,
  height: 2.35,
  passiveSpeed: 1.25,
  searchSpeed: 2.0,
  huntSpeed: 3.35,
  huntSpeedPerAggression: 0.22,
  attackRange: 1.25,
  attackWindup: 0.55,
  viewDistanceDark: 7.5,
  viewDistanceLit: 20,
  viewFovDeg: 125,
  loseTrackTime: 5.5,
  maxHuntTime: 38,
  retreatMinTime: 14,
  retreatMaxTime: 24,
  graceTime: 40, // no hunting at game start
};

export const DIFFICULTY = {
  leicht: { enemySpeed: 0.88, batteryDrain: 0.75, lives: 4, ritualTime: 50 },
  normal: { enemySpeed: 1.0, batteryDrain: 1.0, lives: 3, ritualTime: 60 },
  albtraum: { enemySpeed: 1.12, batteryDrain: 1.3, lives: 2, ritualTime: 75 },
};

export const PLAYER_COLORS = ['#d9c27a', '#7aa7d9', '#c77ad9', '#7ad99a'];

/** World y of a storey's floor. Storey 0 = cellar, 1 = ground floor, 2 = attic. */
export function floorY(storey) {
  return (storey - 1) * FLOOR_HEIGHT;
}

/** Storey index from a world y coordinate (rounded to the nearest storey). */
export function storeyFromY(y) {
  return Math.round(y / FLOOR_HEIGHT) + 1;
}
