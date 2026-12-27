import { DeskMetricConstants } from '../../api/models/desk-metric-constants';
import { QueueCountModel } from '../../api/models/queue-count-model';
import { WallboardEventModel } from '../../api/models/wallboard-event-model';
import { WallboardLeaderModel } from '../../api/models/wallboard-leader-model';
import { WallboardModel } from '../../api/models/wallboard-model';
import { WallboardPlacementMapModel } from '../../api/models/wallboard-placement-map-model';
import { UsMapDot } from '../../shared/components/us-map/us-map-model';
import { UsMapLayout } from '../../shared/components/us-state-map/us-state-map-model';
import { byHeads, facilityText, facilityTitle, placementDots, placementStateMap, plural as pluralText, unmappedFacilities, unmappedText } from '../analytics/owner/placement-map/placement-map-model';
import { METRIC_ORDER, METRIC_TEXT } from '../desk/desk-view';
import { queueMeta } from '../queues/queue-view';

/**
 * Chunk 63e: the words of the TV wallboard, pure so they are unit tested without a component. A wall screen is read from across a room, so every figure is a count printed as a number, every rank is a number,
 * and the screen that is showing is named in words ("Leaderboard, screen 1 of 4"); nothing is carried by colour or motion alone.
 */

/** How often the numbers are fetched again, and how long each screen stays up. */
export const REFRESH_SECONDS = 60;
export const ROTATE_SECONDS = 15;

export type WallboardScreen = 'leaderboard' | 'starts' | 'submittals' | 'queues' | 'map';

export const SCREENS: readonly WallboardScreen[] = ['leaderboard', 'starts', 'submittals', 'queues', 'map'];

export const SCREEN_TITLE: Record<WallboardScreen, string> = {
  leaderboard: 'Leaderboard',
  starts: 'Starts this week',
  submittals: 'Submittals today',
  queues: 'Work queues',
  map: 'Where our people are working',
};

/** The next screen, wrapping round; a step of -1 goes back. */
export function stepScreen(index: number, step: 1 | -1, count: number = SCREENS.length): number {
  return (((index + step) % count) + count) % count;
}

export function screenCaption(index: number): string {
  return `${SCREEN_TITLE[SCREENS[index]]}, screen ${index + 1} of ${SCREENS.length}`;
}

export interface TotalView {
  metric: DeskMetricConstants;
  label: string;
  value: number;
}

/** The week's four numbers in the desk's order, plus nothing else; "Submittals today" is its own figure on the board. */
export function totalViews(model: WallboardModel): TotalView[] {
  return METRIC_ORDER.map((metric) => ({
    metric,
    label: METRIC_TEXT[metric].label,
    value: model.totals.find((t) => t.metric === metric)?.thisWeek ?? 0,
  }));
}

export interface LeaderView {
  rank: number;
  name: string;
  starts: number;
  submittals: number;
  interviews: number;
  offers: number;
  /** "Ann Lee, rank 1: 2 starts, 5 submittals, 3 interviews, 1 offer" for a screen reader. */
  spoken: string;
}

function plural(n: number, one: string, many: string): string {
  return `${n} ${n === 1 ? one : many}`;
}

export function leaderViews(rows: WallboardLeaderModel[]): LeaderView[] {
  return rows.map((r) => ({
    rank: r.rank,
    name: r.name,
    starts: r.starts,
    submittals: r.submittals,
    interviews: r.interviews,
    offers: r.offers,
    spoken: `${r.name}, rank ${r.rank}: ${plural(r.starts, 'start', 'starts')}, ${plural(r.submittals, 'submittal', 'submittals')}, ${plural(r.interviews, 'interview', 'interviews')}, ${plural(r.offers, 'offer', 'offers')}`,
  }));
}

/** "Maria S. - Staff Nurse (Ann Lee)"; the candidate part is left out when the server sent no name. */
export function eventLine(event: WallboardEventModel): string {
  const who = event.candidateName ? `${event.candidateName} - ` : '';
  const recruiter = event.recruiterName ? ` (${event.recruiterName})` : '';
  return `${who}${event.jobTitle}${recruiter}`;
}

