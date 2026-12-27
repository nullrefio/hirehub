import { BookedGpReportModel } from '../../../api/models/booked-gp-report-model';
import { ClearToStartModel } from '../../../api/models/clear-to-start-model';
import { CredentialReadinessMissingModel } from '../../../api/models/credential-readiness-missing-model';
import { READINESS_REASON_TEXT } from '../../../shared/components/kanban-card/card-pills';
import { HeadsOnBillingReportModel } from '../../../api/models/heads-on-billing-report-model';
import { niceCountScale, niceScale, shortDate } from '../../../shared/components/charts/chart-scale';
import { GoalLine, verticalGoalLine } from '../../../shared/components/charts/goal-line-model';
import { dollars, shareText } from '../spread/spread-model';

/**
 * Chunk 64a: the pure part of the Analytics "Owner" tab (revenue on the books and heads on billing): turns the two API reports into chart layouts, one-sentence summaries,
 * notes, table rows and the per-week readout the keyboard cursor announces. No Angular, no DOM. The server does every sum (and withholds money without ViewRates or under five
 * assignments); nothing here computes a figure of its own beyond stacking the bands.
 */

export const OWNER_WIDTH = 720;
export const OWNER_HEIGHT = 300;
export const OWNER_MARGIN = { top: 26, right: 20, bottom: 44, left: 56 };

/** The horizons on offer for revenue on the books (the server allows 1 to 26). */
export const OWNER_WEEK_CHOICES = [13, 26] as const;
export type OwnerWeeks = (typeof OWNER_WEEK_CHOICES)[number];
export const OWNER_DEFAULT_WEEKS: OwnerWeeks = 13;

const plotLeft = OWNER_MARGIN.left;
const plotRight = OWNER_WIDTH - OWNER_MARGIN.right;
const plotTop = OWNER_MARGIN.top;
const plotBottom = OWNER_HEIGHT - OWNER_MARGIN.bottom;
const plotWidth = plotRight - plotLeft;
const plotHeight = plotBottom - plotTop;

const round = (n: number): number => Math.round(n * 100) / 100;
const plural = (n: number, one: string, many: string) => `${n} ${n === 1 ? one : many}`;

/** The x of week `index` of `count`: evenly spread, a single week in the middle. */
export function weekX(index: number, count: number): number {
  return count <= 1 ? round((plotLeft + plotRight) / 2) : round(plotLeft + (index / (count - 1)) * plotWidth);
}

/** The week nearest to an x in chart units (pointer position), for the cursor. */
export function nearestWeekIndex(x: number, count: number): number {
  if (count <= 1) return 0;
  return Math.min(count - 1, Math.max(0, Math.round(((x - plotLeft) / plotWidth) * (count - 1))));
}

/** "$40k" for an axis label; small values stay whole dollars. */
export function moneyTick(value: number): string {
  if (value >= 1000) return `$${Math.round((value / 1000) * 10) / 10}k`;
  return `$${Math.round(value)}`;
}

export interface OwnerTick {
  value: number;
  y: number;
  text: string;
}
export interface OwnerXTick {
  index: number;
  x: number;
  text: string;
}

function xTicks(labels: string[]): OwnerXTick[] {
  const step = Math.max(1, Math.ceil(labels.length / 8));
  const ticks: OwnerXTick[] = [];
  labels.forEach((label, index) => {
    if (index % step === 0) ticks.push({ index, x: weekX(index, labels.length), text: shortDate(label) });
  });
  return ticks;
}

const line = (points: { x: number; y: number }[]): string => points.map((p, i) => `${i === 0 ? 'M' : 'L'}${p.x} ${p.y}`).join(' ');

/** A closed band between two y lines over the same xs. */
function band(xs: number[], upper: number[], lower: number[]): string {
  if (xs.length === 0) return '';
  const top = xs.map((x, i) => `${i === 0 ? 'M' : 'L'}${x} ${upper[i]}`);
  const back = xs.map((x, i) => `L${x} ${lower[i]}`).reverse();
  return `${top.join(' ')} ${back.join(' ')} Z`;
}

// ---------------------------------------------------------------- booked GP

export interface BookedGpPoint {
  index: number;
  x: number;
  weekStart: string;
  weekEnd: string;
  contracted: number;
  upside: number;
  expected: number | null;
  endingCount: number;
  contractedCount: number;
  yContracted: number;
  yTop: number;
  yExpected: number | null;
  /** The sentence the cursor announces. */
  readout: string;
}

