import { AssignmentCancelledByConstants } from '../../../api/models/assignment-cancelled-by-constants';
import { AssignmentMarkerKindConstants } from '../../../api/models/assignment-marker-kind-constants';
import { AssignmentStatusConstants } from '../../../api/models/assignment-status-constants';
import { MarginBandConstants } from '../../../api/models/margin-band-constants';
import { AssignmentTimelineBarModel } from '../../../api/models/assignment-timeline-bar-model';
import { AssignmentTimelineMarkerModel } from '../../../api/models/assignment-timeline-marker-model';
import { AssignmentTimelineModel } from '../../../api/models/assignment-timeline-model';
import { AssignmentTimelineRowModel } from '../../../api/models/assignment-timeline-row-model';
import { BarPattern } from '../../../shared/components/charts/stacked-bar-model';
import { shortDate } from '../../../shared/components/charts/chart-scale';
import { addDays, durationLabel, statusView } from '../assignment-view';

/**
 * Chunk 54b: the pure layout behind the assignment timeline (Gantt). No Angular, no DOM, no clock: the page passes the server's model and the options, this returns
 * every coordinate, label and sentence the SVG and the data table draw. Dates are `YYYY-MM-DD` strings and all calendar arithmetic is done on UTC day numbers, so a
 * daylight-saving change never moves a bar. The component only draws what comes back.
 *
 * Reading the geometry: a day is `pxPerDay` wide and starts at `x(date)`; a bar covers its first and last day, so it ends at `x(end + 1)`. A bar that starts before or
 * ends after the window is clipped to it and flagged (`clippedStart` / `clippedEnd`). An extension shows as a lighter `tail` after the original end; an assignment that
 * was ended early shows its plan as a dashed `planned` outline after the last day worked. Nothing here is money: the model has no rate fields.
 */

/** Chunk 67a: the stacked-bar patterns plus `hollow`, the outline-only look of a Cancelled bar (it never ran, so it has no fill; its dashed border and the "Cancelled ·" label carry the meaning). */
export type TimelinePattern = BarPattern | 'hollow';

export type TimelineZoom = 'month' | 'quarter';
export type TimelineGroup = 'none' | 'facility' | 'recruiter';
/** Chunk 62a: `margin` colours a bar by its deal band (Thin, Healthy, Strong); it is offered only when the server sent bands (the viewer holds ViewRates). */
export type TimelineColour = 'facility' | 'status' | 'margin';

/** Pixels per day: month zoom reads weeks, quarter zoom reads months. */
export const PX_PER_DAY: Record<TimelineZoom, number> = { month: 8, quarter: 3 };

export const AXIS_HEIGHT = 44;
export const LANE_HEADER_HEIGHT = 28;
export const TRACK_HEIGHT = 34;
export const BAR_TOP = 4;
export const BAR_HEIGHT = 22;
export const ROW_PAD_BOTTOM = 8;
export const DRAG_HANDLE_WIDTH = 9;
/** Average glyph width of the bar label in viewBox units, for fitting text without measuring. */
const CHAR_WIDTH = 6.4;
const MIN_LABEL_CHARS = 3;
/** Colour slots 1..7 are for facilities; slot 8 (red) is kept for the credential diamonds. 0 means "no facility". */
const FACILITY_SLOTS = 7;

export interface TimelineOptions {
  zoom: TimelineZoom;
  group: TimelineGroup;
  colour: TimelineColour;
}

export interface TickLayout {
  x: number;
  label: string;
  /** `month` ticks carry the month name, `week` ticks (month zoom only) the day of the month. */
  kind: 'month' | 'week';
  date: string;
}

export interface MarkerLayout {
  key: string;
  kind: 'credential' | 'jobStart';
  /** Centre of the marked day. */
  x: number;
  y: number;
  date: string;
  expired: boolean;
  /** The sentence for the tooltip, the `<title>` and the table: "BLS expires 20 Nov — 6 weeks before end". */
  text: string;
}

