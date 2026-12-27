import { SupplyDemandBandConstants } from '../../../api/models/supply-demand-band-constants';
import { SupplyDemandCellModel } from '../../../api/models/supply-demand-cell-model';
import { SupplyDemandColumnModel } from '../../../api/models/supply-demand-column-model';
import { SupplyDemandReportModel } from '../../../api/models/supply-demand-report-model';
import { SupplyDemandRowModel } from '../../../api/models/supply-demand-row-model';
import { HeatGridInput, HeatLegendItem, HeatTone } from '../../../shared/components/charts/heat-grid-model';
import { GapMapState, UsMapLayout, buildCountMap, buildGapMap } from '../../../shared/components/us-state-map/us-state-map-model';
import { JOB_FILTER_NO_SPECIALTY, JOB_FILTER_UNKNOWN_STATE, JobFilter, jobFilterParams } from '../../../shared/utils/job-filter';

/**
 * Chunk 66a "Supply vs demand" section of the Demand tab: the pure mapping from the report to what the diverging heat grid, the tables, the maps and the sentences show (no Angular, no DOM), so it is unit tested on its own.
 * Supply is PEOPLE (a person counts once however many licences or specialties they have), demand is OPEN OPENINGS; gap = supply minus demand. A supply figure of 1 to 4 is withheld ("<5"); zero never is.
 */

/** Horizons the page offers, in days (the API accepts 1 to 180). */
export const SUPPLY_DEMAND_HORIZONS = [14, 30, 60, 90] as const;
export type SupplyDemandHorizon = (typeof SUPPLY_DEMAND_HORIZONS)[number];
export const SUPPLY_DEMAND_DEFAULT_HORIZON: SupplyDemandHorizon = 30;

/** The "No specialty" row key, as the demand grid and the candidate list use it. */
export const SUPPLY_DEMAND_NO_SPECIALTY = '~none~';

const MINUS = '−';
const noun = (count: number, one: string, many: string) => `${count} ${count === 1 ? one : many}`;
const openings = (n: number) => noun(n, 'open opening', 'open openings');

/** The wording of a band, for the table. */
export const BAND_WORDS: Record<SupplyDemandBandConstants, string> = {
  [SupplyDemandBandConstants.Balanced]: 'Balanced',
  [SupplyDemandBandConstants.Surplus]: 'Surplus',
  [SupplyDemandBandConstants.StrongSurplus]: 'Strong surplus',
  [SupplyDemandBandConstants.Unmet]: 'Unmet',
  [SupplyDemandBandConstants.StrongUnmet]: 'Strong unmet',
  [SupplyDemandBandConstants.Withheld]: 'Withheld (<5)',
  [SupplyDemandBandConstants.NotCompared]: 'Not compared',
};

const TONES: Record<SupplyDemandBandConstants, HeatTone> = {
  [SupplyDemandBandConstants.Balanced]: 'balanced',
  [SupplyDemandBandConstants.Surplus]: 'surplus',
  [SupplyDemandBandConstants.StrongSurplus]: 'surplus-strong',
  [SupplyDemandBandConstants.Unmet]: 'unmet',
  [SupplyDemandBandConstants.StrongUnmet]: 'unmet-strong',
  [SupplyDemandBandConstants.Withheld]: 'neutral',
  [SupplyDemandBandConstants.NotCompared]: 'neutral',
};

/** "+7", "−3" or "0". */
export function signed(n: number): string {
  return n > 0 ? `+${n}` : n < 0 ? `${MINUS}${-n}` : '0';
}

/**
 * The columns to draw. The API also lists states that only hold licensed people (supply 0, demand 0) for the "Bench coverage" map; the grid hides those. The Unknown state column is always kept.
 */
export function visibleColumns(report: SupplyDemandReportModel): SupplyDemandColumnModel[] {
  return report.columns.filter((c) => c.isUnknown || c.supplyWithheld || (c.supply ?? 0) > 0 || c.demand > 0);
}

/** Supply as printed: the number, or "<5" when withheld. */
const supplyText = (supply: number | null | undefined, withheld: boolean) => (withheld || supply === null || supply === undefined ? '<5' : String(supply));

