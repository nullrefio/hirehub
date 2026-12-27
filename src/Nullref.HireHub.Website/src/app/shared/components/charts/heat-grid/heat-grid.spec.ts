import { ComponentFixture, TestBed } from '@angular/core/testing';
import { HeatGridInput } from '../heat-grid-model';
import { HeatGridComponent, HeatGridSelection } from './heat-grid';

const grid = (): HeatGridInput => ({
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
});

describe('HeatGridComponent', () => {
  let fixture: ComponentFixture<HeatGridComponent>;
  let selected: HeatGridSelection[];
  const el = () => fixture.nativeElement as HTMLElement;
  const cell = (r: number, c: number) => el().querySelector(`[data-testid="hg-cell-${r}-${c}"]`) as HTMLButtonElement;
  const key = (target: HTMLElement, name: string, init: KeyboardEventInit = {}) => {
    target.dispatchEvent(new KeyboardEvent('keydown', { key: name, cancelable: true, bubbles: true, ...init }));
    fixture.detectChanges();
  };

  function create(input: HeatGridInput = grid()) {
    TestBed.configureTestingModule({ imports: [HeatGridComponent] });
    fixture = TestBed.createComponent(HeatGridComponent);
    fixture.componentRef.setInput('grid', input);
    fixture.componentRef.setInput('gridLabel', 'Open openings by specialty and state');
    fixture.componentRef.setInput('rowHeading', 'Specialty');
    selected = [];
    fixture.componentInstance.cellSelected.subscribe((s) => selected.push(s));
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  it('is a labelled grid with a row header per row and a column header per column, the catch-all column last and marked', () => {
    create();

    expect(el().querySelector('table')?.getAttribute('role')).toBe('grid');
    expect(el().querySelector('table')?.getAttribute('aria-label')).toBe('Open openings by specialty and state');
    expect(Array.from(el().querySelectorAll('tbody th[scope="row"]')).map((n) => n.textContent?.trim())).toEqual(['ICU', 'Med/Surg']);
    expect(Array.from(el().querySelectorAll('thead th[scope="col"]')).map((n) => n.textContent?.trim())).toEqual(['Specialty', 'OR', 'WA', 'Unknown state', 'Total']);
    expect(el().querySelector('[data-testid="hg-col-unknown"]')?.classList).toContain('hg__colhead--catchall');
  });

  it('prints the number in every cell, shades by size, and gives each cell a full aria-label', () => {
    create();

    expect(cell(0, 0).textContent?.trim()).toBe('5');
    expect(cell(0, 1).textContent?.trim()).toBe('0');
    expect(cell(0, 0).classList).toContain('hg__cell--l5');
    expect(cell(1, 0).classList).toContain('hg__cell--l2');
    expect(cell(0, 1).classList).toContain('hg__cell--l0');
    expect(cell(0, 0).getAttribute('aria-label')).toBe('ICU, OR: 5 open openings in 2 jobs.');
    expect(cell(0, 1).getAttribute('aria-label')).toBe('ICU, WA: 0 open openings.');
    expect(cell(0, 1).getAttribute('aria-disabled')).toBe('true');
    expect(cell(0, 0).getAttribute('aria-disabled')).toBeNull();
  });

  it('prints row, column and grand totals, and a legend naming the number range of each shade', () => {
    create();

    expect(Array.from(el().querySelectorAll('tbody .hg__total')).map((n) => n.textContent?.trim())).toEqual(['6', '3']);
    expect(Array.from(el().querySelectorAll('tfoot .hg__total')).map((n) => n.textContent?.trim())).toEqual(['7', '1', '1', '9']);
    expect(el().querySelector('[data-testid="hg-grand-total"]')?.textContent?.trim()).toBe('9');
    const legend = el().querySelector('[data-testid="hg-legend"]')?.textContent?.replace(/\s+/g, ' ');
    expect(legend).toContain('none');
    expect(legend).toContain('2'); // the shade that holds 2
    expect(legend).toContain('5');
  });

  it('emits the cell on click, but not for an empty cell', () => {
    create();

    cell(0, 0).click();
    cell(0, 1).click();

    expect(selected).toEqual([{ rowKey: 'icu', columnKey: 'OR', value: 5 }]);
  });

  it('opens a cell with Enter (a button click) and ignores keys it does not use', () => {
    create();
    cell(1, 0).focus();

    key(cell(1, 0), 'a');
    expect(selected).toEqual([]);
    cell(1, 0).click(); // Enter and Space on a button fire click
    expect(selected).toEqual([{ rowKey: 'ms', columnKey: 'OR', value: 2 }]);
  });

  it('has one tab stop that starts on the first cell', () => {
    create();

    const stops = Array.from(el().querySelectorAll('button.hg__cell')).filter((b) => b.getAttribute('tabindex') === '0');
    expect(stops.length).toBe(1);
    expect(stops[0]).toBe(cell(0, 0));
  });

  it('moves focus and the tab stop with the arrow keys, Home, End and the Ctrl jumps', () => {
    create();
    cell(0, 0).focus();

    key(cell(0, 0), 'ArrowRight');
    expect(document.activeElement).toBe(cell(0, 1));
    key(cell(0, 1), 'ArrowDown');
    expect(document.activeElement).toBe(cell(1, 1));
    key(cell(1, 1), 'End');
    expect(document.activeElement).toBe(cell(1, 2));
    key(cell(1, 2), 'Home', { ctrlKey: true });
    expect(document.activeElement).toBe(cell(0, 0));
    key(cell(0, 0), 'End', { ctrlKey: true });
    expect(document.activeElement).toBe(cell(1, 2));

    const stops = Array.from(el().querySelectorAll('button.hg__cell')).filter((b) => b.getAttribute('tabindex') === '0');
    expect(stops).toEqual([cell(1, 2)]);
  });

  it('stops at the edges', () => {
    create();
    cell(0, 0).focus();

    key(cell(0, 0), 'ArrowLeft');
    key(cell(0, 0), 'ArrowUp');

    expect(document.activeElement).toBe(cell(0, 0));
  });

  it('shows an empty message instead of a grid when there is nothing in it', () => {
    create({ ...grid(), cells: [] });

    expect(el().querySelector('[data-testid="hg-empty"]')).not.toBeNull();
    expect(el().querySelector('table')).toBeNull();
  });

  it('prints "<5" in a withheld cell and total, dashes it, and adds a legend entry that explains it (Chunk 63a)', () => {
    create({
      rows: [{ key: 'a', label: 'A', total: 11 }, { key: 'b', label: 'B', total: 0, totalWithheld: true }],
      columns: [{ key: 'x', label: 'X', total: 9 }, { key: 'y', label: 'Y', total: 0, totalWithheld: true }],
      cells: [{ rowKey: 'a', columnKey: 'x', value: 9 }, { rowKey: 'a', columnKey: 'y', value: 0, withheld: true }, { rowKey: 'b', columnKey: 'y', value: 0, withheld: true }],
      unit: ['application', 'applications'],
      withheldBelow: 5,
      grandTotal: 14,
    });

    expect(cell(0, 1).textContent?.trim()).toBe('<5');
    expect(cell(0, 1).classList).toContain('hg__cell--withheld');
    expect(cell(0, 1).getAttribute('aria-label')).toContain('fewer than 5 applications');
    expect(el().querySelector('[data-testid="hg-rowtotal-b"]')?.textContent?.trim()).toBe('<5');
    expect(el().querySelector('[data-testid="hg-coltotal-y"]')?.textContent?.trim()).toBe('<5');
    expect(el().querySelector('[data-testid="hg-grand-total"]')?.textContent?.trim()).toBe('14');
    expect(el().querySelector('[data-testid="hg-legend-withheld"]')?.textContent).toContain('count withheld');
    cell(0, 1).click();
    fixture.detectChanges();
    expect(selected).toEqual([]);
  });

  it('draws plain cells, not buttons, when it is not interactive, and still moves with the arrow keys (Chunk 63a)', () => {
    create();
    fixture.componentRef.setInput('interactive', false);
    fixture.detectChanges();

    expect(el().querySelectorAll('button').length).toBe(0);
    const first = el().querySelector('[data-testid="hg-cell-0-0"]') as HTMLElement;
    expect(first.getAttribute('role')).toBe('img');
    expect(first.getAttribute('aria-label')).toContain('ICU, OR');
    first.focus();
    key(first, 'ArrowRight');
    expect(document.activeElement).toBe(el().querySelector('[data-testid="hg-cell-0-1"]'));
    first.click();
    expect(selected).toEqual([]);
  });
});

