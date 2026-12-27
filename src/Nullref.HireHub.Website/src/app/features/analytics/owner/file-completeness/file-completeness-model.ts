import { FileCompletenessAssignmentTypeConstants as AssignmentType } from '../../../../api/models/file-completeness-assignment-type-constants';
import { FileCompletenessMonthModel } from '../../../../api/models/file-completeness-month-model';
import { FileCompletenessReportModel } from '../../../../api/models/file-completeness-report-model';
import { FileCompletenessStratumModel } from '../../../../api/models/file-completeness-stratum-model';
import { FileComponentConstants } from '../../../../api/models/file-component-constants';
import { FileGapConstants } from '../../../../api/models/file-gap-constants';
import { FileGapModel } from '../../../../api/models/file-gap-model';
import { IncompleteFileModel } from '../../../../api/models/incomplete-file-model';
import { withheldText } from '../fall-offs/fall-offs-model';

/**
 * Chunk 70: the pure side of the Owner tab's "Personnel-file completeness" card (the shape of the Joint Commission measures HCSS-6 per diem and HCSS-7 travel): tiles, the trend chart and its table, the one-sentence summary, the
 * incomplete-file rows and the notes, built from the server's report (no Angular, no DOM, no clock). Rates arrive as fractions 0..1. A stratum of 1 to 4 placements is suppressed (numerator and rate null) and is written `<5`;
 * a stratum with no placements has null figures and is not suppressed and is written as "no placements". The measure IDs are used only when the server set `measureId` (the company switch); the default wording never contains them.
 */

const MONTHS = ['January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December'];
const plural = (n: number, one: string, many: string): string => `${n} ${n === 1 ? one : many}`;

/** 0.872 is "87%": whole percent, as the measure is reported, but never "100%" for a rate under 1 nor "0%" for a rate above 0. */
export function ratePercent(rate: number | null | undefined): string {
  if (rate === null || rate === undefined) return '';
  const whole = Math.round(rate * 100);
  return `${rate < 1 ? Math.min(whole, 99) : whole}%`.replace(/^0%$/, rate > 0 ? '1%' : '0%');
}

/** Travel first, then per diem: the order the card shows them (the server sends per diem first). */
export const FILE_STRATA_ORDER: readonly AssignmentType[] = [AssignmentType.Travel, AssignmentType.PerDiem];
export const FILE_TREND_MONTHS = 12;
export const FILE_MONTH_CHOICES = 24;

export const FILE_ROLE_NOTE = 'Every placement is treated as clinical and in the US.';

/** "2026-09-01", "2026-09" or "2026-09-15" as the year and month number. */
function parseMonth(value: string): { year: number; month: number } {
  const [y, m] = value.split('-').map(Number);
  return { year: y, month: m || 1 };
}

/** "September 2026". */
export function monthLong(value: string): string {
  const { year, month } = parseMonth(value);
  return `${MONTHS[month - 1]} ${year}`;
}

/** "Sep 2026", for a trend axis and table. */
export function monthShort(value: string): string {
  const { year, month } = parseMonth(value);
  return `${MONTHS[month - 1].slice(0, 3)} ${year}`;
}

/** "Sep" for a crowded axis. */
export function monthAbbrev(value: string): string {
  return MONTHS[parseMonth(value).month - 1].slice(0, 3);
}

/** `yyyy-MM`, the month parameter. */
export function monthKey(value: string): string {
  const { year, month } = parseMonth(value);
  return `${year}-${String(month).padStart(2, '0')}`;
}

/** The first day of the month, `yyyy-MM-01`: the `From` of the CSV. */
export function monthStart(value: string): string {
  return `${monthKey(value)}-01`;
}

export interface MonthOption {
  value: string;
  label: string;
}

/** The last 24 months, the current one first: `{ value: '2026-10', label: 'October 2026' }`. `today` is `yyyy-MM-dd` from the caller, so no clock is read here. */
export function monthOptions(today: string, count = FILE_MONTH_CHOICES): MonthOption[] {
  const { year, month } = parseMonth(today);
  const options: MonthOption[] = [];
  for (let i = 0; i < count; i++) {
    const index = year * 12 + (month - 1) - i;
    const y = Math.floor(index / 12);
    const m = (index % 12) + 1;
    const value = `${y}-${String(m).padStart(2, '0')}`;
    options.push({ value, label: monthLong(value) });
  }
  return options;
}