/** What a cell prints: the gap, "<5" when the supply is withheld, "supply / demand" for a cell that is not compared (catch-all row or column). */
export function cellText(cell: SupplyDemandCellModel): string {
  if (cell.band === SupplyDemandBandConstants.Withheld || cell.supplyWithheld) return '<5';
  if (cell.band === SupplyDemandBandConstants.NotCompared) return `${supplyText(cell.supply, false)} / ${cell.demand}`;
  const gap = cell.gap ?? (cell.supply ?? 0) - cell.demand;
  return signed(gap);
}

/** The cell in words: "7 on the bench, 0 open openings: surplus of 7". */
export function cellSentence(cell: Pick<SupplyDemandCellModel, 'supply' | 'supplyWithheld' | 'demand' | 'gap' | 'band'>): string {
  const orders = openings(cell.demand);
  if (cell.supplyWithheld || cell.band === SupplyDemandBandConstants.Withheld) return `fewer than 5 people on the bench (withheld), ${orders}`;
  const supply = cell.supply ?? 0;
  const people = supply === 0 ? 'nobody on the bench' : `${supply} on the bench`;
  if (cell.band === SupplyDemandBandConstants.NotCompared) return `${people}, ${orders} (catch-all, not compared as a gap)`;
  const gap = cell.gap ?? supply - cell.demand;
  if (gap > 0) return `${people}, ${orders}: surplus of ${gap}`;
  if (gap < 0) return supply === 0 ? `${people}, ${orders}: orders with nobody to send` : `${people}, ${orders}: ${-gap} more ${-gap === 1 ? 'opening' : 'openings'} than people`;
  return `${people}, ${orders}: balanced`;
}

// ------------------------------------------------------------------------------------------------------------------------------ heat grid

function totalsText(supply: number | null | undefined, withheld: boolean, demand: number): string {
  return `${supplyText(supply, withheld)} / ${demand}`;
}

/** The key of the diverging grid; the withheld and not-compared lines only when the grid has such cells. */
export function buildLegend(report: SupplyDemandReportModel): HeatLegendItem[] {
  const items: HeatLegendItem[] = [
    { tone: 'surplus-strong', mark: '+9', text: 'Strong surplus: people with no orders (the gap is at least half of the larger figure)' },
    { tone: 'surplus', mark: '+3', text: 'Surplus: more people than open openings' },
    { tone: 'balanced', mark: '0', text: 'Balanced: as many people as open openings' },
    { tone: 'unmet', mark: `${MINUS}2`, text: 'Unmet: more open openings than people' },
    { tone: 'unmet-strong', mark: `${MINUS}6`, text: 'Strong unmet: orders with nobody to send (the gap is at least half of the larger figure)' },
  ];
  if (report.cells.some((c) => c.band === SupplyDemandBandConstants.NotCompared)) {
    items.push({ tone: 'neutral', mark: '5 / 2', text: 'Not compared: No specialty or Unknown state, shown as people / open openings' });
  }
  if (report.cells.some((c) => c.supplyWithheld)) {
    items.push({ tone: 'neutral', mark: '<5', text: 'Withheld: fewer than 5 people on the bench', withheld: true });
  }
  return items;
}

/** The input of the diverging heat grid: a cell prints the gap (people minus open openings); the totals print "people / open openings". */
export function buildSupplyDemandHeatInput(report: SupplyDemandReportModel): HeatGridInput {
  const rowName = new Map(report.rows.map((r) => [r.key, r.name]));
  const columnName = new Map(report.columns.map((c) => [c.key, c.name]));
  return {
    scale: 'diverging',
    rows: report.rows.map((r) => ({ key: r.key, label: r.name, total: r.demand, totalText: totalsText(r.supply, r.supplyWithheld, r.demand), catchAll: r.isUnspecified })),
    columns: visibleColumns(report).map((c) => ({ key: c.key, label: c.name, total: c.demand, totalText: totalsText(c.supply, c.supplyWithheld, c.demand), catchAll: c.isUnknown })),
    cells: report.cells.map((c) => ({
      rowKey: c.rowKey,
      columnKey: c.columnKey,
      value: (c.supply ?? 0) + c.demand,
      secondary: c.demandJobs,
      withheld: c.supplyWithheld,
      tone: TONES[c.band] ?? 'neutral',
      text: cellText(c),
      selectable: true,
      ariaLabel: `${rowName.get(c.rowKey) ?? c.rowKey}, ${columnName.get(c.columnKey) ?? c.columnKey}: ${cellSentence(c)}.`,
    })),
    unit: ['person on the bench', 'people on the bench'],
    withheldBelow: report.minimumSampleSize,
    grandTotal: report.openOpeningCount,
    grandTotalText: report.isSuppressed ? `<5 / ${report.openOpeningCount}` : `${report.benchCount ?? 0} / ${report.openOpeningCount}`,
    legendOverride: buildLegend(report),
  };
}

