import { MessagePartyTypeConstants } from '../../../../api/models/message-party-type-constants';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { ConversationListModel } from '../../../../api/models/conversation-list-model';
import { ConversationListComponent } from './conversation-list';

const row = (over: Partial<ConversationListModel> = {}): ConversationListModel => ({
  conversationId: 'c1',
  subject: 'Senior Engineer',
  isArchived: false,
  lastMessagePreview: 'See you Tuesday',
  lastMessageTimestamp: '2020-01-05T10:00:00Z',
  unreadCount: 0,
  participants: [
    { partyId: 'me', partyType: MessagePartyTypeConstants.Staff, displayName: 'Me Recruiter', isSelf: true, isArchived: false },
    { partyId: 'them', partyType: MessagePartyTypeConstants.Candidate, displayName: 'Cara Candidate', isSelf: false, isArchived: false, candidateId: 'cand-1' },
  ],
  ...over,
});

describe('ConversationListComponent', () => {
  function create(items: ConversationListModel[], selectedId: string | null = null, peerLink: unknown = null) {
    TestBed.configureTestingModule({ imports: [ConversationListComponent], providers: [provideRouter([])] });
    const fixture = TestBed.createComponent(ConversationListComponent);
    fixture.componentRef.setInput('conversations', items);
    fixture.componentRef.setInput('selectedId', selectedId);
    fixture.componentRef.setInput('basePath', ['/messages']);
    fixture.componentRef.setInput('peerLink', peerLink);
    fixture.detectChanges();
    return { fixture, el: fixture.nativeElement as HTMLElement };
  }

  it('renders the peer name, initial, italic subject and preview, each row linking to the thread', () => {
    const { el } = create([row()]);
    expect(el.querySelector('.msg-avatar')?.textContent?.trim()).toBe('C');
    expect(el.querySelector('.msg-conv__title')?.textContent?.trim()).toBe('Cara Candidate');
    expect(el.querySelector('.msg-conv__subject')?.textContent?.trim()).toBe('Senior Engineer');
    expect(el.querySelector('.msg-conv__preview')?.textContent?.trim()).toBe('See you Tuesday');
    expect(el.querySelector('.msg-conv__main')?.getAttribute('href')).toBe('/messages/c1');
    expect(el.querySelector('.msg-conv__time')?.textContent?.trim()).toBe('Jan 5');
  });

  it('marks unread rows: bold preview and a count pill', () => {
    const { el } = create([row({ unreadCount: 3 }), row({ conversationId: 'c2', unreadCount: 0 })]);
    const rows = el.querySelectorAll('.msg-conv');
    expect(rows[0].querySelector('.msg-conv__preview--unread')).not.toBeNull();
    expect(rows[0].querySelector('.msg-unread')?.textContent?.trim()).toBe('3');
    expect(rows[1].querySelector('.msg-conv__preview--unread')).toBeNull();
    expect(rows[1].querySelector('.msg-unread')).toBeNull();
  });

  it('highlights the selected row and shows a placeholder for an empty thread', () => {
    const { el } = create([row({ lastMessagePreview: null, subject: '' }), row({ conversationId: 'c2' })], 'c2');
    const rows = el.querySelectorAll('.msg-conv');
    expect(rows[0].classList.contains('msg-conv--active')).toBe(false);
    expect(rows[1].classList.contains('msg-conv--active')).toBe(true);
    expect(rows[1].querySelector('a.msg-conv__main')?.getAttribute('aria-current')).toBe('true');
    expect(rows[0].textContent).toContain('No messages yet');
    expect(rows[0].querySelector('.msg-conv__subject')).toBeNull();
  });

  it('adds a profile link on the avatar only when peerLink yields a route', () => {
    const withLink = create([row()], null, (p: { candidateId?: string | null }) => (p.candidateId ? ['/candidates', p.candidateId] : null));
    const link = withLink.el.querySelector<HTMLAnchorElement>('.msg-conv__profile')!;
    expect(link.getAttribute('href')).toBe('/candidates/cand-1');
    expect(link.target).toBe('_blank');
    TestBed.resetTestingModule();
    const without = create([row()]);
    expect(without.el.querySelector('.msg-conv__profile')).toBeNull();
  });
});
