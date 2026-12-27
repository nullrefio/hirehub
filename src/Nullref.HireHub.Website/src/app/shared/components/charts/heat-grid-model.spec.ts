import { HEAT_LEVELS, HeatGridInput, layoutHeatGrid, legendSteps, moveGridFocus, shadeLevel } from './heat-grid-model';

const input = (over: Partial<HeatGridInput> = {}): HeatGridInput => ({
  rows: [
    { key: 'icu', label: 'ICU', total: 6 },
    { key: 'ms', label: 'Med/Surg', total: 3 },
  ],
  columns: [
    { key: 'OR', label: 'OR', total: 7 },
    { key: 'WA', label: 'WA', total: 1 },
    { key: 'unknown', label: 'Unknown state', total: 1, catchAll: true },
  ],
  cells: [
    { rowKey: 'icu', columnKey: 'OR', value: 5, secondary: 2 },
    { rowKey: 'icu', columnKey: 'unknown', value: 1, secondary: 1 },
    { rowKey: 'ms', columnKey: 'OR', value: 2, secondary: 1 },
    { rowKey: 'ms', columnKey: 'WA', value: 1, secondary: 1 },
  ],
  unit: ['open opening', 'open openings'],
  secondaryUnit: ['job', 'jobs'],
  ...over,
});

describe('shadeLevel', () => {
  it('is 0 for an empty cell and for nothing to compare with', () => {
    expect(shadeLevel(0, 10)).toBe(0);
    expect(shadeLevel(5, 0)).toBe(0);
    expect(shadeLevel(-1, 10)).toBe(0);
    expect(shadeLevel(Number.NaN, 10)).toBe(0);
  });

  it('gives any non-empty cell at least the first shade and the largest the last', () => {
    expect(shadeLevel(1, 100)).toBe(1);
    expect(shadeLevel(100, 100)).toBe(HEAT_LEVELS);
  });

  it('steps in equal fifths of the largest value', () => {
    const levels = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10].map((v) => shadeLevel(v, 10));
    expect(levels).toEqual([1, 1, 2, 2, 3, 3, 4, 4, 5, 5]);
  });

  it('never goes above the last shade', () => {
    expect(shadeLevel(11, 10)).toBe(HEAT_LEVELS);
  });
});

describe('legendSteps', () => {
  it('names the numbers each shade covers, with no gaps and no overlaps', () => {
    expect(legendSteps(10).map((s) => s.text)).toEqual(['1 to 2', '3 to 4', '5 to 6', '7 to 8', '9 to 10']);
    const steps = legendSteps(23);
    expect(steps[0].from).toBe(1);
    expect(steps[steps.length - 1].to).toBe(23);
    for (let i = 1; i < steps.length; i++) expect(steps[i].from).toBe(steps[i - 1].to + 1);
  });

  it('leaves out shades no whole number falls into when the maximum is small', () => {
    expect(legendSteps(3).map((s) => s.text)).toEqual(['1', '2', '3']);
    expect(legendSteps(1).map((s) => s.text)).toEqual(['1']);
  });

  it('is empty when there is nothing to show', () => {
    expect(legendSteps(0)).toEqual([]);
  });

  it('agrees with shadeLevel for every value up to the maximum', () => {
    for (const max of [1, 2, 3, 7, 12, 40]) {
      const steps = legendSteps(max);
      for (let v = 1; v <= max; v++) {
        const level = shadeLevel(v, max);
        const step = steps.find((s) => s.level === level);
        expect(step, `max ${max}, value ${v}`).toBeDefined();
        expect(v >= step!.from && v <= step!.to, `max ${max}, value ${v}`).toBe(true);
      }
    }
  });
});