// ------------------------------------------------------------------------------------------------------------------------------ table

export interface SupplyDemandTableRow {
  key: string;
  rowKey: string;
  columnKey: string;
  specialty: string;
  state: string;
  supply: string;
  demand: number;
  jobs: number;
  /** "+7", "−3", "0", "<5" or "Not compared". */
  gap: string;
  band: string;
}

/** The cells as a flat list, the biggest gaps first (withheld and not compared after them), then by specialty and state: the table alternative to the grid. */
export function buildSupplyDemandTable(report: SupplyDemandReportModel): SupplyDemandTableRow[] {
  const rows = new Map(report.rows.map((r) => [r.key, r]));
  const columns = new Map(report.columns.map((c) => [c.key, c]));
  const size = (c: SupplyDemandCellModel) => (c.band === SupplyDemandBandConstants.Withheld || c.band === SupplyDemandBandConstants.NotCompared ? -1 : Math.abs(c.gap ?? 0));
  return [...report.cells]
    .sort((a, b) => size(b) - size(a) || b.demand + (b.supply ?? 0) - (a.demand + (a.supply ?? 0)) || (rows.get(a.rowKey)?.name ?? a.rowKey).localeCompare(rows.get(b.rowKey)?.name ?? b.rowKey) || a.columnKey.localeCompare(b.columnKey))
    .map((c) => ({
      key: `${c.rowKey}\u0000${c.columnKey}`,
      rowKey: c.rowKey,
      columnKey: c.columnKey,
      specialty: rows.get(c.rowKey)?.name ?? c.rowKey,
      state: columns.get(c.columnKey)?.name ?? c.columnKey,
      supply: supplyText(c.supply, c.supplyWithheld),
      demand: c.demand,
      jobs: c.demandJobs,
      gap: c.band === SupplyDemandBandConstants.NotCompared ? 'Not compared' : cellText(c),
      band: BAND_WORDS[c.band] ?? String(c.band),
    }));
}

/** For a suppressed report: the open openings by specialty (demand is never withheld), biggest first. */
export function buildDemandOnlyTable(report: SupplyDemandReportModel): { key: string; specialty: string; demand: number }[] {
  return report.rows
    .filter((r) => r.demand > 0)
    .map((r) => ({ key: r.key, specialty: r.name, demand: r.demand }))
    .sort((a, b) => b.demand - a.demand || a.specialty.localeCompare(b.specialty));
}

// ------------------------------------------------------------------------------------------------------------------------------ maps

/** Per state (the Unknown column is not a state): people free in the window and wanting to work there, against open openings. A withheld supply is null. */
export function buildGapMapInput(report: SupplyDemandReportModel): Record<string, GapMapState> {
  const states: Record<string, GapMapState> = {};
  for (const c of report.columns) {
    if (c.isUnknown) continue;
    states[c.key] = { supply: c.supplyWithheld ? null : (c.supply ?? 0), demand: c.demand };
  }
  return states;
}

/** The "Gap" map: surplus, unmet, even or withheld per state. A state with anything on it can be selected. */
export function buildSupplyDemandGapMap(report: SupplyDemandReportModel): UsMapLayout {
  return buildGapMap(buildGapMapInput(report), { selectable: true });
}

