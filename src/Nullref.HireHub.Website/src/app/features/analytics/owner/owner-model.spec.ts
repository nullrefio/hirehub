import { clearToStartItem, clearToStartReport, bookedGpReport, bgpWeek, headsReport, headsWeek } from './owner-fixtures';
import {
  OWNER_MARGIN,
  OWNER_WIDTH,
  bookedGpNotes,
  bookedGpWeekReadout,
  buildBookedGpChart,
  buildBookedGpTable,
  buildClearToStartRows,
  describeClearToStart,
  missingItemsText,
  startsInText,
  buildHeadsChart,
  buildHeadsTable,
  describeBookedGp,
  describeHeads,
  headsNotes,
  headsWeekReadout,
  moneyTick,
  nearestWeekIndex,
  weekX,
} from './owner-model';

describe('owner-model: helpers', () => {
  it('spreads weeks evenly across the plot and puts a single week in the middle', () => {
    expect(weekX(0, 5)).toBe(OWNER_MARGIN.left);
    expect(weekX(4, 5)).toBe(OWNER_WIDTH - OWNER_MARGIN.right);
    expect(weekX(0, 1)).toBe((OWNER_MARGIN.left + OWNER_WIDTH - OWNER_MARGIN.right) / 2);
  });

  it('finds the week nearest to a pointer x and clamps it', () => {
    expect(nearestWeekIndex(0, 13)).toBe(0);
    expect(nearestWeekIndex(OWNER_WIDTH, 13)).toBe(12);
    expect(nearestWeekIndex(weekX(6, 13), 13)).toBe(6);
    expect(nearestWeekIndex(300, 1)).toBe(0);
  });

  it('writes axis money in thousands from $1,000', () => {
    expect(moneyTick(0)).toBe('$0');
    expect(moneyTick(500)).toBe('$500');
    expect(moneyTick(10000)).toBe('$10k');
    expect(moneyTick(12500)).toBe('$12.5k');
  });
});

describe('buildBookedGpChart', () => {
  it('stacks upside on top of contracted and draws the expected line', () => {
    const chart = buildBookedGpChart(bookedGpReport());
    expect(chart.isEmpty).toBe(false);
    expect(chart.points).toHaveLength(3);
    const week2 = chart.points[1];
    expect(week2.yTop).toBeLessThan(week2.yContracted);
    expect(chart.points[0].yTop).toBe(chart.points[0].yContracted);
    expect(chart.hasUpside).toBe(true);
    expect(chart.hasExpected).toBe(true);
    expect(chart.expectedPath.startsWith('M')).toBe(true);
    expect(chart.contractedPath.endsWith('Z')).toBe(true);
    expect(chart.upsidePath.endsWith('Z')).toBe(true);
    expect(chart.ticks[0]).toMatchObject({ value: 0, text: '$0', y: chart.plotBottom });
    expect(chart.ticks[chart.ticks.length - 1].y).toBeGreaterThanOrEqual(chart.plotTop);
  });

  it('keeps every point inside the plot', () => {
    const chart = buildBookedGpChart(bookedGpReport());
    for (const p of chart.points) {
      expect(p.yTop).toBeGreaterThanOrEqual(chart.plotTop);
      expect(p.yContracted).toBeLessThanOrEqual(chart.plotBottom);
    }
  });

  it('draws no expected line and no upside band when the report has neither', () => {
    const weeks = [bgpWeek(0, { upside: 0, expected: null, endingCount: 0 }), bgpWeek(1, { upside: 0, expected: null, endingCount: 0 })];
    const chart = buildBookedGpChart(bookedGpReport({ weeks, extensionRate: null, totalExpected: null, totalUpside: 0, endingCount: 0 }));
    expect(chart.hasExpected).toBe(false);
    expect(chart.hasUpside).toBe(false);
    expect(chart.expectedPath).toBe('');
  });

  it('breaks the expected line where a week has no figure', () => {
    const weeks = [bgpWeek(0), bgpWeek(1, { expected: null }), bgpWeek(2), bgpWeek(3)];
    const chart = buildBookedGpChart(bookedGpReport({ weeks, weekCount: 4 }));
    expect(chart.expectedPath.match(/M/g)).toHaveLength(2);
  });

  it('is empty with a reason when rates are hidden, the money is withheld, or there is nothing', () => {
    expect(buildBookedGpChart(null).isEmpty).toBe(true);
    expect(buildBookedGpChart(bookedGpReport({ ratesHidden: true })).emptyText).toContain('Rates are hidden');
    expect(buildBookedGpChart(bookedGpReport({ isSuppressed: true })).emptyText).toContain('Fewer than 5 assignments');
    expect(buildBookedGpChart(bookedGpReport({ assignmentCount: 0, weeks: [] })).emptyText).toContain('No assignment');
  });

  it('gives each week a readout sentence that names the upside and the expected figure', () => {
    const chart = buildBookedGpChart(bookedGpReport());
    expect(chart.points[1].readout).toBe('Week of 2 Nov: $9,000 contracted from 7 assignments; $2,000 more if the 2 assignments ending are extended; $9,760 expected.');
    expect(chart.points[0].readout).toContain('(this week)');
    expect(chart.points[0].readout).not.toContain('more if');
    expect(bookedGpWeekReadout({ weekStart: '2026-11-02', contracted: 500, upside: 100, expected: null, endingCount: 1, contractedCount: 1 }, false)).toBe(
      'Week of 2 Nov: $500 contracted from 1 assignment; $100 more if the 1 assignment ending is extended.',
    );
  });
});

