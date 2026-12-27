import { TestBed } from '@angular/core/testing';
import { of, throwError } from 'rxjs';
import { CandidateAvailabilityModel } from '../../../api/models/candidate-availability-model';
import { CandidateShiftPreferenceConstants } from '../../../api/models/candidate-shift-preference-constants';
import { CandidateTravelPreferenceConstants } from '../../../api/models/candidate-travel-preference-constants';
import { CompensationPeriodConstants } from '../../../api/models/compensation-period-constants';
import { CandidateAvailabilityService } from '../candidate-availability.service';
import { CandidateAvailabilityComponent, rateText, weeksText } from './candidate-availability';

const model = (over: Partial<CandidateAvailabilityModel> = {}): CandidateAvailabilityModel => ({
  exists: true,
  isStale: false,
  preferredStates: ['TX', 'CA'],
  specialties: ['ICU'],
  windows: [{ from: '2026-11-01', to: '2027-02-01' }],
  shift: CandidateShiftPreferenceConstants.Night,
  minWeeks: 13,
  maxWeeks: 26,
  minRate: 60,
  ratePeriod: CompensationPeriodConstants.Hourly,
  travelPreference: CandidateTravelPreferenceConstants.Both,
  confirmedAt: '2026-09-20T10:00:00Z',
  daysSinceConfirmed: 12,
  ...over,
});

describe('CandidateAvailabilityComponent', () => {
  const get = vi.fn();

  function render() {
    TestBed.configureTestingModule({
      imports: [CandidateAvailabilityComponent],
      providers: [{ provide: CandidateAvailabilityService, useValue: { get } }],
    });
    const fixture = TestBed.createComponent(CandidateAvailabilityComponent);
    fixture.componentRef.setInput('candidateId', 'c1');
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }

  beforeEach(() => get.mockReset());

  it('shows the answers and when they were last confirmed', () => {
    get.mockReturnValue(of(model()));
    const el = render();
    expect(get).toHaveBeenCalledWith('c1');
    expect(el.textContent).toContain('Last confirmed');
    expect(el.textContent).toContain('12 days ago');
    expect(el.textContent).toContain('TX, CA');
    expect(el.textContent).toContain('13-26 weeks');
    expect(el.textContent).toContain('60 / hour');
    expect(el.textContent).not.toContain('Needs a refresh');
  });

  it('flags a stale confirmation', () => {
    get.mockReturnValue(of(model({ isStale: true, daysSinceConfirmed: 45 })));
    expect(render().textContent).toContain('Needs a refresh');
  });

  it('shows an empty state when the candidate never filled it in', () => {
    get.mockReturnValue(of({ exists: false, isStale: false, preferredStates: [], specialties: [], windows: [] }));
    expect(render().textContent).toContain("hasn't shared their availability");
  });

  it('shows an error when it cannot be loaded', () => {
    get.mockReturnValue(throwError(() => new Error('x')));
    expect(render().textContent).toContain("Couldn't load availability");
  });

  it('formats rate and weeks', () => {
    expect(rateText({ minRate: null, ratePeriod: null })).toBeNull();
    expect(rateText({ minRate: 90000, ratePeriod: CompensationPeriodConstants.Annual })).toBe('90000 / year');
    expect(weeksText({ minWeeks: 8, maxWeeks: 8 })).toBe('8 weeks');
    expect(weeksText({ minWeeks: 8, maxWeeks: null })).toBe('At least 8 weeks');
    expect(weeksText({ minWeeks: null, maxWeeks: 13 })).toBe('Up to 13 weeks');
    expect(weeksText({ minWeeks: null, maxWeeks: null })).toBeNull();
  });
});