export interface BookedGpChart {
  /** True when there is nothing to draw (no weeks, money withheld or hidden). */
  isEmpty: boolean;
  emptyText: string;
  hasExpected: boolean;
  hasUpside: boolean;
  width: number;
  height: number;
  plotLeft: number;
  plotRight: number;
  plotTop: number;
  plotBottom: number;
  ticks: OwnerTick[];
  xTicks: OwnerXTick[];
  points: BookedGpPoint[];
  contractedPath: string;
  upsidePath: string;
  expectedPath: string;
}

function emptyBookedGp(emptyText: string): BookedGpChart {
  return {
    isEmpty: true, emptyText, hasExpected: false, hasUpside: false, width: OWNER_WIDTH, height: OWNER_HEIGHT, plotLeft, plotRight, plotTop, plotBottom,
    ticks: [], xTicks: [], points: [], contractedPath: '', upsidePath: '', expectedPath: '',
  };
}

export function bookedGpWeekReadout(p: Pick<BookedGpPoint, 'weekStart' | 'contracted' | 'upside' | 'expected' | 'endingCount' | 'contractedCount'>, current: boolean): string {
  const parts = [`${dollars(p.contracted)} contracted from ${plural(p.contractedCount, 'assignment', 'assignments')}`];
  if (p.endingCount > 0) parts.push(`${dollars(p.upside)} more if the ${plural(p.endingCount, 'assignment', 'assignments')} ending ${p.endingCount === 1 ? 'is' : 'are'} extended`);
  if (p.expected !== null) parts.push(`${dollars(p.expected)} expected`);
  return `Week of ${shortDate(p.weekStart)}${current ? ' (this week)' : ''}: ${parts.join('; ')}.`;
}

/** The stacked areas (Contracted, then Upside on top) and the dashed Expected line. */
export function buildBookedGpChart(report: BookedGpReportModel | null): BookedGpChart {
  if (!report) return emptyBookedGp('Nothing to chart yet.');
  if (report.ratesHidden) return emptyBookedGp('Rates are hidden for you, so there is no money to chart.');
  if (report.isSuppressed) return emptyBookedGp(`Fewer than ${report.minimumSampleSize} assignments with rates: the money is withheld.`);
  if (report.weeks.length === 0 || report.assignmentCount === 0) return emptyBookedGp('No assignment is on the books for these weeks.');

  const weeks = report.weeks;
  const count = weeks.length;
  const contracted = weeks.map((w) => w.contracted ?? 0);
  const upside = weeks.map((w) => w.upside ?? 0);
  const expected = weeks.map((w) => w.expected ?? null);
  const hasExpected = expected.some((e) => e !== null);
  const top = Math.max(0, ...weeks.map((w, i) => Math.max(contracted[i] + upside[i], expected[i] ?? 0)));
  const scale = niceScale(top);
  const y = (v: number): number => round(plotBottom - (v / scale.top) * plotHeight);

  const xs = weeks.map((_w, i) => weekX(i, count));
  const points: BookedGpPoint[] = weeks.map((w, i) => {
    const point = {
      index: i, x: xs[i], weekStart: w.weekStart, weekEnd: w.weekEnd, contracted: contracted[i], upside: upside[i], expected: expected[i], endingCount: w.endingCount, contractedCount: w.contractedCount,
      yContracted: y(contracted[i]), yTop: y(contracted[i] + upside[i]), yExpected: expected[i] === null ? null : y(expected[i] as number),
    };
    return { ...point, readout: bookedGpWeekReadout(point, i === 0) };
  });

  // The expected line skips weeks without a figure (it breaks rather than drawing through nothing).
  let expectedPath = '';
  let pen = false;
  for (const p of points) {
    if (p.yExpected === null) {
      pen = false;
      continue;
    }
    expectedPath += `${pen ? 'L' : expectedPath ? ' M' : 'M'}${p.x} ${p.yExpected}`;
    pen = true;
  }

  return {
    isEmpty: false,
    emptyText: '',
    hasExpected,
    hasUpside: upside.some((u) => u > 0),
    width: OWNER_WIDTH,
    height: OWNER_HEIGHT,
    plotLeft, plotRight, plotTop, plotBottom,
    ticks: scale.ticks.map((value) => ({ value, y: y(value), text: moneyTick(value) })),
    xTicks: xTicks(weeks.map((w) => w.weekStart)),
    points,
    contractedPath: band(xs, points.map((p) => p.yContracted), xs.map(() => plotBottom)),
    upsidePath: band(xs, points.map((p) => p.yTop), points.map((p) => p.yContracted)),
    expectedPath,
  };
}