export interface BarLayout {
  key: string;
  assignmentId: string;
  ticketId: string;
  rowKey: string;
  laneKey: string;
  candidateName: string;
  jobTitle: string;
  x: number;
  y: number;
  width: number;
  height: number;
  /** The part up to the original end (the whole bar when it was never extended). */
  mainWidth: number;
  tail: { x: number; width: number } | null;
  planned: { x: number; width: number } | null;
  clippedStart: boolean;
  clippedEnd: boolean;
  label: string;
  /** 0 = no colour of its own (a bar with no facility, in facility colouring). */
  colourSlot: number;
  pattern: TimelinePattern;
  /** Chunk 67a: true for a Cancelled bar, which is drawn as an outline. */
  hollow: boolean;
  status: AssignmentStatusConstants;
  statusLabel: string;
  /** Chunk 62a: the deal band in words ("Thin"), or null when the server sent none (no ViewRates, or no rates on the assignment). */
  marginBand: string | null;
  startDate: string;
  endDate: string;
  canExtend: boolean;
  /** x of the drag handle at the right end, or null when the bar cannot be extended or its end is clipped. */
  handleX: number | null;
  markers: MarkerLayout[];
  /** Everything a screen reader hears when the bar is focused. */
  ariaLabel: string;
  /** The same facts, one per line, for the focus and hover tooltip. */
  tooltip: string[];
}

export interface RowLayout {
  key: string;
  candidateId: string;
  name: string;
  y: number;
  height: number;
  laneKey: string;
  /** Oldest start first. */
  bars: BarLayout[];
}

export interface LaneLayout {
  key: string;
  label: string;
  /** Clinicians in the lane. */
  count: number;
  showHeader: boolean;
  headerY: number;
  headerHeight: number;
  rows: RowLayout[];
}

export interface LegendEntry {
  label: string;
  slot: number;
  pattern: TimelinePattern;
}

export interface TimelineLayout {
  from: string;
  to: string;
  today: string;
  dayCount: number;
  pxPerDay: number;
  width: number;
  height: number;
  axisHeight: number;
  ticks: TickLayout[];
  /** x of the today line (centre of today), or null when today is outside the window. */
  todayX: number | null;
  lanes: LaneLayout[];
  rows: RowLayout[];
  bars: BarLayout[];
  /** What the colours mean: facilities or statuses, depending on the colouring. */
  legend: LegendEntry[];
  /** The fill patterns, which always mean the status. */
  statusLegend: LegendEntry[];
  isEmpty: boolean;
}

// ---- dates

export function dayNumber(iso: string): number {
  const [y, m, d] = iso.split('-').map(Number);
  return Math.floor(Date.UTC(y, m - 1, d) / 86_400_000);
}

export function isoOfDay(day: number): string {
  return new Date(day * 86_400_000).toISOString().slice(0, 10);
}

/** The first day of the month `months` after `iso`'s month (negative goes back), same day number clamped to the month's length. */
export function addMonths(iso: string, months: number): string {
  const [y, m, d] = iso.split('-').map(Number);
  const target = new Date(Date.UTC(y, m - 1 + months, 1));
  const last = new Date(Date.UTC(target.getUTCFullYear(), target.getUTCMonth() + 1, 0)).getUTCDate();
  return new Date(Date.UTC(target.getUTCFullYear(), target.getUTCMonth(), Math.min(d, last))).toISOString().slice(0, 10);
}

/** The request window: from one month before `todayIso` for `totalMonths` months (the server allows at most 18). */
export function buildWindow(todayIso: string, totalMonths: number): { from: string; to: string } {
  const from = addMonths(todayIso, -1);
  return { from, to: addMonths(from, totalMonths) };
}

function monthName(iso: string): string {
  return new Date(dayNumber(iso) * 86_400_000).toLocaleDateString('en-GB', { month: 'short', timeZone: 'UTC' });
}

function yearOf(iso: string): string {
  return iso.slice(0, 4);
}

// ---- wording

/** "6 weeks before end", "3 days before end", "on the last day". */
export function beforeEndPhrase(days: number): string {
  if (days <= 0) return 'on the last day';
  if (days < 14) return days === 1 ? '1 day before end' : `${days} days before end`;
  return `${Math.round(days / 7)} weeks before end`;
}

