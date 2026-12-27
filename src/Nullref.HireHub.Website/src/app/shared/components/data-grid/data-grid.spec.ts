import { Component, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { DataGridComponent, GridCellDirective } from './data-grid';
import { GridAccent, GridCellEdit, GridColumn, GridSort } from './data-grid.model';

interface Row {
  id: string;
  name: string;
  stage: string;
  note: string;
}

const COLUMNS: GridColumn<Row>[] = [
  { key: 'name', label: 'Name', required: true, sortable: true, value: (r) => r.name },
  { key: 'stage', label: 'Stage', sortable: true, value: (r) => r.stage, editor: 'select', options: () => [{ value: 's1', label: 'Applied' }, { value: 's2', label: 'Interview' }] },
  { key: 'note', label: 'Note', value: (r) => r.note, editor: 'text', editable: (r) => r.id !== 'r2' },
];

@Component({
  selector: 'app-grid-host',
  standalone: true,
  imports: [DataGridComponent, GridCellDirective],
  template: `
    <app-data-grid
      caption="People"
      [columns]="columns()"
      [rows]="rows()"
      [rowId]="rowId"
      [visibleKeys]="visibleKeys()"
      [defaultKeys]="defaultKeys"
      [sort]="sort()"
      [selectable]="true"
      [selectedIds]="selected()"
      [rowAccent]="accent"
      (sortChange)="sorts.push($event)"
      (selectionChange)="picked.push($event)"
      (selectAllChange)="allPicked.push($event)"
      (visibleKeysChange)="keyChanges.push($event)"
      (cellEdit)="edits.push($event)"
      (rowActivate)="opened.push($event.id)"
    >
      <ng-template appGridCell="name" let-row><a class="name-link" href="#" (click)="$event.preventDefault()">{{ row.name }}</a></ng-template>
    </app-data-grid>
  `,
})
class HostComponent {
  columns = signal<GridColumn<Row>[]>(COLUMNS);
  defaultKeys = ['name', 'stage'];
  rows = signal<Row[]>([
    { id: 'r1', name: 'Ada', stage: 'Applied', note: 'first' },
    { id: 'r2', name: 'Bo', stage: 'Interview', note: 'locked' },
    { id: 'r3', name: 'Cy', stage: 'Applied', note: '' },
  ]);
  visibleKeys = signal<string[] | null>(null);
  sort = signal<GridSort | null>(null);
  selected = signal<ReadonlySet<string>>(new Set(['r3']));
  rowId = (r: Row) => r.id;
  accent = (r: Row): GridAccent | null => (r.id === 'r1' ? { css: 'rgb(200, 0, 0)', label: 'Over target' } : null);
  sorts: (GridSort | null)[] = [];
  picked: string[] = [];
  allPicked: boolean[] = [];
  keyChanges: string[][] = [];
  edits: GridCellEdit<Row>[] = [];
  opened: string[] = [];
}

describe('DataGridComponent', () => {
  let fixture: ComponentFixture<HostComponent>;
  let host: HostComponent;
  let el: HTMLElement;

  beforeEach(() => {
    TestBed.configureTestingModule({ imports: [HostComponent] });
    fixture = TestBed.createComponent(HostComponent);
    host = fixture.componentInstance;
    el = fixture.nativeElement as HTMLElement;
    fixture.detectChanges();
  });

  const cell = (r: number, c: number) => el.querySelector<HTMLElement>(`td[data-r="${r}"][data-c="${c}"]`) as HTMLElement;
  const key = (target: HTMLElement, k: string, init: KeyboardEventInit = {}) => {
    target.dispatchEvent(new KeyboardEvent('keydown', { key: k, bubbles: true, cancelable: true, ...init }));
    fixture.detectChanges();
  };
  const settle = async () => {
    await Promise.resolve();
    fixture.detectChanges();
  };

  it('renders a grid with a header row, a checkbox column and one row per item', () => {
    expect(el.querySelector('table')?.getAttribute('role')).toBe('grid');
    expect(el.querySelectorAll('tr.data-grid__row').length).toBe(3);
    expect(Array.from(el.querySelectorAll('th')).map((h) => h.textContent?.trim())).toEqual(['', 'Name', 'Stage', 'Note']);
    expect(el.querySelector('.name-link')?.textContent).toBe('Ada');
  });

  it('puts only one cell in the tab order', () => {
    expect(el.querySelectorAll('td[tabindex="0"]').length).toBe(1);
  });

  it('moves between cells with the arrow keys', async () => {
    key(cell(0, 0), 'ArrowRight');
    await settle();
    expect(document.activeElement).toBe(cell(0, 1));
    key(cell(0, 1), 'ArrowDown');
    await settle();
    expect(document.activeElement).toBe(cell(1, 1));
    key(cell(1, 1), 'End');
    await settle();
    expect(document.activeElement).toBe(cell(1, 3));
    expect(cell(1, 3).getAttribute('tabindex')).toBe('0');
    expect(cell(0, 0).getAttribute('tabindex')).toBe('-1');
  });

  it('emits sort changes from the header buttons and marks aria-sort', () => {
    const headerButton = el.querySelectorAll<HTMLButtonElement>('.data-grid__sort')[1];
    headerButton.click();
    expect(host.sorts).toEqual([{ key: 'stage', direction: 'asc' }]);
    host.sort.set({ key: 'stage', direction: 'asc' });
    fixture.detectChanges();
    expect(el.querySelectorAll('th')[2].getAttribute('aria-sort')).toBe('ascending');
    expect(el.querySelectorAll('th')[1].getAttribute('aria-sort')).toBe('none');
  });

  it('edits a text cell with Enter, saves with Enter and emits the new value', async () => {
    key(cell(0, 3), 'Enter');
    await settle();
    const input = el.querySelector<HTMLInputElement>('input.data-grid__editor') as HTMLInputElement;
    expect(input.value).toBe('first');
    input.value = '  second  ';
    input.dispatchEvent(new Event('input'));
    key(input, 'Enter');
    expect(host.edits.length).toBe(1);
    expect(host.edits[0].value).toBe('second');
    expect(host.edits[0].column.key).toBe('note');
    expect(host.edits[0].row.id).toBe('r1');
    expect(el.querySelector('input.data-grid__editor')).toBeNull();
  });

  it('opens an editor on editValue when a column shows formatted text', async () => {
    host.columns.set([
      COLUMNS[0],
      { key: 'note', label: 'Note', value: (r) => `Note: ${r.note}`, editValue: (r) => r.note, editor: 'text' },
    ]);
    fixture.detectChanges();
    const shown = el.querySelector<HTMLElement>('td[data-r="0"][data-c="2"]') as HTMLElement;
    expect(shown.textContent?.trim()).toBe('Note: first');
    key(shown, 'Enter');
    await settle();
    const input = el.querySelector<HTMLInputElement>('input.data-grid__editor') as HTMLInputElement;
    expect(input.value).toBe('first');
    // Leaving the seed unchanged is not an edit, even though it differs from the shown text.
    key(input, 'Enter');
    expect(host.edits).toEqual([]);
  });

  it('cancels an edit with Escape and emits nothing', async () => {
    key(cell(0, 3), 'F2');
    await settle();
    const input = el.querySelector<HTMLInputElement>('input.data-grid__editor') as HTMLInputElement;
    input.value = 'changed';
    input.dispatchEvent(new Event('input'));
    key(input, 'Escape');
    expect(host.edits).toEqual([]);
    expect(el.querySelector('input.data-grid__editor')).toBeNull();
  });

  it('does not emit when an edit leaves the value as it was', async () => {
    key(cell(0, 3), 'Enter');
    await settle();
    key(el.querySelector('input.data-grid__editor') as HTMLElement, 'Enter');
    expect(host.edits).toEqual([]);
  });

  it('does not edit a read-only cell: Enter opens the row instead', () => {
    key(cell(1, 3), 'Enter');
    expect(el.querySelector('.data-grid__editor')).toBeNull();
    expect(host.opened).toEqual(['r2']);
  });

  it('edits a select cell and emits the chosen option value', async () => {
    key(cell(0, 2), 'Enter');
    await settle();
    const select = el.querySelector<HTMLSelectElement>('select.data-grid__editor') as HTMLSelectElement;
    expect(select.selectedOptions[0].textContent?.trim()).toBe('Applied');
    select.value = 's2';
    select.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    expect(host.edits.map((e) => e.value)).toEqual(['s2']);
  });

  it('toggles the row selection with Space and the checkbox, and ticks the header for the whole page', () => {
    key(cell(0, 1), ' ');
    expect(host.picked).toEqual(['r1']);
    (cell(1, 0).querySelector('input') as HTMLInputElement).click();
    expect(host.picked).toEqual(['r1', 'r2']);
    expect((el.querySelector('th input') as HTMLInputElement).indeterminate).toBe(true);
    (el.querySelector('th input') as HTMLInputElement).click();
    expect(host.allPicked).toEqual([true]);
  });

  it('shows the row accent as words, not just colour', () => {
    const accent = el.querySelector('.data-grid__accent');
    expect(accent?.textContent?.trim()).toBe('Over target');
    expect(el.querySelectorAll('.data-grid__accent').length).toBe(1);
    expect((el.querySelector('tr.data-grid__row') as HTMLElement).classList.contains('has-accent')).toBe(true);
  });

  it('shows only the chosen columns, in the chosen order', () => {
    host.visibleKeys.set(['stage', 'name']);
    fixture.detectChanges();
    expect(Array.from(el.querySelectorAll('th')).map((h) => h.textContent?.trim())).toEqual(['', 'Stage', 'Name']);
  });

  it('lets the viewer hide, show, move and reset columns from the chooser', () => {
    (el.querySelector('.data-grid__columns-button') as HTMLButtonElement).click();
    fixture.detectChanges();
    const items = Array.from(el.querySelectorAll<HTMLElement>('.data-grid__chooser-item'));
    expect(items.length).toBe(3);
    expect((items[0].querySelector('input') as HTMLInputElement).disabled).toBe(true); // required column
    (items[1].querySelector('input') as HTMLInputElement).click();
    expect(host.keyChanges.at(-1)).toEqual(['name', 'note']);
    (items[1].querySelectorAll('button')[0] as HTMLButtonElement).click();
    expect(host.keyChanges.at(-1)).toEqual(['stage', 'name', 'note']);
    const reset = Array.from(el.querySelectorAll('button')).find((b) => b.textContent?.includes('Reset')) as HTMLButtonElement;
    reset.click();
    expect(host.keyChanges.at(-1)).toEqual(['name', 'stage']);
  });

  it('says so when there is nothing to show', () => {
    host.rows.set([]);
    fixture.detectChanges();
    expect(el.querySelector('.data-grid__empty')?.textContent).toContain('Nothing to show');
  });
});