describe('describeBookedGp and bookedGpNotes', () => {
  it('writes the whole sentence: contracted, the upside and the expected figure at the rate', () => {
    expect(describeBookedGp(bookedGpReport())).toBe(
      '$27,000 is contracted over the next 3 weeks; 2 assignments ending without an extension could add $2,000; expected $27,760 at your 38% extension rate.',
    );
  });

  it('leaves out the expected clause without an extension rate, and the upside clause when nothing ends', () => {
    expect(describeBookedGp(bookedGpReport({ extensionRate: null, totalExpected: null }))).toBe('$27,000 is contracted over the next 3 weeks; 2 assignments ending without an extension could add $2,000.');
    expect(describeBookedGp(bookedGpReport({ endingCount: 0, totalUpside: 0, extensionRate: null, totalExpected: null }))).toBe('$27,000 is contracted over the next 3 weeks.');
  });

  it('says why there is no money when rates are hidden, nothing is booked or the sample is small', () => {
    expect(describeBookedGp(bookedGpReport({ ratesHidden: true }))).toBe('Rates are hidden for you, so the money is not shown.');
    expect(describeBookedGp(bookedGpReport({ assignmentCount: 0 }))).toBe('No assignment is on the books for the next 3 weeks.');
    expect(describeBookedGp(bookedGpReport({ isSuppressed: true, assignmentCount: 3 }))).toBe('3 assignments on the books: fewer than 5, so the money is withheld.');
    expect(describeBookedGp(bookedGpReport({ weekCount: 1, endingCount: 0, extensionRate: null, totalExpected: null }))).toContain('over the next 1 week');
  });

  it('notes the extension rate with its basis, or the dash when there is too little history', () => {
    expect(bookedGpNotes(bookedGpReport())).toContain('Expected uses your 12-month extension rate of 38% (5 of 13 ended assignments were extended).');
    const none = bookedGpNotes(bookedGpReport({ extensionRate: null, endedCount: 3, extendedCount: 1, totalExpected: null }));
    expect(none.join(' ')).toContain('there is no expected line');
    expect(none.join(' ')).toContain('Expected is —');
  });

  it('notes hidden rates, withheld money and assignments without rates', () => {
    expect(bookedGpNotes(bookedGpReport({ ratesHidden: true }))).toEqual(['You do not have access to rates, so the dollar figures are not shown.']);
    expect(bookedGpNotes(bookedGpReport({ isSuppressed: true }))[0]).toContain('withheld');
    const notes = bookedGpNotes(bookedGpReport({ assignmentsWithoutRates: 2 }));
    expect(notes).toContain('2 assignments have no usable rates recorded and are left out of the money.');
    expect(bookedGpNotes(bookedGpReport({ assignmentsWithoutRates: 1 }))).toContain('1 assignment has no usable rates recorded and is left out of the money.');
  });
});