/** "BLS expires 20 Nov — 6 weeks before end" (a lapsed one says "expired"). */
export function markerText(marker: Pick<AssignmentTimelineMarkerModel, 'kind' | 'label' | 'date' | 'daysBeforeEnd' | 'isExpired'>): string {
  if (marker.kind === AssignmentMarkerKindConstants.JobStart) return `Job start ${shortDate(marker.date)}`;
  const verb = marker.isExpired ? 'expired' : 'expires';
  return `${marker.label} ${verb} ${shortDate(marker.date)} — ${beforeEndPhrase(marker.daysBeforeEnd ?? 0)}`;
}

/** The extension tail starts the day after the original end; none when never extended or the early end came before it. */
export function tailStart(originalEnd: string | null | undefined, endDate: string): string | null {
  return originalEnd && originalEnd < endDate ? addDays(originalEnd, 1) : null;
}

function barLabelText(bar: AssignmentTimelineBarModel): string {
  return bar.facility?.trim() || bar.jobTitle;
}

function fitLabel(text: string, widthPx: number): string {
  const chars = Math.floor((widthPx - 12) / CHAR_WIDTH);
  if (chars < MIN_LABEL_CHARS) return '';
  return text.length <= chars ? text : `${text.slice(0, Math.max(1, chars - 1)).trimEnd()}…`;
}

const PATTERN: Record<AssignmentStatusConstants, TimelinePattern> = {
  [AssignmentStatusConstants.Scheduled]: 'stripes',
  [AssignmentStatusConstants.Active]: 'solid',
  [AssignmentStatusConstants.Completed]: 'dots',
  [AssignmentStatusConstants.EndedEarly]: 'cross',
  [AssignmentStatusConstants.Cancelled]: 'hollow',
};

const STATUS_SLOT: Record<AssignmentStatusConstants, number> = {
  [AssignmentStatusConstants.Scheduled]: 1,
  [AssignmentStatusConstants.Active]: 3,
  [AssignmentStatusConstants.Completed]: 7,
  [AssignmentStatusConstants.EndedEarly]: 2,
  [AssignmentStatusConstants.Cancelled]: 2,
};

/** Band colours: Thin takes the warm slot, Strong the green one; the band is also printed in the bar label, the tooltip, the aria label and the table, so colour is never the only cue. */
const BAND_SLOT: Record<MarginBandConstants, number> = {
  [MarginBandConstants.Thin]: 2,
  [MarginBandConstants.Healthy]: 4,
  [MarginBandConstants.Strong]: 3,
};
const BAND_ORDER = [MarginBandConstants.Thin, MarginBandConstants.Healthy, MarginBandConstants.Strong];

/** The band as words: "Thin margin". */
export function bandWords(band: MarginBandConstants | null | undefined): string | null {
  return band ? `${band} margin` : null;
}

const STATUS_ORDER = [AssignmentStatusConstants.Scheduled, AssignmentStatusConstants.Active, AssignmentStatusConstants.Completed, AssignmentStatusConstants.EndedEarly, AssignmentStatusConstants.Cancelled];

/** Chunk 67a: who called it off and why in words ("Facility · Census low"), or null for a row from before the fall-off record (neither is known). */
export function calledOffText(bar: Pick<AssignmentTimelineBarModel, 'cancelledBy' | 'cancellationReasonName'>): string | null {
  const parts = [bar.cancelledBy as AssignmentCancelledByConstants | null | undefined, bar.cancellationReasonName?.trim()].filter((p) => !!p);
  return parts.length > 0 ? parts.join(' · ') : null;
}

/** Chunk 67a: the "Show cancelled" switch. Cancelled bars are left out, and so is a clinician who is left with no bar, so the sentence, the chart and the table all agree. */
export function filterCancelled(model: AssignmentTimelineModel, showCancelled: boolean): AssignmentTimelineModel {
  if (showCancelled) return model;
  return {
    ...model,
    rows: model.rows.map((r) => ({ ...r, bars: r.bars.filter((b) => b.status !== AssignmentStatusConstants.Cancelled) })).filter((r) => r.bars.length > 0),
  };
}

