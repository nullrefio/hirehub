import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap, provideRouter } from '@angular/router';
import { Observable, of, throwError } from 'rxjs';
import { CandidateApplicationModel } from '../../../api/models/candidate-application-model';
import { CandidateApplicationModelListItemsModel } from '../../../api/models/candidate-application-model-list-items-model';
import { CandidateHubMeModel } from '../../../api/models/candidate-hub-me-model';
import { CandidatePendingActionKindConstants } from '../../../api/models/candidate-pending-action-kind-constants';
import { StageKindConstants } from '../../../api/models/stage-kind-constants';
import { CandidateHubService } from '../../../api/services/candidate-hub.service';
import { CandidateMessageService } from '../../../api/services/candidate-message.service';
import { CandidateSessionService } from '../../../core/candidate/candidate-session.service';
import { CandidateApplicationsComponent } from './applications';

const me: CandidateHubMeModel = {
  firstName: 'Jo',
  email: 'jo@example.com',
  companyName: 'Acme',
  companyLogoUrl: null,
  companyPrimaryColorHex: null,
  tenantSlug: 'acme',
};

const app = (over: Partial<CandidateApplicationModel> = {}): CandidateApplicationModel => ({
  jobTitle: 'Engineer',
  appliedAt: '2026-09-01T10:00:00Z',
  stageLabel: 'Interviewing',
  ticketId: 'ticket-1',
  stageKind: StageKindConstants.Active,
  enteredStageAt: '2026-09-10T10:00:00Z',
  contactName: null,
  contactEmail: null,
  outcomeReasonName: null,
  pendingActions: [],
  ...over,
});