/** People on the bench licensed in each state (a compact licence covers its member states), whether or not they want to work there; a count of 1 to 4 is listed as withheld. */
export function buildCoverageTotals(report: SupplyDemandReportModel): { totals: Record<string, number>; withheld: string[] } {
  const totals: Record<string, number> = {};
  const withheld: string[] = [];
  for (const c of report.columns) {
    if (c.isUnknown) continue;
    if (c.licensedSupplyWithheld) withheld.push(c.key);
    else if ((c.licensedSupply ?? 0) > 0) totals[c.key] = c.licensedSupply ?? 0;
  }
  return { totals, withheld };
}

/** The "Bench coverage" map: how many people on the bench are licensed in each state. */
export function buildCoverageMap(report: SupplyDemandReportModel): UsMapLayout {
  const { totals, withheld } = buildCoverageTotals(report);
  return buildCountMap(totals, { unit: ['person licensed here', 'people licensed here'], selectable: false, withheld, withheldText: 'fewer than 5 people on the bench are licensed here (withheld)' });
}

// ------------------------------------------------------------------------------------------------------------------------------ sentence

function cellName(report: SupplyDemandReportModel, cell: SupplyDemandCellModel): string {
  const row = report.rows.find((r) => r.key === cell.rowKey)?.name ?? cell.rowKey;
  const column = report.columns.find((c) => c.key === cell.columnKey)?.name ?? cell.columnKey;
  return `${row} in ${column}`;
}

const isCompared = (c: SupplyDemandCellModel) => c.band !== SupplyDemandBandConstants.Withheld && c.band !== SupplyDemandBandConstants.NotCompared && !c.supplyWithheld;

/** Why a suppressed report has no supply figures. */
export function suppressedReason(report: SupplyDemandReportModel): string {
  return `Fewer than ${report.minimumSampleSize} people are free to start within ${noun(report.horizonDays, 'day', 'days')}, so the supply figures are withheld to protect their privacy. The open openings are still counted.`;
}

/** One sentence: the bench against the openings, the biggest surplus, the biggest shortfall, and who was left out and why. */
export function describeSupplyDemand(report: SupplyDemandReportModel): string {
  const days = noun(report.horizonDays, 'day', 'days');
  if (report.isSuppressed) {
    return `${suppressedReason(report)} There ${report.openOpeningCount === 1 ? 'is' : 'are'} ${openings(report.openOpeningCount)}.`;
  }

  const bench = report.benchCount ?? 0;
  let text = `${noun(bench, 'person is', 'people are')} free to start within ${days} against ${openings(report.openOpeningCount)}`;

  const compared = report.cells.filter(isCompared);
  const surplus = compared.filter((c) => (c.gap ?? 0) > 0).sort((a, b) => (b.gap ?? 0) - (a.gap ?? 0))[0];
  const unmet = compared.filter((c) => (c.gap ?? 0) < 0).sort((a, b) => (a.gap ?? 0) - (b.gap ?? 0))[0];
  if (surplus) text += `; the biggest surplus is ${cellName(report, surplus)} (${surplus.gap} spare)`;
  if (unmet) {
    const short = -(unmet.gap ?? 0);
    text += `; the biggest shortfall is ${cellName(report, unmet)} (${(unmet.supply ?? 0) === 0 ? `${openings(unmet.demand)} and nobody to send` : `${short} short`})`;
  }
  if (!surplus && !unmet) text += '; no specialty and state has a gap that can be shown';

  const left: string[] = [];
  if (report.staleExcludedCount > 0) left.push(`${report.staleExcludedCount} whose availability was not confirmed in the last ${report.availabilityStaleAfterDays} days`);
  if (report.busyExcludedCount > 0) left.push(`${report.busyExcludedCount} already on an assignment`);
  if (report.outsidePreferenceCount > 0) left.push(`${report.outsidePreferenceCount} licensed only outside the states they prefer`);
  if (left.length > 0) text += `. Not counted: ${left.join(', ')}`;
  return text + '.';
}

// ------------------------------------------------------------------------------------------------------------------------------ selection and links

/** A selected cell (row and column) or a selected state of the map (column only). */
export interface SupplyDemandSelection {
  rowKey: string | null;
  columnKey: string;
}