/** "Ada Nurse, Cedar Grove, Nights, Active, 6 Oct to 4 Jan (13 weeks), extended once from 4 Jan; BLS expires 20 Nov — 6 weeks before end." */
export function barAriaLabel(name: string, bar: AssignmentTimelineBarModel, markers: string[]): string {
  const parts = [name, bar.facility?.trim() || bar.jobTitle];
  if (bar.shift) parts.push(bar.shift);
  const calledOff = calledOffText(bar);
  if (bar.status === AssignmentStatusConstants.Cancelled) parts.push(`cancelled before start${calledOff ? ` · ${calledOff}` : ''}`);
  else parts.push(statusView(bar.status).label);
  const band = bandWords(bar.marginBand);
  if (band) parts.push(band);
  const days = dayNumber(bar.endDate) - dayNumber(bar.startDate) + 1;
  parts.push(`${shortDate(bar.startDate)} to ${shortDate(bar.endDate)} (${durationLabel(days)})`);
  if (bar.extensionCount > 0) {
    parts.push(bar.extensionCount === 1 ? 'extended once' : `extended ${bar.extensionCount} times`);
    if (bar.originalEndDate) parts.push(`original end ${shortDate(bar.originalEndDate)}`);
  }
  if (bar.status === AssignmentStatusConstants.EndedEarly && bar.plannedEndDate) parts.push(`planned end was ${shortDate(bar.plannedEndDate)}`);
  if (bar.status === AssignmentStatusConstants.EndedEarly && calledOff) parts.push(`called off by ${calledOff}`);
  let text = parts.join(', ');
  if (markers.length > 0) text += `. ${markers.join('. ')}`;
  return `${text}.`;
}

// ---- layout

function laneOf(bar: AssignmentTimelineBarModel, group: TimelineGroup): { key: string; label: string } {
  if (group === 'facility') {
    const name = bar.facility?.trim();
    return name ? { key: `f:${name}`, label: name } : { key: 'f:', label: 'No facility' };
  }
  if (group === 'recruiter') {
    return bar.recruiterUserId ? { key: `r:${bar.recruiterUserId}`, label: bar.recruiterName?.trim() || 'Recruiter' } : { key: 'r:', label: 'No recruiter' };
  }
  return { key: 'all', label: 'All clinicians' };
}

/** Greedy track assignment: bars of one clinician that overlap in time go on separate tracks. Input must be sorted by start. */
export function assignTracks(bars: { startDate: string; endDate: string }[]): number[] {
  const trackEnds: number[] = [];
  return bars.map((bar) => {
    const start = dayNumber(bar.startDate);
    let track = trackEnds.findIndex((end) => end < start);
    if (track < 0) {
      track = trackEnds.length;
      trackEnds.push(0);
    }
    trackEnds[track] = dayNumber(bar.endDate);
    return track;
  });
}

function buildTicks(from: string, to: string, pxPerDay: number, zoom: TimelineZoom): TickLayout[] {
  const first = dayNumber(from);
  const last = dayNumber(to);
  const ticks: TickLayout[] = [];
  const xOf = (day: number) => (day - first) * pxPerDay;
  // Month starts, labelled with the month (and the year on the first tick and every January).
  let cursor = from.slice(0, 7) + '-01';
  if (cursor < from) cursor = addMonths(cursor, 1);
  let firstMonth = true;
  while (dayNumber(cursor) <= last) {
    const showYear = firstMonth || cursor.slice(5, 7) === '01';
    ticks.push({ x: xOf(dayNumber(cursor)), label: showYear ? `${monthName(cursor)} ${yearOf(cursor)}` : monthName(cursor), kind: 'month', date: cursor });
    firstMonth = false;
    cursor = addMonths(cursor, 1);
  }
  if (zoom === 'month') {
    // Mondays: 1970-01-01 was a Thursday, so a day number d is a Monday when (d + 3) % 7 === 0.
    for (let day = first; day <= last; day++) {
      if ((day + 3) % 7 === 0) ticks.push({ x: xOf(day), label: String(Number(isoOfDay(day).slice(8, 10))), kind: 'week', date: isoOfDay(day) });
    }
  }
  return ticks.sort((a, b) => a.x - b.x || (a.kind === 'month' ? -1 : 1));
}