describe('layoutHeatGrid', () => {
  it('lays the cells out rows by columns, filling the ones with no data with zero', () => {
    const layout = layoutHeatGrid(input());

    expect(layout.cells.length).toBe(2);
    expect(layout.cells[0].map((c) => c.value)).toEqual([5, 0, 1]);
    expect(layout.cells[1].map((c) => c.value)).toEqual([2, 1, 0]);
    expect(layout.cells[1][2].level).toBe(0);
    expect(layout.max).toBe(5);
    expect(layout.total).toBe(9);
    expect(layout.isEmpty).toBe(false);
  });

  it('shades by the largest cell and keeps row, column and keys on every cell', () => {
    const layout = layoutHeatGrid(input());

    expect(layout.cells[0][0].level).toBe(HEAT_LEVELS);
    expect(layout.cells[0][2].level).toBe(1);
    expect(layout.cells[1][0].level).toBe(2);
    const cell = layout.cells[1][1];
    expect([cell.row, cell.col, cell.rowKey, cell.columnKey]).toEqual([1, 1, 'ms', 'WA']);
  });

  it('writes a full label for every cell, empty ones too, so no cell relies on shade', () => {
    const layout = layoutHeatGrid(input());

    expect(layout.cells[0][0].ariaLabel).toBe('ICU, OR: 5 open openings in 2 jobs.');
    expect(layout.cells[0][2].ariaLabel).toBe('ICU, Unknown state: 1 open opening in 1 job.');
    expect(layout.cells[1][2].ariaLabel).toBe('Med/Surg, Unknown state: 0 open openings.');
  });

  it('is empty when there are no rows, no columns or no counts', () => {
    expect(layoutHeatGrid(input({ rows: [], cells: [] })).isEmpty).toBe(true);
    expect(layoutHeatGrid(input({ columns: [], cells: [] })).isEmpty).toBe(true);
    expect(layoutHeatGrid(input({ cells: [] })).isEmpty).toBe(true);
    expect(layoutHeatGrid(input({ cells: [] })).legend).toEqual([]);
  });

  it('ignores a cell whose row or column is not in the grid', () => {
    const layout = layoutHeatGrid(input({ cells: [{ rowKey: 'nope', columnKey: 'OR', value: 9 }, { rowKey: 'icu', columnKey: 'OR', value: 1 }] }));

    expect(layout.cells.flat().reduce((sum, c) => sum + c.value, 0)).toBe(1);
  });
});

describe('moveGridFocus', () => {
  const at = (row: number, col: number) => ({ row, col });

  it('moves one cell with the arrows and stops at the edges', () => {
    expect(moveGridFocus(at(1, 1), 'ArrowRight', false, 3, 4)).toEqual(at(1, 2));
    expect(moveGridFocus(at(1, 1), 'ArrowLeft', false, 3, 4)).toEqual(at(1, 0));
    expect(moveGridFocus(at(1, 1), 'ArrowDown', false, 3, 4)).toEqual(at(2, 1));
    expect(moveGridFocus(at(1, 1), 'ArrowUp', false, 3, 4)).toEqual(at(0, 1));
    expect(moveGridFocus(at(0, 0), 'ArrowLeft', false, 3, 4)).toEqual(at(0, 0));
    expect(moveGridFocus(at(0, 0), 'ArrowUp', false, 3, 4)).toEqual(at(0, 0));
    expect(moveGridFocus(at(2, 3), 'ArrowRight', false, 3, 4)).toEqual(at(2, 3));
    expect(moveGridFocus(at(2, 3), 'ArrowDown', false, 3, 4)).toEqual(at(2, 3));
  });

  it('jumps with Home, End, Ctrl+Home, Ctrl+End, PageUp and PageDown', () => {
    expect(moveGridFocus(at(1, 2), 'Home', false, 3, 4)).toEqual(at(1, 0));
    expect(moveGridFocus(at(1, 2), 'End', false, 3, 4)).toEqual(at(1, 3));
    expect(moveGridFocus(at(1, 2), 'Home', true, 3, 4)).toEqual(at(0, 0));
    expect(moveGridFocus(at(1, 2), 'End', true, 3, 4)).toEqual(at(2, 3));
    expect(moveGridFocus(at(1, 2), 'PageUp', false, 3, 4)).toEqual(at(0, 2));
    expect(moveGridFocus(at(1, 2), 'PageDown', false, 3, 4)).toEqual(at(2, 2));
  });

  it('ignores other keys and an empty grid', () => {
    expect(moveGridFocus(at(0, 0), 'a', false, 3, 4)).toBeNull();
    expect(moveGridFocus(at(0, 0), 'Enter', false, 3, 4)).toBeNull();
    expect(moveGridFocus(at(0, 0), 'ArrowRight', false, 0, 4)).toBeNull();
    expect(moveGridFocus(at(0, 0), 'ArrowRight', false, 3, 0)).toBeNull();
  });
});

