/**
 * Item catalogue. `kind` drives behaviour in the simulation; `name` is shown in
 * the UI. New items only need an entry here plus handling in the simulation if
 * they are usable.
 */
export const ITEMS = {
  key_library: { kind: 'key', name: 'Bibliotheksschlüssel', color: '#c9a44a' },
  key_cellar: { kind: 'key', name: 'Kellerschlüssel', color: '#8f8f86' },
  key_attic: { kind: 'key', name: 'Dachbodenschlüssel', color: '#a0643c' },
  fuse: { kind: 'fuse', name: 'Alte Sicherung', color: '#c8c8c8' },
  fragment_a: { kind: 'fragment', name: 'Siegelfragment (Mond)', color: '#9fd0ff' },
  fragment_b: { kind: 'fragment', name: 'Siegelfragment (Dorn)', color: '#ff9f9f' },
  fragment_c: { kind: 'fragment', name: 'Siegelfragment (Asche)', color: '#d7ff9f' },
  battery: { kind: 'battery', name: 'Batterie', color: '#e3d25b', usable: true },
  salt: { kind: 'salt', name: 'Geweihtes Salz', color: '#f2f2f2', usable: true },
};

export const FRAGMENTS = ['fragment_a', 'fragment_b', 'fragment_c'];

export function itemName(type) {
  return ITEMS[type]?.name ?? type;
}