describe('buildBookedGpTable', () => {
  it('lists each week in whole dollars with a dash for a missing figure, and a total row', () => {
    const table = buildBookedGpTable(bookedGpReport({ weeks: [bgpWeek(0, { expected: null }), bgpWeek(1)] }));
    expect(table.rows[0]).toEqual({ key: '2026-10-26', week: '26 Oct to 1 Nov', contracted: '$10,000', upside: '$0', expected: '—', assignments: 8, ending: 0 });
    expect(table.rows[1].upside).toBe('$2,000');
    expect(table.total).toEqual({ contracted: '$27,000', upside: '$2,000', expected: '$27,760', assignments: 8, ending: 2 });
  });

  it('shows dashes for every money cell when the report has none', () => {
    const table = buildBookedGpTable(bookedGpReport({ ratesHidden: true, totalContracted: null, totalUpside: null, totalExpected: null, weeks: [bgpWeek(0, { contracted: null, upside: null, expected: null })] }));
    expect(table.rows[0]).toMatchObject({ contracted: '—', upside: '—', expected: '—' });
    expect(table.total).toMatchObject({ contracted: '—', upside: '—', expected: '—' });
  });
});

describe('buildHeadsChart', () => {
  it('draws past weeks solid, weeks ahead dashed (joined at this week) and a Today marker over this week', () => {
    const chart = buildHeadsChart(headsReport());
    expect(chart.isEmpty).toBe(false);
    expect(chart.points).toHaveLength(6);
    expect(chart.solidPath.match(/L/g)).toHaveLength(2);
    expect(chart.dashedPath.match(/L/g)).toHaveLength(3);
    expect(chart.today).not.toBeNull();
    expect(chart.today?.label).toBe('Today');
    expect(chart.today?.x1).toBe(chart.points[2].x);
    expect(chart.dashedPath.startsWith(`M${chart.points[2].x} ${chart.points[2].y}`)).toBe(true);
  });

  it('has no dashed path without future weeks and no Today marker when the range misses this week', () => {
    const past = buildHeadsChart(headsReport({ weeks: [0, 1].map((i) => headsWeek(i, { isCurrent: false, isFuture: false })) }));
    expect(past.dashedPath).toBe('');
    expect(past.today).toBeNull();
    expect(past.solidPath).not.toBe('');
  });

  it('starts the dashed run at the week before the first future week when no week is current', () => {
    const chart = buildHeadsChart(headsReport({ weeks: [headsWeek(0, { isCurrent: false, isFuture: false }), headsWeek(1, { isCurrent: false, isFuture: true }), headsWeek(2, { isCurrent: false, isFuture: true })] }));
    expect(chart.dashedPath.match(/M/g)).toHaveLength(1);
    expect(chart.dashedPath.startsWith(`M${chart.points[0].x}`)).toBe(true);
  });

  it('uses a whole-number axis from zero', () => {
    const chart = buildHeadsChart(headsReport());
    expect(chart.ticks[0].text).toBe('0');
    expect(chart.ticks.every((t) => Number.isInteger(t.value))).toBe(true);
  });

  it('is empty with the count when the weekly figures are withheld', () => {
    const chart = buildHeadsChart(headsReport({ isSuppressed: true, candidateCount: 3, weeks: [headsWeek(0, { heads: null })] }));
    expect(chart.isEmpty).toBe(true);
    expect(chart.emptyText).toBe('Only 3 people in this range: fewer than 5, so the weekly counts are withheld.');
    expect(buildHeadsChart(null).isEmpty).toBe(true);
    expect(buildHeadsChart(headsReport({ weeks: [] })).isEmpty).toBe(true);
  });

  it('writes a readout for each week, saying when it is this week or booked ahead', () => {
    const chart = buildHeadsChart(headsReport());
    expect(chart.points[2].readout).toBe('Week of 26 Oct (this week): 12 people on billing.');
    expect(chart.points[3].readout).toBe('Week of 2 Nov: 13 people on billing, from assignments already booked.');
    expect(headsWeekReadout({ weekStart: '2026-10-12', heads: 1, isCurrent: false, isFuture: false })).toBe('Week of 12 Oct: 1 person on billing.');
    expect(headsWeekReadout({ weekStart: '2026-10-12', heads: null, isCurrent: false, isFuture: false })).toBe('Week of 12 Oct: withheld.');
  });
});

