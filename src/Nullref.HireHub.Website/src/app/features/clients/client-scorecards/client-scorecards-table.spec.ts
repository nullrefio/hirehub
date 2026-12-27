import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { ClientScorecardFigureConstants as F } from '../../../api/models/client-scorecard-figure-constants';
import { ToastService } from '../../../shared/notifications/toast.service';
import { listReport } from '../client-scorecard/client-scorecard-fixtures';
import { ClientScorecardsTableComponent } from './client-scorecards-table';

describe('ClientScorecardsTableComponent', () => {
  let fixture: ComponentFixture<ClientScorecardsTableComponent>;
  const el = () => fixture.nativeElement as HTMLElement;
  const q = (selector: string) => el().querySelector(selector) as HTMLElement | null;
  const names = () => Array.from(el().querySelectorAll('tbody tr')).map((r) => r.querySelector('th')!.textContent!.replace(/\s+/g, ' ').trim().replace(/ Work on jobs.*/, ''));

  function create(report = listReport()) {
    TestBed.configureTestingModule({
      imports: [ClientScorecardsTableComponent],
      providers: [provideRouter([]), { provide: ToastService, useValue: { success: vi.fn(), error: vi.fn() } }],
    });
    fixture = TestBed.createComponent(ClientScorecardsTableComponent);
    fixture.componentRef.setInput('report', report);
    fixture.detectChanges();
  }

  it('draws a row per client in the server order, the No client row last, and the agency row at the foot', () => {
    create();
    expect(names()).toEqual(['Cedar Grove Health', 'Birch Hospital', 'Aspen Clinic', 'No client']);
    expect(q('[data-testid="scorecards-agency"]')!.textContent).toContain('All clients');
    expect(q('[data-testid="scorecards-no-client"] a')).toBeNull();
    expect(q('[data-testid="scorecards-row"] a')!.getAttribute('href')).toBe('/clients/c1');
  });

  it('prints <5 for a withheld figure and an N under each value', () => {
    create();
    const aspen = el().querySelectorAll('[data-testid="scorecards-row"]')[2];
    expect(aspen.textContent).toContain('<5');
    expect(aspen.textContent).toContain('N 3');
    expect(aspen.textContent).toContain('no starts');
  });

  it('has an aria-sort on every header, none at first', () => {
    create();
    const heads = Array.from(el().querySelectorAll('thead th'));
    expect(heads).toHaveLength(13);
    expect(heads.every((h) => h.getAttribute('aria-sort') === 'none')).toBe(true);
  });

  it('sorts when a header is pressed, flips on the second press and keeps withheld values and No client last', () => {
    create();
    (q('[data-testid="sort-name"]') as HTMLButtonElement).click();
    fixture.detectChanges();
    expect(names()).toEqual(['Aspen Clinic', 'Birch Hospital', 'Cedar Grove Health', 'No client']);
    expect(q('thead th')!.getAttribute('aria-sort')).toBe('ascending');

    (q('[data-testid="sort-name"]') as HTMLButtonElement).click();
    fixture.detectChanges();
    expect(names()).toEqual(['Cedar Grove Health', 'Birch Hospital', 'Aspen Clinic', 'No client']);
    expect(q('thead th')!.getAttribute('aria-sort')).toBe('descending');

    (q(`[data-testid="sort-${F.ResponseDays}"]`) as HTMLButtonElement).click();
    fixture.detectChanges();
    expect(names()).toEqual(['Birch Hospital', 'Cedar Grove Health', 'Aspen Clinic', 'No client']);
    expect(q('thead th')!.getAttribute('aria-sort')).toBe('none');
    expect(q('[data-testid="scorecards-summary"]')!.textContent).toContain('sorted by response time, highest first');
  });

  it('headers are real buttons so Enter and Space sort them', () => {
    create();
    const button = q('[data-testid="sort-startCount"]') as HTMLButtonElement;
    expect(button.tagName).toBe('BUTTON');
    expect(button.type).toBe('button');
    expect(button.getAttribute('aria-label')).toBe('Sort by Starts');
  });

  it('leaves the money columns out without rates and carries the range into the export', () => {
    create(listReport({ canViewRates: false }));
    expect(el().querySelectorAll('thead th')).toHaveLength(10);
    const params = fixture.componentInstance.exportParams();
    expect(params).toEqual({ Report: 'client-scorecards', From: '2026-08-01', To: '2026-10-29' });
  });
});
