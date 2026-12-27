import { SubmittalStatusConstants } from '../../../api/models/submittal-status-constants';
import { TicketCompareColumnModel } from '../../../api/models/ticket-compare-column-model';
import { TicketCompareModel } from '../../../api/models/ticket-compare-model';
import { distanceText } from '../../../shared/utils/home-distance';

/**
 * Chunk 63f: the words of the Compare candidates dialog, pure so they are unit tested without a component. Every fact is printed as words or numbers ("3.5 of 4 (2 ratings)", "Highest"), never carried by colour, and a fact the viewer is not allowed
 * to see says so ("Not shown to you") instead of reading as "none". The server has already left out what the viewer may not see; nothing here decides permissions.
 */

export const MIN_COMPARE = 2;
export const MAX_COMPARE = 4;
export const NOT_SHOWN = 'Not shown to you';

/** One row of the table: a label and one cell of text per column, in the column order. `highest` flags the cells that are the strict maximum of a numeric row (the word is added to the text as well). */
export interface CompareRow {
  key: string;
  label: string;
  cells: string[];
  /** Lines under the main text of a cell (for example the submittal history), per column. */
  details: string[][];
}

const STATUS_TEXT: Record<SubmittalStatusConstants, string> = {
  [SubmittalStatusConstants.Sent]: 'Sent',
  [SubmittalStatusConstants.ClientReviewing]: 'Client reviewing',
  [SubmittalStatusConstants.InterviewRequested]: 'Interview requested',
  [SubmittalStatusConstants.Declined]: 'Declined',
  [SubmittalStatusConstants.Withdrawn]: 'Withdrawn',
  [SubmittalStatusConstants.Accepted]: 'Accepted',
};

export function statusText(status: SubmittalStatusConstants): string {
  return STATUS_TEXT[status] ?? String(status);
}

export function dateText(iso: string | null | undefined): string {
  if (!iso) return '';
  const date = new Date(iso.length <= 10 ? `${iso}T00:00:00` : iso);
  return Number.isNaN(date.getTime()) ? '' : date.toLocaleDateString([], { day: 'numeric', month: 'short', year: 'numeric' });
}

export function moneyText(value: number | null | undefined): string {
  return value == null ? '' : value.toLocaleString('en-US', { style: 'currency', currency: 'USD' });
}

/** Whether a selection of tickets can be compared, with the sentence that says why not. `jobIds` are the jobs of the selected tickets, where known. */
export function compareCheck(count: number, jobIds: readonly (string | null | undefined)[]): { ok: boolean; hint: string } {
  if (count < MIN_COMPARE || count > MAX_COMPARE) return { ok: false, hint: `Compare needs ${MIN_COMPARE} to ${MAX_COMPARE} cards.` };
  const known = new Set(jobIds.filter((j): j is string => !!j));
  if (known.size > 1) return { ok: false, hint: 'Compare needs cards from the same job.' };
  return { ok: true, hint: '' };
}

function plural(n: number, one: string, many: string): string {
  return `${n} ${n === 1 ? one : many}`;
}

export function stageCell(c: TicketCompareColumnModel): string {
  const days = c.daysInStage == null ? '' : `, ${plural(c.daysInStage, 'day', 'days')} in stage`;
  return `${c.stageName}${days}`;
}

export function readinessCell(c: TicketCompareColumnModel): string {
  if (c.readinessRequired == null) return 'No required credentials';
  const base = `${c.readinessSatisfied ?? 0} of ${c.readinessRequired} ready`;
  return c.readinessMissing.length > 0 ? `${base}. Missing: ${c.readinessMissing.join(', ')}` : base;
}

export function licenceCell(c: TicketCompareColumnModel, canView: boolean): string {
  if (!canView) return NOT_SHOWN;
  return c.licenceStates.length > 0 ? c.licenceStates.join(', ') : 'No valid licence on file';
}

export function availabilityCell(c: TicketCompareColumnModel, canView: boolean): string {
  if (!canView) return NOT_SHOWN;
  return c.availableFrom ? dateText(c.availableFrom) : 'Not given';
}

/** Chunk 68a: "Lives in" and "Distance from facility" cells; "—" when this column has nothing (the server sends nothing without ViewCandidates, no home ZIP, or an unknown point). */
export function livesCell(c: TicketCompareColumnModel): string {
  return c.homeArea?.trim() || '—';
}

export function distanceCell(c: TicketCompareColumnModel): string {
  return c.distanceMiles == null ? '—' : distanceText(c.distanceMiles);
}

