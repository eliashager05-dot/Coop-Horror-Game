import {
  WALK_SPEED, SPRINT_SPEED, CROUCH_SPEED, STAMINA_MAX, STAMINA_DRAIN, STAMINA_REGEN,
  STAMINA_REGEN_DELAY, STAMINA_MIN_TO_SPRINT, PLAYER_RADIUS,
} from './constants.js';

/**
 * Player movement model shared by client (prediction) and simulation
 * (validation + stamina authority).
 */
export function createMoveState(x, y, z) {
  return { x, y, z, stamina: STAMINA_MAX, exhausted: false, staminaDelay: 0 };
}

/** Advance stamina. Returns whether sprinting was actually possible. */
export function updateStamina(ms, wantsSprint, dt) {
  const canSprint = wantsSprint && !ms.exhausted && ms.stamina > 0;
  if (canSprint) {
    ms.stamina = Math.max(0, ms.stamina - STAMINA_DRAIN * dt);
    ms.staminaDelay = STAMINA_REGEN_DELAY;
    if (ms.stamina <= 0) ms.exhausted = true;
  } else {
    if (ms.staminaDelay > 0) ms.staminaDelay -= dt;
    else ms.stamina = Math.min(STAMINA_MAX, ms.stamina + STAMINA_REGEN * dt);
    if (ms.exhausted && ms.stamina >= STAMINA_MIN_TO_SPRINT) ms.exhausted = false;
  }
  return canSprint;
}

export function maxSpeed(sprinting, crouching) {
  if (crouching) return CROUCH_SPEED;
  return sprinting ? SPRINT_SPEED : WALK_SPEED;
}

/**
 * Client-side movement step.
 * @param {import('./map/MapData.js').MapData} map
 * @param {{x:number,y:number,z:number,stamina:number,exhausted:boolean,staminaDelay:number}} ms
 * @param {{fwd:number,right:number,yaw:number,sprint:boolean,crouch:boolean}} input
 * @returns {{moving:boolean,sprinting:boolean,speed:number}}
 */
export function stepPlayer(map, ms, input, dt) {
  let fx = input.fwd, rx = input.right;
  const len = Math.hypot(fx, rx);
  const moving = len > 0.01;
  if (moving) {
    fx /= len;
    rx /= len;
  }
  const sprinting = updateStamina(ms, input.sprint && moving && !input.crouch && fx > 0.1, dt);
  const speed = moving ? maxSpeed(sprinting, input.crouch) : 0;
  if (moving) {
    const s = Math.sin(input.yaw), c = Math.cos(input.yaw);
    // forward = (-sin, -cos), right = (cos, -sin)
    const dx = (-s * fx + c * rx) * speed * dt;
    const dz = (-c * fx - s * rx) * speed * dt;
    const p = map.moveBody(ms, dx, dz, PLAYER_RADIUS);
    ms.x = p.x;
    ms.y = p.y;
    ms.z = p.z;
  }
  return { moving, sprinting, speed };
}