export function buildTimelineLayout(model: AssignmentTimelineModel, options: TimelineOptions): TimelineLayout {
  const pxPerDay = PX_PER_DAY[options.zoom];
  const first = dayNumber(model.from);
  const last = dayNumber(model.to);
  const dayCount = last - first + 1;
  const width = dayCount * pxPerDay;
  const xOf = (iso: string) => (dayNumber(iso) - first) * pxPerDay;
  const clampX = (x: number) => Math.min(width, Math.max(0, x));

  const facilityNames = [...new Set([...model.facilities, ...model.rows.flatMap((r) => r.bars.map((b) => b.facility?.trim() ?? '')).filter((n) => n)])].sort((a, b) => a.localeCompare(b));
  const facilitySlot = (facility: string | null | undefined): number => {
    const name = facility?.trim();
    if (!name) return 0;
    return (facilityNames.indexOf(name) % FACILITY_SLOTS) + 1;
  };

  // Group the bars into lanes, each lane into one row per clinician.
  interface Entry {
    row: AssignmentTimelineRowModel;
    bars: AssignmentTimelineBarModel[];
  }
  const laneEntries = new Map<string, { label: string; entries: Map<string, Entry> }>();
  for (const row of model.rows) {
    for (const bar of row.bars) {
      const lane = laneOf(bar, options.group);
      let laneBucket = laneEntries.get(lane.key);
      if (!laneBucket) laneEntries.set(lane.key, (laneBucket = { label: lane.label, entries: new Map() }));
      let entry = laneBucket.entries.get(row.candidateId);
      if (!entry) laneBucket.entries.set(row.candidateId, (entry = { row, bars: [] }));
      entry.bars.push(bar);
    }
  }
  const laneKeys = [...laneEntries.keys()].sort((a, b) => {
    const la = laneEntries.get(a)!.label;
    const lb = laneEntries.get(b)!.label;
    // "No facility" / "No recruiter" sink to the bottom.
    const aNone = a.endsWith(':') ? 1 : 0;
    const bNone = b.endsWith(':') ? 1 : 0;
    return aNone - bNone || la.localeCompare(lb);
  });

  const showHeaders = options.group !== 'none';
  const lanes: LaneLayout[] = [];
  const rows: RowLayout[] = [];
  const bars: BarLayout[] = [];
  let y = AXIS_HEIGHT;

  for (const laneKey of laneKeys) {
    const bucket = laneEntries.get(laneKey)!;
    const lane: LaneLayout = { key: laneKey, label: bucket.label, count: bucket.entries.size, showHeader: showHeaders, headerY: y, headerHeight: showHeaders ? LANE_HEADER_HEIGHT : 0, rows: [] };
    if (showHeaders) y += LANE_HEADER_HEIGHT;

    const entries = [...bucket.entries.values()].sort((a, b) => a.row.name.localeCompare(b.row.name, undefined, { sensitivity: 'base' }) || a.row.candidateId.localeCompare(b.row.candidateId));
    for (const entry of entries) {
      const sorted = [...entry.bars].sort((a, b) => a.startDate.localeCompare(b.startDate) || a.endDate.localeCompare(b.endDate) || a.assignmentId.localeCompare(b.assignmentId));
      const tracks = assignTracks(sorted);
      const trackCount = Math.max(1, ...tracks.map((t) => t + 1));
      const rowKey = `${laneKey}|${entry.row.candidateId}`;
      const rowLayout: RowLayout = { key: rowKey, candidateId: entry.row.candidateId, name: entry.row.name, y, height: trackCount * TRACK_HEIGHT + ROW_PAD_BOTTOM, laneKey, bars: [] };

      sorted.forEach((bar, i) => {
        const barY = y + BAR_TOP + tracks[i] * TRACK_HEIGHT;
        const startX = xOf(bar.startDate);
        const endX = xOf(bar.endDate) + pxPerDay;
        const x = clampX(startX);
        const right = clampX(endX);
        const barWidth = Math.max(pxPerDay, right - x);
        const tailFrom = tailStart(bar.originalEndDate, bar.endDate);
        const tailX = tailFrom ? clampX(xOf(tailFrom)) : null;
        const tail = tailX !== null && tailX < right ? { x: tailX, width: right - tailX } : null;
        const mainWidth = tail ? tail.x - x : barWidth;
        const plannedX = right;
        const plannedRight = bar.status === AssignmentStatusConstants.EndedEarly && bar.plannedEndDate ? clampX(xOf(bar.plannedEndDate) + pxPerDay) : null;
        const planned = plannedRight !== null && plannedRight > plannedX ? { x: plannedX, width: plannedRight - plannedX } : null;
        const status = statusView(bar.status);

        const markers: MarkerLayout[] = bar.markers.map((m, mi) => {
          const credential = m.kind === AssignmentMarkerKindConstants.CredentialExpiry;
          return {
            key: `${bar.assignmentId}:${mi}`,
            kind: credential ? 'credential' : 'jobStart',
            x: clampX(xOf(m.date) + pxPerDay / 2),
            y: credential ? barY + BAR_HEIGHT : barY,
            date: m.date,
            expired: m.isExpired,
            text: markerText(m),
          };
        });
        const markerSentences = markers.map((m) => m.text);
        const extendedLine = bar.extensionCount > 0 ? `Extended ${bar.extensionCount === 1 ? 'once' : `${bar.extensionCount} times`}${bar.originalEndDate ? `, original end ${shortDate(bar.originalEndDate)}` : ''}` : null;
        const plannedLine = bar.status === AssignmentStatusConstants.EndedEarly && bar.plannedEndDate ? `Planned end was ${shortDate(bar.plannedEndDate)}` : null;
        const calledOff = calledOffText(bar);
        const hollow = PATTERN[bar.status] === 'hollow';
        const tooltip = [
          `${entry.row.name} · ${bar.jobTitle}`,
          [bar.facility?.trim(), bar.shift?.trim()].filter((p) => p).join(' · ') || 'No facility or shift recorded',
          `${status.label}: ${shortDate(bar.startDate)} to ${shortDate(bar.endDate)}`,
          ...(bar.status === AssignmentStatusConstants.Cancelled ? [`Cancelled before start${calledOff ? ` · ${calledOff}` : ''}`] : []),
          ...(bar.status === AssignmentStatusConstants.EndedEarly && calledOff ? [`Called off by ${calledOff}`] : []),
          ...(bandWords(bar.marginBand) ? [bandWords(bar.marginBand)!] : []),
          ...(extendedLine ? [extendedLine] : []),
          ...(plannedLine ? [plannedLine] : []),
          ...markerSentences,
        ];

        const layout: BarLayout = {
          key: bar.assignmentId,
          assignmentId: bar.assignmentId,
          ticketId: bar.ticketId,
          rowKey,
          laneKey,
          candidateName: entry.row.name,
          jobTitle: bar.jobTitle,
          x,
          y: barY,
          width: barWidth,
          height: BAR_HEIGHT,
          mainWidth,
          tail,
          planned,
          clippedStart: startX < 0,
          clippedEnd: endX > width,
          label: fitLabel(`${hollow ? 'Cancelled · ' : ''}${options.colour === 'margin' ? `${bar.marginBand ?? 'No rates'}: ${barLabelText(bar)}` : barLabelText(bar)}`, barWidth),
          colourSlot: options.colour === 'status' ? STATUS_SLOT[bar.status] : options.colour === 'margin' ? (bar.marginBand ? BAND_SLOT[bar.marginBand] : 0) : facilitySlot(bar.facility),
          pattern: PATTERN[bar.status],
          hollow,
          status: bar.status,
          statusLabel: status.label,
          marginBand: bar.marginBand ?? null,
          startDate: bar.startDate,
          endDate: bar.endDate,
          canExtend: bar.canExtend,
          handleX: bar.canExtend && endX <= width ? right - DRAG_HANDLE_WIDTH : null,
          markers,
          ariaLabel: barAriaLabel(entry.row.name, bar, markerSentences),
          tooltip,
        };
        rowLayout.bars.push(layout);
        bars.push(layout);
      });

      lane.rows.push(rowLayout);
      rows.push(rowLayout);
      y += rowLayout.height;
    }
    lanes.push(lane);
  }

  const todayDay = dayNumber(model.today);
  const legend: LegendEntry[] =
    options.colour === 'status'
      ? STATUS_ORDER.map((s) => ({ label: statusView(s).label, slot: STATUS_SLOT[s], pattern: PATTERN[s] }))
      : options.colour === 'margin'
        ? [...BAND_ORDER.map((b) => ({ label: bandWords(b)!, slot: BAND_SLOT[b], pattern: 'solid' as BarPattern })), ...(bars.some((b) => b.marginBand === null) ? [{ label: 'No rates', slot: 0, pattern: 'solid' as BarPattern }] : [])]
        : [
          ...facilityNames.map((name) => ({ label: name, slot: facilitySlot(name), pattern: 'solid' as BarPattern })),
          ...(bars.some((b) => b.colourSlot === 0) ? [{ label: 'No facility', slot: 0, pattern: 'solid' as BarPattern }] : []),
        ];

  return {
    from: model.from,
    to: model.to,
    today: model.today,
    dayCount,
    pxPerDay,
    width,
    height: Math.max(y, AXIS_HEIGHT + TRACK_HEIGHT),
    axisHeight: AXIS_HEIGHT,
    ticks: buildTicks(model.from, model.to, pxPerDay, options.zoom),
    todayX: todayDay >= first && todayDay <= last ? (todayDay - first) * pxPerDay + pxPerDay / 2 : null,
    lanes,
    rows,
    bars,
    legend,
    statusLegend: STATUS_ORDER.map((s) => ({ label: statusView(s).label, slot: 0, pattern: PATTERN[s] })),
    isEmpty: bars.length === 0,
  };
}