export function describeBookedGp(report: BookedGpReportModel): string {
  const weeks = plural(report.weekCount, 'week', 'weeks');
  if (report.ratesHidden) return 'Rates are hidden for you, so the money is not shown.';
  if (report.assignmentCount === 0) return `No assignment is on the books for the next ${weeks}.`;
  if (report.isSuppressed) return `${plural(report.assignmentCount, 'assignment', 'assignments')} on the books: fewer than ${report.minimumSampleSize}, so the money is withheld.`;
  const parts = [`${dollars(report.totalContracted)} is contracted over the next ${weeks}`];
  if (report.endingCount > 0 && (report.totalUpside ?? 0) > 0) {
    parts.push(`${plural(report.endingCount, 'assignment', 'assignments')} ending without an extension could add ${dollars(report.totalUpside)}`);
  }
  if (report.totalExpected !== null && report.totalExpected !== undefined && report.extensionRate !== null && report.extensionRate !== undefined) {
    parts.push(`expected ${dollars(report.totalExpected)} at your ${shareText(report.extensionRate)} extension rate`);
  }
  return `${parts.join('; ')}.`;
}

/** The sentences under the chart: what is hidden, what is left out and how the expected line is made. */
export function bookedGpNotes(report: BookedGpReportModel): string[] {
  const notes: string[] = [];
  if (report.ratesHidden) {
    notes.push('You do not have access to rates, so the dollar figures are not shown.');
    return notes;
  }
  if (report.isSuppressed) notes.push(`Fewer than ${report.minimumSampleSize} assignments have usable rates, so the money is withheld.`);
  if (report.assignmentsWithoutRates > 0) {
    notes.push(`${plural(report.assignmentsWithoutRates, 'assignment has', 'assignments have')} no usable rates recorded and ${report.assignmentsWithoutRates === 1 ? 'is' : 'are'} left out of the money.`);
  }
  if (!report.isSuppressed) {
    if (report.extensionRate === null || report.extensionRate === undefined) {
      notes.push(`Expected is — and there is no expected line: fewer than ${report.minimumSampleSize} assignments ended in the last 12 months, too few to give an extension rate.`);
    } else {
      notes.push(`Expected uses your 12-month extension rate of ${shareText(report.extensionRate)} (${report.extendedCount} of ${report.endedCount} ended assignments were extended).`);
    }
    notes.push('Upside is what an assignment ending inside these weeks would earn over four more weeks if it were extended at its current rates. The first week is the current week in full.');
  }
  return notes;
}

export interface BookedGpTableRow {
  key: string;
  week: string;
  contracted: string;
  upside: string;
  expected: string;
  assignments: number;
  ending: number;
}
export interface BookedGpTable {
  rows: BookedGpTableRow[];
  total: { contracted: string; upside: string; expected: string; assignments: number; ending: number };
}

/** Whole dollars, a dash where the figure is withheld or not available. */
export function buildBookedGpTable(report: BookedGpReportModel): BookedGpTable {
  return {
    rows: report.weeks.map((w) => ({
      key: w.weekStart,
      week: `${shortDate(w.weekStart)} to ${shortDate(w.weekEnd)}`,
      contracted: dollars(w.contracted),
      upside: dollars(w.upside),
      expected: dollars(w.expected),
      assignments: w.contractedCount,
      ending: w.endingCount,
    })),
    total: { contracted: dollars(report.totalContracted), upside: dollars(report.totalUpside), expected: dollars(report.totalExpected), assignments: report.assignmentCount, ending: report.endingCount },
  };
}

// ------------------------------------------------------------ heads on billing

export interface HeadsPoint {
  index: number;
  x: number;
  weekStart: string;
  weekEnd: string;
  heads: number | null;
  isCurrent: boolean;
  isFuture: boolean;
  y: number | null;
  readout: string;
}

