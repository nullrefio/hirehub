import { SubmittalStatusConstants } from '../../../api/models/submittal-status-constants';
import { StageKindConstants } from '../../../api/models/stage-kind-constants';
import { TicketCompareColumnModel } from '../../../api/models/ticket-compare-column-model';
import { TicketCompareModel } from '../../../api/models/ticket-compare-model';
import { NOT_SHOWN, availabilityCell, averageText, compareCheck, compareRows, headline, licenceCell, rateCell, readinessCell, recommendationCell, strictHighest, submittalLines, submittalSummary } from './compare-view';

function column(over: Partial<TicketCompareColumnModel> = {}): TicketCompareColumnModel {
  return {
    ticketId: 't1',
    candidateId: 'c1',
    candidateName: 'Ada Lovelace',
    stageName: 'Phone screen',
    stageKind: StageKindConstants.Active,
    daysInStage: 3,
    assignedToName: null,
    readinessRequired: null,
    readinessSatisfied: null,
    readinessMissing: [],
    licenceStates: [],
    availableFrom: null,
    scorecardWithheldReason: null,
    scorecardCount: 0,
    recommendYes: 0,
    recommendNo: 0,
    averages: [],
    submittals: [],
    billRatePresented: null,
    payRatePresented: null,
    ...over,
  };
}

function model(columns: TicketCompareColumnModel[], over: Partial<TicketCompareModel> = {}): TicketCompareModel {
  return {
    generatedAt: '2026-10-09T12:00:00Z',
    jobId: 'j1',
    jobTitle: 'Staff Nurse',
    clientName: 'Mercy Health',
    canViewRates: false,
    canViewCandidateFacts: true,
    scaleMax: 4,
    scorecardAttributes: [],
    columns,
    ...over,
  };
}

