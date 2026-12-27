import { ClientScorecardFigureConstants as F } from '../../../../api/models/client-scorecard-figure-constants';
import { ClientScorecardListModel } from '../../../../api/models/client-scorecard-list-model';
import { ClientScorecardModel } from '../../../../api/models/client-scorecard-model';
import { QuadrantKey, QuadrantLayout, QuadrantNames, QuadrantPointInput, buildQuadrantLayout, emptyQuadrant, median, quadrantOf } from '../../../../shared/components/charts/quadrant-model';
import { figureOf, reportDays, unitText } from '../../../clients/client-scorecard/client-scorecard-model';
import { moneyTick } from '../owner-model';

/**
 * Chunk 65b (Decision 12): the pure part of the Owner tab's client quadrant, "which clients are worth the effort?". It consumes the 65a client scorecard list: x is submittals per start (effort), y is GP per start
 * (or, without ViewRates, the number of starts), bubble area is the people working today. The dividers are the median of the plotted clients' own values, worked out here from the same list; a value EQUAL to the median
 * counts as high on that axis ("at or above the median"; with three clients the middle one sits on both dividers). A client with no starts, a withheld or missing x or y, the "No client" row: not plotted,
 * and listed in words with the reason. No Angular, no DOM.
 */

export const TIE_RULE = 'A client at or above the median counts as high on that axis.';

/** Quadrant names: reward is the y axis, effort the x axis. Without ViewRates the y axis is starts and "Fix the rates" becomes "Win more orders". */
export function quadrantNames(volume: boolean): QuadrantNames {
  return { topLeft: 'Grow', topRight: 'Fix the process', bottomLeft: volume ? 'Win more orders' : 'Fix the rates', bottomRight: 'Rethink' };
}

export interface QuadrantLeftOut {
  key: string;
  name: string;
  reason: string;
  isUnassigned: boolean;
}

export interface QuadrantRow {
  key: string;
  name: string;
  effort: string;
  reward: string;
  heads: number;
  quadrant: string;
  quadrantKey: QuadrantKey;
}

export interface ClientQuadrant {
  /** True when the viewer cannot see rates: y is starts, not GP per start. */
  volume: boolean;
  days: number;
  names: QuadrantNames;
  layout: QuadrantLayout;
  rows: QuadrantRow[];
  leftOut: QuadrantLeftOut[];
  /** Named clients in the list (the "No client" row is not counted). */
  clientCount: number;
  plottedCount: number;
  xMedian: number | null;
  yMedian: number | null;
  xTitle: string;
  yTitle: string;
  minimum: number;
}

const oneDecimal = (n: number) => String(Math.round(n * 10) / 10);

function rewardText(value: number, volume: boolean): string {
  return volume ? `${oneDecimal(value)} ${value === 1 ? 'start' : 'starts'}` : unitText(F.GpPerStart, value);
}

/** The value of a figure, or why there is none ('suppressed' = withheld under the minimum sample, 'missing' = nothing to show). */
function figureValue(client: ClientScorecardModel, figure: F): { value: number } | 'suppressed' | 'missing' {
  const f = figureOf(client, figure);
  if (!f) return 'missing';
  if (f.isSuppressed) return 'suppressed';
  return f.value === null || f.value === undefined ? 'missing' : { value: f.value };
}