/** True when the month starts after today's month: such a month has no placements to count, and the server answers 422. */
export function isFutureMonth(value: string, today: string): boolean {
  return monthKey(value) > monthKey(today);
}

// ---------------------------------------------------------------- names and figures

/** "Travel", "Per diem", or "HCSS-7 Travel" when the server sent the measure ID. */
export function stratumTitle(stratum: FileCompletenessStratumModel): string {
  const id = stratum.measureId?.trim();
  return id ? `${id} ${stratum.label}` : stratum.label;
}

/** The stratum of a type in a month's list (null when absent). */
export function stratumOf(strata: readonly FileCompletenessStratumModel[], type: AssignmentType): FileCompletenessStratumModel | null {
  return strata.find((s) => s.assignmentType === type) ?? null;
}

const isHidden = (s: FileCompletenessStratumModel): boolean => s.isSuppressed || s.numerator === null || s.numerator === undefined || s.rate === null || s.rate === undefined;

/** The rate as text: "87%", "<5" for a suppressed stratum and "No placements" for an empty one. */
export function rateText(s: FileCompletenessStratumModel, minimum: number): string {
  if (s.isSuppressed) return withheldText(minimum);
  if (s.denominator === 0 || isHidden(s)) return 'No placements';
  return ratePercent(s.rate);
}

/** "41 of 47 placements", "<5 (3 placements)" or "No placements". */
export function countText(s: FileCompletenessStratumModel, minimum: number): string {
  if (s.isSuppressed) return `${withheldText(minimum)} (${plural(s.denominator, 'placement', 'placements')})`;
  if (s.denominator === 0 || isHidden(s)) return 'No placements';
  return `${s.numerator} of ${plural(s.denominator, 'placement', 'placements')}`;
}

export interface FileTile {
  key: string;
  title: string;
  /** "87%", "<5" or "-" */
  value: string;
  caption: string;
  note: string;
}

/** The two tiles, Travel then Per diem. */
export function tiles(report: FileCompletenessReportModel): FileTile[] {
  const minimum = report.minimumSampleSize;
  return FILE_STRATA_ORDER.map((type) => stratumOf(report.strata, type)).filter((s): s is FileCompletenessStratumModel => s !== null).map((s) => {
    const empty = !s.isSuppressed && (s.denominator === 0 || isHidden(s));
    return {
      key: s.assignmentType,
      title: stratumTitle(s),
      value: s.isSuppressed ? withheldText(minimum) : empty ? '-' : ratePercent(s.rate),
      caption: countText(s, minimum),
      note: s.isSuppressed ? `Fewer than ${minimum} placements, so the rate is not shown.` : empty ? 'Nothing to count this month.' : 'complete personnel files',
    };
  });
}

// ---------------------------------------------------------------- trend table

export interface FileTrendRow {
  key: string;
  month: string;
  isPartial: boolean;
  /** One per stratum, Travel then Per diem. */
  cells: { complete: string; placements: string; rate: string }[];
}

export function trendHeadings(report: FileCompletenessReportModel): string[] {
  return FILE_STRATA_ORDER.map((t) => stratumOf(report.strata, t)).filter((s): s is FileCompletenessStratumModel => s !== null).map(stratumTitle);
}

export function trendRows(report: FileCompletenessReportModel): FileTrendRow[] {
  const minimum = report.minimumSampleSize;
  return report.trend.map((m) => ({
    key: m.month,
    month: monthShort(m.month),
    isPartial: !m.isMonthComplete,
    cells: FILE_STRATA_ORDER.map((t) => stratumOf(m.strata, t)).filter((s): s is FileCompletenessStratumModel => s !== null).map((s) => ({
      complete: s.isSuppressed ? withheldText(minimum) : isHidden(s) ? '-' : String(s.numerator),
      placements: String(s.denominator),
      rate: s.isSuppressed ? withheldText(minimum) : isHidden(s) ? '-' : ratePercent(s.rate),
    })),
  }));
}

