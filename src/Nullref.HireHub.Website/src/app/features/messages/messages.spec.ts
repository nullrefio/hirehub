import { MessagePartyTypeConstants } from '../../api/models/message-party-type-constants';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap, provideRouter } from '@angular/router';
import { BehaviorSubject, of } from 'rxjs';
import { ConversationListModel } from '../../api/models/conversation-list-model';
import { MessageUnreadService } from './message-unread.service';
import { MessagesComponent } from './messages';
import { StaffMessagingAdapter } from './staff-messaging.adapter';

const row = (id: string): ConversationListModel => ({
  conversationId: id,
  subject: 'Engineer',
  isArchived: false,
  lastMessagePreview: 'hi',
  lastMessageTimestamp: '2020-01-01T00:00:00Z',
  unreadCount: 0,
  participants: [
    { partyId: 'me', partyType: MessagePartyTypeConstants.Staff, displayName: 'Me', isSelf: true, isArchived: false },
    { partyId: 'them', partyType: MessagePartyTypeConstants.Candidate, displayName: 'Cara Candidate', isSelf: false, isArchived: false, candidateId: 'cand-1' },
  ],
});

describe('MessagesComponent (recruiter inbox)', () => {
  const adapter = {
    list: vi.fn(),
    get: vi.fn(),
    send: vi.fn(),
    markRead: vi.fn(),
    archive: vi.fn(),
  };
  const unread = { refresh: vi.fn() };
  let params: BehaviorSubject<ReturnType<typeof convertToParamMap>>;

  function create(conversationId: string | null = null) {
    params = new BehaviorSubject(convertToParamMap(conversationId ? { conversationId } : {}));
    TestBed.configureTestingModule({
      imports: [MessagesComponent],
      providers: [
        provideRouter([]),
        { provide: ActivatedRoute, useValue: { paramMap: params, snapshot: { paramMap: params.value } } },
        { provide: StaffMessagingAdapter, useValue: adapter },
        { provide: MessageUnreadService, useValue: unread },
      ],
    });
    const fixture = TestBed.createComponent(MessagesComponent);
    fixture.detectChanges();
    return { fixture, el: fixture.nativeElement as HTMLElement, c: fixture.componentInstance };
  }

  beforeEach(() => {
    adapter.list.mockReset().mockReturnValue(of([row('c1')]));
    adapter.get.mockReset().mockReturnValue(of({ ...row('c1'), ticketId: 't1', messages: [] }));
    adapter.markRead.mockReset().mockReturnValue(of({}));
    unread.refresh.mockReset();
  });

  it('renders the page header inside the shared .page wrapper with the inbox', () => {
    const { el } = create();
    expect(el.querySelector('.page .page-header h1')?.textContent?.trim()).toBe('Messages');
    expect(el.querySelector('app-messaging-inbox')).not.toBeNull();
    expect(el.querySelectorAll('.msg-conv')).toHaveLength(1);
    expect(el.querySelector('.msg-conv__main')?.getAttribute('href')).toBe('/messages/c1');
  });

  it('opens the conversation from the route parameter and follows parameter changes without rebuilding', () => {
    const { fixture, c } = create('c1');
    expect(c.conversationId()).toBe('c1');
    expect(adapter.get).toHaveBeenCalledWith('c1');
    params.next(convertToParamMap({ conversationId: 'c2' }));
    fixture.detectChanges();
    expect(c.conversationId()).toBe('c2');
    expect(adapter.get).toHaveBeenLastCalledWith('c2');
  });

  it('links the peer to the candidate profile and the thread to the board card', () => {
    const { el, c } = create('c1');
    expect(el.querySelector('.msg-conv__profile')?.getAttribute('href')).toBe('/candidates/cand-1');
    expect(el.querySelector('.msg-head__action')?.getAttribute('href')).toBe('/tickets/t1');
    expect(c.peerLink({ partyId: 'x', partyType: MessagePartyTypeConstants.Candidate, displayName: 'X', isSelf: false, isArchived: false })).toBeNull();
  });

  it('refreshes the sidebar unread badge after a conversation is marked read', () => {
    create('c1');
    expect(adapter.markRead).toHaveBeenCalledWith('c1');
    expect(unread.refresh).toHaveBeenCalled();
  });

  it('empty inbox points at the board', () => {
    adapter.list.mockReturnValue(of([]));
    const { fixture, el } = create();
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    expect(el.textContent).toContain('No conversations yet');
    el.querySelector<HTMLButtonElement>('app-button[messaging-empty-action] button')!.click();
    fixture.detectChanges();
    expect(navigate).toHaveBeenCalledWith(['/board']);
  });
});
