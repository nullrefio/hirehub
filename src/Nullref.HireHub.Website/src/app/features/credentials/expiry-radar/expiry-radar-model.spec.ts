import { CandidateCredentialStatusConstants } from '../../../api/models/candidate-credential-status-constants';
import { CredentialCategoryConstants } from '../../../api/models/credential-category-constants';
import { CredentialExpiryCountsModel } from '../../../api/models/credential-expiry-counts-model';
import { CredentialExpiryRadarModel } from '../../../api/models/credential-expiry-radar-model';
import { CredentialRadarGroupConstants } from '../../../api/models/credential-radar-group-constants';
import { ExpiringCredentialModel } from '../../../api/models/expiring-credential-model';
import {
  EXPIRED_KEY,
  buildRadarChart,
  cooldownHoursAgo,
  describeRadar,
  gpAtRiskLine,
  gpAtRiskText,
  expiryText,
  reminderErrorMessage,
  rowsForSelection,
  selectionLabel,
  sortRows,
  statusText,
  weekKey,
} from './expiry-radar-model';

const counts = (licence = 0, lifeSupport = 0, health = 0, other = 0): CredentialExpiryCountsModel => ({
  licence,
  lifeSupport,
  health,
  other,
  total: licence + lifeSupport + health + other,
});

// 13 weeks starting Monday 5 Oct 2026 (the radar counts from today, so "this week" is the first).
const weekStart = (i: number) => {
  const d = new Date(Date.UTC(2026, 9, 5 + i * 7));
  return d.toISOString().slice(0, 10);
};
const weekEnd = (i: number) => {
  const d = new Date(Date.UTC(2026, 9, 5 + i * 7 + 6));
  return d.toISOString().slice(0, 10);
};

const row = (over: Partial<ExpiringCredentialModel> = {}): ExpiringCredentialModel => ({
  credentialId: 'c1',
  candidateId: 'p1',
  name: 'Ada Lovelace',
  credentialType: 'BLS',
  category: CredentialCategoryConstants.Certification,
  group: CredentialRadarGroupConstants.LifeSupport,
  expiresOn: '2026-10-08',
  daysUntilExpiry: 3,
  isExpired: false,
  status: CandidateCredentialStatusConstants.Verified,
  onAssignment: false,
  ...over,
});

const radar = (items: ExpiringCredentialModel[] = [], weeks: Record<number, CredentialExpiryCountsModel> = {}, expired = counts()): CredentialExpiryRadarModel => ({
  today: '2026-10-05',
  days: 90,
  lookbackDays: 90,
  truncated: false,
  onAssignmentAvailable: false,
  gpAtRiskAvailable: false,
  alreadyExpired: expired,
  items,
  weeks: Array.from({ length: 13 }, (_, i) => ({ index: i, startsOn: weekStart(i), endsOn: weekEnd(i), isCurrentWeek: i === 0, counts: weeks[i] ?? counts() })),
});

describe('buildRadarChart', () => {
  it('has the already-expired bar first, then one bar per week, with the current week marked', () => {
    const model = buildRadarChart(radar([], { 0: counts(1, 2, 0, 0), 3: counts(0, 0, 4, 1) }, counts(2, 0, 0, 0)));

    expect(model.categories).toHaveLength(14);
    expect(model.categories[0]).toMatchObject({ key: EXPIRED_KEY, label: 'Expired', dividerAfter: true, values: [2, 0, 0, 0] });
    expect(model.categories[1]).toMatchObject({ key: 'w0', label: '5 Oct', sublabel: 'this week', marked: true, values: [1, 2, 0, 0] });
    expect(model.categories[1].description).toBe('This week, 5 Oct to 11 Oct');
    expect(model.categories[4]).toMatchObject({ key: 'w3', label: '26 Oct', values: [0, 0, 4, 1] });
    expect(model.categories[4].marked).toBeFalsy();
    expect(model.categories[4].description).toBe('Week of 26 Oct to 1 Nov');
    expect(model.categories.filter((c) => c.marked)).toHaveLength(1);
  });

  it('stacks licence, life support, health, other in that order, each with its own colour slot and texture', () => {
    const model = buildRadarChart(radar());

    expect(model.series.map((s) => s.label)).toEqual(['Licence', 'Life support & certs', 'Health', 'Other']);
    expect(new Set(model.series.map((s) => s.slot)).size).toBe(4);
    expect(new Set(model.series.map((s) => s.pattern)).size).toBe(4);
  });

  it('totals each bar from its stack and flags a radar with nothing on it as empty', () => {
    const busy = buildRadarChart(radar([], { 2: counts(1, 1, 1, 1) }));
    expect(busy.totals[3]).toBe(4);
    expect(busy.isEmpty).toBe(false);
    expect(buildRadarChart(radar()).isEmpty).toBe(true);
  });
});