// ---------------------------------------------------------------- chart

export const FILE_CHART = { width: 720, height: 300, left: 56, right: 20, top: 26, bottom: 44 } as const;
const plotRight = FILE_CHART.width - FILE_CHART.right;
const plotBottom = FILE_CHART.height - FILE_CHART.bottom;
const round = (n: number): number => Math.round(n * 100) / 100;

export interface FileChartPoint {
  index: number;
  month: string;
  x: number;
  /** One y per series; null when the figure is withheld or there are no placements. */
  ys: (number | null)[];
  readout: string;
}

export interface FileChartSeries {
  key: string;
  title: string;
  /** Travel is a solid line with round markers; per diem a dashed line with square markers: never colour alone. */
  pattern: 'solid' | 'dashed';
  marker: 'circle' | 'square';
  slot: 1 | 2;
  path: string;
}

export interface FileChart {
  isEmpty: boolean;
  emptyText: string;
  width: number;
  height: number;
  plotLeft: number;
  plotRight: number;
  plotTop: number;
  plotBottom: number;
  yTicks: { value: number; y: number; text: string }[];
  xTicks: { index: number; x: number; text: string }[];
  series: FileChartSeries[];
  points: FileChartPoint[];
}

function xAt(index: number, count: number): number {
  const left = FILE_CHART.left;
  return count <= 1 ? (left + plotRight) / 2 : round(left + ((plotRight - left) * index) / (count - 1));
}

const yAt = (rate: number): number => round(plotBottom - (plotBottom - FILE_CHART.top) * Math.min(1, Math.max(0, rate)));

/** The nearest month index for an x in chart units (pointer support). */
export function nearestMonthIndex(x: number, count: number): number {
  if (count <= 1) return 0;
  return Math.min(count - 1, Math.max(0, Math.round(((x - FILE_CHART.left) / (plotRight - FILE_CHART.left)) * (count - 1))));
}

/** A line over the months that have a figure; a month without one breaks the line, so a gap is never drawn as zero. */
function pathOf(points: { x: number; y: number | null }[]): string {
  let d = '';
  let pen = false;
  for (const p of points) {
    if (p.y === null) {
      pen = false;
      continue;
    }
    d += `${pen ? 'L' : 'M'}${p.x} ${p.y} `;
    pen = true;
  }
  return d.trim();
}

function monthReadout(m: FileCompletenessMonthModel, minimum: number, titles: Map<AssignmentType, string>): string {
  const parts = FILE_STRATA_ORDER.map((t) => stratumOf(m.strata, t)).filter((s): s is FileCompletenessStratumModel => s !== null).map((s) => {
    const title = titles.get(s.assignmentType) ?? s.label;
    if (s.isSuppressed) return `${title} ${withheldText(minimum)} (${plural(s.denominator, 'placement', 'placements')})`;
    if (isHidden(s)) return `${title} no placements`;
    return `${title} ${ratePercent(s.rate)} (${s.numerator} of ${s.denominator})`;
  });
  return `${monthShort(m.month)}${m.isMonthComplete ? '' : ' so far'}: ${parts.join('; ')}.`;
}