// ---- interaction

export type NavigationKey = 'ArrowLeft' | 'ArrowRight' | 'ArrowUp' | 'ArrowDown' | 'Home' | 'End';

/**
 * Where the keyboard goes from the focused bar: Left / Right to the neighbour in the same row, Up / Down to the nearest-in-time bar of the next / previous row (across swimlanes),
 * Home / End to the first / last bar of the row. Returns the bar to focus, or null when there is nowhere to go.
 */
export function navigateBars(layout: TimelineLayout, fromKey: string, key: NavigationKey): string | null {
  const rowIndex = layout.rows.findIndex((r) => r.bars.some((b) => b.key === fromKey));
  if (rowIndex < 0) return null;
  const row = layout.rows[rowIndex];
  const index = row.bars.findIndex((b) => b.key === fromKey);
  const current = row.bars[index];

  switch (key) {
    case 'ArrowLeft':
      return index > 0 ? row.bars[index - 1].key : null;
    case 'ArrowRight':
      return index < row.bars.length - 1 ? row.bars[index + 1].key : null;
    case 'Home':
      return row.bars[0].key === fromKey ? null : row.bars[0].key;
    case 'End':
      return row.bars[row.bars.length - 1].key === fromKey ? null : row.bars[row.bars.length - 1].key;
    case 'ArrowUp':
    case 'ArrowDown': {
      const target = layout.rows[rowIndex + (key === 'ArrowDown' ? 1 : -1)];
      if (!target || target.bars.length === 0) return null;
      return target.bars.reduce((best, b) => (Math.abs(b.x - current.x) < Math.abs(best.x - current.x) ? b : best)).key;
    }
  }
}

