export const clamp = (v, lo, hi) => (v < lo ? lo : v > hi ? hi : v);
export const lerp = (a, b, t) => a + (b - a) * t;
export const dist2D = (ax, az, bx, bz) => Math.hypot(ax - bx, az - bz);
export const dist3D = (a, b) => Math.hypot(a.x - b.x, a.y - b.y, a.z - b.z);

/** Wrap an angle to (-PI, PI]. */
export function wrapAngle(a) {
  while (a > Math.PI) a -= Math.PI * 2;
  while (a <= -Math.PI) a += Math.PI * 2;
  return a;
}

/** Yaw (rotation around Y) that faces from (ax,az) towards (bx,bz). 0 = -Z. */
export function yawTowards(ax, az, bx, bz) {
  return Math.atan2(-(bx - ax), -(bz - az));
}

/** Forward vector on the XZ plane for a yaw angle (matches three.js camera). */
export function forwardFromYaw(yaw) {
  return { x: -Math.sin(yaw), z: -Math.cos(yaw) };
}

export function round2(v) {
  return Math.round(v * 100) / 100;
}
