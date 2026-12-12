import { MANSION } from './maps/mansion.js';

/** Registry of available maps. Add new map definitions here. */
export const MAPS = { [MANSION.id]: MANSION };
export const DEFAULT_MAP = MANSION.id;

export function getMapDef(id) {
  const def = MAPS[id];
  if (!def) throw new Error(`Unknown map: ${id}`);
  return def;
}