export function recommendationCell(c: TicketCompareColumnModel): string {
  if (c.scorecardWithheldReason) return c.scorecardWithheldReason;
  if (c.scorecardCount === 0) return 'No scorecards handed in yet';
  return `${plural(c.recommendYes, 'yes', 'yes')}, ${plural(c.recommendNo, 'no', 'no')} (${plural(c.scorecardCount, 'scorecard', 'scorecards')})`;
}

export function averageText(average: number | null | undefined, ratings: number, scaleMax: number): string {
  if (average == null) return 'No ratings';
  return `${Number(average.toFixed(2))} of ${scaleMax} (${plural(ratings, 'rating', 'ratings')})`;
}

/** The index of the strictly highest value, or -1 when fewer than two columns have a value or the top is tied. */
export function strictHighest(values: readonly (number | null | undefined)[]): number {
  const present = values.map((v, i) => ({ v, i })).filter((x): x is { v: number; i: number } => x.v != null);
  if (present.length < 2) return -1;
  const max = Math.max(...present.map((x) => x.v));
  const tops = present.filter((x) => x.v === max);
  return tops.length === 1 ? tops[0].i : -1;
}

export function submittalSummary(c: TicketCompareColumnModel): string {
  if (c.submittals.length === 0) return 'Not sent to a client yet';
  return `${plural(c.submittals.length, 'submittal', 'submittals')}, latest ${dateText(c.submittals[0].submittedAt)}`;
}

export function submittalLines(c: TicketCompareColumnModel): string[] {
  return c.submittals.map((s) => `${dateText(s.submittedAt)}${s.contactName ? ` to ${s.contactName}` : ''}: ${statusText(s.status)}`);
}

export function rateCell(c: TicketCompareColumnModel): string {
  const bill = moneyText(c.billRatePresented);
  const pay = moneyText(c.payRatePresented);
  if (!bill && !pay) return 'No rate presented';
  return [bill && `Bill ${bill}`, pay && `Pay ${pay}`].filter(Boolean).join(', ');
}

/** The rows of the table. The rate row exists only when the server says the viewer may see rates. */
export function compareRows(model: TicketCompareModel): CompareRow[] {
  const cols = model.columns;
  const blank = (): string[][] => cols.map(() => []);
  const rows: CompareRow[] = [
    { key: 'stage', label: 'Stage', cells: cols.map(stageCell), details: blank() },
    { key: 'assigned', label: 'Assigned to', cells: cols.map((c) => c.assignedToName || 'Nobody'), details: blank() },
    { key: 'readiness', label: 'Credential readiness', cells: cols.map(readinessCell), details: blank() },
    { key: 'licences', label: 'Licensed states', cells: cols.map((c) => licenceCell(c, model.canViewCandidateFacts)), details: blank() },
    { key: 'available', label: 'Available from', cells: cols.map((c) => availabilityCell(c, model.canViewCandidateFacts)), details: blank() },
    { key: 'recommendation', label: 'Scorecard recommendation', cells: cols.map(recommendationCell), details: blank() },
  ];

  // The two location rows exist only when the server returned something for at least one column.
  if (cols.some((c) => !!c.homeArea?.trim())) rows.splice(5, 0, { key: 'lives', label: 'Lives in', cells: cols.map(livesCell), details: blank() });
  if (cols.some((c) => c.distanceMiles != null)) {
    rows.splice(rows.some((r) => r.key === 'lives') ? 6 : 5, 0, { key: 'distance', label: 'Distance from facility', cells: cols.map(distanceCell), details: blank() });
  }

  model.scorecardAttributes.forEach((attribute) => {
    const averages = cols.map((c) => c.averages.find((a) => a.attributeId === attribute.id));
    const top = strictHighest(averages.map((a) => a?.average));
    rows.push({
      key: `attribute-${attribute.id}`,
      label: `${attribute.name} (${attribute.categoryName})`,
      cells: cols.map((c, i) => {
        if (c.scorecardWithheldReason) return c.scorecardWithheldReason;
        const text = averageText(averages[i]?.average, averages[i]?.ratings ?? 0, model.scaleMax);
        return i === top ? `${text} - highest` : text;
      }),
      details: blank(),
    });
  });

  rows.push({ key: 'submittals', label: 'Submittal history', cells: cols.map(submittalSummary), details: cols.map(submittalLines) });
  if (model.canViewRates) rows.push({ key: 'rate', label: 'Rate presented', cells: cols.map(rateCell), details: blank() });
  return rows;
}

export function headline(model: TicketCompareModel): string {
  const names = model.columns.map((c) => c.candidateName).join(', ');
  return `${names} for ${model.jobTitle}${model.clientName ? ` (${model.clientName})` : ''}`;
}