export interface HeadsChart {
  isEmpty: boolean;
  emptyText: string;
  width: number;
  height: number;
  plotLeft: number;
  plotRight: number;
  plotTop: number;
  plotBottom: number;
  ticks: OwnerTick[];
  xTicks: OwnerXTick[];
  points: HeadsPoint[];
  /** Weeks up to and including this one: solid. */
  solidPath: string;
  /** From this week on: dashed (booked, not yet worked). Empty when there are no future weeks. */
  dashedPath: string;
  /** The "Today" marker over the current week, or null when the range does not hold it. */
  today: GoalLine | null;
}

function emptyHeads(emptyText: string): HeadsChart {
  return { isEmpty: true, emptyText, width: OWNER_WIDTH, height: OWNER_HEIGHT, plotLeft, plotRight, plotTop, plotBottom, ticks: [], xTicks: [], points: [], solidPath: '', dashedPath: '', today: null };
}

export function headsWeekReadout(p: Pick<HeadsPoint, 'weekStart' | 'heads' | 'isCurrent' | 'isFuture'>): string {
  const when = p.isCurrent ? ' (this week)' : '';
  const heads = p.heads === null ? 'withheld' : plural(p.heads, 'person', 'people');
  const tail = p.isFuture ? ' on billing, from assignments already booked.' : ' on billing.';
  return `Week of ${shortDate(p.weekStart)}${when}: ${heads}${p.heads === null ? '.' : tail}`;
}

/** One line of distinct people on billing per week: past weeks solid, weeks ahead dashed, with a "Today" marker. */
export function buildHeadsChart(report: HeadsOnBillingReportModel | null): HeadsChart {
  if (!report) return emptyHeads('Nothing to chart yet.');
  if (report.isSuppressed) return emptyHeads(`Only ${plural(report.candidateCount, 'person', 'people')} in this range: fewer than ${report.minimumSampleSize}, so the weekly counts are withheld.`);
  if (report.weeks.length === 0) return emptyHeads('No weeks to chart.');

  const weeks = report.weeks;
  const count = weeks.length;
  const scale = niceCountScale(Math.max(0, ...weeks.map((w) => w.heads ?? 0)));
  const y = (v: number): number => round(plotBottom - (v / scale.top) * plotHeight);
  const points: HeadsPoint[] = weeks.map((w, i) => {
    const base = { index: i, x: weekX(i, count), weekStart: w.weekStart, weekEnd: w.weekEnd, heads: w.heads ?? null, isCurrent: w.isCurrent, isFuture: w.isFuture, y: w.heads === null || w.heads === undefined ? null : y(w.heads) };
    return { ...base, readout: headsWeekReadout(base) };
  });

  const currentIndex = points.findIndex((p) => p.isCurrent);
  const firstFuture = points.findIndex((p) => p.isFuture);
  // The dashed run starts at the last solid point so the two pieces join.
  const splitAt = currentIndex >= 0 ? currentIndex : firstFuture > 0 ? firstFuture - 1 : firstFuture === 0 ? 0 : count - 1;
  const solid = points.filter((p, i) => i <= splitAt && p.y !== null) as (HeadsPoint & { y: number })[];
  const dashed = points.filter((p, i) => i >= splitAt && p.y !== null) as (HeadsPoint & { y: number })[];

  const today =
    currentIndex >= 0
      ? verticalGoalLine({ value: currentIndex + 1, label: 'Today', toX: (v) => weekX(v - 1, count), left: plotLeft, right: plotRight, top: plotTop, bottom: plotBottom })
      : null;

  return {
    isEmpty: false,
    emptyText: '',
    width: OWNER_WIDTH,
    height: OWNER_HEIGHT,
    plotLeft, plotRight, plotTop, plotBottom,
    ticks: scale.ticks.map((value) => ({ value, y: y(value), text: String(value) })),
    xTicks: xTicks(weeks.map((w) => w.weekStart)),
    points,
    solidPath: line(solid),
    dashedPath: dashed.length > 1 ? line(dashed) : '',
    today,
  };
}

