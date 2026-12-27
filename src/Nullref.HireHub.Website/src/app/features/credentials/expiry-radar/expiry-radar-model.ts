import { CandidateCredentialStatusConstants } from '../../../api/models/candidate-credential-status-constants';
import { CredentialExpiryCountsModel } from '../../../api/models/credential-expiry-counts-model';
import { CredentialExpiryRadarModel } from '../../../api/models/credential-expiry-radar-model';
import { CredentialRadarGroupConstants } from '../../../api/models/credential-radar-group-constants';
import { ExpiringCredentialModel } from '../../../api/models/expiring-credential-model';
import { dollars } from '../../analytics/spread/spread-model';
import { shortDate } from '../../../shared/components/charts/chart-scale';
import { StackedBarCategory, StackedBarModel, StackedBarSeries, buildStackedBars } from '../../../shared/components/charts/stacked-bar-model';

/**
 * Chunk 53b: the pure data mapping behind the credential expiry radar page (no Angular, no DOM), so it is unit tested on its own: the chart model, which rows a selected bar
 * shows, the one-sentence summary, the table sort and the reminder cool-down. Counts only; there is no rate here, so no small-N suppression applies.
 */

/** The four bars, bottom to top, each with a colour slot and a texture so none is told apart by colour alone. */
export const RADAR_SERIES: (StackedBarSeries & { group: CredentialRadarGroupConstants })[] = [
  { key: 'licence', group: CredentialRadarGroupConstants.Licence, label: 'Licence', slot: 1, pattern: 'solid' },
  { key: 'lifeSupport', group: CredentialRadarGroupConstants.LifeSupport, label: 'Life support & certs', slot: 2, pattern: 'stripes' },
  { key: 'health', group: CredentialRadarGroupConstants.Health, label: 'Health', slot: 3, pattern: 'dots' },
  { key: 'other', group: CredentialRadarGroupConstants.Other, label: 'Other', slot: 4, pattern: 'cross' },
];

export const EXPIRED_KEY = 'expired';

/** The reminder button is off for this long after any reminder (the server refuses a second one inside it). */
export const REMINDER_COOLDOWN_HOURS = 24;

const counts = (c: CredentialExpiryCountsModel): number[] => [c.licence, c.lifeSupport, c.health, c.other];

export const weekKey = (index: number): string => `w${index}`;

export function buildRadarChart(radar: CredentialExpiryRadarModel): StackedBarModel {
  const categories: StackedBarCategory[] = [
    {
      key: EXPIRED_KEY,
      label: 'Expired',
      sublabel: `last ${radar.lookbackDays} days`,
      values: counts(radar.alreadyExpired),
      dividerAfter: true,
      description: `Already expired in the last ${radar.lookbackDays} days`,
    },
    ...radar.weeks.map(
      (w): StackedBarCategory => ({
        key: weekKey(w.index),
        label: shortDate(w.startsOn),
        sublabel: w.isCurrentWeek ? 'this week' : undefined,
        values: counts(w.counts),
        marked: w.isCurrentWeek,
        description: `${w.isCurrentWeek ? 'This week, ' : 'Week of '}${shortDate(w.startsOn)} to ${shortDate(w.endsOn)}`,
      }),
    ),
  ];
  return buildStackedBars(RADAR_SERIES, categories);
}

/** The rows a selected bar stands for; no selection (or an unknown key) shows every row. */
export function rowsForSelection(radar: CredentialExpiryRadarModel, key: string | null): ExpiringCredentialModel[] {
  if (key === null) return radar.items;
  if (key === EXPIRED_KEY) return radar.items.filter((r) => r.isExpired);
  const week = radar.weeks.find((w) => weekKey(w.index) === key);
  if (!week) return radar.items;
  // ISO dates compare correctly as strings; both ends of the week are inclusive.
  return radar.items.filter((r) => !r.isExpired && r.expiresOn >= week.startsOn && r.expiresOn <= week.endsOn);
}

/** "Already expired" or "Week of 12 Oct to 18 Oct" for the filter chip. */
export function selectionLabel(radar: CredentialExpiryRadarModel, key: string | null): string | null {
  if (key === null) return null;
  if (key === EXPIRED_KEY) return 'Already expired';
  const week = radar.weeks.find((w) => weekKey(w.index) === key);
  return week ? `${week.isCurrentWeek ? 'This week' : 'Week of'} ${shortDate(week.startsOn)} to ${shortDate(week.endsOn)}` : null;
}

const plural = (n: number, one: string, many: string) => `${n} ${n === 1 ? one : many}`;

/** One sentence for the chart: how many expire, the split by kind, how many have expired and the busiest week. */
export function describeRadar(radar: CredentialExpiryRadarModel): string {
  const expiring = radar.weeks.reduce((sum, w) => sum + w.counts.total, 0);
  const expired = radar.alreadyExpired.total;
  const horizon = plural(radar.weeks.length, 'week', 'weeks');
  if (expiring === 0 && expired === 0) {
    return `No credentials expire in the next ${horizon} and none expired in the last ${radar.lookbackDays} days.`;
  }

  const sum = (pick: (c: CredentialExpiryCountsModel) => number) => radar.weeks.reduce((s, w) => s + pick(w.counts), 0);
  const split = `${sum((c) => c.licence)} licence, ${sum((c) => c.lifeSupport)} life support and certification, ${sum((c) => c.health)} health, ${sum((c) => c.other)} other`;
  const busiest = radar.weeks.reduce((best, w) => (w.counts.total > best.counts.total ? w : best), radar.weeks[0]);
  const busy = expiring > 0 ? `; the busiest week is ${shortDate(busiest.startsOn)} with ${busiest.counts.total}` : '';
  const gp = gpAtRiskLine(radar);
  return (
    `${plural(expiring, 'credential expires', 'credentials expire')} in the next ${horizon} (${split})${busy}, ` +
    `and ${plural(expired, 'has', 'have')} already expired in the last ${radar.lookbackDays} days.` +
    (gp ? ` ${gp}.` : '')
  );
}