export function buildFileChart(report: FileCompletenessReportModel | null): FileChart {
  const base: FileChart = {
    isEmpty: true,
    emptyText: 'There are no placements to chart in these months.',
    width: FILE_CHART.width,
    height: FILE_CHART.height,
    plotLeft: FILE_CHART.left,
    plotRight,
    plotTop: FILE_CHART.top,
    plotBottom,
    yTicks: [],
    xTicks: [],
    series: [],
    points: [],
  };
  if (!report || report.trend.length === 0) return base;
  const count = report.trend.length;
  const titles = new Map<AssignmentType, string>();
  for (const s of report.strata) titles.set(s.assignmentType, stratumTitle(s));
  const types = FILE_STRATA_ORDER.filter((t) => titles.has(t));
  const points: FileChartPoint[] = report.trend.map((m, index) => ({
    index,
    month: m.month,
    x: xAt(index, count),
    ys: types.map((t) => {
      const s = stratumOf(m.strata, t);
      return s && !isHidden(s) && s.denominator > 0 ? yAt(s.rate as number) : null;
    }),
    readout: monthReadout(m, report.minimumSampleSize, titles),
  }));
  const series: FileChartSeries[] = types.map((t, i) => ({
    key: t,
    title: titles.get(t) as string,
    pattern: i === 0 ? 'solid' : 'dashed',
    marker: i === 0 ? 'circle' : 'square',
    slot: i === 0 ? 1 : 2,
    path: pathOf(points.map((p) => ({ x: p.x, y: p.ys[i] }))),
  }));
  const any = points.some((p) => p.ys.some((y) => y !== null));
  return {
    ...base,
    isEmpty: !any,
    series,
    points,
    yTicks: [0, 0.25, 0.5, 0.75, 1].map((v) => ({ value: v, y: yAt(v), text: `${Math.round(v * 100)}%` })),
    xTicks: points.filter((p) => p.index % 2 === count % 2 || p.index === count - 1).map((p) => ({ index: p.index, x: p.x, text: monthAbbrev(p.month) })),
  };
}

// ---------------------------------------------------------------- gaps and sentence

const COMPONENT_WORDS: Record<FileComponentConstants, string> = {
  [FileComponentConstants.JobCredentials]: 'required credential',
  [FileComponentConstants.Competency]: 'skills checklist or competency record',
  [FileComponentConstants.BackgroundCheck]: 'background check',
};

/** One gap in words: "Background check — missing", "BLS — lapsed during the month (expired 14 Sep 2026)". */
export function gapText(gap: FileGapModel): string {
  const name = gap.name;
  const on = gap.expiresOn ? dayText(gap.expiresOn) : '';
  switch (gap.gap) {
    case FileGapConstants.Missing:
      return `${name} — missing`;
    case FileGapConstants.Expired:
      return `${name} — expired${on ? ` on ${on}` : ''}`;
    case FileGapConstants.Unverified:
      return `${name} — uploaded but not verified`;
    case FileGapConstants.LapsedDuringMonth:
      return `${name} — lapsed during the month${on ? ` (expires ${on})` : ''}`;
    case FileGapConstants.NoRequirementsSet:
      return 'No required credentials are set for this job';
    case FileGapConstants.NoTypeConfigured:
      return `No document type is set up for the ${COMPONENT_WORDS[gap.component] ?? name}`;
    default:
      return name;
  }
}

const GAP_PHRASES: Record<FileGapConstants, (component: string) => string> = {
  [FileGapConstants.Missing]: (c) => `a missing ${c}`,
  [FileGapConstants.Expired]: (c) => `an expired ${c}`,
  [FileGapConstants.Unverified]: (c) => `a ${c} that is not yet verified`,
  [FileGapConstants.LapsedDuringMonth]: (c) => `a ${c} that lapsed during the month`,
  [FileGapConstants.NoRequirementsSet]: () => 'a job with no required credentials set',
  [FileGapConstants.NoTypeConfigured]: (c) => `no document type set up for the ${c}`,
};

/** The most common gap in the incomplete files, in words ("a missing background check"), or '' when there is no list. Ties go to the first seen. */
export function mostCommonGap(files: readonly IncompleteFileModel[]): string {
  const counts = new Map<string, { n: number; gap: FileGapModel }>();
  for (const f of files) {
    for (const g of f.gaps) {
      const key = `${g.component}|${g.gap}`;
      const entry = counts.get(key);
      if (entry) entry.n++;
      else counts.set(key, { n: 1, gap: g });
    }
  }
  let best: { n: number; gap: FileGapModel } | null = null;
  for (const e of counts.values()) if (!best || e.n > best.n) best = e;
  return best ? GAP_PHRASES[best.gap.gap](COMPONENT_WORDS[best.gap.component] ?? 'document') : '';
}

