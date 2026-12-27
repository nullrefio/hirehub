import { SourceSpendGridModel } from '../../../api/models/source-spend-grid-model';
import {
  SpendRow,
  cellEditorText,
  columnsFor,
  defaultWindowStart,
  localKey,
  monthLabel,
  monthOfColumn,
  monthsFrom,
  parseAmount,
  saveBody,
  shiftWindow,
  spendText,
  toRows,
  totalOf,
  validateSourceName,
} from './source-spend-model';

const grid: SourceSpendGridModel = {
  from: '2026-05-01',
  to: '2026-10-01',
  months: monthsFrom('2026-05-01'),
  defaultCurrency: 'USD',
  sources: [
    {
      sourceKey: 'client:abc',
      name: 'Northwind Therapy',
      isIntegrationClient: true,
      integrationClientId: 'abc',
      total: 2400,
      cells: [
        { id: 'c1', month: '2026-09-01', amount: 1200, currency: 'USD', note: 'Spring promo' },
        { id: 'c2', month: '2026-10-01', amount: 1200, currency: 'USD' },
      ],
    },
    { sourceKey: 'source:referral', name: 'Referral', isIntegrationClient: false, total: null, cells: [] },
  ],
};

describe('source-spend-model', () => {
  it('lists six months from a start and moves the window by six', () => {
    expect(monthsFrom('2026-05-01')).toEqual(['2026-05-01', '2026-06-01', '2026-07-01', '2026-08-01', '2026-09-01', '2026-10-01']);
    expect(monthsFrom('2026-11-01', 3)).toEqual(['2026-11-01', '2026-12-01', '2027-01-01']);
    expect(shiftWindow('2026-05-01', -1)).toBe('2025-11-01');
    expect(shiftWindow('2026-05-01', 1)).toBe('2026-11-01');
  });

  it('starts the default window five months before this month', () => {
    expect(defaultWindowStart('2026-10-29')).toBe('2026-05-01');
    expect(defaultWindowStart('2026-02-03')).toBe('2025-09-01');
  });

  it('labels months and formats money', () => {
    expect(monthLabel('2026-10-01')).toBe('Oct 2026');
    expect(spendText(1200)).toBe('$1,200');
    expect(spendText(12.5)).toBe('$12.50');
    expect(spendText(null)).toBe('—');
    expect(spendText(100, 'CAD')).toContain('100');
  });

  it('turns the grid into rows keyed by the server source key, with cells by month', () => {
    const rows = toRows(grid);

    expect(rows.map((r) => [r.key, r.name, r.integrationClientId, r.total])).toEqual([
      ['client:abc', 'Northwind Therapy', 'abc', 2400],
      ['source:referral', 'Referral', null, null],
    ]);
    expect(rows[0].cells['2026-09-01'].note).toBe('Spring promo');
    expect(Object.keys(rows[1].cells)).toEqual([]);
  });

  it('sums a row only when every amount is in one currency', () => {
    const rows = toRows(grid);
    expect(totalOf(rows[0].cells)).toBe(2400);
    expect(totalOf({})).toBeNull();
    expect(totalOf({ a: { month: 'a', amount: 1, currency: 'USD' }, b: { month: 'b', amount: 2, currency: 'CAD' } })).toBeNull();
    expect(totalOf({ a: { month: 'a', amount: 0.1, currency: 'USD' }, b: { month: 'b', amount: 0.2, currency: 'USD' } })).toBe(0.3);
  });

  it('builds a required read-only Source column, a number column per month and a read-only Total', () => {
    const [row] = toRows(grid);
    const columns = columnsFor(grid.months, true);

    expect(columns.map((c) => c.key)).toEqual(['source', ...grid.months.map((m) => `m:${m}`), 'total']);
    expect(columns[0].required).toBe(true);
    expect(columns[0].editor).toBeUndefined();
    expect(columns[columns.length - 1].editor).toBeUndefined();
    const sep = columns.find((c) => c.key === 'm:2026-09-01')!;
    expect(sep.editor).toBe('number');
    expect(sep.value(row)).toBe('$1,200');
    expect(sep.editValue?.(row)).toBe('1200');
    expect(sep.editable?.(row)).toBe(true);
    expect(columns.find((c) => c.key === 'm:2026-05-01')!.value(row)).toBe('—');
    expect(columns.find((c) => c.key === 'm:2026-05-01')!.editValue?.(row)).toBe('');
    expect(columns[columns.length - 1].value(row)).toBe('$2,400');
  });

  it('makes the month cells read-only without edit rights', () => {
    const [row] = toRows(grid);
    expect(columnsFor(grid.months, false).filter((c) => c.editor === 'number').every((c) => c.editable?.(row) === false)).toBe(true);
  });

  it('finds the month of a column key', () => {
    expect(monthOfColumn('m:2026-09-01')).toBe('2026-09-01');
    expect(monthOfColumn('source')).toBeNull();
    expect(monthOfColumn('total')).toBeNull();
  });

  describe('parseAmount', () => {
    it('reads plain, dollar-sign and comma amounts', () => {
      expect(parseAmount('1200')).toEqual({ ok: true, amount: 1200 });
      expect(parseAmount(' $1,200.50 ')).toEqual({ ok: true, amount: 1200.5 });
      expect(parseAmount('0')).toEqual({ ok: true, amount: 0 });
    });

    it('treats blank as clear', () => {
      expect(parseAmount('')).toEqual({ ok: true, amount: null });
      expect(parseAmount('   ')).toEqual({ ok: true, amount: null });
    });

    it('refuses text, negatives, three decimals and amounts over ten million', () => {
      expect(parseAmount('abc')).toMatchObject({ ok: false });
      expect(parseAmount('-5')).toMatchObject({ ok: false, error: expect.stringContaining('negative') });
      expect(parseAmount('1.234')).toMatchObject({ ok: false, error: expect.stringContaining('two decimal') });
      expect(parseAmount('10000001')).toMatchObject({ ok: false, error: expect.stringContaining('at most') });
      expect(parseAmount('10000000')).toEqual({ ok: true, amount: 10000000 });
    });
  });

  describe('validateSourceName', () => {
    const rows = toRows(grid);

    it('accepts a new name', () => {
      expect(validateSourceName('Indeed Sponsored', rows)).toBeNull();
    });

    it('refuses blank, too long, Manual in any case and a name already there in any case', () => {
      expect(validateSourceName('  ', rows)).toContain('Type the name');
      expect(validateSourceName('x'.repeat(101), rows)).toContain('at most 100');
      expect(validateSourceName(' MANUAL ', rows)).toContain('Manual');
      expect(validateSourceName('referral', rows)).toContain('already in the grid');
      expect(validateSourceName('northwind therapy', rows)).toContain('already in the grid');
    });

    it('keys a typed source like the server does: trimmed and lower-cased', () => {
      expect(localKey('  Indeed ')).toBe('source:indeed');
    });
  });

  describe('saveBody', () => {
    const [client, text] = toRows(grid) as [SpendRow, SpendRow];

    it('sends the client id for a job board and the name for a text source, never both', () => {
      expect(saveBody(client, '2026-09-01', 900, 'USD', null)).toEqual({ integrationClientId: 'abc', month: '2026-09-01', amount: 900, currency: 'USD', note: null });
      expect(saveBody(text, '2026-09-01', 250, 'USD', 'bonus')).toEqual({ source: 'Referral', month: '2026-09-01', amount: 250, currency: 'USD', note: 'bonus' });
    });

    it('sends null to delete', () => {
      expect(saveBody(text, '2026-09-01', null, 'USD', null).amount).toBeNull();
    });
  });

  it('seeds the editor with the plain number', () => {
    expect(cellEditorText({ month: 'x', amount: 1200.5 })).toBe('1200.5');
    expect(cellEditorText({ month: 'x', amount: null })).toBe('');
    expect(cellEditorText(undefined)).toBe('');
  });
});
