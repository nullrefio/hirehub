import { layoutHeatGrid } from '../../../../shared/components/charts/heat-grid-model';
import { clinicianLtvReport, retentionReport } from '../owner-fixtures';
import { buildLtvRows, buildRedeployRows, buildRedeployTile, buildRetentionHeatInput, buildRetentionTable, cohortLabel, describeLtv, describeRetention, ltvTitle, retentionNotes } from './retention-model';

describe('retention-model (Chunk 67c)', () => {
  it('labels a cohort with its month and size, and a withheld one with <5', () => {
    const r = retentionReport();
    expect(cohortLabel(r.cohorts[0], 5)).toBe('Jul 2026 · 23 clinicians');
    expect(cohortLabel(r.cohorts[2], 5)).toBe('Sep 2026 · <5');
  });

  it('maps the cells to rounded percents with the retained count, "to date" for a partial one, and no cells for a withheld cohort', () => {
    const input = buildRetentionHeatInput(retentionReport());
    expect(input.columns.map((c) => c.label)).toEqual(['Month 0', 'Month 1', 'Month 2', 'Month 3']);
    expect(input.unit).toEqual(['% retained', '% retained']);
    expect(input.cells.filter((c) => c.rowKey === '2026-09-01')).toHaveLength(0);
    const cell = input.cells.find((c) => c.rowKey === '2026-07-01' && c.columnKey === 'm2')!;
    expect(cell).toMatchObject({ value: 74, secondary: 17, text: '74' });
    expect(cell.ariaLabel).toContain('74% retained (17 clinicians of 23)');
    expect(cell.ariaLabel).not.toContain('to date');
    expect(input.cells.find((c) => c.rowKey === '2026-07-01' && c.columnKey === 'm3')!.ariaLabel).toContain('to date');
    expect(input.blankMissing).toBe(true);
  });

  it('leaves a month that has not happened blank and still prints a real 0', () => {
    const layout = layoutHeatGrid(buildRetentionHeatInput(retentionReport()));
    expect(layout.cells[1][3]).toMatchObject({ absent: true, text: '', selectable: false });
    expect(layout.cells[1][1]).toMatchObject({ absent: false, text: '0' });
    expect(layout.cells[2].every((c) => c.absent)).toBe(true);
    expect(layout.showTotals).toBe(false);
  });

  it('builds the table with blanks for missing cells, "to date" for partial ones and <5 for a withheld cohort', () => {
    const t = buildRetentionTable(retentionReport());
    expect(t.headings).toHaveLength(4);
    expect(t.rows[0].cells).toEqual(['100% (23)', '87% (20)', '74% (17)', '52% (12) to date']);
    expect(t.rows[1].cells[3]).toBe('');
    expect(t.rows[2].size).toBe('<5');
    expect(t.rows[2].cells.every((c) => c === '')).toBe(true);
  });

  it('writes the summary and the notes', () => {
    expect(describeRetention(retentionReport())).toContain('74%');
    expect(describeRetention(retentionReport({ summary: '' }))).toContain('monthly cohorts');
    expect(retentionNotes(retentionReport()).join(' ')).toContain('<5');
    expect(retentionNotes(retentionReport()).join(' ')).toContain('to date');
  });

  it('shows the redeploy rate, or <5 when withheld, and withheld groups as <5', () => {
    expect(buildRedeployTile(retentionReport())).toMatchObject({ value: '41.4%', suppressed: false });
    expect(buildRedeployTile(retentionReport()).caption).toContain('within 30 days');
    expect(buildRedeployTile(retentionReport()).note).toContain('29 ended assignments');
    const hidden = buildRedeployTile(retentionReport({ redeploy: { ended: 2, redeployed: null, rate: null, isSuppressed: true } }));
    expect(hidden).toMatchObject({ value: '<5', suppressed: true });
    const rows = buildRedeployRows(retentionReport().redeployByRecruiter, 5);
    expect(rows[0]).toMatchObject({ ended: '18', redeployed: '9', rate: '50%' });
    expect(rows[1]).toMatchObject({ ended: '<5', redeployed: '<5', rate: '<5' });
  });

  it('builds the lifetime GP rows and hides money without ViewRates', () => {
    const r = clinicianLtvReport();
    expect(ltvTitle(r)).toBe('Top clinicians by lifetime GP');
    const rows = buildLtvRows(r);
    expect(rows[0]).toMatchObject({ name: 'Ana Rivera', weeks: 39, grossProfit: '$18,400', unrated: false, firstStart: '1 Dec 2025' });
    expect(rows[1].unrated).toBe(true);
    const plain = clinicianLtvReport({ canViewRates: false });
    expect(ltvTitle(plain)).toBe('Top clinicians by weeks on assignment');
    expect(buildLtvRows(plain)[0].grossProfit).toBe('');
    expect(describeLtv(clinicianLtvReport({ summary: '', rows: [] }))).toContain('No clinician');
  });
});