describe('CandidateApplicationsComponent', () => {
  const getMe = vi.fn<() => Observable<CandidateHubMeModel>>();
  const getApps = vi.fn<() => Observable<CandidateApplicationModelListItemsModel>>();
  const getUnread = vi.fn<() => Observable<{ count: number }>>();

  function create(before?: () => void) {
    TestBed.configureTestingModule({
      imports: [CandidateApplicationsComponent],
      providers: [
        provideRouter([]),
        {
          provide: ActivatedRoute,
          useValue: { snapshot: { paramMap: convertToParamMap({ tenantSlug: 'acme' }) } },
        },
        {
          provide: CandidateHubService,
          useValue: { apiV1CandidateMeGet: getMe, apiV1CandidateApplicationsGet: getApps },
        },
        { provide: CandidateMessageService, useValue: { apiV1CandidateMessagesUnreadCountGet: getUnread } },
      ],
    });
    before?.();
    const fixture = TestBed.createComponent(CandidateApplicationsComponent);
    fixture.detectChanges();
    return fixture;
  }

  const el = (f: { nativeElement: unknown }) => f.nativeElement as HTMLElement;

  beforeEach(() => {
    sessionStorage.clear();
    getMe.mockReset().mockReturnValue(of(me));
    getApps.mockReset();
    getUnread.mockReset().mockReturnValue(of({ count: 0 }));
  });
  afterEach(() => sessionStorage.clear());

  it('renders the header, application details and contact/outcome only when present', () => {
    getApps.mockReturnValue(
      of({
        items: [
        app({
          contactName: 'Rita Recruiter',
          contactEmail: 'rita@acme.example',
          outcomeReasonName: 'Position filled',
          stageKind: StageKindConstants.Rejected,
          stageLabel: 'Not moving forward',
        }),
        app({ jobTitle: 'Designer' }),
        ],
      }),
    );
    const fixture = create();
    const text = el(fixture).textContent ?? '';
    expect(text).toContain('Acme');
    expect(text).toContain('Hi Jo');
    expect(text).toContain('Engineer');
    expect(text).toContain('Applied Sep 1, 2026');
    expect(text).toContain('In this stage since Sep 10, 2026');
    expect(text).toContain('Rita Recruiter');
    expect(text).toContain('Position filled');
    expect(el(fixture).querySelectorAll('.hub-app__contact')).toHaveLength(1);
    expect(el(fixture).querySelectorAll('.hub-app__outcome')).toHaveLength(1);
    expect(el(fixture).querySelector('.hub-badge--rejected')).not.toBeNull();
    expect(el(fixture).querySelector('.hub-badge--active')).not.toBeNull();
  });

  it('renders pending actions as links to the existing scheduling and offer pages', () => {
    getApps.mockReturnValue(
      of({
        items: [
        app({
          pendingActions: [
            { kind: CandidatePendingActionKindConstants.ScheduleInterview, token: 'slot-tok', expiresAt: '2026-10-01T00:00:00Z' },
            { kind: CandidatePendingActionKindConstants.RespondToOffer, token: 'offer-tok' },
          ],
        }),
        ],
      }),
    );
    const fixture = create();
    const links = Array.from(el(fixture).querySelectorAll<HTMLAnchorElement>('.hub-app__action'));
    expect(links.map((a) => a.textContent?.trim())).toEqual([
      'Pick an interview time',
      'Review your offer',
    ]);
    expect(links.map((a) => a.getAttribute('href'))).toEqual([
      '/scheduling/acme/slot-tok',
      '/offers/acme/offer-tok',
    ]);
  });

  it('shows the empty state', () => {
    getApps.mockReturnValue(of({ items: [] }));
    const fixture = create();
    expect(el(fixture).textContent).toContain("We don't see any applications for this email");
  });

  it('shows an error state with retry, and reloads on retry', () => {
    getApps.mockReturnValueOnce(throwError(() => new Error('boom')));
    const fixture = create();
    expect(fixture.componentInstance.failed()).toBe(true);
    expect(el(fixture).textContent).toContain("We couldn't load your applications");

    getApps.mockReturnValue(of({ items: [app()] }));
    fixture.componentInstance.load();
    fixture.detectChanges();
    expect(fixture.componentInstance.failed()).toBe(false);
    expect(el(fixture).textContent).toContain('Engineer');
  });

  it('shows a loading skeleton while requests are pending', () => {
    getApps.mockReturnValue(new Observable<CandidateApplicationModelListItemsModel>(() => undefined));
    const fixture = create();
    expect(el(fixture).querySelector('[aria-busy="true"]')).not.toBeNull();
  });

  it('links each application to the "Message the recruiter" page for its ticket', () => {
    getApps.mockReturnValue(of({ items: [app({ ticketId: 'ticket-9' }), app({ jobTitle: 'Designer', ticketId: 'ticket-10' })] }));
    const fixture = create();
    const links = Array.from(el(fixture).querySelectorAll<HTMLAnchorElement>('.hub-app__message'));
    expect(links.map((a) => a.textContent?.trim())).toEqual(['Message the recruiter', 'Message the recruiter']);
    expect(links.map((a) => a.getAttribute('href'))).toEqual([
      '/careers/acme/my/messages/new?ticketId=ticket-9',
      '/careers/acme/my/messages/new?ticketId=ticket-10',
    ]);
  });

  it('shows a Messages link with the unread badge, and none when nothing is unread', () => {
    getApps.mockReturnValue(of({ items: [app()] }));
    getUnread.mockReturnValue(of({ count: 3 }));
    let fixture = create();
    const link = el(fixture).querySelector<HTMLAnchorElement>('.hub-apps__messages')!;
    expect(link.getAttribute('href')).toBe('/careers/acme/my/messages');
    expect(el(fixture).querySelector('.hub-apps__badge')?.textContent?.trim()).toBe('3');
    TestBed.resetTestingModule();
    getUnread.mockReturnValue(of({ count: 0 }));
    fixture = create();
    expect(el(fixture).querySelector('.hub-apps__badge')).toBeNull();
  });

  it('still renders the applications when the unread count fails', () => {
    getApps.mockReturnValue(of({ items: [app()] }));
    getUnread.mockReturnValue(throwError(() => new Error('nope')));
    const fixture = create();
    expect(fixture.componentInstance.failed()).toBe(false);
    expect(el(fixture).textContent).toContain('Engineer');
    expect(el(fixture).querySelector('.hub-apps__badge')).toBeNull();
  });

  it('sign out clears the session and navigates to the sign-in page', () => {
    getApps.mockReturnValue(of({ items: [app()] }));
    let session!: CandidateSessionService;
    let navigate!: ReturnType<typeof vi.spyOn>;
    const fixture = create(() => {
      session = TestBed.inject(CandidateSessionService);
      session.start({
        accessToken: 't',
        expiresAtUtc: new Date(Date.now() + 3600_000).toISOString(),
        tenantSlug: 'acme',
      });
      navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    });
    const btn = Array.from(el(fixture).querySelectorAll('button')).find((b) =>
      b.textContent?.includes('Sign out'),
    )!;
    btn.click();
    expect(session.isSignedIn('acme')).toBe(false);
    expect(navigate).toHaveBeenCalledWith(['/careers', 'acme', 'my']);
  });
});
