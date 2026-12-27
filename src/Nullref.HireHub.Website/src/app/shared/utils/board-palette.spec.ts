import { BOARD_PALETTE, isPaletteKey, NEUTRAL_COLOUR, paletteLabel, paletteVar, specialtyPaletteKey } from './board-palette';

describe('board palette', () => {
  it('has exactly the eight keys the server accepts (BoardColorPalette in Services.Core), in order', () => {
    expect(BOARD_PALETTE.map((p) => p.key)).toEqual(['violet', 'cyan', 'blue', 'slate', 'amber', 'teal', 'rose', 'green']);
  });

  it('recognises palette keys and nothing else', () => {
    expect(isPaletteKey('teal')).toBe(true);
    expect(isPaletteKey('Teal')).toBe(false);
    expect(isPaletteKey('#ff0000')).toBe(false);
    expect(isPaletteKey('')).toBe(false);
    expect(isPaletteKey(null)).toBe(false);
    expect(isPaletteKey(undefined)).toBe(false);
    expect(isPaletteKey(3)).toBe(false);
  });

  it('maps a key to its theme token and a readable label', () => {
    expect(paletteVar('rose')).toBe('var(--board-color-rose)');
    expect(paletteLabel('green')).toBe('Green');
    expect(NEUTRAL_COLOUR).toBe('var(--color-border-strong)');
  });

  describe('specialtyPaletteKey', () => {
    it('is stable: the same specialty always gets the same key', () => {
      expect(specialtyPaletteKey('ICU')).toBe(specialtyPaletteKey('ICU'));
    });

    it('ignores case and surrounding blanks', () => {
      expect(specialtyPaletteKey('  Critical Care ')).toBe(specialtyPaletteKey('critical care'));
    });

    it('is a palette key for any text, and null for blank text', () => {
      for (const text of ['ICU', 'ER', 'Pediatrics', 'Ortho', 'x', 'Long term care']) {
        expect(isPaletteKey(specialtyPaletteKey(text))).toBe(true);
      }
      expect(specialtyPaletteKey('   ')).toBeNull();
      expect(specialtyPaletteKey('')).toBeNull();
      expect(specialtyPaletteKey(null)).toBeNull();
      expect(specialtyPaletteKey(undefined)).toBeNull();
    });

    it('spreads different specialties over more than one colour', () => {
      const keys = new Set(['ICU', 'ER', 'Pediatrics', 'Ortho', 'Oncology', 'Surgery', 'Telemetry', 'Dialysis'].map((s) => specialtyPaletteKey(s)));
      expect(keys.size).toBeGreaterThan(2);
    });
  });
});
