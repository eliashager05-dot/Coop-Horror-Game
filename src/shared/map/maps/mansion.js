/**
 * MAP: "Anwesen Wolfsgrund" – the first level.
 *
 * Storeys are authored as ASCII grids (1 char = 1 m cell). Legend:
 *   '#'  wall              '.'  floor
 *   'D'  ordinary door     'E'  exit door (main portal, locked until the curse is broken)
 *   'S'  staircase cell (present on both storeys it connects)
 *   '1'-'9' special doors, configured per storey in `specialDoors`
 *
 * All other metadata (rooms, furniture, lamps, item spots …) uses cell
 * coordinates (x = column, z = row) or world coordinates (cell + 0.5 = centre).
 * Storey 0 = Keller, 1 = Erdgeschoss, 2 = Dachboden.
 *
 * To add a new map: copy this file, adapt grids/metadata and register it in
 * ../index.js. Run `npm test` – the map validation test checks door
 * orientation, stair consistency, reachability and puzzle solvability.
 */
export const MANSION = {
  id: 'mansion',
  name: 'Anwesen Wolfsgrund',
  width: 44,
  depth: 32,
  storeys: [
    {
      name: 'Keller',
      rows: [
        '############################################',
        '#........#.......#.............####........#',
        '#........#.......#.............####........#',
        '#........#.......#.............####........#',
        '#........#.......#.............####........#',
        '#........#.......#.............####........#',
        '#........#.......#.............####........#',
        '#........#.......#.............####........#',
        '#........#.......#.............####........#',
        '####D########D######D#######D######........#',
        '#.................................#........#',
        '#.................................D........#',
        '#.................................#........#',
        '#S###########1###########S###.#####........#',
        '#S##.................####S###.#####........#',
        '#S##.................####S###D########D#####',
        '#S##.................####S#..............###',
        '#S##.................####S#..............###',
        '####.................######..............###',
        '####.................######..............###',
        '####.................######..............###',
        '####.................######..............###',
        '####.................######..............###',
        '####.................######..............###',
        '####.................######..............###',
        '###########################..............###',
        '###########################..............###',
        '############################################',
        '############################################',
        '############################################',
        '############################################',
        '############################################',
      ],
    },
    {
      name: 'Erdgeschoss',
      rows: [
        '############################################',
        '#............#......#.........#............#',
        '#............#......#.........#............#',
        '#............4......#.........D............#',
        '#............#......#.........#............#',
        '#............#......#.........#............#',
        '#............############D#####............#',
        '#............#................#............#',
        '#............3................D............#',
        '#............#................#............#',
        '#............#................#............#',
        '#####################..#############D#######',
        '###..........#..###.....###...#............#',
        '#S#..........#..#S#.....#S#...#............#',
        '#S#..........#..#S#.....#S#...#............#',
        '#S#..........D..#S#.....#S#...#............#',
        '#S#..........#..#S#.....#S#...D............#',
        '#S#..........#..#S#.....#S#...#............#',
        '#.5..........#..#2#.....#1#...#............#',
        '###..........#................#............#',
        '######D############......###########D#######',
        '#............#................#............#',
        '#............#................#............#',
        '#............#................#............#',
        '#............#................#............#',
        '#............D................D............#',
        '#............#................#............#',
        '#............#................#............#',
        '#............#................#............#',
        '#............#................#............#',
        '#............#................#............#',
        '#####################EE#####################',
      ],
    },
    {
      name: 'Dachboden',
      rows: [
        '############################################',
        '############################################',
        '############################################',
        '############################################',
        '##.........#...................#..........##',
        '##.........#...................#..........##',
        '##.........#...................#..........##',
        '##.........#...................#..........##',
        '##.........D...................D..........##',
        '##.........#...................#..........##',
        '##.........#...................#..........##',
        '##.........#...................#..........##',
        '##.........#....#.#............#..........##',
        '#################S####D#####################',
        '#################S#..........###############',
        '#################S#..........###############',
        '#################S#..........###############',
        '#################S#..........###############',
        '###################..........###############',
        '###################..........###############',
        '###################..........###############',
        '############################################',
        '############################################',
        '############################################',
        '############################################',
        '############################################',
        '############################################',
        '############################################',
        '############################################',
        '############################################',
        '############################################',
        '############################################',
      ],
    },
  ],

  /** Per storey: char -> door config. lock = item id or puzzle flag needed. */
  specialDoors: {
    0: {
      1: { name: 'Eisengitter', lock: 'power', style: 'gate', lockedHint: 'Das Gitter ist elektrisch verriegelt. Kein Strom.' },
    },
    1: {
      1: { name: 'Kellertür', lock: 'key_cellar', lockedHint: 'Verschlossen. Ein schwerer Eisenschlüssel wäre nötig.' },
      2: { name: 'Dachbodentür', lock: 'key_attic', lockedHint: 'Verschlossen. Das Schloss ist verrostet.' },
      3: { name: 'Bibliothekstür', lock: 'key_library', lockedHint: 'Verschlossen. Auf dem Messingschild steht „Bibliothek“.' },
      4: { name: 'Bücherregal', lock: 'puzzle_symbols', style: 'bookshelf', secret: true, lockedHint: 'Ein schweres Bücherregal. Es wirkt seltsam lose.' },
      5: { name: 'Wandvertäfelung', style: 'panel', secret: true, lockedHint: null },
    },
    2: {},
  },

  stairs: [
    // lowSide: which end of the run sits at the lower storey ('min' = small z)
    { id: 'stair_attic', name: 'Dachbodentreppe', x0: 17, x1: 17, z0: 13, z1: 17, lower: 1, upper: 2, lowSide: 'max' },
    { id: 'stair_cellar', name: 'Kellertreppe', x0: 25, x1: 25, z0: 13, z1: 17, lower: 0, upper: 1, lowSide: 'min' },
    { id: 'stair_hidden', name: 'Geheimtreppe', x0: 1, x1: 1, z0: 13, z1: 17, lower: 0, upper: 1, lowSide: 'min' },
  ],

  rooms: [
    // Erdgeschoss
    { id: 'bibliothek', name: 'Bibliothek', storey: 1, rects: [[1, 1, 12, 10]], theme: 'library', area: 'library' },
    { id: 'geheimkammer', name: 'Geheimkammer', storey: 1, rects: [[14, 1, 19, 5]], theme: 'hidden', area: 'secret' },
    { id: 'speisekammer', name: 'Speisekammer', storey: 1, rects: [[21, 1, 29, 5]], theme: 'pantry', area: 'base' },
    { id: 'nordflur', name: 'Nordflur', storey: 1, rects: [[14, 7, 29, 10], [21, 11, 22, 11]], theme: 'hall', area: 'base' },
    { id: 'kueche', name: 'Küche', storey: 1, rects: [[31, 1, 42, 10]], theme: 'kitchen', area: 'base' },
    { id: 'wohnzimmer', name: 'Wohnzimmer', storey: 1, rects: [[3, 12, 12, 19]], theme: 'living', area: 'base' },
    { id: 'treppenhalle', name: 'Treppenhalle', storey: 1, rects: [[14, 12, 29, 19], [19, 20, 24, 20]], theme: 'hall', area: 'base' },
    { id: 'schlafzimmer', name: 'Schlafzimmer', storey: 1, rects: [[31, 12, 42, 19]], theme: 'bedroom', area: 'base' },
    { id: 'esszimmer', name: 'Esszimmer', storey: 1, rects: [[1, 21, 12, 30]], theme: 'dining', area: 'base' },
    { id: 'eingangshalle', name: 'Eingangshalle', storey: 1, rects: [[14, 21, 29, 30]], theme: 'entrance', area: 'base' },
    { id: 'gaestezimmer', name: 'Gästezimmer', storey: 1, rects: [[31, 21, 42, 30]], theme: 'bedroom2', area: 'base' },
    { id: 'geheimgang', name: 'Geheimgang', storey: 1, rects: [[1, 18, 1, 18]], theme: 'passage', area: 'base' },
    // Keller
    { id: 'kellergang', name: 'Kellergang', storey: 0, rects: [[1, 10, 33, 12]], theme: 'cellar', area: 'cellar' },
    { id: 'weinkeller', name: 'Weinkeller', storey: 0, rects: [[1, 1, 8, 8]], theme: 'cellar', area: 'cellar' },
    { id: 'heizungsraum', name: 'Heizungsraum', storey: 0, rects: [[10, 1, 16, 8]], theme: 'cellar', area: 'cellar' },
    { id: 'ritualkammer', name: 'Ritualkammer', storey: 0, rects: [[18, 1, 30, 8]], theme: 'ritual', area: 'cellar' },
    { id: 'lagerraum', name: 'Lagerraum', storey: 0, rects: [[35, 1, 42, 14]], theme: 'cellar', area: 'cellar' },
    { id: 'krypta', name: 'Krypta', storey: 0, rects: [[4, 14, 20, 24]], theme: 'crypt', area: 'secret' },
    { id: 'suedgang', name: 'Südgang', storey: 0, rects: [[29, 13, 29, 14]], theme: 'cellar', area: 'cellar' },
    { id: 'gewoelbe', name: 'Gewölbe', storey: 0, rects: [[27, 16, 40, 26]], theme: 'crypt', area: 'cellar' },
    // Dachboden
    { id: 'hauptboden', name: 'Dachboden', storey: 2, rects: [[12, 4, 30, 12]], theme: 'attic', area: 'attic' },
    { id: 'westkammer', name: 'Westkammer', storey: 2, rects: [[2, 4, 10, 12]], theme: 'attic', area: 'attic' },
    { id: 'ostkammer', name: 'Ostkammer', storey: 2, rects: [[32, 4, 41, 12]], theme: 'attic', area: 'attic' },
    { id: 'kinderkammer', name: 'Kinderkammer', storey: 2, rects: [[19, 14, 28, 20]], theme: 'nursery', area: 'attic' },
  ],

  /**
   * Furniture. x/z = top-left cell, w/d = size in cells, face = side the front
   * points to. Blocking props make their cells impassable; tall ones block
   * line of sight too (see PROP_DEFS in MapData.js).
   */
  props: [
    // --- Bibliothek
    { type: 'bookshelf', storey: 1, x: 1, z: 1, w: 4, d: 1, face: 's' },
    { type: 'bookshelf', storey: 1, x: 7, z: 1, w: 4, d: 1, face: 's' },
    { type: 'bookshelf', storey: 1, x: 1, z: 3, w: 1, d: 3, face: 'e' },
    { type: 'bookshelf', storey: 1, x: 1, z: 7, w: 1, d: 2, face: 'e' },
    { type: 'bookshelf', storey: 1, x: 12, z: 5, w: 1, d: 2, face: 'w' },
    { type: 'lectern', storey: 1, x: 6, z: 5, w: 1, d: 1, face: 's', id: 'lectern' },
    { type: 'table', storey: 1, x: 8, z: 7, w: 2, d: 1, face: 's' },
    { type: 'armchair', storey: 1, x: 4, z: 8, w: 1, d: 1, face: 'e' },
    { type: 'clock', storey: 1, x: 11, z: 1, w: 1, d: 1, face: 's' },
    // --- Geheimkammer
    { type: 'pedestal', storey: 1, x: 17, z: 2, w: 1, d: 1, face: 's' },
    { type: 'crate', storey: 1, x: 19, z: 5, w: 1, d: 1, face: 'n' },
    { type: 'candles', storey: 1, x: 15, z: 1, w: 1, d: 1, face: 's' },
    // --- Speisekammer
    { type: 'shelf', storey: 1, x: 21, z: 1, w: 3, d: 1, face: 's' },
    { type: 'shelf', storey: 1, x: 26, z: 1, w: 3, d: 1, face: 's' },
    { type: 'barrel', storey: 1, x: 21, z: 5, w: 1, d: 1, face: 'n' },
    { type: 'barrel', storey: 1, x: 22, z: 5, w: 1, d: 1, face: 'n' },
    // --- Nordflur
    { type: 'bench', storey: 1, x: 15, z: 7, w: 2, d: 1, face: 's' },
    { type: 'sidetable', storey: 1, x: 28, z: 7, w: 1, d: 1, face: 's' },
    // --- Küche
    { type: 'counter', storey: 1, x: 32, z: 1, w: 5, d: 1, face: 's' },
    { type: 'stove', storey: 1, x: 39, z: 1, w: 2, d: 1, face: 's' },
    { type: 'table', storey: 1, x: 35, z: 5, w: 4, d: 2, face: 's' },
    { type: 'cupboard', storey: 1, x: 42, z: 3, w: 1, d: 3, face: 'w' },
    // --- Wohnzimmer
    { type: 'fireplace', storey: 1, x: 3, z: 14, w: 1, d: 3, face: 'e' },
    { type: 'sofa', storey: 1, x: 7, z: 14, w: 1, d: 3, face: 'w' },
    { type: 'coffeetable', storey: 1, x: 5, z: 15, w: 1, d: 1, face: 'e' },
    { type: 'rockingchair', storey: 1, x: 10, z: 13, w: 1, d: 1, face: 's', id: 'rockingchair' },
    { type: 'piano', storey: 1, x: 10, z: 18, w: 2, d: 1, face: 'n' },
    // --- Treppenhalle
    { type: 'wardrobe', storey: 1, x: 14, z: 19, w: 1, d: 1, face: 'e', hide: true },
    { type: 'sidetable', storey: 1, x: 27, z: 12, w: 1, d: 1, face: 's' },
    { type: 'clock', storey: 1, x: 29, z: 12, w: 1, d: 1, face: 's' },
    // --- Schlafzimmer
    { type: 'bed', storey: 1, x: 38, z: 12, w: 2, d: 3, face: 's' },
    { type: 'dresser', storey: 1, x: 33, z: 12, w: 2, d: 1, face: 's' },
    { type: 'wardrobe', storey: 1, x: 42, z: 17, w: 1, d: 1, face: 'w', hide: true },
    { type: 'mirror', storey: 1, x: 42, z: 14, w: 1, d: 1, face: 'w' },
    // --- Esszimmer
    { type: 'table', storey: 1, x: 4, z: 24, w: 6, d: 2, face: 's' },
    { type: 'cupboard', storey: 1, x: 1, z: 27, w: 1, d: 2, face: 'e' },
    { type: 'wardrobe', storey: 1, x: 12, z: 30, w: 1, d: 1, face: 'n', hide: true },
    // --- Eingangshalle
    { type: 'sidetable', storey: 1, x: 14, z: 21, w: 1, d: 1, face: 's' },
    { type: 'sidetable', storey: 1, x: 29, z: 21, w: 1, d: 1, face: 's' },
    { type: 'bench', storey: 1, x: 14, z: 28, w: 1, d: 2, face: 'e' },
    { type: 'statue', storey: 1, x: 26, z: 24, w: 1, d: 1, face: 'w' },
    // --- Gästezimmer
    { type: 'bed', storey: 1, x: 40, z: 27, w: 2, d: 3, face: 'n' },
    { type: 'wardrobe', storey: 1, x: 42, z: 22, w: 1, d: 1, face: 'w', hide: true },
    { type: 'desk', storey: 1, x: 34, z: 21, w: 2, d: 1, face: 's' },
    { type: 'cradle', storey: 1, x: 32, z: 29, w: 1, d: 1, face: 'n' },
    // --- Keller: Weinkeller
    { type: 'winerack', storey: 0, x: 1, z: 1, w: 1, d: 7, face: 'e' },
    { type: 'winerack', storey: 0, x: 8, z: 1, w: 1, d: 6, face: 'w' },
    { type: 'barrel', storey: 0, x: 4, z: 1, w: 1, d: 1, face: 's' },
    { type: 'barrel', storey: 0, x: 5, z: 1, w: 1, d: 1, face: 's' },
    // --- Heizungsraum
    { type: 'boiler', storey: 0, x: 11, z: 1, w: 3, d: 2, face: 's' },
    { type: 'fusebox', storey: 0, x: 16, z: 4, w: 1, d: 1, face: 'w', id: 'fusebox', block: false },
    // --- Ritualkammer
    { type: 'altar', storey: 0, x: 24, z: 4, w: 1, d: 1, face: 's', id: 'altar' },
    // --- Lagerraum
    { type: 'crate', storey: 0, x: 36, z: 2, w: 2, d: 2, face: 's' },
    { type: 'crate', storey: 0, x: 40, z: 6, w: 1, d: 1, face: 's' },
    { type: 'shelf', storey: 0, x: 42, z: 8, w: 1, d: 4, face: 'w' },
    { type: 'crate', storey: 0, x: 37, z: 12, w: 1, d: 1, face: 's' },
    { type: 'wardrobe', storey: 0, x: 35, z: 1, w: 1, d: 1, face: 's', hide: true },
    // --- Kellergang
    { type: 'crate', storey: 0, x: 16, z: 12, w: 1, d: 1, face: 'n' },
    { type: 'barrel', storey: 0, x: 31, z: 10, w: 1, d: 1, face: 's' },
    // --- Krypta
    { type: 'sarcophagus', storey: 0, x: 6, z: 17, w: 2, d: 1, face: 's' },
    { type: 'sarcophagus', storey: 0, x: 6, z: 21, w: 2, d: 1, face: 's' },
    { type: 'sarcophagus', storey: 0, x: 16, z: 17, w: 2, d: 1, face: 's' },
    { type: 'sarcophagus', storey: 0, x: 16, z: 21, w: 2, d: 1, face: 's' },
    { type: 'pillar', storey: 0, x: 10, z: 19, w: 1, d: 1, face: 's' },
    { type: 'pillar', storey: 0, x: 15, z: 19, w: 1, d: 1, face: 's' },
    { type: 'pedestal', storey: 0, x: 12, z: 23, w: 1, d: 1, face: 'n' },
    // --- Gewölbe
    { type: 'pillar', storey: 0, x: 30, z: 19, w: 1, d: 1, face: 's' },
    { type: 'pillar', storey: 0, x: 37, z: 19, w: 1, d: 1, face: 's' },
    { type: 'pillar', storey: 0, x: 30, z: 23, w: 1, d: 1, face: 's' },
    { type: 'pillar', storey: 0, x: 37, z: 23, w: 1, d: 1, face: 's' },
    // --- Dachboden
    { type: 'chest', storey: 2, x: 21, z: 4, w: 1, d: 1, face: 's', id: 'chest' },
    { type: 'sheet', storey: 2, x: 14, z: 6, w: 2, d: 1, face: 's' },
    { type: 'sheet', storey: 2, x: 26, z: 9, w: 2, d: 2, face: 's' },
    { type: 'pillar', storey: 2, x: 15, z: 9, w: 1, d: 1, face: 's' },
    { type: 'pillar', storey: 2, x: 25, z: 6, w: 1, d: 1, face: 's' },
    { type: 'crate', storey: 2, x: 29, z: 11, w: 1, d: 1, face: 's' },
    { type: 'lever', storey: 2, x: 2, z: 8, w: 1, d: 1, face: 'e', id: 'lever_west', block: false },
    { type: 'mannequin', storey: 2, x: 5, z: 5, w: 1, d: 1, face: 's' },
    { type: 'crate', storey: 2, x: 8, z: 11, w: 1, d: 1, face: 'n' },
    { type: 'wardrobe', storey: 2, x: 2, z: 11, w: 1, d: 1, face: 'e', hide: true },
    { type: 'lever', storey: 2, x: 41, z: 8, w: 1, d: 1, face: 'w', id: 'lever_east', block: false },
    { type: 'sheet', storey: 2, x: 34, z: 5, w: 2, d: 1, face: 's' },
    { type: 'crate', storey: 2, x: 38, z: 11, w: 1, d: 1, face: 'n' },
    { type: 'mirror', storey: 2, x: 41, z: 5, w: 1, d: 1, face: 'w' },
    { type: 'crib', storey: 2, x: 27, z: 19, w: 1, d: 1, face: 'n' },
    { type: 'rockinghorse', storey: 2, x: 21, z: 19, w: 1, d: 1, face: 'n' },
    { type: 'smallbed', storey: 2, x: 26, z: 14, w: 2, d: 1, face: 's' },
  ],

  /** Lamps, world coordinates. powered=false lamps need the fuse. */
  lamps: [
    { storey: 1, room: 'bibliothek', x: 6.5, z: 5.5, type: 'chandelier' },
    { storey: 1, room: 'wohnzimmer', x: 8.0, z: 15.5, type: 'chandelier' },
    { storey: 1, room: 'kueche', x: 36.5, z: 5.5, type: 'hanging' },
    { storey: 1, room: 'schlafzimmer', x: 36.5, z: 16.0, type: 'hanging' },
    { storey: 1, room: 'esszimmer', x: 6.5, z: 25.0, type: 'chandelier' },
    { storey: 1, room: 'eingangshalle', x: 21.5, z: 25.5, type: 'chandelier' },
    { storey: 1, room: 'gaestezimmer', x: 36.5, z: 25.5, type: 'hanging' },
    { storey: 1, room: 'treppenhalle', x: 21.5, z: 16.0, type: 'chandelier' },
    { storey: 1, room: 'nordflur', x: 17.5, z: 8.5, type: 'hanging' },
    { storey: 1, room: 'nordflur', x: 26.5, z: 8.5, type: 'hanging' },
    { storey: 1, room: 'speisekammer', x: 25.0, z: 3.0, type: 'bulb' },
    { storey: 1, room: 'geheimkammer', x: 15.5, z: 1.5, type: 'candle' },
    { storey: 0, room: 'kellergang', x: 6.0, z: 11.0, type: 'bulb', powered: false },
    { storey: 0, room: 'kellergang', x: 18.0, z: 11.0, type: 'bulb', powered: false },
    { storey: 0, room: 'kellergang', x: 29.0, z: 11.0, type: 'bulb', powered: false },
    { storey: 0, room: 'heizungsraum', x: 13.0, z: 5.0, type: 'bulb', powered: false },
    { storey: 0, room: 'weinkeller', x: 4.5, z: 4.5, type: 'bulb', powered: false },
    { storey: 0, room: 'lagerraum', x: 38.5, z: 7.5, type: 'bulb', powered: false },
    { storey: 0, room: 'krypta', x: 12.5, z: 19.0, type: 'bulb', powered: false },
    { storey: 0, room: 'gewoelbe', x: 33.5, z: 21.0, type: 'bulb', powered: false },
    { storey: 0, room: 'ritualkammer', x: 24.5, z: 4.5, type: 'ritual' },
    { storey: 2, room: 'kinderkammer', x: 23.5, z: 17.0, type: 'lantern' },
  ],

  spawn: {
    storey: 1,
    yaw: 0,
    points: [
      { x: 20.5, z: 27.5 },
      { x: 23.5, z: 27.5 },
      { x: 20.5, z: 29.0 },
      { x: 23.5, z: 29.0 },
    ],
  },

  enemySpawn: { storey: 0, x: 33.5, z: 24.5 },

  /** Random item spots (world coords, h = height above floor). */
  itemSpots: [
    { storey: 1, x: 5.5, z: 25.0, h: 0.8, area: 'base' },
    { storey: 1, x: 8.5, z: 24.8, h: 0.8, area: 'base' },
    { storey: 1, x: 11.5, z: 28.5, h: 0, area: 'base' },
    { storey: 1, x: 14.5, z: 21.5, h: 0.8, area: 'base' },
    { storey: 1, x: 29.5, z: 21.5, h: 0.8, area: 'base' },
    { storey: 1, x: 16.5, z: 22.5, h: 0, area: 'base' },
    { storey: 1, x: 5.5, z: 15.5, h: 0.5, area: 'base' },
    { storey: 1, x: 11.0, z: 18.5, h: 1.15, area: 'base' },
    { storey: 1, x: 11.5, z: 12.5, h: 0, area: 'base' },
    { storey: 1, x: 36.0, z: 5.6, h: 0.8, area: 'base' },
    { storey: 1, x: 38.0, z: 6.4, h: 0.8, area: 'base' },
    { storey: 1, x: 33.5, z: 1.5, h: 0.95, area: 'base' },
    { storey: 1, x: 22.5, z: 1.5, h: 1.0, area: 'base' },
    { storey: 1, x: 27.5, z: 1.5, h: 1.0, area: 'base' },
    { storey: 1, x: 33.5, z: 12.5, h: 0.85, area: 'base' },
    { storey: 1, x: 38.9, z: 14.0, h: 0.55, area: 'base' },
    { storey: 1, x: 34.6, z: 21.5, h: 0.8, area: 'base' },
    { storey: 1, x: 32.5, z: 27.5, h: 0, area: 'base' },
    { storey: 1, x: 28.5, z: 7.5, h: 0.8, area: 'base' },
    { storey: 1, x: 27.5, z: 12.5, h: 0.8, area: 'base' },
    { storey: 1, x: 9.0, z: 7.5, h: 0.8, area: 'library' },
    { storey: 1, x: 2.5, z: 9.5, h: 0, area: 'library' },
    { storey: 1, x: 11.5, z: 9.5, h: 0, area: 'library' },
    { storey: 0, x: 6.5, z: 6.5, h: 0, area: 'cellar' },
    { storey: 0, x: 4.5, z: 1.5, h: 1.0, area: 'cellar' },
    { storey: 0, x: 10.5, z: 7.5, h: 0, area: 'cellar' },
    { storey: 0, x: 37.0, z: 3.0, h: 1.0, area: 'cellar' },
    { storey: 0, x: 41.5, z: 13.5, h: 0, area: 'cellar' },
    { storey: 0, x: 39.5, z: 25.5, h: 0, area: 'cellar' },
    { storey: 0, x: 27.5, z: 25.5, h: 0, area: 'cellar' },
    { storey: 0, x: 32.5, z: 10.5, h: 0, area: 'cellar' },
    { storey: 0, x: 29.5, z: 1.5, h: 0, area: 'cellar' },
    { storey: 2, x: 3.5, z: 5.5, h: 0, area: 'attic' },
    { storey: 2, x: 9.5, z: 11.5, h: 0, area: 'attic' },
    { storey: 2, x: 40.5, z: 4.5, h: 0, area: 'attic' },
    { storey: 2, x: 33.5, z: 11.5, h: 0, area: 'attic' },
    { storey: 2, x: 13.5, z: 11.5, h: 0, area: 'attic' },
    { storey: 2, x: 29.5, z: 4.5, h: 0, area: 'attic' },
    { storey: 2, x: 19.5, z: 19.5, h: 0, area: 'attic' },
    { storey: 2, x: 27.5, z: 15.5, h: 0, area: 'attic' },
  ],

  /** Where key items may spawn – guarantees solvability (see World.placeItems). */
  itemRules: {
    key_library: ['base'],
    key_cellar: ['base', 'library'],
    key_attic: ['base', 'library', 'cellar'],
    fuse: ['base', 'library', 'cellar', 'attic'],
    symbolNote: ['base', 'library', 'cellar', 'attic'],
    battery: ['base', 'library', 'cellar', 'attic'],
    salt: ['base', 'library', 'cellar', 'attic'],
  },
  extraItems: { battery: 6, salt: 3 },

  fixedItems: [
    { type: 'fragment_a', storey: 1, x: 17.5, z: 2.5, h: 1.0 },
    { type: 'fragment_c', storey: 0, x: 12.5, z: 23.5, h: 1.0 },
  ],

  /** Lore notes at fixed places. Text may contain {placeholders}. */
  fixedNotes: [
    {
      id: 'note_intro', storey: 1, x: 17.5, z: 26.5, h: 0, title: 'Auftrag',
      text:
        'Anwesen Wolfsgrund, verlassen seit 1923.\n\nDie Familie verschwand in einer einzigen Nacht. ' +
        'Nachbarn berichten von Licht im Keller und einer großen, dürren Gestalt hinter den Fenstern.\n\n' +
        'Dokumentiert alles. Bleibt zusammen. Und wenn das Licht zu flackern beginnt – lauft.',
    },
    {
      id: 'note_ritual', storey: 1, x: 3.5, z: 6.5, h: 0, title: 'Ritualbuch (Abschrift)',
      text:
        'Das Siegel, das den Hohlen band, ist in drei Stücke zerbrochen.\n\n' +
        'Eines ruht hinter den Büchern, deren Zeichen nur der Kundige kennt.\n' +
        'Eines schläft in der Truhe unter dem Dach.\n' +
        'Eines liegt in der Gruft, die nur mit Strom zu öffnen ist.\n\n' +
        'Legt die Stücke auf den Altar im Keller und sprecht die Worte. ' +
        'Der Kreis muss besetzt bleiben, bis das Ritual vollendet ist – er wird kommen, um es zu verhindern.',
    },
    {
      id: 'note_fuse', storey: 0, x: 15.5, z: 7.5, h: 0, title: 'Notiz des Hausmeisters',
      text:
        'Die Sicherung für das Gruftgitter ist wieder durchgebrannt. Habe die alte irgendwo im Haus liegen lassen.\n' +
        'Ohne Strom bleibt das Gitter zu und der ganze Keller ist stockdunkel.\n\n— H.',
    },
    {
      id: 'note_levers', storey: 2, x: 22.5, z: 6.0, h: 0, title: 'Zettel an der Truhe',
      text:
        'Zwei Hebel, an den Enden des Dachbodens.\nSie müssen zugleich gezogen werden – ein Atemzug, nicht mehr.\n\n' +
        'Wer allein ist, muss rennen.',
    },
    {
      id: 'note_panel', storey: 1, x: 4.5, z: 18.5, h: 0, title: 'Zerknitterter Zettel',
      text: 'An der Westwand des Wohnzimmers zieht es. Hinter der Vertäfelung geht es hinab.\nWer flieht, sollte sie kennen.',
    },
    {
      id: 'note_creature', storey: 1, x: 35.2, z: 1.5, h: 0.95, title: 'Tagebuch der Köchin',
      text:
        'Er hört alles. Wenn wir rennen, kommt er. Wenn wir die Lampen tragen, sieht er uns von weit her.\n\n' +
        'Das Salz hält ihn kurz fern. Nur kurz.\n\nIn den Schränken hat er mich nicht gefunden.',
    },
  ],

  /** Where captured players are held (the Hollow One drags them away). */
  captureSpots: [
    { storey: 0, x: 33.5, z: 21.5 },
    { storey: 2, x: 23.5, z: 17.5 },
    { storey: 0, x: 5.0, z: 5.0 },
    { storey: 1, x: 36.5, z: 24.5 },
    { storey: 1, x: 3.5, z: 28.5 },
    { storey: 1, x: 40.5, z: 8.5 },
  ],

  exit: { storey: 1, cells: [[21, 31], [22, 31]] },
};
