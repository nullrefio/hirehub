import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { Subject, of, throwError } from 'rxjs';
import { SourceSpendCellModel } from '../../../api/models/source-spend-cell-model';
import { SourceSpendGridModel } from '../../../api/models/source-spend-grid-model';
import { Permission } from '../../../core/auth/auth.models';
import { AuthService } from '../../../core/auth/auth.service';
import { ToastService } from '../../../shared/notifications/toast.service';
import { HelpPreferencesService } from '../../../shared/tours/help-preferences.service';
import { SourceSpendComponent } from './source-spend';
import { SourceSpendAdminService } from './source-spend.service';
import { SpendRow, columnsFor, monthsFrom, shiftWindow } from './source-spend-model';

const months = monthsFrom('2026-05-01');
const makeGrid = (over: Partial<SourceSpendGridModel> = {}): SourceSpendGridModel => ({
  from: months[0],
  to: months[5],
  months,
  defaultCurrency: 'USD',
  sources: [
    {
      sourceKey: 'client:abc',
      name: 'Northwind Therapy',
      isIntegrationClient: true,
      integrationClientId: 'abc',
      total: 1200,
      cells: [{ id: 'c1', month: '2026-10-01', amount: 1200, currency: 'USD', note: 'Spring promo' }],
    },
    { sourceKey: 'source:referral', name: 'Referral', isIntegrationClient: false, total: null, cells: [] },
  ],
  ...over,
});

