import { describe, expect, it } from 'vitest';
import { GridColumn, ariaSortFor, moveActive, moveColumn, nextSort, resolveColumns, toggleColumn } from './data-grid.model';

const col = (key: string, required = false): GridColumn<unknown> => ({ key, label: key, required, value: () => '' });
const ALL = [col('name', true), col('stage'), col('owner'), col('age')];

describe('data grid rules', () => {
  it('cycles the sort ascending, descending, then back to the default', () => {
    const asc = nextSort(null, 'stage');
    expect(asc).toEqual({ key: 'stage', direction: 'asc' });
    const desc = nextSort(asc, 'stage');
    expect(desc).toEqual({ key: 'stage', direction: 'desc' });
    expect(nextSort(desc, 'stage')).toBeNull();
    expect(nextSort(desc, 'owner')).toEqual({ key: 'owner', direction: 'asc' });
  });

  it('reports aria-sort for the sorted column only', () => {
    const sort = { key: 'stage', direction: 'desc' } as const;
    expect(ariaSortFor(sort, 'stage')).toBe('descending');
    expect(ariaSortFor(sort, 'owner')).toBe('none');
    expect(ariaSortFor(null, 'stage')).toBe('none');
    expect(ariaSortFor({ key: 'stage', direction: 'asc' }, 'stage')).toBe('ascending');
  });

  it('shows every column when no keys are chosen', () => {
    expect(resolveColumns(ALL, null).map((c) => c.key)).toEqual(['name', 'stage', 'owner', 'age']);
  });

  it('shows the chosen columns in the chosen order, drops unknown and duplicate keys, and keeps required columns', () => {
    expect(resolveColumns(ALL, ['age', 'nope', 'stage', 'age']).map((c) => c.key)).toEqual(['name', 'age', 'stage']);
    expect(resolveColumns(ALL, ['name', 'owner']).map((c) => c.key)).toEqual(['name', 'owner']);
  });

  it('toggles a column but never hides a required one', () => {
    expect(toggleColumn(ALL, ['name', 'stage'], 'stage')).toEqual(['name']);
    expect(toggleColumn(ALL, ['name', 'stage'], 'owner')).toEqual(['name', 'stage', 'owner']);
    expect(toggleColumn(ALL, ['name', 'stage'], 'name')).toEqual(['name', 'stage']);
    expect(toggleColumn(ALL, ['name'], 'ghost')).toEqual(['name']);
  });

  it('moves a column one place and stops at the ends', () => {
    expect(moveColumn(['a', 'b', 'c'], 'b', -1)).toEqual(['b', 'a', 'c']);
    expect(moveColumn(['a', 'b', 'c'], 'b', 1)).toEqual(['a', 'c', 'b']);
    expect(moveColumn(['a', 'b', 'c'], 'a', -1)).toEqual(['a', 'b', 'c']);
    expect(moveColumn(['a', 'b', 'c'], 'c', 1)).toEqual(['a', 'b', 'c']);
    expect(moveColumn(['a', 'b', 'c'], 'z', 1)).toEqual(['a', 'b', 'c']);
  });

  it('moves the active cell with the arrows, clamped and never wrapping', () => {
    const at = { row: 1, col: 1 };
    expect(moveActive(at, 'ArrowUp', false, 3, 3)).toEqual({ row: 0, col: 1 });
    expect(moveActive(at, 'ArrowDown', false, 3, 3)).toEqual({ row: 2, col: 1 });
    expect(moveActive({ row: 2, col: 2 }, 'ArrowDown', false, 3, 3)).toEqual({ row: 2, col: 2 });
    expect(moveActive({ row: 0, col: 0 }, 'ArrowLeft', false, 3, 3)).toEqual({ row: 0, col: 0 });
    expect(moveActive(at, 'ArrowRight', false, 3, 3)).toEqual({ row: 1, col: 2 });
    expect(moveActive(at, 'Home', false, 3, 3)).toEqual({ row: 1, col: 0 });
    expect(moveActive(at, 'End', false, 3, 3)).toEqual({ row: 1, col: 2 });
    expect(moveActive(at, 'Home', true, 3, 3)).toEqual({ row: 0, col: 0 });
    expect(moveActive(at, 'End', true, 3, 3)).toEqual({ row: 2, col: 2 });
    expect(moveActive(at, 'x', false, 3, 3)).toEqual(at);
    expect(moveActive(at, 'ArrowDown', false, 0, 3)).toEqual({ row: 0, col: 0 });
  });
});