export function buildQuadrant(list: ClientScorecardListModel, canViewRates: boolean): ClientQuadrant {
  const volume = !(canViewRates && list.canViewRates);
  const min = list.minimumSampleSize;
  const names = quadrantNames(volume);
  const xTitle = 'Submittals per start (more effort to the right)';
  const yTitle = volume ? 'Starts (more to the top)' : 'GP per start (more to the top)';
  const leftOut: QuadrantLeftOut[] = [];
  const plotted: { client: ClientScorecardModel; id: string; x: number; y: number }[] = [];
  let clientCount = 0;

  for (const client of list.clients) {
    const key = client.clientId ?? 'none';
    if (client.isUnassigned || !client.clientId) {
      leftOut.push({ key, name: client.name, reason: 'work on jobs without a client is not a client to compare', isUnassigned: true });
      continue;
    }
    clientCount++;
    if (client.startCount === 0) {
      leftOut.push({ key, name: client.name, reason: 'no starts in this range', isUnassigned: false });
      continue;
    }
    const x = figureValue(client, F.SubmittalsPerStart);
    const y = volume ? { value: client.startCount } : figureValue(client, F.GpPerStart);
    const why: string[] = [];
    if (x === 'suppressed') why.push(`submittals per start is withheld (built on fewer than ${min} cases)`);
    else if (x === 'missing') why.push('no submittals per start figure');
    if (y === 'suppressed') why.push(`GP per start is withheld (built on fewer than ${min} cases)`);
    else if (y === 'missing') why.push('no GP per start figure');
    if (typeof x === 'string' || typeof y === 'string') {
      leftOut.push({ key, name: client.name, reason: why.join(' and '), isUnassigned: false });
      continue;
    }
    plotted.push({ client, id: client.clientId, x: x.value, y: y.value });
  }

  const xMedian = median(plotted.map((p) => p.x));
  const yMedian = median(plotted.map((p) => p.y));
  const labelOptions = { xTitle, yTitle, xDividerLabel: '', yDividerLabel: '' };
  const days = reportDays(list);
  if (xMedian === null || yMedian === null) {
    return { volume, days, names, layout: emptyQuadrant(labelOptions), rows: [], leftOut, clientCount, plottedCount: 0, xMedian: null, yMedian: null, xTitle, yTitle, minimum: min };
  }

  const points: QuadrantPointInput[] = plotted.map((p) => ({
    id: p.id, label: p.client.name, x: p.x, y: p.y, size: p.client.activeHeads, href: `/clients/${p.id}`,
    detail: `${unitText(F.SubmittalsPerStart, p.x)}, ${rewardText(p.y, volume)}, ${p.client.activeHeads} ${p.client.activeHeads === 1 ? 'person' : 'people'} working now`,
  }));
  const layout = buildQuadrantLayout({
    points, xDivider: xMedian, yDivider: yMedian, names, xTitle, yTitle,
    formatX: (v) => oneDecimal(v),
    formatY: (v) => (volume ? String(Math.round(v * 10) / 10) : moneyTick(v)),
    xDividerLabel: `Median ${oneDecimal(xMedian)} submittals per start`,
    yDividerLabel: volume ? `Median ${oneDecimal(yMedian)} starts` : `Median ${unitText(F.GpPerStart, yMedian)} GP per start`,
  });
  const rows = plotted.map((p): QuadrantRow => {
    const quadrantKey = quadrantOf(p.x, p.y, xMedian, yMedian);
    return { key: p.id, name: p.client.name, effort: unitText(F.SubmittalsPerStart, p.x), reward: rewardText(p.y, volume), heads: p.client.activeHeads, quadrant: names[quadrantKey], quadrantKey };
  });
  return { volume, days, names, layout, rows, leftOut, clientCount, plottedCount: plotted.length, xMedian, yMedian, xTitle, yTitle, minimum: min };
}

/** One sentence under the heading (the 52f pattern): how many clients are plotted, how they split, and the tie rule. */
export function describeQuadrant(q: ClientQuadrant): string {
  const noun = q.clientCount === 1 ? 'client' : 'clients';
  if (q.plottedCount === 0) {
    return q.clientCount === 0
      ? `No clients had work in the last ${q.days} days.`
      : `None of the ${q.clientCount} ${noun} can be plotted for the last ${q.days} days; the reasons are listed below.`;
  }
  const order: QuadrantKey[] = ['topLeft', 'topRight', 'bottomLeft', 'bottomRight'];
  const split = order
    .map((k) => ({ name: q.names[k], n: q.rows.filter((r) => r.quadrantKey === k).length }))
    .filter((s) => s.n > 0)
    .map((s) => `${s.n} in ${s.name}`)
    .join(', ');
  const axis = q.volume ? 'starts' : 'GP per start';
  return `Over the last ${q.days} days the chart plots ${q.plottedCount} of ${q.clientCount} ${noun} by submittals per start and ${axis}: ${split}. The dividers sit at the median of the plotted clients. ${TIE_RULE}`;
}

/** The words under the chart for the clients left out, one per entry ("Aspen Clinic: no starts in this range."). */
export function leftOutText(item: QuadrantLeftOut): string {
  return `${item.name}: ${item.reason}.`;
}
