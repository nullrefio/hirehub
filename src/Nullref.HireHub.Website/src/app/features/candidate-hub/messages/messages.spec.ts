import { MessagePartyTypeConstants } from '../../../api/models/message-party-type-constants';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap, provideRouter } from '@angular/router';
import { BehaviorSubject, of, throwError } from 'rxjs';
import { CandidateHubMeModel } from '../../../api/models/candidate-hub-me-model';
import { CandidateHubService } from '../../../api/services/candidate-hub.service';
import { CandidateMessageService } from '../../../api/services/candidate-message.service';
import { CandidateSessionService } from '../../../core/candidate/candidate-session.service';
import { CandidateMessagesComponent } from './messages';
import { CandidateMessagingAdapter } from './candidate-messaging.adapter';

const me: CandidateHubMeModel = {
  firstName: 'Jo',
  email: 'jo@example.com',
  companyName: 'Acme',
  companyLogoUrl: null,
  companyPrimaryColorHex: '#336699',
  tenantSlug: 'acme',
};

describe('CandidateMessagesComponent', () => {
  const adapter = { list: vi.fn(), get: vi.fn(), send: vi.fn(), markRead: vi.fn(), archive: vi.fn() };
  const getMe = vi.fn();
  const getUnread = vi.fn();
  let params: BehaviorSubject<ReturnType<typeof convertToParamMap>>;

  function create(conversationId: string | null = null) {
    params = new BehaviorSubject(convertToParamMap({ tenantSlug: 'acme', ...(conversationId ? { conversationId } : {}) }));
    TestBed.configureTestingModule({
      imports: [CandidateMessagesComponent],
      providers: [
        provideRouter([]),
        { provide: ActivatedRoute, useValue: { paramMap: params, snapshot: { paramMap: params.value } } },
        { provide: CandidateMessagingAdapter, useValue: adapter },
        { provide: CandidateHubService, useValue: { apiV1CandidateMeGet: getMe } },
        { provide: CandidateMessageService, useValue: { apiV1CandidateMessagesUnreadCountGet: getUnread } },
      ],
    });
    const fixture = TestBed.createComponent(CandidateMessagesComponent);
    fixture.detectChanges();
    return { fixture, el: fixture.nativeElement as HTMLElement, c: fixture.componentInstance };
  }

  beforeEach(() => {
    sessionStorage.clear();
    adapter.list.mockReset().mockReturnValue(of([]));
    adapter.get.mockReset();
    adapter.markRead.mockReset().mockReturnValue(of({}));
    getMe.mockReset().mockReturnValue(of(me));
    getUnread.mockReset().mockReturnValue(of({ count: 2 }));
  });
  afterEach(() => sessionStorage.clear());

  it('is branded with the tenant colour and shows the header with Applications / Messages links and the unread badge', () => {
    const { el } = create();
    const root = el.querySelector<HTMLElement>('.hub-msgs')!;
    expect(root.style.getPropertyValue('--color-primary')).toBe('#336699');
    expect(el.querySelector('.hub-header__company')?.textContent?.trim()).toBe('Acme');
    const links = Array.from(el.querySelectorAll<HTMLAnchorElement>('.hub-header__link'));
    expect(links.map((a) => a.getAttribute('href'))).toEqual([
      '/careers/acme/my/applications',
      '/careers/acme/my/messages',
    ]);
    expect(el.querySelector('.hub-header__badge')?.textContent?.trim()).toBe('2');
  });

  it('shows the candidate empty state pointing at the applications', () => {
    const { fixture, el } = create();
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    expect(el.textContent).toContain('No conversations yet');
    el.querySelector<HTMLButtonElement>('app-button[messaging-empty-action] button')!.click();
    fixture.detectChanges();
    expect(navigate).toHaveBeenCalledWith(['/careers', 'acme', 'my', 'applications']);
  });

  it('roots the inbox links under careers/:slug/my/messages and reads the conversation id from the route', () => {
    adapter.list.mockReturnValue(
      of([
        {
          conversationId: 'c1',
          subject: 'Engineer',
          isArchived: false,
          lastMessagePreview: 'hi',
          lastMessageTimestamp: '2020-01-01T00:00:00Z',
          unreadCount: 0,
          participants: [
            { partyId: 'me', partyType: MessagePartyTypeConstants.Candidate, displayName: 'Jo', isSelf: true, isArchived: false },
            { partyId: 'rita', partyType: MessagePartyTypeConstants.Staff, displayName: 'Rita Recruiter', isSelf: false, isArchived: false },
          ],
        },
      ]),
    );
    adapter.get.mockReturnValue(of({ conversationId: 'c1', subject: 'Engineer', isArchived: false, lastMessageTimestamp: '2020-01-01T00:00:00Z', participants: [], messages: [] }));
    const { el, c } = create('c1');
    expect(c.conversationId()).toBe('c1');
    expect(el.querySelector('.msg-conv__main')?.getAttribute('href')).toBe('/careers/acme/my/messages/c1');
    expect(el.querySelector('.msg-conv__profile')).toBeNull();
  });

  it('refreshes the unread badge after a conversation is marked read, and survives a failing count', () => {
    adapter.list.mockReturnValue(of([]));
    const { c } = create();
    getUnread.mockReturnValue(of({ count: 0 }));
    c.refreshUnread();
    expect(c.unread()).toBe(0);
    getUnread.mockReturnValue(throwError(() => new Error('down')));
    c.refreshUnread();
    expect(c.unread()).toBe(0);
  });

  it('still renders without branding when the profile call fails', () => {
    getMe.mockReturnValue(throwError(() => new Error('down')));
    const { el } = create();
    expect(el.querySelector('app-messaging-inbox')).not.toBeNull();
    expect(el.querySelector('.hub-header__company')).toBeNull();
  });

  it('signs out from the header and returns to the tenant sign-in', () => {
    const { el } = create();
    const session = TestBed.inject(CandidateSessionService);
    session.start({ accessToken: 't', expiresAtUtc: new Date(Date.now() + 3600_000).toISOString(), tenantSlug: 'acme' });
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    Array.from(el.querySelectorAll<HTMLButtonElement>('.hub-header button'))
      .find((b) => b.textContent?.includes('Sign out'))!
      .click();
    expect(session.isSignedIn('acme')).toBe(false);
    expect(navigate).toHaveBeenCalledWith(['/careers', 'acme', 'my']);
  });
});
