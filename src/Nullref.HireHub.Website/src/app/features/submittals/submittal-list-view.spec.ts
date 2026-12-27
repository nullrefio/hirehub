import { SubmittalListItemModel } from '../../api/models/submittal-list-item-model';
import { SubmittalStatusConstants } from '../../api/models/submittal-status-constants';
import { NO_FILTERS, buildQuery, describeResult, emptyText, filterParams, hasAnyFilter, noReplyText, placeText, readFilters, waitedText, weekRange } from './submittal-list-view';

const NOW = new Date(2026, 9, 7, 15, 30); // Wednesday 7 Oct 2026, local time

function item(extra: Partial<SubmittalListItemModel> = {}): SubmittalListItemModel {
  return {
    id: 's1', ticketId: 't1', candidateId: 'p1', candidateName: 'Ada Nurse', jobId: 'j1', jobTitle: 'ICU RN', submittedAt: new Date(2026, 9, 4, 9).toISOString(), submittedByUserId: 'u1',
    status: SubmittalStatusConstants.Sent, isAwaiting: true, isNoReply: true, daysWaiting: 3, ...extra,
  };
}

describe('submittal list view', () => {
  describe('filters in the address', () => {
    it('reads the flags, a known status and the search; ignores anything else', () => {
      const params = new Map([['mine', '1'], ['awaiting', '1'], ['week', '1'], ['status', 'Sent'], ['q', '  ortiz ']]);
      expect(readFilters((n) => params.get(n) ?? null)).toEqual({ mine: true, awaiting: true, noReply: false, thisWeek: true, status: SubmittalStatusConstants.Sent, search: 'ortiz' });
      expect(readFilters((n) => (n === 'status' ? 'Mystery' : n === 'mine' ? 'yes' : null))).toEqual(NO_FILTERS);
      expect(readFilters(null)).toEqual(NO_FILTERS);
    });

    it('round-trips through filterParams, leaving unset filters out', () => {
      const filters = { mine: true, awaiting: false, noReply: true, thisWeek: true, status: SubmittalStatusConstants.Declined, search: 'jo' };
      const params = filterParams(filters);
      expect(params).toEqual({ mine: '1', noReply: '1', week: '1', status: 'Declined', q: 'jo' });
      expect(readFilters((n) => params[n] ?? null)).toEqual(filters);
      expect(filterParams(NO_FILTERS)).toEqual({});
    });

    it('knows when any filter is on', () => {
      expect(hasAnyFilter(NO_FILTERS)).toBe(false);
      expect(hasAnyFilter({ ...NO_FILTERS, search: '  ' })).toBe(false);
      expect(hasAnyFilter({ ...NO_FILTERS, status: SubmittalStatusConstants.Sent })).toBe(true);
      expect(hasAnyFilter({ ...NO_FILTERS, thisWeek: true })).toBe(true);
    });
  });

  describe('this week', () => {
    it('runs from Monday 00:00 to the next Monday 00:00 in local time', () => {
      const { from, to } = weekRange(NOW);
      expect(new Date(from)).toEqual(new Date(2026, 9, 5));
      expect(new Date(to)).toEqual(new Date(2026, 9, 12));
    });

    it('treats Sunday as the last day of the week that began on the Monday before, and Monday as its first', () => {
      expect(new Date(weekRange(new Date(2026, 9, 11, 23, 59)).from)).toEqual(new Date(2026, 9, 5));
      expect(new Date(weekRange(new Date(2026, 9, 5, 0, 0)).from)).toEqual(new Date(2026, 9, 5));
      expect(new Date(weekRange(new Date(2026, 9, 12, 0, 0)).from)).toEqual(new Date(2026, 9, 12));
    });
  });

  describe('the server query', () => {
    it('sends only what is set, with the week range when This week is on', () => {
      const query = buildQuery({ ...NO_FILTERS, awaiting: true, thisWeek: true, search: ' jo ' }, 'c1', { pageNumber: 2, pageSize: 20 }, NOW);
      expect(query).toMatchObject({ awaiting: true, clientId: 'c1', search: 'jo', pageNumber: 2, pageSize: 20 });
      expect(query.mine).toBeUndefined();
      expect(query.noReply).toBeUndefined();
      expect(query.status).toBeUndefined();
      expect(new Date(query.from!)).toEqual(new Date(2026, 9, 5));
      expect(new Date(query.to!)).toEqual(new Date(2026, 9, 12));
    });

    it('sends no dates and no client for the plain list', () => {
      const query = buildQuery(NO_FILTERS, null, { pageNumber: 1, pageSize: 10 }, NOW);
      expect(query.from).toBeUndefined();
      expect(query.clientId).toBeUndefined();
    });
  });

  describe('words', () => {
    it('marks a row with no reply as "No reply 3d", in text', () => {
      expect(noReplyText(item(), NOW)).toBe('No reply 3d');
      expect(noReplyText(item({ daysWaiting: 2 }), NOW)).toBe('No reply 2d');
    });

    it('says hours inside the first day (a company window shorter than a day)', () => {
      const sent = new Date(NOW.getTime() - 20 * 3_600_000).toISOString();
      expect(noReplyText(item({ daysWaiting: 0, submittedAt: sent }), NOW)).toBe('No reply 20h');
    });

    it('has no mark for a row that is answered or still inside the window', () => {
      expect(noReplyText(item({ isNoReply: false }), NOW)).toBeNull();
    });

    it('writes how long it has waited', () => {
      expect(waitedText(item({ daysWaiting: 3 }), NOW)).toBe('3 days');
      expect(waitedText(item({ daysWaiting: 1 }), NOW)).toBe('1 day');
      expect(waitedText(item({ daysWaiting: 0, submittedAt: new Date(NOW.getTime() - 5 * 3_600_000).toISOString() }), NOW)).toBe('5 hours');
      expect(waitedText(item({ daysWaiting: 0, submittedAt: new Date(NOW.getTime() - 1 * 3_600_000).toISOString() }), NOW)).toBe('1 hour');
    });

    it('writes where the job is', () => {
      expect(placeText({ facilityName: 'Mercy General', clientName: 'Mercy Health' })).toBe('Mercy General (Mercy Health)');
      expect(placeText({ facilityName: 'Mercy Health', clientName: 'Mercy Health' })).toBe('Mercy Health');
      expect(placeText({ facilityName: 'Old Hospital', clientName: null })).toBe('Old Hospital');
      expect(placeText({ facilityName: null, clientName: 'Mercy Health' })).toBe('Mercy Health');
      expect(placeText({ facilityName: ' ', clientName: undefined })).toBe('');
    });

    it('describes the result and the empty state for each filter', () => {
      expect(describeResult(1, NO_FILTERS)).toBe('1 submittal.');
      expect(describeResult(4, { ...NO_FILTERS, awaiting: true })).toBe('4 submittals waiting on the client.');
      expect(describeResult(2, { ...NO_FILTERS, noReply: true })).toBe('2 submittals with no reply from the client.');
      expect(describeResult(0, { ...NO_FILTERS, awaiting: true })).toBe('Nothing is waiting on a client.');
      expect(emptyText({ ...NO_FILTERS, mine: true })).toBe('No submittal matches these filters.');
      expect(emptyText(NO_FILTERS)).toContain('No candidate has been sent to a client yet');
      expect(emptyText({ ...NO_FILTERS, noReply: true })).toContain('past the client reply window');
    });
  });
});
