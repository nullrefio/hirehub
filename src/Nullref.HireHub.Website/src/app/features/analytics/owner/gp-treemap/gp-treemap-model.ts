import { GpConcentrationClientModel } from '../../../../api/models/gp-concentration-client-model';
import { GpConcentrationReportModel } from '../../../../api/models/gp-concentration-report-model';
import { TreemapLayout, TreemapNodeInput, buildTreemapLayout } from '../../../../shared/components/charts/treemap-model';
import { rangeLength } from '../../flow/date-range';
import { dollars } from '../../spread/spread-model';

/**
 * Chunk 65b (Decision 13): the pure part of the Owner tab's "Where the gross profit comes from" treemap. The server does the grouping and the folding (a client or facility with fewer than 5 assignments becomes
 * one "Other" node, and a report with fewer than 5 assignments in all is withheld), so nothing here recomputes a total or a share. This file turns the report into treemap nodes, the callout, the sentence and the
 * table rows. A folded block is never named in the callout. No Angular, no DOM.
 */

/** "41%", "<1%" for a share that rounds to nothing, "0%" for none. */
export function sharePercent(share: number): string {
  if (share <= 0) return '0%';
  const pct = Math.round(share * 100);
  return pct === 0 ? '<1%' : `${pct}%`;
}

const plural = (n: number, one: string, many: string) => `${n} ${n === 1 ? one : many}`;

function clientHref(c: GpConcentrationClientModel): string | null {
  return c.clientId && !c.isOther && !c.isUnassigned ? `/clients/${c.clientId}` : null;
}

export function buildTreemapNodes(report: GpConcentrationReportModel): TreemapNodeInput[] {
  if (report.isSuppressed) return [];
  return report.clients.map((c): TreemapNodeInput => ({
    key: c.key,
    label: c.name,
    value: c.gp,
    isOther: c.isOther,
    href: clientHref(c),
    caption: `${dollars(c.gp)} · ${sharePercent(c.share)}`,
    readout: `${c.name}: ${dollars(c.gp)} of gross profit, ${sharePercent(c.share)} of the total, from ${plural(c.assignmentCount, 'assignment', 'assignments')}${c.isOther ? ' (clients with fewer than 5 assignments each, folded together)' : ''}${clientHref(c) ? '. Press Enter to open the client.' : '.'}`,
    children: c.facilities.map((f) => ({
      key: `${c.key}/${f.key}`,
      label: f.name,
      value: f.gp,
      isOther: f.isOther,
      caption: `${dollars(f.gp)} · ${sharePercent(f.shareOfClient)}`,
      readout: `${c.name}, ${f.name}: ${dollars(f.gp)}, ${sharePercent(f.shareOfClient)} of this client, from ${plural(f.assignmentCount, 'assignment', 'assignments')}${f.isOther ? ' (facilities with fewer than 5 assignments each, folded together)' : ''}.`,
    })),
  }));
}

export function buildConcentrationLayout(report: GpConcentrationReportModel | null): TreemapLayout {
  return buildTreemapLayout(report ? buildTreemapNodes(report) : []);
}

/** "Top client = 41% of GP"; null when withheld. The name is left out on purpose: a folded block must never be named. */
export function calloutText(report: GpConcentrationReportModel): string | null {
  if (report.isSuppressed || report.topClientShare === null || report.topClientShare === undefined) return null;
  return `Top client = ${sharePercent(report.topClientShare)} of GP`;
}

/** "Top three clients = 78% of GP"; null when withheld or there are fewer than three. */
export function topThreeText(report: GpConcentrationReportModel): string | null {
  if (report.isSuppressed || report.topThreeShare === null || report.topThreeShare === undefined) return null;
  return `Top three clients = ${sharePercent(report.topThreeShare)} of GP`;
}

export function describeConcentration(report: GpConcentrationReportModel): string {
  const days = rangeLength(report.from, report.to);
  if (report.isSuppressed) {
    return `Only ${plural(report.assignmentCount, 'assignment', 'assignments')} with rates fell in the last ${days} days, fewer than ${report.minimumSampleSize}, so the split by client is not shown.`;
  }
  const clients = report.clients.filter((c) => !c.isOther).length;
  const total = report.totalGp === null || report.totalGp === undefined ? '' : `${dollars(report.totalGp)} of gross profit`;
  const lead = `Over the last ${days} days ${total || 'gross profit'} came from ${plural(report.assignmentCount, 'assignment', 'assignments')}`;
  const topShare = report.topClientShare;
  const topPart = topShare === null || topShare === undefined ? '' : `${report.topClientName || 'the top client'} is ${sharePercent(topShare)} of it`;
  const threeShare = report.topThreeShare;
  const threePart = threeShare === null || threeShare === undefined ? '' : `the top three clients are ${sharePercent(threeShare)}`;
  const parts = [topPart, threePart].filter(Boolean);
  return `${lead} across ${plural(clients, 'client', 'clients')}${parts.length ? `; ${parts.join(' and ')}` : ''}.`;
}

/** Notes under the chart: assignments left out for want of rates, and clients with no positive gross profit that the picture cannot draw. */
export function concentrationNotes(report: GpConcentrationReportModel, layout: TreemapLayout): string[] {
  const notes: string[] = [];
  if (report.assignmentsWithoutRates > 0) {
    notes.push(`${plural(report.assignmentsWithoutRates, 'assignment has', 'assignments have')} no bill or pay rate yet and ${report.assignmentsWithoutRates === 1 ? 'is' : 'are'} not counted.`);
  }
  if (!report.isSuppressed && layout.notDrawn > 0) {
    notes.push(`${plural(layout.notDrawn, 'client has', 'clients have')} no gross profit to draw; ${layout.notDrawn === 1 ? 'it is' : 'they are'} in the table.`);
  }
  return notes;
}

export interface ConcentrationRow {
  key: string;
  client: string;
  facility: string;
  /** A client's own row (its facilities follow); false for a facility row. */
  isClient: boolean;
  assignments: number;
  gp: string;
  share: string;
}

/** The table equal to the data: a row per client (share of the total), then a row per facility (share of that client). */
export function buildConcentrationTable(report: GpConcentrationReportModel): ConcentrationRow[] {
  if (report.isSuppressed) return [];
  return report.clients.flatMap((c) => [
    { key: c.key, client: c.name, facility: c.facilities.length ? 'All facilities' : '—', isClient: true, assignments: c.assignmentCount, gp: dollars(c.gp), share: `${sharePercent(c.share)} of total` },
    ...c.facilities.map((f) => ({ key: `${c.key}/${f.key}`, client: c.name, facility: f.name, isClient: false, assignments: f.assignmentCount, gp: dollars(f.gp), share: `${sharePercent(f.shareOfClient)} of client` })),
  ]);
}
