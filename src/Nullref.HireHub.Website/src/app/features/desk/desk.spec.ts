import { signal } from '@angular/core';
import { HelpPreferencesService } from '../../shared/tours/help-preferences.service';
import { HttpErrorResponse } from '@angular/common/http';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { NEVER, of, throwError } from 'rxjs';
import { DeskModel } from '../../api/models/desk-model';
import { DeskComponent } from './desk';
import { DeskService } from './desk.service';
import { DigestService } from './digest/digest.service';
import { makeModel } from './desk-fixtures';

describe('DeskComponent', () => {
  let fixture: ComponentFixture<DeskComponent>;
  let get: ReturnType<typeof vi.fn>;

  function create(result: unknown = of(makeModel())) {
    get = vi.fn(() => result);
    TestBed.configureTestingModule({ imports: [DeskComponent], providers: [{ provide: HelpPreferencesService, useValue: { hintsEnabled: signal(true) } }, provideRouter([]), { provide: DeskService, useValue: { get } }, { provide: DigestService, useValue: { options: vi.fn(() => NEVER), list: vi.fn(() => NEVER) } }] });
    fixture = TestBed.createComponent(DeskComponent);
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  const el = () => fixture.nativeElement as HTMLElement;
  const q = (id: string) => el().querySelector(`[data-testid="${id}"]`) as HTMLElement | null;
  const click = (target: HTMLElement | null) => {
    target!.click();
    fixture.detectChanges();
  };

  it('asks the server once, passing the browser time zone', () => {
    create();
    expect(get).toHaveBeenCalledTimes(1);
    const zone = get.mock.calls[0][0];
    expect(zone === null || typeof zone === 'string').toBe(true);
  });

  it('shows a skeleton while loading', () => {
    create(NEVER);
    expect(el().querySelector('[aria-busy="true"]')).not.toBeNull();
    expect(q('desk-tiles')).toBeNull();
  });

  it('writes the week so far in the header and shows the four tiles plus the credentials tile', () => {
    create();
    expect(q('desk-summary')?.textContent).toContain('This week so far: 3 submittals, 1 interview, 1 offer, 0 starts.');
    expect(q('desk-tiles')?.querySelectorAll('app-kpi-tile')).toHaveLength(5);
    expect(q('desk-tile-Submittals')?.textContent).toContain('Up 2 on last week at this point');
    expect(q('desk-tile-credentials')?.textContent).toContain('in the next 30 days');
    expect(q('desk-tile-credentials')?.querySelector('a')?.getAttribute('href')).toBe('/credential-expiries');
  });

  it('links to the wallboard', () => {
    create();
    expect(q('desk-wallboard-link')?.getAttribute('href')).toBe('/wallboard');
  });

  it('shows the Weekly spread tile only when the server sent it (ViewRates), with thin deals in words', () => {
    create(of(makeModel({ spread: { weekStartsOn: '2026-10-05', weekEndsOn: '2026-10-11', mySpread: 2500, myAssignmentCount: 5, myThinCount: 2, myAssignmentsWithoutRates: 0, thinBelow: 0.15 } })));
    expect(q('desk-tile-spread')?.textContent).toContain('$2,500');
    expect(q('desk-tile-spread')?.textContent).toContain('2 of 5 deals are thin');
  });

  it('leaves the Weekly spread tile out when the server did not send it', () => {
    create(of(makeModel()));
    expect(q('desk-tile-spread')).toBeNull();
  });

  it('shows the "GP booked, next 13 weeks" tile only when the server sent it (ViewRates), linking to the Owner tab (Chunk 64a)', () => {
    create(of(makeModel({ bookedGp: { weeks: 13, extensionRate: 0.4, myContracted: 41230.4, myUpside: 4810, myAssignmentCount: 6, myEndingCount: 2 } })));
    const tile = q('desk-tile-booked-gp');
    expect(tile?.textContent).toContain('GP booked, next 13 weeks');
    expect(tile?.textContent).toContain('$41,230');
    expect(tile?.textContent).toContain('+$4,810 if the 2 ending are extended');
    expect(tile?.querySelector('a')?.getAttribute('href')).toBe('/analytics?tab=owner');
  });

  it('leaves the GP booked tile out when the server did not send it (Chunk 64a)', () => {
    create(of(makeModel()));
    expect(q('desk-tile-booked-gp')).toBeNull();
  });

  it('shows the starts-not-clear tile with its GP caption, linking to the queue narrowed to my tickets (Chunk 64b)', () => {
    create(of(makeModel({ clearToStart: { days: 14, myCount: 3, myGpAtRisk: 11400 } })));
    const tile = q('desk-tile-clear-to-start');
    expect(tile?.textContent).toContain('3 starts not clear');
    expect(tile?.textContent).toContain('$11,400 GP at risk');
    expect(tile?.querySelector('a')?.getAttribute('href')).toBe('/queues?queue=ClearToStart&mine=1');
  });

  it('leaves the GP caption off the starts-not-clear tile without rates, and the tile off when not sent (Chunk 64b)', () => {
    create(of(makeModel({ clearToStart: { days: 14, myCount: 2 } })));
    expect(q('desk-tile-clear-to-start')?.textContent).toContain('2 starts not clear');
    expect(q('desk-tile-clear-to-start')?.textContent).not.toContain('GP at risk');
    TestBed.resetTestingModule();
    create(of(makeModel()));
    expect(q('desk-tile-clear-to-start')).toBeNull();
  });

  it('shows no progress bar on any tile when there are no targets (Chunk 62b)', () => {
    create();
    expect(q('desk-tiles')?.querySelector('[data-testid="kpi-progress"]')).toBeNull();
  });

  it('shows "3 / 10" with a bar and the words on a tile that has a target (Chunk 62b)', () => {
    const model = makeModel();
    model.metrics[0] = { ...model.metrics[0], target: 10, targetIsPersonal: true };
    create(of(model));
    const tile = q('desk-tile-Submittals')!;
    expect(tile.querySelector('[data-testid="kpi-progress-figures"]')?.textContent).toBe('3 / 10');
    expect(tile.querySelector('[data-testid="kpi-progress-text"]')?.textContent).toBe('30% of your weekly target');
    expect(tile.querySelector('[data-testid="kpi-progress-bar"]')).not.toBeNull();
    expect(q('desk-tile-Interviews')?.querySelector('[data-testid="kpi-progress"]')).toBeNull();
  });

  it('hides the credentials tile when the server did not send it', () => {
    create(of(makeModel({ credentials: null })));
    expect(q('desk-tiles')?.querySelectorAll('app-kpi-tile')).toHaveLength(4);
    expect(q('desk-tile-credentials')).toBeNull();
  });

  it('lists the to-do groups with their counts, links and the cut-off line', () => {
    create();
    expect(q('desk-todo-headline')?.textContent).toBe('16 things to do.');
    const stalled = q('desk-group-Stalled')!;
    expect(stalled.textContent).toContain('Stalled candidates (12)');
    expect(stalled.querySelector('a')?.getAttribute('href')).toBe('/tickets/t1');
    expect(stalled.querySelector('[data-testid="desk-group-more"]')?.textContent).toBe('Showing 1 of 12.');
    expect(q('desk-group-ScorecardOwed')?.querySelector('[data-testid="desk-group-empty"]')?.textContent).toContain('no scorecards');
    expect(q('desk-group-UnreadMessage')?.textContent).toContain('Ben Carer');
    expect(q('desk-group-EndingSoon')?.textContent).toContain('1 day left');
  });

  it('lists the submittals the client has not answered, linking to the card and to the awaiting-client queue', () => {
    create();
    const awaiting = q('desk-group-AwaitingClient')!;
    expect(awaiting.textContent).toContain('Awaiting client (2)');
    expect(awaiting.textContent).toContain('Di Nurse');
    expect(awaiting.textContent).toContain('No reply 4d');
    expect(awaiting.querySelector('a')?.getAttribute('href')).toBe('/tickets/t2');
    const seeAll = Array.from(awaiting.querySelectorAll('a')).at(-1)!;
    expect(seeAll.textContent).toContain('awaiting-client queue');
    expect(seeAll.getAttribute('href')).toBe('/queues?queue=AwaitingClient&mine=1');
    expect(awaiting.querySelector('[data-testid="desk-group-more"]')?.textContent).toBe('Showing 1 of 2.');
  });

  it('shows only the groups the server sent', () => {
    create(of(makeModel({ todo: [], todoTotal: 0 })));
    expect(q('desk-todo-headline')?.textContent).toBe('Nothing on your to-do list.');
    expect(q('desk-group-Stalled')).toBeNull();
  });

  it('reveals the counting rules and the weekly table on request, as text', () => {
    create();
    expect(q('desk-table')).toBeNull();
    expect(q('desk-rules')).toBeNull();

    click(q('desk-table-toggle'));
    const rows = q('desk-table')!.querySelectorAll('tbody tr');
    expect(rows).toHaveLength(12);
    expect(rows[11].textContent).toContain('(this week so far)');
    expect(q('desk-table-toggle')?.getAttribute('aria-expanded')).toBe('true');

    click(q('desk-rules-toggle'));
    expect(q('desk-rules')?.textContent).toContain('first move into a "Submitted to client" stage');
    expect(q('desk-rules')?.textContent).toContain('counted once');

    click(q('desk-table-toggle'));
    expect(q('desk-table')).toBeNull();
  });

  it('shows an error with a retry that asks again', () => {
    const c = create(throwError(() => new HttpErrorResponse({ status: 500 })));
    expect(q('desk-error')).not.toBeNull();
    get.mockReturnValue(of(makeModel() as DeskModel));
    click(q('desk-error')!.querySelector('button'));
    expect(get).toHaveBeenCalledTimes(2);
    expect(q('desk-error')).toBeNull();
    expect(c.model()).not.toBeNull();
  });

  it('draws a dashed goal line on the sparkline of a tile with a target and names it in words (Chunk 62c)', () => {
    const model = makeModel();
    model.metrics[0] = { ...model.metrics[0], target: 10, targetIsPersonal: true };
    create(of(model));
    const tile = q('desk-tile-Submittals')!;
    expect(tile.querySelector('[data-testid="sparkline-goal"]')).not.toBeNull();
    expect(tile.querySelector('[data-testid="sparkline-goal-text"]')?.textContent?.trim()).toBe('Dashed line: your target 10 a week');
    expect(tile.querySelector('desc')?.textContent).toContain('The dashed line marks your target 10 a week');
    expect(q('desk-tile-Interviews')?.querySelector('[data-testid="sparkline-goal"]')).toBeNull();
  });

  it('draws no goal line on any sparkline and no target row in the table without targets (Chunk 62c)', () => {
    create();
    expect(q('desk-tiles')?.querySelector('[data-testid="sparkline-goal"]')).toBeNull();
    click(q('desk-table-toggle'));
    expect(q('desk-table-targets')).toBeNull();
  });

  it('adds the weekly targets to the weekly table, in the order of its columns (Chunk 62c)', () => {
    const model = makeModel();
    model.metrics[0] = { ...model.metrics[0], target: 10, targetIsPersonal: true };
    model.metrics[2] = { ...model.metrics[2], target: 2.5, targetIsPersonal: false };
    create(of(model));
    click(q('desk-table-toggle'));
    const cells = Array.from(q('desk-table-targets')!.querySelectorAll('th,td')).map((c) => c.textContent?.trim());
    expect(cells).toEqual(['Weekly target (the dashed line, as it is now)', '10 (your target)', '—', '2.5 (team target)', '—']);
  });
});
