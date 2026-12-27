import { ComponentFixture, TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { NEVER, of, throwError } from 'rxjs';
import { DeskMetricConstants } from '../../api/models/desk-metric-constants';
import { QueueKindConstants } from '../../api/models/queue-kind-constants';
import { WallboardModel } from '../../api/models/wallboard-model';
import { PlacementEndingBandConstants } from '../../api/models/placement-ending-band-constants';
import { provideUsAtlasStub } from '../../shared/components/us-map/us-map.testing';
import { WallboardComponent } from './wallboard';
import { WallboardService } from './wallboard.service';

function makeModel(over: Partial<WallboardModel> = {}): WallboardModel {
  return {
    generatedAt: new Date().toISOString(),
    today: '2026-10-09',
    weekStartsOn: '2026-10-05',
    showsNames: false,
    submittalsToday: 2,
    totals: [
      { metric: DeskMetricConstants.Submittals, thisWeek: 6 },
      { metric: DeskMetricConstants.Interviews, thisWeek: 3 },
      { metric: DeskMetricConstants.Offers, thisWeek: 1 },
      { metric: DeskMetricConstants.Starts, thisWeek: 1 },
    ],
    leaderboard: [{ rank: 1, name: 'Ann Lee', starts: 1, submittals: 4, interviews: 2, offers: 1 }],
    starts: [{ at: new Date().toISOString(), jobTitle: 'Staff Nurse', recruiterName: 'Ann Lee', candidateName: null }],
    submittals: [{ at: new Date().toISOString(), jobTitle: 'ICU Nurse', recruiterName: 'Bo Kim', candidateName: null }],
    queues: [{ kind: QueueKindConstants.AwaitingClient, count: 3 }],
    placementMap: {
      totalHeads: 9,
      totalOpenOpenings: 3,
      unmappedFacilityCount: 1,
      facilities: [
        { name: 'Cedar Grove Riverside', state: 'OR', latitude: 45.52, longitude: -122.68, headsNow: 6, endingBand: PlacementEndingBandConstants.Within14Days, openOpenings: 1 },
        { name: 'Summit Boise Clinic', state: 'ID', latitude: 43.62, longitude: -116.2, headsNow: 0, endingBand: PlacementEndingBandConstants.NoneOnAssignment, openOpenings: 2 },
        { name: 'Mobile Clinic Unit', state: null, latitude: null, longitude: null, headsNow: 3, endingBand: PlacementEndingBandConstants.Later, openOpenings: 0 },
      ],
    },
    ...over,
  };
}

describe('WallboardComponent', () => {
  let fixture: ComponentFixture<WallboardComponent>;
  let get: ReturnType<typeof vi.fn>;

  function create(result: unknown = of(makeModel())) {
    get = vi.fn(() => result);
    TestBed.configureTestingModule({ imports: [WallboardComponent], providers: [provideRouter([]), provideUsAtlasStub(), { provide: WallboardService, useValue: { get } }] });
    fixture = TestBed.createComponent(WallboardComponent);
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  const el = () => fixture.nativeElement as HTMLElement;
  const q = (id: string) => el().querySelector(`[data-testid="${id}"]`) as HTMLElement | null;
  const click = (id: string) => {
    q(id)!.click();
    fixture.detectChanges();
  };

  beforeEach(() => vi.useFakeTimers());
  afterEach(() => {
    vi.useRealTimers();
    TestBed.resetTestingModule();
  });

  it('asks the server once on opening, with the screen time zone', () => {
    create();
    expect(get).toHaveBeenCalledTimes(1);
    const zone = get.mock.calls[0][0];
    expect(zone === null || typeof zone === 'string').toBe(true);
  });

  it('shows the week numbers and today\'s submittals as printed counts', () => {
    create();
    expect(q('wallboard-total-Submittals')?.textContent).toContain('6');
    expect(q('wallboard-total-Submittals')?.textContent).toContain('Submittals this week');
    expect(q('wallboard-total-Starts')?.textContent).toContain('Starts this week');
    expect(q('wallboard-total-today')?.textContent).toContain('2');
  });

  it('starts on the leaderboard and names the screen in words', () => {
    create();
    expect(q('wallboard-caption')?.textContent).toContain('Leaderboard, screen 1 of 5');
    expect(q('wallboard-leaderboard')?.textContent).toContain('Ann Lee');
    expect(q('wallboard-leaderboard')?.querySelector('tbody td')?.textContent).toContain('1');
  });

  it('rotates to the next screen every 15 seconds, wrapping round', () => {
    create();
    vi.advanceTimersByTime(15_000);
    fixture.detectChanges();
    expect(q('wallboard-caption')?.textContent).toContain('Starts this week, screen 2 of 5');
    expect(q('wallboard-starts')?.textContent).toContain('Staff Nurse (Ann Lee)');
    vi.advanceTimersByTime(15_000);
    fixture.detectChanges();
    expect(q('wallboard-submittals')?.textContent).toContain('ICU Nurse (Bo Kim)');
    vi.advanceTimersByTime(15_000);
    fixture.detectChanges();
    expect(q('wallboard-queues')?.textContent).toContain('Awaiting client');
    vi.advanceTimersByTime(15_000);
    fixture.detectChanges();
    expect(q('wallboard-caption')?.textContent).toContain('Where our people are working, screen 5 of 5');
    expect(q('wallboard-map')).not.toBeNull();
    vi.advanceTimersByTime(15_000);
    fixture.detectChanges();
    expect(q('wallboard-caption')?.textContent).toContain('Leaderboard, screen 1 of 5');
  });

  it('stops rotating when paused, says so in words, and resumes', () => {
    create();
    click('wallboard-pause');
    expect(q('wallboard-pause')?.textContent).toContain('Resume rotation');
    expect(q('wallboard-pause')?.getAttribute('aria-pressed')).toBe('true');
    expect(q('wallboard-caption')?.textContent).toContain('Paused');
    vi.advanceTimersByTime(60_000 - 1);
    fixture.detectChanges();
    expect(q('wallboard-caption')?.textContent).toContain('Leaderboard, screen 1 of 5');
    click('wallboard-pause');
    expect(q('wallboard-caption')?.textContent).toContain('Changes every 15 seconds');
  });

  it('moves with the Next and Previous buttons and the arrow keys', () => {
    const c = create();
    click('wallboard-next');
    expect(q('wallboard-caption')?.textContent).toContain('screen 2 of 5');
    click('wallboard-previous');
    click('wallboard-previous');
    expect(q('wallboard-caption')?.textContent).toContain('screen 5 of 5');
    c.onKey(new KeyboardEvent('keydown', { key: 'ArrowRight' }));
    fixture.detectChanges();
    expect(q('wallboard-caption')?.textContent).toContain('screen 1 of 5');
  });

  it('shows the placement map screen: big numbers, a dot per mapped facility, text lines and the unmapped note, with no money', () => {
    const c = create();
    c.show(4);
    fixture.detectChanges();
    expect(q('wallboard-map-number-heads')?.textContent).toContain('9');
    expect(q('wallboard-map-number-open')?.textContent).toContain('3');
    expect(q('wallboard-map-unmapped')?.textContent).toContain('1 facility is not on the map: Mobile Clinic Unit');
    expect(el().querySelectorAll('[data-dot]')).toHaveLength(2);
    expect(el().querySelector('[data-shape="square"]')).not.toBeNull();
    expect(el().querySelector('[data-shape="ring"]')).not.toBeNull();
    expect(q('wallboard-map-lines')?.textContent).toContain('Cedar Grove Riverside, OR: 6 on assignment');
    expect(q('placement-legend')?.textContent).toContain('Triangle');
    expect(el().querySelector('.usmap__toggle')).toBeNull();
    expect(q('wallboard-map')?.textContent).not.toMatch(/\$|\bGP\b|gross profit|rate/i);
  });

  it('says so in words when nothing is on assignment and no order is open', () => {
    const c = create(of(makeModel({ placementMap: { totalHeads: 0, totalOpenOpenings: 0, unmappedFacilityCount: 0, facilities: [] } })));
    c.show(4);
    fixture.detectChanges();
    expect(q('wallboard-map-empty')?.textContent).toContain('Nobody is on assignment');
  });

  it('fetches again every minute', () => {
    create();
    vi.advanceTimersByTime(60_000);
    expect(get).toHaveBeenCalledTimes(2);
  });

  it('keeps the last numbers and says so when a refresh fails', () => {
    create();
    get.mockReturnValue(throwError(() => ({ status: 500 })));
    vi.advanceTimersByTime(60_000);
    fixture.detectChanges();
    expect(q('wallboard-total-Submittals')).not.toBeNull();
    expect(q('wallboard-status')?.textContent).toContain('The last refresh failed');
  });

  it('says it could not load when the first call fails', () => {
    create(throwError(() => ({ status: 500 })));
    expect(q('wallboard-error')?.textContent).toContain('could not load');
  });

  it('says it is loading while it waits', () => {
    create(NEVER);
    expect(el().querySelector('[aria-busy="true"]')).not.toBeNull();
  });

  it('says candidate names are not shown when the server left them out, and shows them when sent', () => {
    create();
    expect(q('wallboard-names-note')).not.toBeNull();
    TestBed.resetTestingModule();
    create(of(makeModel({ showsNames: true, starts: [{ at: new Date().toISOString(), jobTitle: 'Staff Nurse', recruiterName: 'Ann Lee', candidateName: 'Maria S.' }] })));
    expect(q('wallboard-names-note')).toBeNull();
    click('wallboard-next');
    expect(q('wallboard-starts')?.textContent).toContain('Maria S. - Staff Nurse (Ann Lee)');
  });

  it('shows a sentence instead of an empty table', () => {
    create(of(makeModel({ leaderboard: [] })));
    expect(el().textContent).toContain('Nobody has a count yet this week.');
  });

  it('has a way back to My Desk', () => {
    create();
    expect(q('wallboard-exit')?.getAttribute('href')).toBe('/desk');
  });

  it('stops its timers when it is destroyed', () => {
    create();
    fixture.destroy();
    vi.advanceTimersByTime(120_000);
    expect(get).toHaveBeenCalledTimes(1);
  });
});

describe('WallboardComponent as a kiosk (no sign-in)', () => {
  let fixture: ComponentFixture<WallboardComponent>;
  let get: ReturnType<typeof vi.fn>;
  let getKiosk: ReturnType<typeof vi.fn>;

  function create(result: unknown = of(makeModel()), fragment: string | null = 'k=tok-123') {
    get = vi.fn();
    getKiosk = vi.fn(() => result);
    TestBed.configureTestingModule({
      imports: [WallboardComponent],
      providers: [
        provideRouter([]),
        provideUsAtlasStub(),
        { provide: ActivatedRoute, useValue: { snapshot: { paramMap: convertToParamMap({ tenantSlug: 'acme' }), fragment } } },
        { provide: WallboardService, useValue: { get, getKiosk } },
      ],
    });
    fixture = TestBed.createComponent(WallboardComponent);
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  const el = () => fixture.nativeElement as HTMLElement;
  const q = (id: string) => el().querySelector(`[data-testid="${id}"]`) as HTMLElement | null;

  beforeEach(() => vi.useFakeTimers());
  afterEach(() => {
    vi.useRealTimers();
    TestBed.resetTestingModule();
  });

  it('reads the token from the URL fragment and asks the kiosk endpoint, never the staff one', () => {
    create();
    expect(getKiosk).toHaveBeenCalledTimes(1);
    expect(getKiosk.mock.calls[0][0]).toBe('acme');
    expect(getKiosk.mock.calls[0][1]).toBe('tok-123');
    expect(get).not.toHaveBeenCalled();
    expect(q('wallboard-total-Submittals')?.textContent).toContain('6');
  });

  it('has no way out to the staff app', () => {
    create();
    expect(q('wallboard-exit')).toBeNull();
  });

  it('says the link is not valid, shows no numbers and stops asking, when the server answers 404', () => {
    create(throwError(() => new HttpErrorResponse({ status: 404 })));
    expect(q('wallboard-revoked')?.textContent).toContain('not valid');
    expect(q('wallboard-totals')).toBeNull();
    expect(q('wallboard-status')?.textContent).toContain('not valid');
    vi.advanceTimersByTime(5 * 60_000);
    expect(getKiosk).toHaveBeenCalledTimes(1);
  });

  it('a link with no token never calls the server and says so', () => {
    create(of(makeModel()), null);
    expect(getKiosk).not.toHaveBeenCalled();
    expect(q('wallboard-revoked')).not.toBeNull();
  });

  it('keeps the last numbers and tries again after a failure that is not a 404', () => {
    create(throwError(() => new HttpErrorResponse({ status: 500 })));
    expect(q('wallboard-error')).not.toBeNull();
    expect(q('wallboard-revoked')).toBeNull();
    vi.advanceTimersByTime(60_000);
    expect(getKiosk.mock.calls.length).toBeGreaterThan(1);
  });
});
