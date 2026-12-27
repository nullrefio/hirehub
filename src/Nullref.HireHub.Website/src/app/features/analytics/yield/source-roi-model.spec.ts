import {
  RoiRow,
  barLabel,
  buildRoiRows,
  chartedRows,
  countText,
  describeRoi,
  gpText,
  layoutRoiBars,
  money,
  monthEnd,
  monthSpan,
  monthsCovering,
  reasonText,
  unchartedRows,
  validateRoiMonths,
} from './source-roi-model';
import { roiReport, roiRow } from './source-roi-fixtures';

const therapy = roiRow('Northwind Therapy', { spend: 1640, startCount: 4, submittalCount: 12, costPerStart: 410, costPerSubmittal: 136.67, costPerApplication: 41, gpPerDollar: 3.2 });
const nursing = roiRow('Harborside Nursing');

describe('source-roi-model', () => {
  it('builds one row per source in the server order, nulls kept as null', () => {
    const rows = buildRoiRows(roiReport([therapy, roiRow('Indeed', { spend: null, startCount: 0, costPerStart: null })]));

    expect(rows.map((r) => r.name)).toEqual(['Northwind Therapy', 'Indeed']);
    expect(rows[0].costPerStart).toBe(410);
    expect(rows[1].spend).toBeNull();
    expect(rows[1].costPerStart).toBeNull();
  });

  it('charts sources with spend and a start, cheapest first, and lists the rest with a reason', () => {
    const rows = buildRoiRows(
      roiReport([
        nursing,
        therapy,
        roiRow('No spend', { spend: null, costPerStart: null, costPerApplication: null, startCount: 3 }),
        roiRow('No starts', { startCount: 0, costPerStart: null }),
        roiRow('Tiny', { isSuppressed: true, applicationCount: 4, submittalCount: null, startCount: null, costPerStart: null }),
        roiRow('Mixed', { hasMixedCurrency: true, spend: null, costPerStart: null }),
      ]),
    );

    expect(chartedRows(rows).map((r) => r.name)).toEqual(['Northwind Therapy', 'Harborside Nursing']);
    expect(unchartedRows(rows).map((r) => [r.name, r.reason])).toEqual([
      ['No spend', 'no-spend'],
      ['No starts', 'no-starts'],
      ['Tiny', 'withheld'],
      ['Mixed', 'mixed-currency'],
    ]);
    expect(reasonText('no-spend', 5)).toBe('no spend entered');
    expect(reasonText('no-starts', 5)).toBe('no starts');
    expect(reasonText('withheld', 5)).toBe('fewer than 5 applications');
  });

  it('gives no reason (and no bar) at all without ViewRates', () => {
    const rows = buildRoiRows(roiReport([nursing, roiRow('Indeed', { spend: null })], { canViewMoney: false }));
    expect(rows.every((r) => r.reason === null)).toBe(true);
  });

  it('writes the one-sentence summary', () => {
    expect(describeRoi(roiReport([nursing, therapy]))).toBe(
      'Northwind Therapy had the lowest cost per start ($410); Harborside Nursing spent $9,600 for 2 starts ($4,800 each).',
    );
    expect(describeRoi(roiReport([therapy]))).toBe('Northwind Therapy had the lowest cost per start ($410); it is the only source with a start and spend.');
    expect(describeRoi(roiReport([roiRow('Indeed', { spend: null, costPerStart: null })]))).toContain('No spend has been entered');
    expect(describeRoi(roiReport([roiRow('Indeed', { startCount: 0, costPerStart: null })]))).toContain('no cost per start to compare');
    expect(describeRoi(roiReport([nursing], { canViewMoney: false }))).toBe('Spend and cost need the View Rates permission.');
  });

  it('formats money, GP per $1 and counts', () => {
    expect(money(410)).toBe('$410');
    expect(money(12.5)).toBe('$12.50');
    expect(money(1234567)).toBe('$1,234,567');
    expect(money(null)).toBe('—');
    expect(money(5, 'ZZ')).toBe('$5');
    expect(gpText(3.2)).toBe('$3.20');
    expect(gpText(null)).toBe('—');
    expect(countText(0)).toBe('0');
    expect(countText(null)).toBe('—');
  });

  it('lays the bars out longest-is-dearest with the words beside each bar', () => {
    const charted = chartedRows(buildRoiRows(roiReport([nursing, therapy, roiRow('Mid', { spend: 3000, startCount: 3, costPerStart: 1000 })])));
    const layout = layoutRoiBars(charted, 'USD');

    expect(layout.bars.map((b) => b.valueText)).toEqual(['$410 per start (lowest)', '$1,000 per start', '$4,800 per start (highest)']);
    expect(layout.bars.map((b) => b.pattern)).toEqual(['solid', 'dots', 'stripes']);
    expect(layout.bars[2].width).toBeGreaterThan(layout.bars[0].width);
    expect(layout.bars[0].ariaLabel).toBe('Northwind Therapy: $410 per start, $1,640 spent for 4 starts, the lowest cost per start.');
  });

  it('does not call a lone bar lowest or highest', () => {
    const only = chartedRows(buildRoiRows(roiReport([therapy])));
    expect(layoutRoiBars(only, 'USD').bars[0].valueText).toBe('$410 per start');
    const row = only[0] as RoiRow;
    expect(barLabel(row, 'USD', null)).toBe('Northwind Therapy: $410 per start, $1,640 spent for 4 starts.');
  });

  describe('months', () => {
    it('finds the months covering a range of days', () => {
      expect(monthsCovering('2026-08-15', '2026-10-03')).toEqual({ from: '2026-08', to: '2026-10' });
      expect(monthsCovering('2026-10-03', '2026-10-03')).toEqual({ from: '2026-10', to: '2026-10' });
    });

    it('cuts a range longer than a year to the last twelve months', () => {
      expect(monthsCovering('2025-01-01', '2026-10-31')).toEqual({ from: '2025-11', to: '2026-10' });
      expect(monthSpan('2025-11', '2026-10')).toBe(12);
    });

    it('gives the last day of a month, leap years included', () => {
      expect(monthEnd('2026-10')).toBe('2026-10-31');
      expect(monthEnd('2028-02')).toBe('2028-02-29');
      expect(monthEnd('2026-02')).toBe('2026-02-28');
    });

    it('validates a month range', () => {
      expect(validateRoiMonths('2026-01', '2026-06')).toBeNull();
      expect(validateRoiMonths('2025-10', '2026-10')).toContain('at most 12');
      expect(validateRoiMonths('2026-10', '2026-09')).toContain('must not be after');
      expect(validateRoiMonths('', '2026-09')).toContain('Choose both');
    });
  });
});