describe('compare-view', () => {
  it('allows two to four cards of one job, and says why not otherwise', () => {
    expect(compareCheck(2, ['j1', 'j1']).ok).toBe(true);
    expect(compareCheck(3, ['j1', 'j1', 'j1']).ok).toBe(true);
    expect(compareCheck(4, ['j1', 'j1', 'j1', 'j1']).ok).toBe(true);
    expect(compareCheck(1, ['j1'])).toEqual({ ok: false, hint: 'Compare needs 2 to 4 cards.' });
    expect(compareCheck(5, [])).toEqual({ ok: false, hint: 'Compare needs 2 to 4 cards.' });
    expect(compareCheck(2, ['j1', 'j2'])).toEqual({ ok: false, hint: 'Compare needs cards from the same job.' });
    expect(compareCheck(2, [undefined, 'j1']).ok).toBe(true);
  });

  it('writes readiness in words, with what is missing', () => {
    expect(readinessCell(column())).toBe('No required credentials');
    expect(readinessCell(column({ readinessRequired: 4, readinessSatisfied: 4 }))).toBe('4 of 4 ready');
    expect(readinessCell(column({ readinessRequired: 4, readinessSatisfied: 2, readinessMissing: ['BLS', 'TB test'] }))).toBe('2 of 4 ready. Missing: BLS, TB test');
  });

  it('says "Not shown to you" for a candidate fact the viewer may not see, which is not the same as none', () => {
    expect(licenceCell(column(), false)).toBe(NOT_SHOWN);
    expect(licenceCell(column(), true)).toBe('No valid licence on file');
    expect(licenceCell(column({ licenceStates: ['CA', 'OR'] }), true)).toBe('CA, OR');
    expect(availabilityCell(column(), false)).toBe(NOT_SHOWN);
    expect(availabilityCell(column(), true)).toBe('Not given');
    expect(availabilityCell(column({ availableFrom: '2026-11-02' }), true)).toContain('2026');
  });

  it('writes the recommendation, or the reason it is withheld', () => {
    expect(recommendationCell(column({ scorecardWithheldReason: 'Seeing scorecards needs the View scorecards permission.' }))).toContain('View scorecards');
    expect(recommendationCell(column())).toBe('No scorecards handed in yet');
    expect(recommendationCell(column({ scorecardCount: 3, recommendYes: 2, recommendNo: 1 }))).toBe('2 yes, 1 no (3 scorecards)');
  });

  it('writes an average with its scale and count', () => {
    expect(averageText(null, 0, 4)).toBe('No ratings');
    expect(averageText(3.5, 2, 4)).toBe('3.5 of 4 (2 ratings)');
    expect(averageText(3, 1, 4)).toBe('3 of 4 (1 rating)');
  });

  it('finds the strictly highest value only', () => {
    expect(strictHighest([3, 3.5])).toBe(1);
    expect(strictHighest([3.5, 3.5])).toBe(-1);
    expect(strictHighest([3.5, null])).toBe(-1);
    expect(strictHighest([null, 2, 4])).toBe(2);
  });

  it('summarises the submittal history, newest first', () => {
    const c = column({
      submittals: [
        { submittedAt: '2026-10-05T10:00:00Z', contactName: 'J. Ortiz', status: SubmittalStatusConstants.ClientReviewing },
        { submittedAt: '2026-09-28T10:00:00Z', contactName: null, status: SubmittalStatusConstants.Sent },
      ],
    });
    expect(submittalSummary(column())).toBe('Not sent to a client yet');
    expect(submittalSummary(c)).toContain('2 submittals, latest');
    const lines = submittalLines(c);
    expect(lines[0]).toContain('to J. Ortiz: Client reviewing');
    expect(lines[1]).toMatch(/: Sent$/);
  });

  it('writes the rate presented', () => {
    expect(rateCell(column())).toBe('No rate presented');
    expect(rateCell(column({ billRatePresented: 90, payRatePresented: 60 }))).toBe('Bill $90.00, Pay $60.00');
  });

  it('builds the rows, with an attribute row per attribute naming the highest average in words', () => {
    const rows = compareRows(
      model(
        [
          column({ ticketId: 'a', averages: [{ attributeId: 'x', average: 3.5, ratings: 2 }] }),
          column({ ticketId: 'b', candidateName: 'Grace Hopper', averages: [{ attributeId: 'x', average: 2, ratings: 1 }] }),
        ],
        { scorecardAttributes: [{ id: 'x', name: 'Clinical skills', categoryName: 'Clinical' }] },
      ),
    );
    expect(rows.map((r) => r.key)).toEqual(['stage', 'assigned', 'readiness', 'licences', 'available', 'recommendation', 'attribute-x', 'submittals']);
    const attribute = rows.find((r) => r.key === 'attribute-x')!;
    expect(attribute.label).toBe('Clinical skills (Clinical)');
    expect(attribute.cells).toEqual(['3.5 of 4 (2 ratings) - highest', '2 of 4 (1 rating)']);
  });

  it('leaves the rate row out unless the server says the viewer may see rates', () => {
    const cols = [column(), column({ ticketId: 'b' })];
    expect(compareRows(model(cols)).some((r) => r.key === 'rate')).toBe(false);
    expect(compareRows(model(cols, { canViewRates: true })).some((r) => r.key === 'rate')).toBe(true);
  });

  it('shows the withheld reason on every attribute row of a withheld column', () => {
    const rows = compareRows(
      model([column({ scorecardWithheldReason: 'Hand in your own scorecard for this candidate to see the others\'.' }), column()], {
        scorecardAttributes: [{ id: 'x', name: 'Clinical skills', categoryName: 'Clinical' }],
      }),
    );
    expect(rows.find((r) => r.key === 'attribute-x')!.cells[0]).toContain('Hand in your own scorecard');
  });

  it('heads the dialog with the names, the job and the client', () => {
    expect(headline(model([column(), column({ candidateName: 'Grace Hopper' })]))).toBe('Ada Lovelace, Grace Hopper for Staff Nurse (Mercy Health)');
  });

  describe('location rows (Chunk 68a)', () => {
    const keys = (m: TicketCompareModel) => compareRows(m).map((r) => r.key);

    it('adds Lives in and Distance from facility, with dashes where a column has nothing', () => {
      const rows = compareRows(model([column({ homeArea: 'Gresham, OR', distanceMiles: 12 }), column({ ticketId: 't2' })]));
      const lives = rows.find((r) => r.key === 'lives')!;
      const distance = rows.find((r) => r.key === 'distance')!;
      expect(lives.label).toBe('Lives in');
      expect(lives.cells).toEqual(['Gresham, OR', '—']);
      expect(distance.label).toBe('Distance from facility');
      expect(distance.cells).toEqual(['about 12 mi', '—']);
    });

    it('says same ZIP for 0 miles', () => {
      const distance = compareRows(model([column({ homeArea: 'Gresham, OR', distanceMiles: 0 }), column({ ticketId: 't2' })])).find((r) => r.key === 'distance')!;
      expect(distance.cells[0]).toBe('same ZIP');
    });

    it('hides both rows when the server returned nothing', () => {
      expect(keys(model([column(), column({ ticketId: 't2' })]))).not.toContain('lives');
      expect(keys(model([column(), column({ ticketId: 't2' })]))).not.toContain('distance');
    });

    it('shows only the row the server filled', () => {
      const k = keys(model([column({ homeArea: 'Gresham, OR' }), column({ ticketId: 't2' })]));
      expect(k).toContain('lives');
      expect(k).not.toContain('distance');
    });
  });
});
