/** How a column's ticket count compares with its stage limits (Chunk 52c). */
export type StageLimitState = 'none' | 'ok' | 'over' | 'under';

export interface StageLimitView {
  state: StageLimitState;
  /** The count the header shows: "4" without a maximum, "4 / 3" with one. */
  text: string;
  /** Tooltip and accessible label: "4 in Interview, limit 3". */
  title: string;
  /** Short words for the two states that need attention ("Over limit", "Below minimum"); empty otherwise. */
  hint: string;
}

/**
 * The limit state of one column. `count` is the number of tickets the board itself holds for the stage, counted BEFORE the client-side
 * filters (search, assignee, flagged, blocked-only), the way Jira ignores quick filters: a filter must not make an over-full column look
 * fine. Pure. Limits are soft: nothing here stops a move.
 *
 * Over the maximum wins over under the minimum (they cannot both hold when min <= max, which the server enforces). A limit that is null or
 * undefined does not exist; 0 is a real limit (a maximum of 0 means "nothing should sit here").
 */
export function stageLimitView(
  stageName: string,
  count: number,
  minTickets: number | null | undefined,
  maxTickets: number | null | undefined,
): StageLimitView {
  const hasMin = minTickets != null;
  const hasMax = maxTickets != null;
  if (!hasMin && !hasMax) {
    return { state: 'none', text: String(count), title: `${count} in ${stageName}`, hint: '' };
  }

  const parts = [`${count} in ${stageName}`];
  if (hasMax) parts.push(`limit ${maxTickets}`);
  if (hasMin) parts.push(`minimum ${minTickets}`);
  const text = hasMax ? `${count} / ${maxTickets}` : String(count);

  if (hasMax && count > maxTickets) {
    return { state: 'over', text, title: `${parts.join(', ')} (over the limit)`, hint: 'Over limit' };
  }
  if (hasMin && count < minTickets) {
    return { state: 'under', text, title: `${parts.join(', ')} (below the minimum)`, hint: 'Below minimum' };
  }
  return { state: 'ok', text, title: parts.join(', '), hint: '' };
}
