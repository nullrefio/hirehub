/** Pseudo-user id for the board filter's "Unassigned" circle (never a real user id). */
export const UNASSIGNED_FILTER_ID = '__unassigned__';

/** Ten clearly different hues (white text stays readable on all of them, in light and dark
 * themes). Deliberately spread around the colour wheel -- no two are neighbours. */
export const AVATAR_COLORS = [
  '#0c66e4', // blue
  '#d97008', // orange
  '#1f845a', // green
  '#c9372c', // red
  '#6e5dc6', // purple
  '#0e8ea3', // teal
  '#c1428a', // pink
  '#a37b00', // gold
  '#626f86', // slate
  '#5f7d1a', // olive
];

/** Gives every user in `ids` their own colour: ids are sorted, then dealt colours in order, so
 * nobody shares a colour until there are more users than colours. Stable for a given set of
 * users (independent of ticket order); the board uses this for both the filter avatars and the
 * cards' avatars so they always match. */
export function assignAvatarColors(ids: Iterable<string>): Map<string, string> {
  const sorted = [...new Set(ids)].sort();
  return new Map(sorted.map((id, i) => [id, AVATAR_COLORS[i % AVATAR_COLORS.length]]));
}

/** Hash-based fallback colour for a user id, used only where no board-wide assignment is
 * available (e.g. a card rendered on its own). */
export function userAvatarColor(userId: string): string {
  let hash = 0;
  for (let i = 0; i < userId.length; i++) {
    hash = (hash * 31 + userId.charCodeAt(i)) >>> 0;
  }
  return AVATAR_COLORS[hash % AVATAR_COLORS.length];
}

/** Up to two initials: first letter of the first and last word ("Uma User" -> "UU", "Cher" ->
 * "C"). Falls back to "?" for an empty name. */
export function userInitials(name: string): string {
  const words = name.trim().split(/\s+/).filter(Boolean);
  if (words.length === 0) return '?';
  const first = words[0].charAt(0);
  const last = words.length > 1 ? words[words.length - 1].charAt(0) : '';
  return (first + last).toUpperCase();
}