describe('layoutHeatGrid with withheld counts (Chunk 63a)', () => {
  const input = (): HeatGridInput => ({
    rows: [
      { key: 'a', label: 'A', total: 11 },
      { key: 'b', label: 'B', total: 0, totalWithheld: true },
    ],
    columns: [
      { key: 'x', label: 'X', total: 9 },
      { key: 'y', label: 'Y', total: 0, totalWithheld: true },
    ],
    cells: [
      { rowKey: 'a', columnKey: 'x', value: 9 },
      { rowKey: 'a', columnKey: 'y', value: 0, withheld: true },
      { rowKey: 'b', columnKey: 'y', value: 0, withheld: true },
    ],
    unit: ['application', 'applications'],
    withheldBelow: 5,
    grandTotal: 14,
  });

  it('prints "<5" for a withheld cell and total, gives it no shade and says why in its label', () => {
    const layout = layoutHeatGrid(input());

    expect(layout.cells[0].map((c) => c.text)).toEqual(['9', '<5']);
    expect(layout.cells[1].map((c) => c.text)).toEqual(['0', '<5']);
    expect(layout.cells[0][1].level).toBe(0);
    expect(layout.cells[0][1].withheld).toBe(true);
    expect(layout.cells[0][1].ariaLabel).toBe('A, Y: fewer than 5 applications, the count is withheld.');
    expect(layout.rowTotals).toEqual(['11', '<5']);
    expect(layout.columnTotals).toEqual(['9', '<5']);
    expect(layout.hasWithheld).toBe(true);
    expect(layout.withheldText).toBe('<5');
  });

  it('uses the given grand total, and shades only by the counts that are shown', () => {
    const layout = layoutHeatGrid(input());

    expect(layout.total).toBe(14);
    expect(layout.max).toBe(9);
    expect(layout.cells[0][0].level).toBe(5);
  });

  it('is not empty when every cell is withheld, and without withheld cells nothing changes', () => {
    const allWithheld = layoutHeatGrid({ ...input(), cells: [{ rowKey: 'a', columnKey: 'x', value: 0, withheld: true }] });
    expect(allWithheld.isEmpty).toBe(false);

    const plain = layoutHeatGrid({ rows: [{ key: 'a', label: 'A', total: 2 }], columns: [{ key: 'x', label: 'X', total: 2 }], cells: [{ rowKey: 'a', columnKey: 'x', value: 2 }], unit: ['x', 'xs'] });
    expect(plain.hasWithheld).toBe(false);
    expect(plain.rowTotals).toEqual(['2']);
    expect(plain.total).toBe(2);
    expect(plain.cells[0][0].text).toBe('2');
  });
});

