import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { NEVER, Observable, of, throwError } from 'rxjs';
import { OfferStatusConstants } from '../../api/models/offer-status-constants';
import { PublicOfferModel } from '../../api/models/public-offer-model';
import { OfferDeclineReasonModelListItemsModel } from '../../api/models/offer-decline-reason-model-list-items-model';
import { PublicOfferDeclineReasonService } from '../../api/services/public-offer-decline-reason.service';
import { PublicOfferService } from '../../api/services/public-offer.service';
import { OfferAcceptanceComponent } from './offer-acceptance';

const offer = (status: OfferStatusConstants): PublicOfferModel => ({
  renderedBody: '<p>Body</p>',
  renderedSubject: 'Your offer',
  status,
});

describe('OfferAcceptanceComponent', () => {
  const get = vi.fn<(p: unknown) => Observable<PublicOfferModel>>();
  const accept = vi.fn<(p: unknown) => Observable<PublicOfferModel>>();
  const decline = vi.fn<(p: unknown) => Observable<PublicOfferModel>>();

  const reasons = vi.fn<(p: unknown) => Observable<OfferDeclineReasonModelListItemsModel>>();

  let fixture: ComponentFixture<OfferAcceptanceComponent>;

  function create(): OfferAcceptanceComponent {
    TestBed.configureTestingModule({
      imports: [OfferAcceptanceComponent],
      providers: [
        provideRouter([]),
        {
          provide: ActivatedRoute,
          useValue: { snapshot: { paramMap: convertToParamMap({ tenantSlug: 'acme', token: 'tok' }) } },
        },
        {
          provide: PublicOfferService,
          useValue: {
            apiV1PublicTenantSlugOffersTokenGet: get,
            apiV1PublicTenantSlugOffersTokenAcceptPost: accept,
            apiV1PublicTenantSlugOffersTokenDeclinePost: decline,
          },
        },
        {
          provide: PublicOfferDeclineReasonService,
          useValue: { apiV1PublicTenantSlugOfferDeclineReasonsGet: reasons },
        },
      ],
    });
    fixture = TestBed.createComponent(OfferAcceptanceComponent);
    fixture.detectChanges();
    return fixture.componentInstance;
  }

  beforeEach(() => {
    get.mockReset().mockReturnValue(of(offer(OfferStatusConstants.Extended)));
    accept.mockReset();
    decline.mockReset();
    reasons.mockReset().mockReturnValue(of({ items: [] }));
  });

  describe('initial load', () => {
    it('shows a busy skeleton (and no invalid state) while the offer loads', () => {
      get.mockReturnValue(NEVER);
      const c = create();
      const el = fixture.nativeElement as HTMLElement;
      expect(c.loading()).toBe(true);
      expect(el.querySelector('[aria-busy="true"] app-skeleton')).not.toBeNull();
      expect(el.textContent).not.toContain('Offer Link Not Found');
    });

    it('loads the offer using the route params', () => {
      const c = create();
      expect(get).toHaveBeenCalledWith({ tenantSlug: 'acme', token: 'tok' });
      expect(c.offer()?.renderedSubject).toBe('Your offer');
      expect(c.loading()).toBe(false);
      expect(c.invalid()).toBe(false);
      expect(c.actionStep()).toBe('review');
      expect(c.isExtended).toBe(true);
    });

    it('marks the page invalid when loading fails', () => {
      get.mockReturnValue(throwError(() => ({ status: 404 })));
      const c = create();
      expect(c.invalid()).toBe(true);
      expect(c.loading()).toBe(false);
      expect(c.offer()).toBeNull();
      expect(c.isExtended).toBe(false);
    });

    it('maps an already-Accepted offer to the accepted step', () => {
      get.mockReturnValue(of(offer(OfferStatusConstants.Accepted)));
      const c = create();
      expect(c.actionStep()).toBe('accepted');
      expect(c.isExtended).toBe(false);
    });

    it('maps an already-Declined offer to the declined step', () => {
      get.mockReturnValue(of(offer(OfferStatusConstants.Declined)));
      const c = create();
      expect(c.actionStep()).toBe('declined');
    });

    it('stays on review for other statuses', () => {
      get.mockReturnValue(of(offer(OfferStatusConstants.Rescinded)));
      const c = create();
      expect(c.actionStep()).toBe('review');
      expect(c.isExtended).toBe(false);
    });
  });

  describe('dialogs', () => {
    it('opens and cancels the sign dialog, clearing errors', () => {
      const c = create();
      c.error.set('old');
      c.openSignDialog();
      expect(c.actionStep()).toBe('sign');
      expect(c.error()).toBeNull();
      c.error.set('again');
      c.cancelDialog();
      expect(c.actionStep()).toBe('review');
      expect(c.error()).toBeNull();
    });

    it('opens the decline dialog and clears errors', () => {
      const c = create();
      c.error.set('old');
      c.openDeclineDialog();
      expect(c.actionStep()).toBe('decline');
      expect(c.error()).toBeNull();
    });
  });

  describe('confirmAccept', () => {
    it.each(['', '   ', '\t\n'])('rejects blank name %j without calling the API', (name) => {
      const c = create();
      c.signedByName.set(name);
      c.confirmAccept();
      expect(c.error()).toBe('Please type your full legal name to sign and accept.');
      expect(accept).not.toHaveBeenCalled();
      expect(c.submitting()).toBe(false);
    });

    it('posts the trimmed name and moves to accepted on success', () => {
      const accepted = offer(OfferStatusConstants.Accepted);
      accept.mockReturnValue(of(accepted));
      const c = create();
      c.openSignDialog();
      c.signedByName.set('  Jane Doe ');
      c.confirmAccept();
      expect(accept).toHaveBeenCalledWith({
        tenantSlug: 'acme',
        token: 'tok',
        body: { signedByName: 'Jane Doe' },
      });
      expect(c.actionStep()).toBe('accepted');
      expect(c.offer()).toBe(accepted);
      expect(c.submitting()).toBe(false);
      expect(c.error()).toBeNull();
    });

    it.each([404, 410])('treats HTTP %i as an invalid link', (status) => {
      accept.mockReturnValue(throwError(() => ({ status })));
      const c = create();
      c.signedByName.set('Jane');
      c.confirmAccept();
      expect(c.invalid()).toBe(true);
      expect(c.submitting()).toBe(false);
      expect(c.error()).toBeNull();
    });

    it('surfaces the server message on other errors', () => {
      accept.mockReturnValue(throwError(() => ({ status: 400, error: { message: 'Offer expired' } })));
      const c = create();
      c.signedByName.set('Jane');
      c.confirmAccept();
      expect(c.error()).toBe('Offer expired');
      expect(c.invalid()).toBe(false);
      expect(c.submitting()).toBe(false);
    });

    it('falls back to a generic message when the error has no message', () => {
      accept.mockReturnValue(throwError(() => ({ status: 500 })));
      const c = create();
      c.signedByName.set('Jane');
      c.confirmAccept();
      expect(c.error()).toBe(
        'Unable to accept this offer. Please try again or contact the hiring team.',
      );
    });
  });

  describe('confirmDecline', () => {
    it('posts an empty body when no reason is selected and moves to declined on success', () => {
      const declined = offer(OfferStatusConstants.Declined);
      decline.mockReturnValue(of(declined));
      const c = create();
      c.openDeclineDialog();
      c.confirmDecline();
      expect(decline).toHaveBeenCalledWith({ tenantSlug: 'acme', token: 'tok', body: {} });
      expect(c.actionStep()).toBe('declined');
      expect(c.offer()).toBe(declined);
      expect(c.submitting()).toBe(false);
    });

    it('posts the selected reason id', () => {
      decline.mockReturnValue(of(offer(OfferStatusConstants.Declined)));
      reasons.mockReturnValue(of({ items: [{ id: 'r1', name: 'Salary' }] }));
      const c = create();
      c.openDeclineDialog();
      c.selectedDeclineReasonId.set('r1');
      c.confirmDecline();
      expect(decline).toHaveBeenCalledWith({
        tenantSlug: 'acme',
        token: 'tok',
        body: { offerDeclineReasonId: 'r1' },
      });
    });

    it.each([404, 410])('treats HTTP %i as an invalid link', (status) => {
      decline.mockReturnValue(throwError(() => ({ status })));
      const c = create();
      c.confirmDecline();
      expect(c.invalid()).toBe(true);
      expect(c.submitting()).toBe(false);
    });

    it('surfaces the server message on other errors', () => {
      decline.mockReturnValue(throwError(() => ({ status: 400, error: { message: 'Nope' } })));
      const c = create();
      c.confirmDecline();
      expect(c.error()).toBe('Nope');
    });

    it('falls back to a generic message on other errors', () => {
      decline.mockReturnValue(throwError(() => ({ status: 500 })));
      const c = create();
      c.confirmDecline();
      expect(c.error()).toBe('Unable to decline this offer. Please try again.');
      expect(c.invalid()).toBe(false);
    });
  });

  describe('decline reasons', () => {
    it('loads reasons when the decline dialog opens, only once', () => {
      reasons.mockReturnValue(of({ items: [{ id: 'r1', name: 'Salary' }] }));
      const c = create();
      expect(reasons).not.toHaveBeenCalled();
      c.openDeclineDialog();
      expect(reasons).toHaveBeenCalledWith({ tenantSlug: 'acme' });
      expect(c.declineReasons()).toEqual([{ id: 'r1', name: 'Salary' }]);
      c.cancelDialog();
      c.openDeclineDialog();
      expect(reasons).toHaveBeenCalledTimes(1);
    });

    it('keeps an empty list without an error when loading fails, and still declines', () => {
      reasons.mockReturnValue(throwError(() => ({ status: 500 })));
      decline.mockReturnValue(of(offer(OfferStatusConstants.Declined)));
      const c = create();
      c.openDeclineDialog();
      expect(c.declineReasons()).toEqual([]);
      expect(c.error()).toBeNull();
      expect(c.invalid()).toBe(false);
      c.confirmDecline();
      expect(decline).toHaveBeenCalledWith({ tenantSlug: 'acme', token: 'tok', body: {} });
      expect(c.actionStep()).toBe('declined');
    });

    it('renders the select only when reasons exist', () => {
      const c = create();
      c.openDeclineDialog();
      fixture.detectChanges();
      expect(fixture.nativeElement.querySelector('select[name="declineReason"]')).toBeNull();

      c.declineReasons.set([{ id: 'r1', name: 'Salary' }]);
      fixture.detectChanges();
      const select = fixture.nativeElement.querySelector('select[name="declineReason"]');
      expect(select).not.toBeNull();
      expect(select.querySelectorAll('option').length).toBe(2);
    });
  });
});