/**
 * The end date a drag of the bar's right end proposes: the end moved by the whole days the pointer travelled, held to the window. Null when that is not later than the current end
 * (nothing to extend: the dialog is never opened for a drag back or a click). Never saves anything.
 */
export function draggedEndDate(endDate: string, deltaPx: number, pxPerDay: number, windowTo: string): string | null {
  const days = Math.round(deltaPx / pxPerDay);
  if (days <= 0) return null;
  const proposed = addDays(endDate, days);
  const capped = proposed > windowTo ? windowTo : proposed;
  return capped > endDate ? capped : null;
}

// ---- text and table

/** One sentence for the chart, the SVG description and the table caption. */
export function describeTimeline(model: AssignmentTimelineModel): string {
  const bars = model.rows.flatMap((r) => r.bars);
  if (bars.length === 0) return `No assignments between ${shortDate(model.from)} ${model.from.slice(0, 4)} and ${shortDate(model.to)} ${model.to.slice(0, 4)}.`;
  const people = model.rows.length;
  const thirty = dayNumber(model.today) + 30;
  const endingSoon = bars.filter((b) => b.status === AssignmentStatusConstants.Active && dayNumber(b.endDate) <= thirty).length;
  const diamonds = bars.reduce((sum, b) => sum + b.markers.filter((m) => m.kind === AssignmentMarkerKindConstants.CredentialExpiry).length, 0);
  const parts = [
    `${bars.length} ${bars.length === 1 ? 'assignment' : 'assignments'} for ${people} ${people === 1 ? 'clinician' : 'clinicians'} between ${shortDate(model.from)} ${model.from.slice(0, 4)} and ${shortDate(model.to)} ${model.to.slice(0, 4)}`,
  ];
  const cancelled = bars.filter((b) => b.status === AssignmentStatusConstants.Cancelled).length;
  if (cancelled > 0) parts.push(`${cancelled} ${cancelled === 1 ? 'was' : 'were'} cancelled before the start`);
  if (endingSoon > 0) parts.push(`${endingSoon} ${endingSoon === 1 ? 'ends' : 'end'} within 30 days`);
  if (diamonds > 0) parts.push(`${diamonds} ${diamonds === 1 ? 'credential expires' : 'credentials expire'} inside an assignment`);
  return `${parts.join('; ')}.`;
}