describe('SourceSpendComponent (Chunk 69)', () => {
  const service = { grid: vi.fn(), save: vi.fn() };
  const toast = { success: vi.fn(), error: vi.fn() };
  let perms: Permission[];
  let fixture: ReturnType<typeof TestBed.createComponent<SourceSpendComponent>>;
  const el = () => fixture.nativeElement as HTMLElement;
  const q = (id: string) => el().querySelector(`[data-testid="${id}"]`) as HTMLElement | null;

  function create(): SourceSpendComponent {
    TestBed.configureTestingModule({
      imports: [SourceSpendComponent],
      providers: [
        { provide: SourceSpendAdminService, useValue: service },
        { provide: AuthService, useValue: { hasPermission: (p: Permission) => perms.includes(p) } },
        { provide: ToastService, useValue: toast },
        { provide: HelpPreferencesService, useValue: { hintsEnabled: signal(true) } },
      ],
    });
    fixture = TestBed.createComponent(SourceSpendComponent);
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  /** What the grid's cell editor emits when a month cell of a row is edited. */
  const edit = (c: SourceSpendComponent, row: SpendRow, month: string, value: string) => {
    const column = columnsFor(c.months(), true).find((col) => col.key === `m:${month}`)!;
    c.onCellEdit({ row, column, value });
    fixture.detectChanges();
  };
  const row = (c: SourceSpendComponent, key: string) => c.rows().find((r) => r.key === key) as SpendRow;

  beforeEach(() => {
    perms = [Permission.ViewRates, Permission.ManageSourceSpend];
    service.grid.mockReset().mockReturnValue(of(makeGrid()));
    service.save.mockReset().mockImplementation((body) => of({ id: 'new', month: body.month, amount: body.amount, currency: body.currency, note: body.note } as SourceSpendCellModel));
    toast.success.mockReset();
    toast.error.mockReset();
  });

  it('loads six months and lists the sources in a grid with a total', () => {
    const c = create();

    expect(service.grid).toHaveBeenCalledTimes(1);
    expect(service.grid.mock.calls[0]).toEqual([c.months()[0], c.months()[5]]);
    expect(c.months()).toHaveLength(6);
    expect(el().querySelector('app-data-grid')?.querySelector('table')?.getAttribute('aria-label')).toBe('Monthly spend by source');
    const names = Array.from(el().querySelectorAll('tr.data-grid__row')).map((r) => r.querySelector('td')?.textContent?.trim());
    expect(names).toEqual(['Northwind Therapy', 'Referral']);
    expect(el().textContent).toContain('$1,200');
  });

  it('says what permission is missing, and asks for nothing, without ViewRates', () => {
    perms = [Permission.ManageSourceSpend];
    create();

    expect(q('spend-blocked')?.textContent).toContain('You need the View Rates permission to see spend');
    expect(service.grid).not.toHaveBeenCalled();
    expect(el().querySelector('app-data-grid')).toBeNull();
  });

  it('says so, and asks for nothing, without ManageSourceSpend', () => {
    perms = [Permission.ViewRates];
    create();

    expect(q('spend-blocked')?.textContent).toContain('Manage Source Spend');
    expect(service.grid).not.toHaveBeenCalled();
  });

  it('saves a typed amount for a new cell, with the selected currency, and shows it and the new total', () => {
    const c = create();
    c.currency.set('CAD');

    edit(c, row(c, 'source:referral'), '2026-09-01', '250');

    expect(service.save).toHaveBeenCalledWith({ source: 'Referral', month: '2026-09-01', amount: 250, currency: 'CAD', note: null });
    expect(row(c, 'source:referral').cells['2026-09-01'].amount).toBe(250);
    expect(row(c, 'source:referral').total).toBe(250);
  });

  it('keeps an existing cell in its own currency, its note, and sends the client id for a job board', () => {
    const c = create();
    c.currency.set('CAD');

    edit(c, row(c, 'client:abc'), '2026-10-01', '1,500.50');

    expect(service.save).toHaveBeenCalledWith({ integrationClientId: 'abc', month: '2026-10-01', amount: 1500.5, currency: 'USD', note: 'Spring promo' });
    expect(row(c, 'client:abc').total).toBe(1500.5);
  });

  it('deletes a cell when it is cleared', () => {
    const c = create();

    edit(c, row(c, 'client:abc'), '2026-10-01', '');

    expect(service.save.mock.calls[0][0].amount).toBeNull();
    expect(row(c, 'client:abc').cells['2026-10-01']).toBeUndefined();
    expect(row(c, 'client:abc').total).toBeNull();
  });

  it('puts the old value back and shows the server message when a save fails', () => {
    const c = create();
    service.save.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 422, error: { message: 'Amount is too big.' } })));

    edit(c, row(c, 'client:abc'), '2026-10-01', '999');

    expect(toast.error).toHaveBeenCalledWith('Amount is too big.');
    expect(row(c, 'client:abc').cells['2026-10-01'].amount).toBe(1200);
    expect(row(c, 'client:abc').total).toBe(1200);
  });

  it('does not call the API for a typo, and says what is wrong', () => {
    const c = create();

    edit(c, row(c, 'client:abc'), '2026-10-01', 'lots');

    expect(service.save).not.toHaveBeenCalled();
    expect(toast.error).toHaveBeenCalledWith(expect.stringContaining('Enter an amount'));
    expect(row(c, 'client:abc').cells['2026-10-01'].amount).toBe(1200);
  });

  it('lets only the latest save of a cell settle it', () => {
    const c = create();
    const first = new Subject<SourceSpendCellModel>();
    const second = new Subject<SourceSpendCellModel>();
    service.save.mockReturnValueOnce(first).mockReturnValueOnce(second);

    edit(c, row(c, 'source:referral'), '2026-09-01', '100');
    edit(c, row(c, 'source:referral'), '2026-09-01', '200');
    second.next({ id: 'x', month: '2026-09-01', amount: 200, currency: 'USD' });
    first.error(new HttpErrorResponse({ status: 500 }));

    expect(row(c, 'source:referral').cells['2026-09-01'].amount).toBe(200);
  });

  it('moves the window six months and asks again', () => {
    const c = create();
    const start = c.months()[0];

    c.move(-1);

    expect(c.months()[0]).not.toBe(start);
    expect(service.grid).toHaveBeenCalledTimes(2);
    expect(service.grid.mock.calls[1]).toEqual([c.months()[0], c.months()[5]]);
    expect(c.months()).toEqual(monthsFrom(shiftWindow(start, -1)));
  });

  it('adds a source row on the page, refuses Manual and duplicates, and keeps it when the window moves', () => {
    const c = create();

    c.addText.set('Indeed Sponsored');
    c.addSource();
    expect(c.rows().map((r) => r.name)).toEqual(['Northwind Therapy', 'Referral', 'Indeed Sponsored']);

    c.addText.set('manual');
    c.addSource();
    expect(c.addError()).toContain('Manual');
    c.addText.set('REFERRAL');
    c.addSource();
    expect(c.addError()).toContain('already in the grid');
    expect(c.rows()).toHaveLength(3);

    c.move(1);
    expect(c.rows().map((r) => r.name)).toContain('Indeed Sponsored');
  });

  it('saves a note through the same PUT, with the amount and currency of that month', () => {
    const c = create();

    c.openNotes(row(c, 'client:abc'));
    fixture.detectChanges();
    expect(c.notesMonths()).toEqual(['2026-10-01']);
    const input = q('spend-note-2026-10-01') as HTMLInputElement;
    expect(input.value).toBe('Spring promo');
    input.value = 'Featured listing';
    input.dispatchEvent(new Event('input'));
    (q('spend-note-save-2026-10-01') as HTMLElement).querySelector('button')!.click();

    expect(service.save).toHaveBeenCalledWith({ integrationClientId: 'abc', month: '2026-10-01', amount: 1200, currency: 'USD', note: 'Featured listing' });
    expect(row(c, 'client:abc').cells['2026-10-01'].note).toBe('Featured listing');
    expect(toast.success).toHaveBeenCalledWith('Note saved for Oct 2026.');
  });

  it('says there is nothing to annotate for a source with no spend', () => {
    const c = create();

    c.openNotes(row(c, 'source:referral'));
    fixture.detectChanges();

    expect(q('spend-notes-empty')?.textContent).toContain('no spend in these months');
  });

  it('shows an error sentence when the grid cannot be loaded', () => {
    service.grid.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 500 })));
    create();
    expect(q('spend-error')?.textContent).toContain('could not be loaded');
  });

  it('shows only the answer to the latest request when windows are changed quickly', () => {
    const first = new Subject<SourceSpendGridModel>();
    const second = new Subject<SourceSpendGridModel>();
    service.grid.mockReturnValueOnce(first).mockReturnValueOnce(second);
    const c = create();

    c.move(-1);
    second.next(makeGrid({ sources: [] }));
    first.next(makeGrid());

    expect(c.rows()).toEqual([]);
    expect(c.loading()).toBe(false);
  });
});