function partPhrase(s: FileCompletenessStratumModel, minimum: number, noun: string): string {
  const title = noun.toLowerCase();
  if (s.isSuppressed) return `fewer than ${minimum} ${title} placements (${s.denominator}), too few to show a rate`;
  if (isHidden(s) || s.denominator === 0) return `no ${title} placements`;
  return `${s.numerator} of ${s.denominator} ${title} files (${ratePercent(s.rate)})`;
}

/** "In September 41 of 47 travel files (87%) and 18 of 21 per diem files (86%) were complete; the most common gap is a missing background check." */
export function describe(report: FileCompletenessReportModel): string {
  const minimum = report.minimumSampleSize;
  const lead = report.isMonthComplete ? `In ${monthLong(report.month).split(' ')[0]}` : `So far in ${monthLong(report.month).split(' ')[0]}`;
  const strata = FILE_STRATA_ORDER.map((t) => stratumOf(report.strata, t)).filter((s): s is FileCompletenessStratumModel => s !== null);
  if (strata.length === 0 || strata.every((s) => !s.isSuppressed && (s.denominator === 0 || isHidden(s)))) {
    return `${lead} there were no travel or per diem placements to count.`;
  }
  const allCounted = strata.every((s) => !isHidden(s));
  const text = allCounted
    ? `${lead} ${strata.map((s) => partPhrase(s, minimum, s.label)).join(' and ')} were complete`
    : `${lead} ${strata.map((s) => (isHidden(s) ? partPhrase(s, minimum, s.label) : `${partPhrase(s, minimum, s.label)} were complete`)).join('; ')}`;
  const gap = report.canViewFiles ? mostCommonGap(report.incompleteFiles) : '';
  return `${text}${gap ? `; the most common gap is ${gap}` : ''}.`;
}

// ---------------------------------------------------------------- incomplete files

const SHORT_MONTHS = MONTHS.map((m) => m.slice(0, 3));

/** "14 Sep 2026" from `yyyy-MM-dd`. */
export function dayText(iso: string): string {
  const [y, m, d] = iso.split('-').map(Number);
  return `${d} ${SHORT_MONTHS[(m || 1) - 1]} ${y}`;
}

export interface IncompleteFileRow {
  key: string;
  ticketId: string;
  candidate: string;
  job: string;
  facility: string;
  type: string;
  dates: string;
  gaps: string[];
}

export function incompleteRows(report: FileCompletenessReportModel): IncompleteFileRow[] {
  const titles = new Map<AssignmentType, string>();
  for (const s of report.strata) titles.set(s.assignmentType, stratumTitle(s));
  return report.incompleteFiles.map((f) => ({
    key: f.assignmentId,
    ticketId: f.ticketId,
    candidate: f.candidateName,
    job: f.jobTitle,
    facility: f.facilityName ?? '',
    type: titles.get(f.assignmentType) ?? (f.assignmentType === AssignmentType.PerDiem ? 'Per diem' : 'Travel'),
    dates: `${dayText(f.startDate)} to ${dayText(f.endDate)}`,
    gaps: f.gaps.map(gapText),
  }));
}

// ---------------------------------------------------------------- notes

/** The footnotes, in words: the unclassified placements, the clinical and US assumption, the confidential tickets left out. */
export function fileNotes(report: FileCompletenessReportModel): string[] {
  const notes: string[] = [];
  const u = report.unclassified;
  if (u && u.count > 0) {
    const list = u.employmentTypes.length > 0 ? `: ${u.employmentTypes.join(', ')}` : '';
    notes.push(`${plural(u.count, 'placement has', 'placements have')} an employment type we can't classify${list}. ${u.count === 1 ? 'It is' : 'They are'} not counted.`);
  }
  notes.push(FILE_ROLE_NOTE);
  if (report.excludesConfidential) notes.push('Placements on confidential tickets you are not allowed to see are left out of these figures and of the list.');
  return notes;
}

/** True when the report has no document type for the role (the setup panel opens and non-admins see a banner). */
export function missingRoles(report: FileCompletenessReportModel): { competency: boolean; backgroundCheck: boolean } {
  return { competency: report.competencyTypeNames.length === 0, backgroundCheck: report.backgroundCheckTypeNames.length === 0 };
}