export function describeHeads(report: HeadsOnBillingReportModel): string {
  if (report.isSuppressed) {
    return `${plural(report.candidateCount, 'person was', 'people were')} on billing in this range: fewer than ${report.minimumSampleSize}, so the weekly counts are withheld.`;
  }
  const counted = report.weeks.filter((w) => w.heads !== null && w.heads !== undefined);
  if (counted.length === 0 || report.candidateCount === 0) return 'Nobody is on billing in this range.';
  const current = report.weeks.find((w) => w.isCurrent);
  const peak = counted.reduce((a, b) => ((b.heads ?? 0) > (a.heads ?? 0) ? b : a));
  const last = counted[counted.length - 1];
  const parts: string[] = [];
  if (current && current.heads !== null && current.heads !== undefined) parts.push(`${plural(current.heads, 'person is', 'people are')} on billing this week`);
  parts.push(`the range peaks at ${peak.heads} in the week of ${shortDate(peak.weekStart)}`);
  if (last.isFuture) parts.push(`${plural(last.heads ?? 0, 'person is', 'people are')} booked for the week of ${shortDate(last.weekStart)}`);
  const sentence = parts.join('; ');
  return `${sentence.charAt(0).toUpperCase()}${sentence.slice(1)}.`;
}

export function headsNotes(report: HeadsOnBillingReportModel): string[] {
  const notes = ['Heads are the distinct people on a live assignment for at least one day of the week. Weeks ahead count only assignments already booked, so they fall as assignments end.'];
  if (report.isSuppressed) notes.unshift(`Fewer than ${report.minimumSampleSize} people in this range: the weekly counts are withheld, only the number of people is shown.`);
  return notes;
}

export interface HeadsTableRow {
  key: string;
  week: string;
  heads: string;
  status: string;
}

export function buildHeadsTable(report: HeadsOnBillingReportModel): HeadsTableRow[] {
  return report.weeks.map((w) => ({
    key: w.weekStart,
    week: `${shortDate(w.weekStart)} to ${shortDate(w.weekEnd)}`,
    heads: w.heads === null || w.heads === undefined ? '—' : String(w.heads),
    status: w.isCurrent ? 'This week' : w.isFuture ? 'Booked ahead' : 'Past',
  }));
}

// ---- Chunk 64b: "Starts not clear" (assignments starting soon with a required credential outstanding) ----

export interface ClearToStartRow {
  key: string;
  ticketId: string;
  candidateId: string;
  candidate: string;
  job: string;
  starts: string;
  days: string;
  /** Every outstanding credential in words: "BLS (missing), State licence (not verified yet)". */
  missing: string;
  /** "2 of 3 required credentials are in order"; the same outstanding items as `missing`, but as a count for a reader who wants the size of the gap. */
  progress: string;
  /** "$1,234", or null when the server withheld rates (the column is then left out). */
  gp: string | null;
}

/** "BLS (missing), TB test (expired)". */
export function missingItemsText(missing: readonly CredentialReadinessMissingModel[]): string {
  return missing.map((m) => `${m.name} (${READINESS_REASON_TEXT[m.reason] ?? 'not ready'})`).join(', ');
}

/** "Starts today", "Starts tomorrow", "Starts in 5 days". */
export function startsInText(daysToStart: number): string {
  if (daysToStart <= 0) return 'Starts today';
  return daysToStart === 1 ? 'Starts tomorrow' : `Starts in ${daysToStart} days`;
}

export function buildClearToStartRows(report: ClearToStartModel): ClearToStartRow[] {
  return report.items.map((i) => ({
    key: i.assignmentId,
    ticketId: i.ticketId,
    candidateId: i.candidateId,
    candidate: i.candidateName,
    job: [i.jobTitle, i.facility ?? i.clientName].filter((x) => !!x).join(', '),
    starts: shortDate(i.startDate),
    days: startsInText(i.daysToStart),
    missing: missingItemsText(i.missing),
    progress: `${i.satisfied} of ${i.required} required in order`,
    gp: report.ratesHidden ? null : dollars(i.gpOverAssignment),
  }));
}

/** The card's one sentence: how many starts are not clear in the next N days and, with ViewRates, the gross profit riding on them. */
export function describeClearToStart(report: ClearToStartModel): string {
  const n = report.items.length;
  const window = `in the next ${plural(report.days, 'day', 'days')}`;
  if (n === 0) return `Every assignment starting ${window} has its required credentials verified.`;
  const gp = !report.ratesHidden && report.totalGpAtRisk !== null && report.totalGpAtRisk !== undefined ? `, with ${dollars(report.totalGpAtRisk)} gross profit at risk` : '';
  const more = report.truncated ? ' Only the first rows are listed.' : '';
  return `${plural(n, 'assignment starts', 'assignments start')} ${window} without every required credential verified${gp}.${more}`;
}