describe('layoutHeatGrid, diverging scale (Chunk 66a)', () => {
  const diverging = (): HeatGridInput =>
    input({
      scale: 'diverging',
      cells: [
        { rowKey: 'icu', columnKey: 'OR', value: 7, tone: 'surplus-strong', text: '+7', ariaLabel: 'ICU, OR: 7 on the bench', selectable: true },
        { rowKey: 'icu', columnKey: 'WA', value: 3, tone: 'unmet', text: '\u22123', selectable: true },
        { rowKey: 'ms', columnKey: 'OR', value: 4, withheld: true, text: '<5', selectable: true },
        { rowKey: 'ms', columnKey: 'unknown', value: 2 },
      ],
      rows: [
        { key: 'icu', label: 'ICU', total: 3, totalText: '7 / 0' },
        { key: 'ms', label: 'Med/Surg', total: 2, totalWithheld: true },
      ],
      grandTotal: 5,
      grandTotalText: '12 / 5',
      legendOverride: [{ tone: 'surplus', mark: '+3', text: 'Surplus' }],
    });

  it('maps a tone to its CSS class, prints the given text and uses the given label', () => {
    const layout = layoutHeatGrid(diverging());
    expect(layout.scale).toBe('diverging');
    expect(layout.cells[0][0]).toMatchObject({ cssClass: 'hg__cell--surplus-strong', text: '+7', tone: 'surplus-strong', ariaLabel: 'ICU, OR: 7 on the bench', level: 0 });
    expect(layout.cells[0][1]).toMatchObject({ cssClass: 'hg__cell--unmet', text: '\u22123' });
  });

  it('keeps a withheld cell selectable only when asked, and prints <5 with no tone', () => {
    const layout = layoutHeatGrid(diverging());
    expect(layout.cells[1][0]).toMatchObject({ withheld: true, text: '<5', tone: 'neutral', cssClass: 'hg__cell--neutral', selectable: true });
    expect(layout.cells[1][2]).toMatchObject({ tone: 'neutral', selectable: true });
  });

  it('prints total text, the grand total text and the override legend, and has no shade steps', () => {
    const layout = layoutHeatGrid(diverging());
    expect(layout.rowTotals).toEqual(['7 / 0', '<5']);
    expect(layout.grandTotalText).toBe('12 / 5');
    expect(layout.legendItems).toEqual([{ tone: 'surplus', mark: '+3', text: 'Surplus' }]);
    expect(layout.legend).toEqual([]);
  });

  it('leaves a sequential grid unchanged: shade class, the number, no legend items', () => {
    const layout = layoutHeatGrid(input());
    expect(layout.scale).toBe('sequential');
    expect(layout.cells[0][0]).toMatchObject({ cssClass: 'hg__cell--l5', text: '5', selectable: true });
    expect(layout.cells[0][1]).toMatchObject({ selectable: false });
    expect(layout.grandTotalText).toBe('9');
    expect(layout.legendItems).toEqual([]);
  });
});

describe('layoutHeatGrid blankMissing (Chunk 67c)', () => {
  const triangle = (over: Partial<HeatGridInput> = {}): HeatGridInput =>
    input({
      blankMissing: true,
      noTotals: true,
      cells: [
        { rowKey: 'icu', columnKey: 'OR', value: 0 },
        { rowKey: 'icu', columnKey: 'WA', value: 40, text: '40' },
        { rowKey: 'ms', columnKey: 'OR', value: 55 },
      ],
      ...over,
    });

  it('leaves a cell that is not in the input blank and not selectable, and prints the 0 of a cell that is', () => {
    const layout = layoutHeatGrid(triangle());
    expect(layout.cells[0][0]).toMatchObject({ absent: false, text: '0' });
    expect(layout.cells[0][2]).toMatchObject({ absent: true, text: '', selectable: false });
    expect(layout.cells[0][2].ariaLabel).toContain('no figure');
    expect(layout.cells[1][1]).toMatchObject({ absent: true, text: '' });
    expect(layout.showTotals).toBe(false);
  });

  it('still draws 0 for a missing cell in a normal grid', () => {
    const layout = layoutHeatGrid(input());
    expect(layout.cells[0][1]).toMatchObject({ absent: false, text: '0' });
    expect(layout.showTotals).toBe(true);
  });
});