describe('rowsForSelection', () => {
  const rows = [
    row({ credentialId: 'old', expiresOn: '2026-09-20', isExpired: true, daysUntilExpiry: -15 }),
    row({ credentialId: 'first-day', expiresOn: '2026-10-05', daysUntilExpiry: 0 }),
    row({ credentialId: 'last-day', expiresOn: '2026-10-11', daysUntilExpiry: 6 }),
    row({ credentialId: 'next-week', expiresOn: '2026-10-12', daysUntilExpiry: 7 }),
    row({ credentialId: 'far', expiresOn: '2026-12-30', daysUntilExpiry: 86 }),
  ];
  const r = radar(rows);
  const ids = (key: string | null) => rowsForSelection(r, key).map((x) => x.credentialId);

  it('shows everything with no selection or an unknown one', () => {
    expect(ids(null)).toEqual(['old', 'first-day', 'last-day', 'next-week', 'far']);
    expect(ids('w99')).toEqual(ids(null));
  });

  it('shows only expired rows for the already-expired bar', () => {
    expect(ids(EXPIRED_KEY)).toEqual(['old']);
  });

  it('includes both end dates of a week and nothing from the next one', () => {
    expect(ids(weekKey(0))).toEqual(['first-day', 'last-day']);
    expect(ids(weekKey(1))).toEqual(['next-week']);
    expect(ids(weekKey(12))).toEqual(['far']);
  });

  it('labels the selection for the filter chip', () => {
    expect(selectionLabel(r, null)).toBeNull();
    expect(selectionLabel(r, EXPIRED_KEY)).toBe('Already expired');
    expect(selectionLabel(r, 'w0')).toBe('This week 5 Oct to 11 Oct');
    expect(selectionLabel(r, 'w1')).toBe('Week of 12 Oct to 18 Oct');
    expect(selectionLabel(r, 'w99')).toBeNull();
  });
});

describe('describeRadar', () => {
  it('is one sentence with the split by kind, the busiest week and the expired count', () => {
    const text = describeRadar(radar([], { 0: counts(1, 0, 0, 0), 4: counts(2, 3, 1, 0) }, counts(0, 2, 0, 0)));

    expect(text).toBe(
      '7 credentials expire in the next 13 weeks (3 licence, 3 life support and certification, 1 health, 0 other); the busiest week is 2 Nov with 6, and 2 have already expired in the last 90 days.',
    );
  });

  it('uses the singular for one', () => {
    expect(describeRadar(radar([], { 2: counts(0, 1, 0, 0) }, counts(1, 0, 0, 0)))).toContain('1 credential expires');
    expect(describeRadar(radar([], { 2: counts(0, 1, 0, 0) }, counts(1, 0, 0, 0)))).toContain('and 1 has already expired');
  });

  it('says so when there is nothing', () => {
    expect(describeRadar(radar())).toBe('No credentials expire in the next 13 weeks and none expired in the last 90 days.');
  });

  it('leaves out the busiest week when only expired credentials exist', () => {
    expect(describeRadar(radar([], {}, counts(0, 0, 3, 0)))).not.toContain('busiest');
  });
});

describe('GP at risk (Chunk 64b)', () => {
  const withGp = (total: number | null | undefined, available = true) => ({ ...radar([], { 2: counts(0, 1, 0, 0) }), gpAtRiskAvailable: available, totalGpAtRisk: total });

  it('writes the header line only when the server sent the money and there is some at risk', () => {
    expect(gpAtRiskLine(withGp(11400.4))).toBe('$11,400 GP at risk on live assignments');
    expect(gpAtRiskLine(withGp(0))).toBeNull();
    expect(gpAtRiskLine(withGp(null))).toBeNull();
    expect(gpAtRiskLine(withGp(undefined))).toBeNull();
    expect(gpAtRiskLine(withGp(5000, false))).toBeNull();
  });

  it('adds it to the summary sentence, and leaves the sentence as it was without it', () => {
    expect(describeRadar(withGp(11400))).toMatch(/already expired in the last 90 days\. \$11,400 GP at risk on live assignments\.$/);
    expect(describeRadar(withGp(null, false))).not.toContain('GP at risk');
  });

  it('writes a row as dollars, or None when no live assignment rides on it', () => {
    expect(gpAtRiskText(row({ gpAtRisk: 2300.6 }))).toBe('$2,301');
    expect(gpAtRiskText(row({ gpAtRisk: 0 }))).toBe('None');
    expect(gpAtRiskText(row({ gpAtRisk: null }))).toBe('None');
    expect(gpAtRiskText(row())).toBe('None');
  });
});

