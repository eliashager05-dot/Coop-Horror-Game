/**
 * Occult symbols used by the library combination lock. The simulation only
 * deals with ids; the client draws them (see client/render/symbolDraw.js).
 */
export const SYMBOLS = ['mond', 'auge', 'sonne', 'spirale', 'dreieck', 'schlange'];

export const SYMBOL_NAMES = {
  mond: 'Mond',
  auge: 'Auge',
  sonne: 'Sonne',
  spirale: 'Spirale',
  dreieck: 'Dreieck',
  schlange: 'Schlange',
};

/** German article (nominative) for each symbol name. */
export const SYMBOL_ARTICLES = {
  mond: 'der',
  auge: 'das',
  sonne: 'die',
  spirale: 'die',
  dreieck: 'das',
  schlange: 'die',
};

export const ORDINALS = ['erste', 'zweite', 'dritte'];