/** Chunk 64b: "$11,400 GP at risk on live assignments" when the server sent the money (ViewRates) and there is some at risk; otherwise null. */
export function gpAtRiskLine(radar: CredentialExpiryRadarModel): string | null {
  if (!radar.gpAtRiskAvailable || radar.totalGpAtRisk === null || radar.totalGpAtRisk === undefined || radar.totalGpAtRisk <= 0) return null;
  return `${dollars(radar.totalGpAtRisk)} GP at risk on live assignments`;
}

/** The GP at risk cell: the dollars, or "None" for a credential that puts no live assignment at risk. */
export function gpAtRiskText(row: ExpiringCredentialModel): string {
  return row.gpAtRisk === null || row.gpAtRisk === undefined || row.gpAtRisk <= 0 ? 'None' : dollars(row.gpAtRisk);
}

export type RadarSortKey = 'name' | 'credentialType' | 'category' | 'expiresOn' | 'status' | 'lastReminderAt' | 'activeTicketJob';
export type SortDirection = 'asc' | 'desc';

const STATUS_ORDER: Record<string, number> = {
  [CandidateCredentialStatusConstants.Submitted]: 0,
  [CandidateCredentialStatusConstants.Verified]: 1,
  [CandidateCredentialStatusConstants.Rejected]: 2,
};

function compare(a: ExpiringCredentialModel, b: ExpiringCredentialModel, key: RadarSortKey): number {
  switch (key) {
    case 'name':
      return a.name.localeCompare(b.name, undefined, { sensitivity: 'base' });
    case 'credentialType':
      return a.credentialType.localeCompare(b.credentialType, undefined, { sensitivity: 'base' });
    case 'category':
      return a.group.localeCompare(b.group);
    case 'expiresOn':
      return a.expiresOn.localeCompare(b.expiresOn);
    case 'status':
      return (STATUS_ORDER[a.status] ?? 9) - (STATUS_ORDER[b.status] ?? 9);
    case 'lastReminderAt':
      return (a.lastReminderAt ?? '').localeCompare(b.lastReminderAt ?? '');
    case 'activeTicketJob':
      return (a.activeTicketJob ?? '').localeCompare(b.activeTicketJob ?? '', undefined, { sensitivity: 'base' });
  }
}

/** A sorted copy. Empty values (never reminded, no live application) always go last, whichever way it sorts; ties fall back to the expiry date, then the name. */
export function sortRows(rows: ExpiringCredentialModel[], key: RadarSortKey, direction: SortDirection): ExpiringCredentialModel[] {
  const empty = (r: ExpiringCredentialModel) => (key === 'lastReminderAt' ? !r.lastReminderAt : key === 'activeTicketJob' ? !r.activeTicketJob : false);
  const sign = direction === 'asc' ? 1 : -1;
  return [...rows].sort((a, b) => {
    if (empty(a) !== empty(b)) return empty(a) ? 1 : -1;
    const primary = compare(a, b, key) * sign;
    return primary !== 0 ? primary : a.expiresOn.localeCompare(b.expiresOn) || a.name.localeCompare(b.name);
  });
}

/** Hours since the last reminder while it is still inside the cool-down, otherwise null. */
export function cooldownHoursAgo(lastReminderAt: string | null | undefined, now: Date): number | null {
  if (!lastReminderAt) return null;
  const hours = (now.getTime() - new Date(lastReminderAt).getTime()) / 3_600_000;
  return hours >= 0 && hours < REMINDER_COOLDOWN_HOURS ? Math.floor(hours) : null;
}

/** "Expired 12 days ago", "Expires today", "Expires tomorrow", "Expires in 5 days" -- the text half of the expiry cell. */
export function expiryText(daysUntilExpiry: number): string {
  if (daysUntilExpiry < 0) return `Expired ${plural(-daysUntilExpiry, 'day', 'days')} ago`;
  if (daysUntilExpiry === 0) return 'Expires today';
  if (daysUntilExpiry === 1) return 'Expires tomorrow';
  return `Expires in ${daysUntilExpiry} days`;
}

export function statusText(status: CandidateCredentialStatusConstants): string {
  return status === CandidateCredentialStatusConstants.Verified ? 'Verified' : status === CandidateCredentialStatusConstants.Rejected ? 'Rejected' : 'Awaiting review';
}

export function groupLabel(group: CredentialRadarGroupConstants): string {
  return RADAR_SERIES.find((s) => s.group === group)?.label ?? 'Other';
}

const REMINDER_ERRORS: Record<string, string> = {
  reminded_recently: 'This candidate was already reminded about this document in the last 24 hours.',
  already_renewed: 'A newer document of this type has been uploaded, so no reminder is needed. Refresh the list.',
  rejected: 'This document was rejected; the candidate has already been asked to upload it again.',
  no_expiry: 'This document has no expiry date, so there is nothing to renew.',
  no_email: 'This candidate has no email address to send the reminder to.',
};

/** A sentence for a failed reminder, picked by the server's error code anywhere in the response body. */
export function reminderErrorMessage(body: unknown, status: number | undefined): string {
  const text = JSON.stringify(body ?? '');
  const code = Object.keys(REMINDER_ERRORS).find((c) => text.includes(c));
  if (code) return REMINDER_ERRORS[code];
  if (status === 403) return 'You do not have permission to send reminders.';
  if (status === 404) return 'This document no longer exists. Refresh the list.';
  return 'The reminder could not be sent. Try again.';
}