describe('sortRows', () => {
  const rows = [
    row({ credentialId: 'b', name: 'Bea Cole', credentialType: 'TB test', expiresOn: '2026-10-20', status: CandidateCredentialStatusConstants.Verified, lastReminderAt: '2026-10-01T10:00:00Z', activeTicketJob: 'Zed job' }),
    row({ credentialId: 'a', name: 'ada king', credentialType: 'BLS', expiresOn: '2026-10-08', status: CandidateCredentialStatusConstants.Submitted, lastReminderAt: null, activeTicketJob: null }),
    row({ credentialId: 'c', name: 'Cy Dunn', credentialType: 'ACLS', expiresOn: '2026-10-08', status: CandidateCredentialStatusConstants.Verified, lastReminderAt: '2026-09-20T10:00:00Z', activeTicketJob: 'Alpha job' }),
  ];
  const ids = (key: Parameters<typeof sortRows>[1], dir: 'asc' | 'desc') => sortRows(rows, key, dir).map((r) => r.credentialId);

  it('sorts by name ignoring case, both ways', () => {
    expect(ids('name', 'asc')).toEqual(['a', 'b', 'c']);
    expect(ids('name', 'desc')).toEqual(['c', 'b', 'a']);
  });

  it('sorts by expiry date, ties broken by name (in name order either way)', () => {
    expect(ids('expiresOn', 'asc')).toEqual(['a', 'c', 'b']);
    expect(ids('expiresOn', 'desc')).toEqual(['b', 'a', 'c']);
  });

  it('sorts by credential type and by review status (awaiting review first)', () => {
    expect(ids('credentialType', 'asc')).toEqual(['c', 'a', 'b']);
    expect(ids('status', 'asc')[0]).toBe('a');
  });

  it('keeps people never reminded and people with no live application last, whichever way it sorts', () => {
    expect(ids('lastReminderAt', 'asc')).toEqual(['c', 'b', 'a']);
    expect(ids('lastReminderAt', 'desc')).toEqual(['b', 'c', 'a']);
    expect(ids('activeTicketJob', 'asc')).toEqual(['c', 'b', 'a']);
    expect(ids('activeTicketJob', 'desc')).toEqual(['b', 'c', 'a']);
  });

  it('does not change the array it is given', () => {
    const before = rows.map((r) => r.credentialId);
    sortRows(rows, 'name', 'desc');
    expect(rows.map((r) => r.credentialId)).toEqual(before);
  });
});

describe('cooldownHoursAgo', () => {
  const now = new Date('2026-10-05T12:00:00Z');

  it('is null when never reminded or reminded a day or more ago', () => {
    expect(cooldownHoursAgo(null, now)).toBeNull();
    expect(cooldownHoursAgo(undefined, now)).toBeNull();
    expect(cooldownHoursAgo('2026-10-04T12:00:00Z', now)).toBeNull();
    expect(cooldownHoursAgo('2026-10-01T12:00:00Z', now)).toBeNull();
  });

  it('is the whole hours since the reminder while inside 24 hours', () => {
    expect(cooldownHoursAgo('2026-10-05T11:30:00Z', now)).toBe(0);
    expect(cooldownHoursAgo('2026-10-05T09:00:00Z', now)).toBe(3);
    expect(cooldownHoursAgo('2026-10-04T12:00:01Z', now)).toBe(23);
  });
});

describe('text helpers', () => {
  it('words the expiry in days', () => {
    expect(expiryText(-12)).toBe('Expired 12 days ago');
    expect(expiryText(-1)).toBe('Expired 1 day ago');
    expect(expiryText(0)).toBe('Expires today');
    expect(expiryText(1)).toBe('Expires tomorrow');
    expect(expiryText(40)).toBe('Expires in 40 days');
  });

  it('names the review status in plain words', () => {
    expect(statusText(CandidateCredentialStatusConstants.Submitted)).toBe('Awaiting review');
    expect(statusText(CandidateCredentialStatusConstants.Verified)).toBe('Verified');
  });

  it('turns a reminder failure into a sentence by the server code', () => {
    expect(reminderErrorMessage({ errors: { x: [{ code: 'reminded_recently' }] } }, 422)).toContain('last 24 hours');
    expect(reminderErrorMessage({ message: 'already_renewed' }, 422)).toContain('newer document');
    expect(reminderErrorMessage(null, 403)).toContain('permission');
    expect(reminderErrorMessage(null, 404)).toContain('no longer exists');
    expect(reminderErrorMessage(null, 500)).toBe('The reminder could not be sent. Try again.');
  });
});
