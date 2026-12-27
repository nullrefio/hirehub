import { AssignmentCancelledByConstants } from '../../../../api/models/assignment-cancelled-by-constants';
import { fallOffReport } from '../owner-fixtures';
import {
  buildFallOffGroupTable,
  buildFallOffMonthRows,
  buildFallOffPartyChart,
  buildFallOffReasonRows,
  buildFallOffTile,
  describeFallOffs,
  fallOffNotes,
  groupHeading,
  monthText,
  ratePercent,
  rangeText,
  withheldText,
} from './fall-offs-model';

describe('fall-offs model (Chunk 67a)', () => {
  it('writes percents with one decimal and no trailing zero', () => {
    expect([0.086, 0, 0.1, 1, 0.0834, null, undefined].map(ratePercent)).toEqual(['8.6%', '0%', '10%', '100%', '8.3%', '', '']);
  });

  it('writes months, ranges and the withheld mark', () => {
    expect(monthText('2026-10-01')).toBe('Oct 2026');
    expect(rangeText('2025-11-01', '2026-10-31')).toBe('1 Nov 2025 to 31 Oct 2026');
    expect(withheldText(5)).toBe('<5');
    expect(groupHeading('specialty')).toBe('Specialty');
  });

  describe('tile', () => {
    it('shows the rate, what it is made of and a rate series in percent with a gap for each withheld month', () => {
      const t = buildFallOffTile(fallOffReport());
      expect(t.value).toBe('8.6%');
      expect(t.note).toBe('12 of 140 fell off');
      expect(t.series).toHaveLength(12);
      expect(t.series[0]).toBeNull();
      expect(t.series[4]).toBeNull();
      expect(t.series[1]).toBe(8.3);
      expect(t.hasSeries).toBe(true);
      expect(t.seriesSummary).toContain('Nov 2025 <5 (withheld)');
      expect(t.seriesSummary).toContain('2 months are left as a gap');
    });

    it('shows the count due to start, not a rate, when the whole report is withheld, and draws no line of gaps', () => {
      const months = fallOffReport().months.map((m) => ({ ...m, fallOffs: null, rate: null, isSuppressed: true }));
      const t = buildFallOffTile(fallOffReport({ isSuppressed: true, dueToStart: 3, fallOffs: null, beforeStart: null, afterStart: null, rate: null, months }));
      expect(t.value).toBe('3');
      expect(t.caption).toBe('placements due to start');
      expect(t.note).toContain('Fewer than 5');
      expect(t.hasSeries).toBe(false);
    });
  });

  describe('sentence and notes', () => {
    it('uses the server sentence and falls back to a plain one', () => {
      expect(describeFallOffs(fallOffReport())).toContain('12 of 140 placements due to start fell off (8.6%)');
      expect(describeFallOffs(fallOffReport({ summary: '' }))).toBe('12 of 140 placements due to start fell off (8.6%).');
      expect(describeFallOffs(fallOffReport({ summary: '', isSuppressed: true, dueToStart: 3 }))).toContain('fewer than 5');
    });

    it('explains withheld months, withheld rows and the Unknown party', () => {
      const notes = fallOffNotes(fallOffReport());
      expect(notes).toHaveLength(3);
      expect(notes[0]).toContain('2 months have fewer than 5');
      expect(notes[1]).toContain('1 row has fewer than 5');
      expect(notes[2]).toContain('Unknown');
    });

    it('says one thing when the whole report is withheld', () => {
      expect(fallOffNotes(fallOffReport({ isSuppressed: true }))).toHaveLength(1);
    });
  });

  describe('who called it off', () => {
    it('adds the reasons up per party, in a fixed order, with Unknown last and only when there is one', () => {
      const chart = buildFallOffPartyChart(fallOffReport());
      expect(chart.hasData).toBe(true);
      expect(chart.model.categories.map((c) => [c.label, c.values])).toEqual([
        ['Clinician', [2, 0]],
        ['Facility', [2, 3]],
        ['Agency', [1, 0]],
        ['Unknown', [2, 2]],
      ]);
      expect(chart.model.series.map((s) => s.pattern)).toEqual(['stripes', 'solid']);
      expect(chart.summary).toBe('Who called it off, before the start and during the placement: Clinician 2, Facility 5, Agency 1, Unknown 4.');
      const none = buildFallOffPartyChart(fallOffReport({ byParty: [] }));
      expect(none.model.categories.map((c) => c.label)).toEqual(['Clinician', 'Facility', 'Agency']);
      expect(none.hasData).toBe(false);
      expect(none.summary).toBe('No placement fell off in this range.');
    });

    it('says the chart is withheld when the report is', () => {
      const chart = buildFallOffPartyChart(fallOffReport({ isSuppressed: true, byParty: [] }));
      expect(chart.hasData).toBe(false);
      expect(chart.summary).toContain('withheld');
    });

    it('lists party x reason rows, all or one party', () => {
      const all = buildFallOffReasonRows(fallOffReport());
      expect(all.map((r) => [r.party, r.reason, r.total])).toEqual([
        ['Clinician', 'Found another job', 2],
        ['Facility', 'Census low', 5],
        ['Agency', 'Failed compliance', 1],
        ['Unknown', 'Unknown', 4],
      ]);
      expect(buildFallOffReasonRows(fallOffReport(), AssignmentCancelledByConstants.Facility).map((r) => r.reason)).toEqual(['Census low']);
      expect(buildFallOffReasonRows(fallOffReport(), 'Unknown').map((r) => r.party)).toEqual(['Unknown']);
    });
  });

  describe('tables', () => {
    it('builds the group table with fall-offs added up, and <5 (never 0) for a withheld row', () => {
      const t = buildFallOffGroupTable(fallOffReport());
      expect(t.heading).toBe('Recruiter');
      expect(t.rows[0]).toMatchObject({ label: 'Maya Recruiter', dueToStart: 60, beforeStart: '4', afterStart: '2', fallOffs: '6', rate: '10%', withheld: false });
      expect(t.rows[2]).toMatchObject({ label: 'Unassigned', dueToStart: 4, beforeStart: '<5', afterStart: '<5', fallOffs: '<5', rate: '<5', withheld: true });
      expect(t.total).toMatchObject({ label: 'All placements', dueToStart: 140, fallOffs: '12', rate: '8.6%' });
    });

    it('withholds the total row of a withheld report', () => {
      const t = buildFallOffGroupTable(fallOffReport({ isSuppressed: true, fallOffs: null, beforeStart: null, afterStart: null, rate: null, groups: [] }));
      expect(t.total).toMatchObject({ fallOffs: '<5', rate: '<5', withheld: true });
    });

    it('builds the month rows with <5 for the withheld months', () => {
      const rows = buildFallOffMonthRows(fallOffReport());
      expect(rows).toHaveLength(12);
      expect(rows[0]).toMatchObject({ month: 'Nov 2025', dueToStart: 3, fallOffs: '<5', rate: '<5', withheld: true });
      expect(rows[1]).toMatchObject({ month: 'Dec 2025', fallOffs: '1', rate: '8.3%', withheld: false });
      expect(rows[11].month).toBe('Oct 2026');
    });
  });
});
