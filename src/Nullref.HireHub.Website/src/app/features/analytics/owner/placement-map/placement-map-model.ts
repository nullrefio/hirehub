/**
 * Chunk 68d: the pure model behind the placement map (the Owner tab's "Where our people are working today" card and the wallboard's map screen). Facilities become dots (size = heads, shape = when the soonest
 * assignment ends, a hollow ring = open orders only), states are shaded by heads, and the same numbers are written out as a sentence, a table and text lines. Shape and words carry the meaning, never colour alone.
 * No Angular, no DOM. The wallboard passes the money-free model; every money field here is optional and is only read when the viewer may see rates.
 */
import { PlacementEndingBandConstants } from '../../../../api/models/placement-ending-band-constants';
import { PlacementFlowsModel } from '../../../../api/models/placement-flows-model';
import { PlacementMapReportModel } from '../../../../api/models/placement-map-report-model';
import { UsMapDot, UsMapArc, UsMapDotShape, dotRadius } from '../../../../shared/components/us-map/us-map-model';
import { UsMapLayout, buildCountMap, formatMapDate, tileFor } from '../../../../shared/components/us-state-map/us-state-map-model';
import { dollars } from '../../spread/spread-model';

/** The fields both the Owner-tab model and the wallboard model carry for one facility. The money and id fields exist only on the Owner-tab model. */
export interface PlacementFacilityLike {
  name: string;
  state?: string | null;
  latitude?: number | null;
  longitude?: number | null;
  headsNow: number;
  endingBand: PlacementEndingBandConstants;
  openOpenings: number;
  facilityId?: string | null;
  clientId?: string | null;
  soonestEndDate?: string | null;
  grossProfitPerWeek?: number | null;
  grossProfitSuppressed?: boolean;
}

export function plural(n: number, one: string, many: string): string {
  return `${n} ${n === 1 ? one : many}`;
}

/** The ending band in words (the table and the sentences). */
export function bandText(band: PlacementEndingBandConstants): string {
  switch (band) {
    case PlacementEndingBandConstants.Within14Days:
      return 'Ending within 14 days';
    case PlacementEndingBandConstants.Within30Days:
      return 'Ending within 30 days';
    case PlacementEndingBandConstants.Later:
      return 'Later';
    default:
      return 'Nobody on assignment';
  }
}

/** The shape of a facility's dot: square within 14 days, triangle within 30, circle later, hollow ring for open orders only. */
export function bandShape(band: PlacementEndingBandConstants): UsMapDotShape {
  switch (band) {
    case PlacementEndingBandConstants.Within14Days:
      return 'square';
    case PlacementEndingBandConstants.Within30Days:
      return 'triangle';
    case PlacementEndingBandConstants.Later:
      return 'circle';
    default:
      return 'ring';
  }
}

/** The legend of the dot shapes, in words (shown beside the map on both screens). */
export const PLACEMENT_LEGEND: readonly { shape: UsMapDotShape; text: string }[] = [
  { shape: 'square', text: 'Square: an assignment ends within 14 days' },
  { shape: 'triangle', text: 'Triangle: an assignment ends within 30 days' },
  { shape: 'circle', text: 'Circle: assignments end later' },
  { shape: 'ring', text: 'Hollow ring: open orders, nobody on assignment yet' },
];

export const PLACEMENT_SIZE_NOTE = 'A bigger dot means more clinicians on assignment. The number beside a dot is the clinicians on assignment; "open" is open orders.';

export function hasPoint(f: PlacementFacilityLike): boolean {
  return typeof f.latitude === 'number' && typeof f.longitude === 'number';
}

/** "Cedar Grove Riverside, OR" (the state is left off when there is none). */
export function facilityTitle(f: PlacementFacilityLike): string {
  return f.state ? `${f.name}, ${f.state}` : f.name;
}

/** The text beside a dot: the clinicians on assignment, then the open orders ("6", "6 + 2 open", "2 open" for a ring). */
export function dotMark(f: PlacementFacilityLike): string {
  const heads = f.headsNow > 0 ? String(f.headsNow) : '';
  const open = f.openOpenings > 0 ? `${f.openOpenings} open` : '';
  return heads && open ? `${heads} + ${open}` : heads || open;
}

/** What a facility says in words: "6 on assignment, assignment ending within 14 days, 1 open order". */
export function facilityText(f: PlacementFacilityLike): string {
  const parts: string[] = [];
  if (f.headsNow > 0) {
    parts.push(`${f.headsNow} on assignment`);
    if (f.endingBand === PlacementEndingBandConstants.Within14Days) parts.push('an assignment ends within 14 days');
    else if (f.endingBand === PlacementEndingBandConstants.Within30Days) parts.push('an assignment ends within 30 days');
  }
  if (f.openOpenings > 0) parts.push(plural(f.openOpenings, 'open order', 'open orders'));
  return parts.length > 0 ? parts.join(', ') : 'nothing on assignment or open';
}

