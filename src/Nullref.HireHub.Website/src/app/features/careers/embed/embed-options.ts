/**
 * Parsing and validation for the careers widget query string (Chunk 49a). Every value comes from a
 * URL anyone can craft, so each one is reduced to a closed set (theme), a bounded integer (limit)
 * or a strict hex colour (accent) before it is used; nothing is ever passed through as text.
 */
export type EmbedTheme = 'light' | 'dark' | 'auto';

export const EMBED_DEFAULT_LIMIT = 10;
export const EMBED_MAX_LIMIT = 50;

export function parseEmbedLimit(raw: string | null | undefined): number {
  if (!raw || !/^\d{1,4}$/.test(raw.trim())) return EMBED_DEFAULT_LIMIT;
  const n = Number(raw);
  return n < 1 ? EMBED_DEFAULT_LIMIT : Math.min(n, EMBED_MAX_LIMIT);
}

export function parseEmbedTheme(raw: string | null | undefined): EmbedTheme {
  return raw === 'light' || raw === 'dark' ? raw : 'auto';
}

/** Returns "#rrggbb" (lower case) for a 3- or 6-digit hex colour with or without "#", else null. */
export function parseEmbedColor(raw: string | null | undefined): string | null {
  const m = /^#?([0-9a-f]{3}|[0-9a-f]{6})$/i.exec((raw ?? '').trim());
  if (!m) return null;
  const hex = m[1].length === 3 ? [...m[1]].map((c) => c + c).join('') : m[1];
  return `#${hex.toLowerCase()}`;
}
