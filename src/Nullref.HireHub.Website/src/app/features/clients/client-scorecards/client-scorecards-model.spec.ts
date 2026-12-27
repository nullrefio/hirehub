import { ClientScorecardFigureConstants as F } from '../../../api/models/client-scorecard-figure-constants';
import { client, listReport } from '../client-scorecard/client-scorecard-fixtures';
import { ariaSort, buildColumns, cellOf, describeScorecards, nextSort, sortRows, sortValue } from './client-scorecards-model';

const names = (rows: { name: string }[]) => rows.map((r) => r.name);

describe('buildColumns', () => {
  it('starts with the name and the two counts, then the figures in the server order', () => {
    const cols = buildColumns(listReport());
    expect(cols.slice(0, 3).map((c) => c.key)).toEqual(['name', 'submittalCount', 'startCount']);
    expect(cols).toHaveLength(13);
  });

  it('leaves out the money figures without rates', () => {
    const cols = buildColumns(listReport({ canViewRates: false }));
    expect(cols.map((c) => c.key)).not.toContain(F.GpPerHour);
    expect(cols).toHaveLength(10);
  });
});

describe('sortRows', () => {
  const list = listReport();

  it('keeps the server order with no column, the No client row last', () => {
    const shuffled = [list.clients[3], ...list.clients.slice(0, 3)];
    expect(names(sortRows(shuffled, null, 'asc'))).toEqual(['Cedar Grove Health', 'Birch Hospital', 'Aspen Clinic', 'No client']);
  });

  it('sorts by name both ways with the No client row still last', () => {
    expect(names(sortRows(list.clients, 'name', 'asc'))).toEqual(['Aspen Clinic', 'Birch Hospital', 'Cedar Grove Health', 'No client']);
    expect(names(sortRows(list.clients, 'name', 'desc'))).toEqual(['Cedar Grove Health', 'Birch Hospital', 'Aspen Clinic', 'No client']);
  });

  it('puts withheld and missing values last in both directions', () => {
    expect(names(sortRows(list.clients, F.ResponseDays, 'asc'))).toEqual(['Cedar Grove Health', 'Birch Hospital', 'Aspen Clinic', 'No client']);
    expect(names(sortRows(list.clients, F.ResponseDays, 'desc'))).toEqual(['Birch Hospital', 'Cedar Grove Health', 'Aspen Clinic', 'No client']);
    expect(names(sortRows(list.clients, F.SubmittalsPerStart, 'desc')).slice(0, 2)).not.toContain('Aspen Clinic');
  });

  it('sorts by a count and breaks ties by name', () => {
    const rows = [client('Zed', 'z', {}, { startCount: 2 }), client('Amy', 'a', {}, { startCount: 2 }), client('Bo', 'b', {}, { startCount: 9 })];
    expect(names(sortRows(rows, 'startCount', 'desc'))).toEqual(['Bo', 'Amy', 'Zed']);
  });

  it('does not change the array it is given', () => {
    const copy = [...list.clients];
    sortRows(list.clients, 'name', 'desc');
    expect(list.clients).toEqual(copy);
  });

  it('reads a suppressed value as null', () => {
    expect(sortValue(list.clients[2], F.ResponseDays)).toBeNull();
    expect(sortValue(list.clients[0], F.ResponseDays)).toBe(0.9);
  });
});

describe('nextSort and ariaSort', () => {
  it('starts names A to Z and numbers largest first, then flips', () => {
    const a = nextSort(null, 'name');
    expect(a).toEqual({ column: 'name', direction: 'asc' });
    expect(nextSort(a, 'name').direction).toBe('desc');
    expect(nextSort(a, F.FillRate)).toEqual({ column: F.FillRate, direction: 'desc' });
  });

  it('names the state of a header', () => {
    expect(ariaSort(null, 'name')).toBe('none');
    expect(ariaSort({ column: 'name', direction: 'asc' }, 'name')).toBe('ascending');
    expect(ariaSort({ column: 'name', direction: 'desc' }, 'name')).toBe('descending');
    expect(ariaSort({ column: 'name', direction: 'desc' }, 'startCount')).toBe('none');
  });
});

describe('cellOf and describeScorecards', () => {
  const list = listReport();
  const cols = buildColumns(list);

  it('prints <5 for a withheld figure and keeps its N', () => {
    const col = cols.find((c) => c.key === F.ResponseDays)!;
    expect(cellOf(list.clients[2], col, 5)).toEqual({ text: '<5', n: 3, suppressed: true });
    expect(cellOf(list.clients[0], col, 5)).toEqual({ text: '0.9 days', n: 12, suppressed: false });
  });

  it('prints counts without an N', () => {
    expect(cellOf(list.clients[0], cols[1], 5)).toEqual({ text: '14', n: null, suppressed: false });
  });

  it('says in words how the table is sorted', () => {
    expect(describeScorecards(list, null, cols)).toBe('3 clients, each against the agency row at the end.');
    expect(describeScorecards(list, { column: F.FillRate, direction: 'desc' }, cols)).toContain('sorted by fill rate, highest first');
  });
});