/** The GP cell of the table: dollars, the permission note, or the small-number note. */
export function gpCell(f: PlacementFacilityLike, canViewRates: boolean): string {
  if (!canViewRates) return 'Needs the View Rates permission';
  if (f.grossProfitSuppressed) return 'Fewer than 5: GP withheld';
  return f.grossProfitPerWeek === null || f.grossProfitPerWeek === undefined ? '—' : dollars(f.grossProfitPerWeek);
}

export interface PlacementDotOptions {
  /** True on the Owner tab: a dot of a facility with a client opens that client. */
  actionable?: boolean;
  /** True when the viewer may see rates: GP per week joins the dot's spoken label. */
  canViewRates?: boolean;
}

/** One dot per facility that has a point; facilities without one are listed as text, never given a dot. */
export function placementDots(facilities: readonly PlacementFacilityLike[], options: PlacementDotOptions = {}): UsMapDot[] {
  const mapped = facilities.filter(hasPoint);
  const max = Math.max(0, ...mapped.map((f) => f.headsNow));
  return mapped.map((f, i) => {
    const gp = options.canViewRates ? `, gross profit ${f.grossProfitSuppressed ? 'withheld (fewer than 5 assignments)' : f.grossProfitPerWeek === null || f.grossProfitPerWeek === undefined ? 'not available' : dollars(f.grossProfitPerWeek) + ' per week'}` : '';
    const end = f.soonestEndDate ? `, soonest end ${formatMapDate(f.soonestEndDate)}` : '';
    return {
      id: f.facilityId ?? `facility-${i}`,
      lat: f.latitude as number,
      lon: f.longitude as number,
      radius: dotRadius(f.headsNow, max),
      shape: bandShape(f.endingBand),
      mark: dotMark(f),
      ariaLabel: `${facilityTitle(f)}: ${facilityText(f)}${end}${gp}`,
      actionable: !!options.actionable && !!f.clientId,
    };
  });
}

/** The states shaded by heads (the count map: shade steps with a printed number, the legend and a table). */
export function placementStateMap(facilities: readonly PlacementFacilityLike[]): UsMapLayout {
  const totals: Record<string, number> = {};
  for (const f of facilities) {
    const code = tileFor(f.state)?.code;
    if (code && f.headsNow > 0) totals[code] = (totals[code] ?? 0) + f.headsNow;
  }
  return buildCountMap(totals, { unit: ['clinician on assignment', 'clinicians on assignment'] });
}

/** Facilities that cannot be drawn (no point), in the order given. */
export function unmappedFacilities<T extends PlacementFacilityLike>(facilities: readonly T[]): T[] {
  return facilities.filter((f) => !hasPoint(f));
}

export function unmappedText(count: number): string {
  return count === 0 ? '' : `${plural(count, 'facility is', 'facilities are')} not on the map`;
}

/** Heads first, then open orders, then name: the order of the lines and of the default table. */
export function byHeads<T extends PlacementFacilityLike>(facilities: readonly T[]): T[] {
  return [...facilities].sort((a, b) => b.headsNow - a.headsNow || b.openOpenings - a.openOpenings || a.name.localeCompare(b.name));
}

export type PlacementSortKey = 'heads' | 'ending' | 'open' | 'gp';

export const PLACEMENT_SORTS: readonly { key: PlacementSortKey; label: string }[] = [
  { key: 'heads', label: 'Clinicians on assignment' },
  { key: 'ending', label: 'Soonest end' },
  { key: 'open', label: 'Open orders' },
  { key: 'gp', label: 'GP per week' },
];

/** The table order for a sort choice; ties fall back to heads, then name. Facilities with nothing to sort on (no end date, no GP) go last. */
export function sortFacilities<T extends PlacementFacilityLike>(facilities: readonly T[], key: PlacementSortKey): T[] {
  const value = (f: T): number | null => {
    switch (key) {
      case 'ending':
        return f.soonestEndDate ? Date.parse(f.soonestEndDate) : null;
      case 'open':
        return f.openOpenings;
      case 'gp':
        return f.grossProfitSuppressed ? null : (f.grossProfitPerWeek ?? null);
      default:
        return f.headsNow;
    }
  };
  return [...facilities].sort((a, b) => {
    const x = value(a);
    const y = value(b);
    if (x === null || y === null) {
      if (x !== y) return x === null ? 1 : -1;
    } else if (x !== y) {
      return key === 'ending' ? x - y : y - x;
    }
    return b.headsNow - a.headsNow || a.name.localeCompare(b.name);
  });
}

export interface PlacementTableRow {
  key: string;
  facility: string;
  client: string;
  state: string;
  heads: number;
  soonestEnd: string;
  band: string;
  open: number;
  gp: string;
  clientId: string | null;
}