describe('describeHeads, headsNotes and buildHeadsTable', () => {
  it('writes this week, the peak and the last booked week', () => {
    expect(describeHeads(headsReport())).toBe('12 people are on billing this week; the range peaks at 15 in the week of 16 Nov; 15 people are booked for the week of 16 Nov.');
  });

  it('says so for an empty range and for withheld counts', () => {
    expect(describeHeads(headsReport({ candidateCount: 0, weeks: [headsWeek(0, { heads: 0 })] }))).toBe('Nobody is on billing in this range.');
    expect(describeHeads(headsReport({ isSuppressed: true, candidateCount: 1, weeks: [headsWeek(0, { heads: null })] }))).toBe('1 person was on billing in this range: fewer than 5, so the weekly counts are withheld.');
  });

  it('notes how heads are counted, and the withholding first when it applies', () => {
    expect(headsNotes(headsReport())).toHaveLength(1);
    expect(headsNotes(headsReport({ isSuppressed: true }))[0]).toContain('withheld');
  });

  it('labels each table row Past, This week or Booked ahead, with a dash for a withheld count', () => {
    const rows = buildHeadsTable(headsReport({ weeks: [headsWeek(0), headsWeek(2), headsWeek(3, { heads: null })] }));
    expect(rows.map((r) => r.status)).toEqual(['Past', 'This week', 'Booked ahead']);
    expect(rows[0]).toEqual({ key: '2026-10-12', week: '12 Oct to 18 Oct', heads: '10', status: 'Past' });
    expect(rows[2].heads).toBe('—');
  });
});

describe('starts not clear (Chunk 64b)', () => {
  it('writes the outstanding credentials in words, never a bare colour or code', () => {
    expect(missingItemsText(clearToStartReport().items[1].missing)).toBe('BLS (not verified yet), State licence (expires before the job ends)');
    expect(missingItemsText(clearToStartItem().missing)).toBe('BLS (missing)');
  });

  it('writes the days to the start', () => {
    expect(startsInText(0)).toBe('Starts today');
    expect(startsInText(1)).toBe('Starts tomorrow');
    expect(startsInText(12)).toBe('Starts in 12 days');
  });

  it('builds a row per assignment with the job and place, the start, the words and the GP', () => {
    const rows = buildClearToStartRows(clearToStartReport());
    expect(rows[0]).toEqual({
      key: 'a1',
      ticketId: 't1',
      candidateId: 'p1',
      candidate: 'Hannah Brandt',
      job: 'Registered Nurse - Telemetry, Cedar Grove Riverside',
      starts: '3 Nov',
      days: 'Starts in 5 days',
      missing: 'BLS (missing)',
      progress: '1 of 2 required in order',
      gp: '$7,200',
    });
    expect(rows[1].job).toBe('Registered Nurse - Step-down, Cedar Grove');
  });

  it('has no GP in a row when the server withheld rates', () => {
    expect(buildClearToStartRows(clearToStartReport({ ratesHidden: true, totalGpAtRisk: null })).every((r) => r.gp === null)).toBe(true);
  });

  it('describes the count, the window and, with rates, the GP at risk', () => {
    expect(describeClearToStart(clearToStartReport())).toBe('2 assignments start in the next 14 days without every required credential verified, with $11,400 gross profit at risk.');
    expect(describeClearToStart(clearToStartReport({ ratesHidden: true, totalGpAtRisk: null, items: [clearToStartItem()] }))).toBe('1 assignment starts in the next 14 days without every required credential verified.');
    expect(describeClearToStart(clearToStartReport({ truncated: true }))).toContain('Only the first rows are listed.');
    expect(describeClearToStart(clearToStartReport({ items: [] }))).toBe('Every assignment starting in the next 14 days has its required credentials verified.');
  });
});
