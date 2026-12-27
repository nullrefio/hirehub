import { MessagePartyTypeConstants } from '../../../../api/models/message-party-type-constants';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { Observable, Subject, of, throwError } from 'rxjs';
import { ConversationListModel } from '../../../../api/models/conversation-list-model';
import { ConversationModel } from '../../../../api/models/conversation-model';
import { MessageModel } from '../../../../api/models/message-model';
import { ToastService } from '../../../notifications/toast.service';
import { MessagingAdapter } from '../messaging';
import { MessagingInboxComponent } from './messaging-inbox';

const me = { partyId: 'me', partyType: MessagePartyTypeConstants.Staff, displayName: 'Me Recruiter', isSelf: true, isArchived: false };
const them = { partyId: 'them', partyType: MessagePartyTypeConstants.Candidate, displayName: 'Cara Candidate', isSelf: false, isArchived: false };

const row = (id: string, ts: string, over: Partial<ConversationListModel> = {}): ConversationListModel => ({
  conversationId: id,
  subject: `Subject ${id}`,
  isArchived: false,
  lastMessagePreview: `preview ${id}`,
  lastMessageTimestamp: ts,
  unreadCount: 0,
  participants: [me, them],
  ...over,
});

const message = (id: string, over: Partial<MessageModel> = {}): MessageModel => ({
  messageId: id,
  conversationId: 'c1',
  senderPartyId: 'them',
  senderDisplayName: 'Cara Candidate',
  body: `body ${id}`,
  sentTimestamp: '2020-01-05T10:00:00Z',
  isMine: false,
  canDelete: false,
  ...over,
});

const thread = (id: string, messages: MessageModel[] = [message('m1')]): ConversationModel => ({
  conversationId: id,
  subject: `Subject ${id}`,
  isArchived: false,
  lastMessageTimestamp: '2020-01-05T10:00:00Z',
  participants: [me, them],
  messages,
});