export interface TimelineTableRow {
  key: string;
  ticketId: string;
  name: string;
  job: string;
  facility: string;
  shift: string;
  start: string;
  end: string;
  status: string;
  /** Chunk 62a: the deal band in words, or '' when none was sent. */
  margin: string;
  notes: string[];
  markers: string[];
}

/** The data table: one line per bar, the same facts as the chart in words (accessibility and print). */
export function buildTableRows(layout: TimelineLayout, model: AssignmentTimelineModel): TimelineTableRow[] {
  const byId = new Map(model.rows.flatMap((r) => r.bars.map((b) => [b.assignmentId, b] as const)));
  return layout.rows.flatMap((row) =>
    row.bars.map((bar) => {
      const source = byId.get(bar.assignmentId)!;
      const notes: string[] = [];
      if (source.extensionCount > 0) notes.push(`Extended ${source.extensionCount === 1 ? 'once' : `${source.extensionCount} times`}${source.originalEndDate ? `, original end ${shortDate(source.originalEndDate)}` : ''}`);
      if (source.status === AssignmentStatusConstants.EndedEarly && source.plannedEndDate) notes.push(`Planned end was ${shortDate(source.plannedEndDate)}`);
      const calledOff = calledOffText(source);
      if (source.status === AssignmentStatusConstants.Cancelled) notes.push(`Cancelled before start${calledOff ? ` · ${calledOff}` : ''}`);
      if (source.status === AssignmentStatusConstants.EndedEarly && calledOff) notes.push(`Called off by ${calledOff}`);
      return {
        key: bar.key,
        ticketId: bar.ticketId,
        name: row.name,
        job: source.jobTitle,
        facility: source.facility?.trim() ?? '',
        shift: source.shift?.trim() ?? '',
        start: shortDate(bar.startDate),
        end: shortDate(bar.endDate),
        status: bar.statusLabel,
        margin: bandWords(source.marginBand) ?? '',
        notes,
        markers: bar.markers.map((m) => m.text),
      };
    }),
  );
}