export function timeText(atIso: string, timeZone?: string | null): string {
  try {
    return new Date(atIso).toLocaleTimeString([], { hour: 'numeric', minute: '2-digit', ...(timeZone ? { timeZone } : {}) });
  } catch {
    return '';
  }
}

export function dayTimeText(atIso: string, timeZone?: string | null): string {
  try {
    return new Date(atIso).toLocaleString([], { weekday: 'short', hour: 'numeric', minute: '2-digit', ...(timeZone ? { timeZone } : {}) });
  } catch {
    return '';
  }
}

export interface QueueView {
  label: string;
  count: number;
  rule: string;
}

export function queueViews(items: QueueCountModel[]): QueueView[] {
  return items.map((q) => ({ label: queueMeta(q.kind).label, count: q.count, rule: queueMeta(q.kind).rule }));
}

export function emptyText(screen: WallboardScreen): string {
  switch (screen) {
    case 'leaderboard':
      return 'Nobody has a count yet this week.';
    case 'starts':
      return 'No starts yet this week.';
    case 'submittals':
      return 'Nothing has gone to a client yet today.';
    case 'map':
      return 'Nobody is on assignment and no order is open.';
    default:
      return 'No queue counts to show.';
  }
}

// ---- Chunk 68d: the placement map screen. Counts and facility names only; the model has no money, candidate name, home location or arc.

/** How many facilities the text beside the map lists. */
export const MAP_LINES = 8;

/** One dot per facility with a point (never actionable: a wall screen has nobody to click). */
export function mapDots(model: WallboardPlacementMapModel): UsMapDot[] {
  return placementDots(model.facilities);
}

/** The states shaded by clinicians on assignment. */
export function mapLayout(model: WallboardPlacementMapModel): UsMapLayout {
  return placementStateMap(model.facilities);
}

/** The biggest facilities as text lines: "Cedar Grove Riverside, OR: 6 on assignment, an assignment ends within 14 days, 1 open order". */
export function mapLines(model: WallboardPlacementMapModel): string[] {
  return byHeads(model.facilities)
    .slice(0, MAP_LINES)
    .map((f) => `${facilityTitle(f)}: ${facilityText(f)}`);
}

/** Facilities with no point, by name ("Not on the map: Mobile Clinic Unit"); the count can be larger than the names sent, so it comes from the server. */
export function mapUnmappedText(model: WallboardPlacementMapModel): string {
  const text = unmappedText(model.unmappedFacilityCount);
  const names = unmappedFacilities(model.facilities).map((f) => f.name);
  return text && names.length > 0 ? `${text}: ${names.join(', ')}` : text;
}

/** The three big numbers above the map. */
export function mapHeadlines(model: WallboardPlacementMapModel): { key: string; value: number; label: string }[] {
  return [
    { key: 'heads', value: model.totalHeads, label: model.totalHeads === 1 ? 'clinician on assignment' : 'clinicians on assignment' },
    { key: 'open', value: model.totalOpenOpenings, label: model.totalOpenOpenings === 1 ? 'open order' : 'open orders' },
    { key: 'unmapped', value: model.unmappedFacilityCount, label: model.unmappedFacilityCount === 1 ? 'facility not on the map' : 'facilities not on the map' },
  ];
}

/** The map screen's one sentence for a screen reader. */
export function mapSpoken(model: WallboardPlacementMapModel): string {
  return `${pluralText(model.totalHeads, 'clinician', 'clinicians')} on assignment, ${pluralText(model.totalOpenOpenings, 'open order', 'open orders')}, ${unmappedText(model.unmappedFacilityCount) || 'every facility is on the map'}.`;
}

/** "Updated 2 minutes ago", or a plain warning when the last fetch failed or is old. */
export function freshness(generatedAtIso: string | null, nowMs: number, failed: boolean): string {
  if (!generatedAtIso) return failed ? 'Could not load the numbers. Trying again.' : 'Loading';
  const minutes = Math.max(0, Math.floor((nowMs - Date.parse(generatedAtIso)) / 60_000));
  const age = minutes < 1 ? 'Updated just now' : `Updated ${plural(minutes, 'minute', 'minutes')} ago`;
  return failed ? `${age}. The last refresh failed; trying again.` : age;
}