describe('MessagingInboxComponent', () => {
  const adapter = {
    list: vi.fn<(includeArchived: boolean) => Observable<ConversationListModel[]>>(),
    get: vi.fn<(id: string) => Observable<ConversationModel>>(),
    send: vi.fn<(id: string, body: string) => Observable<MessageModel>>(),
    markRead: vi.fn<(id: string) => Observable<unknown>>(),
    archive: vi.fn<(id: string, archived: boolean) => Observable<unknown>>(),
  } satisfies MessagingAdapter;
  const toast = { success: vi.fn(), error: vi.fn() };

  const list = [
    row('c1', '2020-01-01T00:00:00Z', { unreadCount: 2 }),
    row('c2', '2020-01-02T00:00:00Z'),
  ];

  function create(conversationId: string | null = null) {
    TestBed.configureTestingModule({
      imports: [MessagingInboxComponent],
      providers: [provideRouter([]), { provide: ToastService, useValue: toast }],
    });
    const fixture = TestBed.createComponent(MessagingInboxComponent);
    fixture.componentRef.setInput('adapter', adapter);
    fixture.componentRef.setInput('basePath', ['/messages']);
    fixture.componentRef.setInput('conversationId', conversationId);
    fixture.componentRef.setInput('emptyTitle', 'Nothing here');
    fixture.componentRef.setInput('emptyBody', 'Start one from a card.');
    const unreadChanged = vi.fn();
    fixture.componentInstance.unreadChanged.subscribe(unreadChanged);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    const setId = (id: string | null) => {
      fixture.componentRef.setInput('conversationId', id);
      fixture.detectChanges();
    };
    return { fixture, el, c: fixture.componentInstance, unreadChanged, setId };
  }

  beforeEach(() => {
    adapter.list.mockReset().mockReturnValue(of(list));
    adapter.get.mockReset().mockImplementation((id) => of(thread(id)));
    adapter.send.mockReset();
    adapter.markRead.mockReset().mockReturnValue(of({}));
    adapter.archive.mockReset().mockReturnValue(of({}));
    toast.success.mockReset();
    toast.error.mockReset();
  });

  it('loads the list on init and renders the count, rows and the select-a-conversation placeholder', () => {
    const { el } = create();
    expect(adapter.list).toHaveBeenCalledWith(false);
    expect(el.querySelector('.msg-split__count')?.textContent?.trim()).toBe('2');
    expect(el.querySelectorAll('.msg-conv')).toHaveLength(2);
    expect(el.textContent).toContain('Select a conversation');
    expect(el.querySelector('.msg-split--thread-open')).toBeNull();
    expect(adapter.get).not.toHaveBeenCalled();
  });

  it('shows the empty state (no split view) for an inbox with no conversations and no selection', () => {
    adapter.list.mockReturnValue(of([]));
    const { el } = create();
    expect(el.querySelector('.msg-split')).toBeNull();
    expect(el.textContent).toContain('Nothing here');
    expect(el.textContent).toContain('Start one from a card.');
  });

  it('shows a retry card when the list fails, and reloads on retry', () => {
    adapter.list.mockReturnValueOnce(throwError(() => new Error('boom')));
    const { fixture, el, c } = create();
    expect(el.querySelector('[role="alert"]')?.textContent).toContain('Loading your messages failed.');
    expect(el.querySelector('.msg-split')).toBeNull();
    c.loadList();
    fixture.detectChanges();
    expect(el.querySelectorAll('.msg-conv')).toHaveLength(2);
  });

  it('opens a conversation, marks it read exactly once and clears its unread count', () => {
    const { el, c, unreadChanged } = create('c1');
    expect(adapter.get).toHaveBeenCalledWith('c1');
    expect(adapter.markRead).toHaveBeenCalledTimes(1);
    expect(adapter.markRead).toHaveBeenCalledWith('c1');
    expect(c.conversations()!.find((i) => i.conversationId === 'c1')!.unreadCount).toBe(0);
    expect(unreadChanged).toHaveBeenCalled();
    expect(el.querySelector('.msg-split--thread-open')).not.toBeNull();
    expect(el.querySelectorAll('.msg-row')).toHaveLength(1);
  });

  it('marks read again only when a different conversation is opened', () => {
    const { setId } = create('c1');
    setId('c2');
    expect(adapter.get).toHaveBeenLastCalledWith('c2');
    expect(adapter.markRead).toHaveBeenCalledTimes(2);
    expect(adapter.markRead).toHaveBeenLastCalledWith('c2');
  });

  it('keeps going when marking read fails', () => {
    adapter.markRead.mockReturnValue(throwError(() => new Error('nope')));
    const { c } = create('c1');
    expect(c.conversation()?.conversationId).toBe('c1');
    expect(c.threadError()).toBeNull();
  });

  it('shows a thread error with a way back when the conversation cannot be loaded', () => {
    adapter.get.mockReturnValue(throwError(() => ({ status: 403, error: { message: 'Not yours.' } })));
    const { el } = create('c1');
    expect(el.querySelector('.msg-state__text')?.textContent).toContain('Not yours.');
    expect(adapter.markRead).not.toHaveBeenCalled();
  });

  describe('sending', () => {
    it('appends the message, clears the composer and re-sorts the list', () => {
      const sent = message('m2', { isMine: true, body: 'Hi Cara', sentTimestamp: '2020-01-09T10:00:00Z', senderPartyId: 'me' });
      adapter.send.mockReturnValue(of(sent));
      const { fixture, el, c } = create('c1');
      expect(c.conversations()!.map((i) => i.conversationId)).toEqual(['c1', 'c2']);
      const textarea = el.querySelector<HTMLTextAreaElement>('textarea')!;
      textarea.value = 'Hi Cara';
      textarea.dispatchEvent(new Event('input'));
      fixture.detectChanges();
      el.querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
      fixture.detectChanges();

      expect(adapter.send).toHaveBeenCalledWith('c1', 'Hi Cara');
      expect(c.conversation()!.messages.map((m) => m.messageId)).toEqual(['m1', 'm2']);
      expect(el.querySelectorAll('.msg-row')).toHaveLength(2);
      expect(el.querySelector<HTMLTextAreaElement>('textarea')!.value).toBe('');
      const first = c.conversations()![0];
      expect(first.conversationId).toBe('c1');
      expect(first.lastMessagePreview).toBe('Hi Cara');
      expect(first.unreadCount).toBe(0);
      expect(c.sending()).toBe(false);
    });

    it('re-sorts so the conversation just answered moves to the top', () => {
      adapter.list.mockReturnValue(of([row('c2', '2020-01-02T00:00:00Z'), row('c1', '2020-01-01T00:00:00Z')]));
      adapter.send.mockReturnValue(of(message('m2', { isMine: true, sentTimestamp: '2020-01-09T10:00:00Z' })));
      const { c } = create('c1');
      expect(c.conversations()!.map((i) => i.conversationId)).toEqual(['c2', 'c1']);
      c.onSend('hello');
      expect(c.conversations()!.map((i) => i.conversationId)).toEqual(['c1', 'c2']);
    });

    it('blocks a double submit: one API call while the first is in flight', () => {
      const pending = new Subject<MessageModel>();
      adapter.send.mockReturnValue(pending);
      const { c } = create('c1');
      c.onSend('hello');
      c.onSend('hello');
      expect(adapter.send).toHaveBeenCalledTimes(1);
      expect(c.sending()).toBe(true);
      pending.next(message('m2', { isMine: true }));
      pending.complete();
      expect(c.sending()).toBe(false);
      c.onSend('again');
      expect(adapter.send).toHaveBeenCalledTimes(2);
    });

    it('shows the server error, keeps the draft and re-enables sending on failure', () => {
      adapter.send.mockReturnValue(throwError(() => ({ status: 400, error: { message: 'Message is too long.' } })));
      const { fixture, el, c } = create('c1');
      const textarea = el.querySelector<HTMLTextAreaElement>('textarea')!;
      textarea.value = 'hello';
      textarea.dispatchEvent(new Event('input'));
      fixture.detectChanges();
      c.onSend('hello');
      fixture.detectChanges();
      expect(c.sendError()).toBe('Message is too long.');
      expect(el.querySelector('.msg-composer__error')?.textContent).toContain('Message is too long.');
      expect(el.querySelector<HTMLTextAreaElement>('textarea')!.value).toBe('hello');
      expect(c.sending()).toBe(false);
    });
  });

  describe('archiving', () => {
    it('archives, drops the row from the list and returns to the inbox root', () => {
      const { c, unreadChanged } = create('c1');
      const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
      unreadChanged.mockClear();
      c.onArchive(true);
      expect(adapter.archive).toHaveBeenCalledWith('c1', true);
      expect(c.conversations()!.map((i) => i.conversationId)).toEqual(['c2']);
      expect(navigate).toHaveBeenCalledWith(['/messages']);
      expect(toast.success).toHaveBeenCalledWith('Conversation archived.');
      expect(unreadChanged).toHaveBeenCalled();
    });

    it('keeps the row (flagged) when archived conversations are shown, and can restore it', () => {
      const { c } = create('c1');
      c.toggleArchived();
      expect(adapter.list).toHaveBeenLastCalledWith(true);
      c.onArchive(true);
      expect(c.conversations()!.find((i) => i.conversationId === 'c1')!.isArchived).toBe(true);
      expect(c.conversation()!.participants.find((p) => p.isSelf)!.isArchived).toBe(true);
      c.onArchive(false);
      expect(adapter.archive).toHaveBeenLastCalledWith('c1', false);
      expect(toast.success).toHaveBeenLastCalledWith('Conversation restored.');
    });

    it('toasts the error and leaves the list alone when archiving fails', () => {
      adapter.archive.mockReturnValue(throwError(() => new Error('nope')));
      const { c } = create('c1');
      c.onArchive(true);
      expect(toast.error).toHaveBeenCalled();
      expect(c.conversations()).toHaveLength(2);
      expect(c.archiving()).toBe(false);
    });
  });

  describe('polling', () => {
    beforeEach(() => {
      vi.useFakeTimers();
      vi.spyOn(document, 'visibilityState', 'get').mockReturnValue('visible');
    });
    afterEach(() => {
      vi.useRealTimers();
      vi.restoreAllMocks();
    });

    it('re-fetches the list every 20s while the document is visible', () => {
      create();
      expect(adapter.list).toHaveBeenCalledTimes(1);
      vi.advanceTimersByTime(20_000);
      expect(adapter.list).toHaveBeenCalledTimes(2);
      vi.advanceTimersByTime(20_000);
      expect(adapter.list).toHaveBeenCalledTimes(3);
    });

    it('does not poll while the document is hidden', () => {
      vi.spyOn(document, 'visibilityState', 'get').mockReturnValue('hidden');
      create();
      vi.advanceTimersByTime(60_000);
      expect(adapter.list).toHaveBeenCalledTimes(1);
    });

    it('picks up a new message in the open thread and marks it read', () => {
      const { c } = create('c1');
      expect(adapter.markRead).toHaveBeenCalledTimes(1);
      adapter.get.mockReturnValue(of(thread('c1', [message('m1'), message('m2')])));
      vi.advanceTimersByTime(20_000);
      expect(c.conversation()!.messages.map((m) => m.messageId)).toEqual(['m1', 'm2']);
      expect(adapter.markRead).toHaveBeenCalledTimes(2);
    });

    it('leaves the thread untouched when nothing changed, and never shows the open thread as unread', () => {
      adapter.list.mockReturnValue(of([row('c1', '2020-01-01T00:00:00Z', { unreadCount: 5 })]));
      const { c } = create('c1');
      const before = c.conversation();
      vi.advanceTimersByTime(20_000);
      expect(c.conversation()).toBe(before);
      expect(adapter.markRead).toHaveBeenCalledTimes(1);
      expect(c.conversations()![0].unreadCount).toBe(0);
    });

    it('stops polling when destroyed', () => {
      const { fixture } = create();
      fixture.destroy();
      vi.advanceTimersByTime(60_000);
      expect(adapter.list).toHaveBeenCalledTimes(1);
    });
  });
});