export function buildPlacementRows(report: PlacementMapReportModel, key: PlacementSortKey): PlacementTableRow[] {
  return sortFacilities(report.facilities, key).map((f, i) => ({
    key: f.facilityId ?? `row-${i}`,
    facility: f.name,
    client: f.clientName ?? '—',
    state: f.state ?? '—',
    heads: f.headsNow,
    soonestEnd: f.soonestEndDate ? formatMapDate(f.soonestEndDate) : '—',
    band: bandText(f.endingBand),
    open: f.openOpenings,
    gp: gpCell(f, report.canViewRates),
    clientId: f.clientId ?? null,
  }));
}

/** The one-sentence summary: "48 clinicians on assignment at 11 facilities in 6 states; 3 facilities have an assignment ending within 14 days; 9 open orders; 2 facilities are not on the map." */
export function describePlacementMap(report: Pick<PlacementMapReportModel, 'totalHeads' | 'totalOpenOpenings' | 'unmappedFacilityCount' | 'facilities'>): string {
  const staffed = report.facilities.filter((f) => f.headsNow > 0);
  if (staffed.length === 0 && report.totalOpenOpenings === 0) return 'Nobody is on assignment and no order is open.';
  const states = new Set(staffed.map((f) => tileFor(f.state)?.code).filter((c): c is string => !!c));
  const soon = staffed.filter((f) => f.endingBand === PlacementEndingBandConstants.Within14Days).length;
  const parts = [
    `${plural(report.totalHeads, 'clinician', 'clinicians')} on assignment at ${plural(staffed.length, 'facility', 'facilities')} in ${plural(states.size, 'state', 'states')}`,
    soon === 0 ? 'no assignment ends within 14 days' : `${plural(soon, 'facility has', 'facilities have')} an assignment ending within 14 days`,
    plural(report.totalOpenOpenings, 'open order', 'open orders'),
  ];
  if (report.unmappedFacilityCount > 0) parts.push(unmappedText(report.unmappedFacilityCount));
  return `${parts.join('; ')}.`;
}

/** Notes under the table: GP rules, in words. */
export function placementNotes(report: PlacementMapReportModel): string[] {
  const notes: string[] = [];
  if (!report.canViewRates) {
    notes.push('Gross profit is not shown: it needs the View Rates permission.');
  } else if (report.totalGrossProfitPerWeek !== null && report.totalGrossProfitPerWeek !== undefined) {
    notes.push(`Gross profit this week across the map: ${dollars(report.totalGrossProfitPerWeek)}. A facility with fewer than 5 assignments shows no gross profit.`);
  } else {
    notes.push('A facility with fewer than 5 assignments shows no gross profit, and the total needs 5 across the map.');
  }
  return notes;
}

// ---- talent-flow arcs (Owner tab only, behind a toggle)

export interface FlowRow {
  key: string;
  from: string;
  to: string;
  count: number;
}

function stateName(code: string): string {
  const t = tileFor(code);
  return t ? `${t.name} (${t.code})` : code;
}

export function flowArcs(flows: PlacementFlowsModel | null | undefined): UsMapArc[] {
  if (!flows?.available) return [];
  return flows.arcs.map((a) => ({
    from: a.fromState,
    to: a.toState,
    count: a.count,
    ariaLabel: `${plural(a.count, 'clinician', 'clinicians')} live in ${stateName(a.fromState)} and work in ${stateName(a.toState)}`,
  }));
}

export function flowRows(flows: PlacementFlowsModel | null | undefined): FlowRow[] {
  if (!flows?.available) return [];
  return [...flows.arcs]
    .sort((a, b) => b.count - a.count || a.fromState.localeCompare(b.fromState) || a.toState.localeCompare(b.toState))
    .map((a) => ({ key: `${a.fromState}-${a.toState}`, from: stateName(a.fromState), to: stateName(a.toState), count: a.count }));
}

/** The text under the arcs table: how many people work in their home state and how many flows were too small to show. */
export function flowNotes(flows: PlacementFlowsModel | null | undefined): string[] {
  if (!flows?.available) return [];
  const notes = [`${plural(flows.sameStateCount, 'clinician works', 'clinicians work')} in the state they live in (not drawn).`];
  if (flows.withheldArcCount > 0) notes.push(`${plural(flows.withheldArcCount, 'smaller flow', 'smaller flows')} (under 5 clinicians) not drawn.`);
  return notes;
}

/** Why the toggle is off, or '' when it can be used. */
export function flowsUnavailableText(flows: PlacementFlowsModel | null | undefined): string {
  if (!flows || flows.available) return '';
  return flows.unavailableReason ?? 'Too few clinicians on assignment have a home state to show where they live.';
}

