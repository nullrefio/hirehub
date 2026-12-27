import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { NEVER, Observable, of, throwError } from 'rxjs';
import { InterviewSlotOfferStatusConstants } from '../../api/models/interview-slot-offer-status-constants';
import { PublicInterviewConfirmationModel } from '../../api/models/public-interview-confirmation-model';
import { PublicInterviewSlotOfferModel } from '../../api/models/public-interview-slot-offer-model';
import { PublicSchedulingService } from '../../api/services/public-scheduling.service';
import { SchedulingComponent } from './scheduling';

const opt = (id: string, wasSelected = false) => ({
  id,
  wasSelected,
  start: '2026-10-01T09:00:00Z',
  end: '2026-10-01T10:00:00Z',
});

const offer = (options: ReturnType<typeof opt>[] | null | undefined): PublicInterviewSlotOfferModel => ({
  companyName: 'Acme',
  jobTitle: 'Engineer',
  expiresAt: '2026-10-10T00:00:00Z',
  status: InterviewSlotOfferStatusConstants.Open,
  options,
});

const confirmation: PublicInterviewConfirmationModel = {
  scheduledStart: '2026-10-01T09:00:00Z',
  scheduledEnd: '2026-10-01T10:00:00Z',
  location: 'Zoom',
};

describe('SchedulingComponent', () => {
  const get = vi.fn<(p: unknown) => Observable<PublicInterviewSlotOfferModel>>();
  const select = vi.fn<(p: unknown) => Observable<PublicInterviewConfirmationModel>>();

  let fixture: ComponentFixture<SchedulingComponent>;

  function create(): SchedulingComponent {
    TestBed.configureTestingModule({
      imports: [SchedulingComponent],
      providers: [
        provideRouter([]),
        {
          provide: ActivatedRoute,
          useValue: { snapshot: { paramMap: convertToParamMap({ tenantSlug: 'acme', token: 'tok' }) } },
        },
        {
          provide: PublicSchedulingService,
          useValue: {
            apiV1PublicTenantSlugSchedulingTokenGet: get,
            apiV1PublicTenantSlugSchedulingTokenSelectPost: select,
          },
        },
      ],
    });
    fixture = TestBed.createComponent(SchedulingComponent);
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  beforeEach(() => {
    get.mockReset().mockReturnValue(of(offer([opt('a'), opt('b')])));
    select.mockReset();
  });

  describe('load', () => {
    it('shows a busy skeleton (and no invalid state) while loading', () => {
      get.mockReturnValue(NEVER);
      const c = create();
      const el = fixture.nativeElement as HTMLElement;
      expect(c.loading()).toBe(true);
      expect(el.querySelector('[aria-busy="true"] app-skeleton')).not.toBeNull();
      expect(el.textContent).not.toContain('Link No Longer Valid');
    });

    it('loads the offer with the route params and pre-selects the first option', () => {
      const c = create();
      expect(get).toHaveBeenCalledWith({ tenantSlug: 'acme', token: 'tok' });
      expect(c.offer()?.companyName).toBe('Acme');
      expect(c.loading()).toBe(false);
      expect(c.selectedOptionId()).toBe('a');
    });

    it('pre-selects the first option not already selected', () => {
      get.mockReturnValue(of(offer([opt('a', true), opt('b')])));
      expect(create().selectedOptionId()).toBe('b');
    });

    it('falls back to the first option when all were selected', () => {
      get.mockReturnValue(of(offer([opt('a', true), opt('b', true)])));
      expect(create().selectedOptionId()).toBe('a');
    });

    it.each([null, undefined, []])('selects nothing when options are %j', (options) => {
      get.mockReturnValue(of(offer(options)));
      expect(create().selectedOptionId()).toBeNull();
    });

    it('marks the page invalid on load error', () => {
      get.mockReturnValue(throwError(() => ({ status: 404 })));
      const c = create();
      expect(c.invalid()).toBe(true);
      expect(c.loading()).toBe(false);
      expect(c.offer()).toBeNull();
    });
  });

  it('selectOption changes the selection and clears the error', () => {
    const c = create();
    c.error.set('old');
    c.selectOption('b');
    expect(c.selectedOptionId()).toBe('b');
    expect(c.error()).toBeNull();
  });

  describe('onConfirm', () => {
    it('requires a selected option and makes no API call without one', () => {
      get.mockReturnValue(of(offer([])));
      const c = create();
      c.onConfirm();
      expect(c.error()).toBe('Please select an available interview time.');
      expect(select).not.toHaveBeenCalled();
    });

    it('posts the selected option and stores the confirmation', () => {
      select.mockReturnValue(of(confirmation));
      const c = create();
      c.selectOption('b');
      c.onConfirm();
      expect(select).toHaveBeenCalledWith({
        tenantSlug: 'acme',
        token: 'tok',
        body: { interviewSlotOptionId: 'b' },
      });
      expect(c.confirmation()).toBe(confirmation);
      expect(c.submitting()).toBe(false);
      expect(c.error()).toBeNull();
    });

    it.each([404, 410])('treats HTTP %i as an invalid link', (status) => {
      select.mockReturnValue(throwError(() => ({ status })));
      const c = create();
      c.onConfirm();
      expect(c.invalid()).toBe(true);
      expect(c.submitting()).toBe(false);
      expect(c.confirmation()).toBeNull();
    });

    it('surfaces the server message on other errors', () => {
      select.mockReturnValue(throwError(() => ({ status: 409, error: { message: 'Slot taken' } })));
      const c = create();
      c.onConfirm();
      expect(c.error()).toBe('Slot taken');
      expect(c.invalid()).toBe(false);
    });

    it('falls back to a generic message when the error has no message', () => {
      select.mockReturnValue(throwError(() => ({ status: 500 })));
      const c = create();
      c.onConfirm();
      expect(c.error()).toBe(
        'Failed to confirm selected slot. The slot may have just been claimed or expired.',
      );
      expect(c.submitting()).toBe(false);
    });
  });
});
