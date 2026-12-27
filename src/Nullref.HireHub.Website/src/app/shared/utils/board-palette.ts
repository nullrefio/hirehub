/**
 * The board's colour palette (Chunk 52d), defined once. A job's colour and a colour rule's colour are palette KEYS, never free hex
 * values: the server validates the same eight keys (BoardColorPalette in Services.Core; a test on each side pins its own copy), and the
 * light and dark colours behind each key are the `--board-color-<key>` tokens in styles.scss, so the bar follows the theme.
 */
export const BOARD_PALETTE = [
  { key: 'violet', label: 'Violet' },
  { key: 'cyan', label: 'Cyan' },
  { key: 'blue', label: 'Blue' },
  { key: 'slate', label: 'Slate' },
  { key: 'amber', label: 'Amber' },
  { key: 'teal', label: 'Teal' },
  { key: 'rose', label: 'Rose' },
  { key: 'green', label: 'Green' },
] as const;

export type PaletteKey = (typeof BOARD_PALETTE)[number]['key'];

/** The colour of a card that matches nothing (no rule, no specialty, unassigned): the neutral border colour. */
export const NEUTRAL_COLOUR = 'var(--color-border-strong)';

export function isPaletteKey(value: unknown): value is PaletteKey {
  return typeof value === 'string' && BOARD_PALETTE.some((p) => p.key === value);
}

/** The CSS colour for a palette key (a custom property, so light and dark themes both work). */
export function paletteVar(key: PaletteKey): string {
  return `var(--board-color-${key})`;
}

export function paletteLabel(key: PaletteKey): string {
  return BOARD_PALETTE.find((p) => p.key === key)?.label ?? key;
}

/** A stable, case-insensitive 32-bit hash of a text (FNV-1a), so the same specialty gets the same colour on every screen. */
function hashText(text: string): number {
  let hash = 0x811c9dc5;
  for (let i = 0; i < text.length; i++) {
    hash ^= text.charCodeAt(i);
    hash = Math.imul(hash, 0x01000193) >>> 0;
  }
  return hash >>> 0;
}

/** Specialty colour mode, for a job with no colour of its own: a palette key derived from a hash of its specialty (blank = none). */
export function specialtyPaletteKey(specialty: string | null | undefined): PaletteKey | null {
  const normalised = specialty?.trim().toLowerCase();
  if (!normalised) return null;
  return BOARD_PALETTE[hashText(normalised) % BOARD_PALETTE.length].key;
}