export interface SelectionDetail {
  /** "ICU · TX: 7 on the bench, 0 open openings (surplus of 7)" */
  text: string;
  /** People on the bench in the selection; null when withheld. */
  supply: number | null;
  supplyWithheld: boolean;
  demand: number;
  /** True when there is somebody (or a withheld small number) to list on the candidate list. */
  hasPeople: boolean;
  /** "See the 7 candidates", or "See the candidates" when the count is withheld. */
  candidatesLabel: string;
  /** True when there are open openings to list on the job list. */
  hasJobs: boolean;
}

function selectionNames(report: SupplyDemandReportModel, sel: SupplyDemandSelection): { row?: SupplyDemandRowModel; column?: SupplyDemandColumnModel; label: string } {
  const row = sel.rowKey === null ? undefined : report.rows.find((r) => r.key === sel.rowKey);
  const column = report.columns.find((c) => c.key === sel.columnKey);
  const columnLabel = column?.name ?? sel.columnKey;
  return { row, column, label: sel.rowKey === null ? columnLabel : `${row?.name ?? sel.rowKey} · ${columnLabel}` };
}

/** The line under the grid or map for a selected cell or state, and what it may link to. Null when the selection is not in the report. */
export function describeSelection(report: SupplyDemandReportModel, sel: SupplyDemandSelection): SelectionDetail | null {
  const { column, label } = selectionNames(report, sel);
  if (sel.rowKey === null) {
    if (!column) return null;
    const cell = { supply: column.supply ?? null, supplyWithheld: column.supplyWithheld, demand: column.demand, gap: column.supplyWithheld ? null : (column.supply ?? 0) - column.demand, band: column.supplyWithheld ? SupplyDemandBandConstants.Withheld : SupplyDemandBandConstants.Balanced };
    return detailOf(label, cell);
  }
  const found = report.cells.find((c) => c.rowKey === sel.rowKey && c.columnKey === sel.columnKey);
  return found ? detailOf(label, found) : null;
}

function detailOf(label: string, cell: Pick<SupplyDemandCellModel, 'supply' | 'supplyWithheld' | 'demand' | 'gap' | 'band'>): SelectionDetail {
  const supply = cell.supplyWithheld ? null : (cell.supply ?? 0);
  const hasPeople = cell.supplyWithheld || (supply ?? 0) > 0;
  return {
    text: `${label}: ${cellSentence(cell)}.`,
    supply,
    supplyWithheld: cell.supplyWithheld,
    demand: cell.demand,
    hasPeople,
    candidatesLabel: supply === null ? 'See the candidates' : `See the ${noun(supply, 'candidate', 'candidates')}`,
    hasJobs: cell.demand > 0,
  };
}

export interface CandidateLink {
  path: string;
  queryParams: Record<string, string | number>;
}

/** The candidate list narrowed to the people behind a cell (or a state): free within the horizon, the specialty (row) and the state (column). The specialty is left out for a state. */
export function candidateLinkFor(sel: SupplyDemandSelection, horizonDays: number): CandidateLink {
  const queryParams: Record<string, string | number> = { availableWithinDays: horizonDays };
  if (sel.rowKey !== null) queryParams['specialty'] = sel.rowKey.slice(0, 80);
  queryParams['benchState'] = sel.columnKey;
  return { path: '/candidates', queryParams };
}

/** The job list narrowed to the open jobs behind a cell (or a state), through the job list's own query keys. */
export function jobLinkFor(report: SupplyDemandReportModel, sel: SupplyDemandSelection): { path: string; queryParams: Record<string, string> } {
  const row = sel.rowKey === null ? undefined : report.rows.find((r) => r.key === sel.rowKey);
  const column = report.columns.find((c) => c.key === sel.columnKey);
  const filter: JobFilter = {
    openOnly: true,
    specialty: sel.rowKey === null ? null : row?.isUnspecified ? JOB_FILTER_NO_SPECIALTY : (row?.key ?? sel.rowKey),
    state: column?.isUnknown ? JOB_FILTER_UNKNOWN_STATE : (column?.key ?? sel.columnKey),
  };
  return { path: '/jobs', queryParams: jobFilterParams(filter) };
}
