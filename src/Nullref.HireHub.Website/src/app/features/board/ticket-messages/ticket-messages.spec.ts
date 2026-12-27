import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { NEVER, Subject, of, throwError } from 'rxjs';
import { ConversationListModel } from '../../../api/models/conversation-list-model';
import { ConversationModel } from '../../../api/models/conversation-model';
import { MessageService } from '../../../api/services/message.service';
import { ToastService } from '../../../shared/notifications/toast.service';
import { TicketMessagesComponent } from './ticket-messages';

const existing: ConversationListModel = {
  conversationId: 'c1',
  subject: 'Engineer',
  isArchived: false,
  lastMessagePreview: 'Can you do Tuesday?',
  lastMessageTimestamp: '2026-09-29T10:00:00Z',
  unreadCount: 2,
  participants: [],
};

describe('TicketMessagesComponent', () => {
  const list = vi.fn();
  const create = vi.fn();
  const toast = { success: vi.fn(), error: vi.fn() };

  function setup(inputs: { canStart?: boolean; candidateEmail?: string | null | undefined; ticketId?: string } = {}) {
    TestBed.configureTestingModule({
      imports: [TicketMessagesComponent],
      providers: [
        provideRouter([]),
        { provide: MessageService, useValue: { apiV1MessagesConversationsGet: list, apiV1MessagesConversationsPost: create } },
        { provide: ToastService, useValue: toast },
      ],
    });
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    const fixture = TestBed.createComponent(TicketMessagesComponent);
    fixture.componentRef.setInput('ticketId', inputs.ticketId ?? 't1');
    fixture.componentRef.setInput('canStart', inputs.canStart ?? true);
    fixture.componentRef.setInput('candidateEmail', 'candidateEmail' in inputs ? inputs.candidateEmail : 'cara@example.com');
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    const type = (text: string) => {
      const ta = el.querySelector<HTMLTextAreaElement>('textarea')!;
      ta.value = text;
      ta.dispatchEvent(new Event('input'));
      fixture.detectChanges();
    };
    return { fixture, el, c: fixture.componentInstance, navigate, type };
  }

  beforeEach(() => {
    list.mockReset().mockReturnValue(of({ items: [] }));
    create.mockReset();
    toast.success.mockReset();
    toast.error.mockReset();
  });

  it('looks up the conversation for this ticket, archived ones included', () => {
    setup({ ticketId: 't42' });
    expect(list).toHaveBeenCalledWith({ ticketId: 't42', includeArchived: true });
  });

  it('shows a loading skeleton while the lookup is pending', () => {
    list.mockReturnValue(NEVER);
    const { el } = setup();
    expect(el.querySelector('[aria-busy="true"]')).not.toBeNull();
  });

  it('links to the existing conversation with its preview and unread count', () => {
    list.mockReturnValue(of({ items: [existing] }));
    const { el } = setup();
    expect(el.querySelector('.ticket-messages__open')?.getAttribute('href')).toBe('/messages/c1');
    expect(el.querySelector('.ticket-messages__preview')?.textContent).toContain('Can you do Tuesday?');
    expect(el.querySelector('.badge')?.textContent).toContain('2 unread');
    expect(el.querySelector('textarea')).toBeNull();
  });

  it('shows the first-message composer when there is no conversation yet', () => {
    const { el } = setup();
    expect(el.querySelector('textarea')).not.toBeNull();
    expect(el.querySelector('.ticket-messages__count')?.textContent?.trim()).toBe('0/3000 characters');
  });

  it('without EditCandidates it cannot start a conversation', () => {
    const { el, c } = setup({ canStart: false });
    expect(el.textContent).toContain('You can read messages but not start a conversation');
    expect(el.querySelector('textarea')).toBeNull();
    c.draft.set('hello');
    c.submit();
    expect(create).not.toHaveBeenCalled();
  });

  it('explains when the candidate has no email, and waits while the candidate is loading', () => {
    const none = setup({ candidateEmail: null });
    expect(none.el.textContent).toContain("has no email address");
    expect(none.el.querySelector('textarea')).toBeNull();
    TestBed.resetTestingModule();
    const loading = setup({ candidateEmail: undefined });
    expect(loading.el.querySelector('[aria-busy="true"]')).not.toBeNull();
    expect(loading.el.querySelector('textarea')).toBeNull();
  });

  it('offers a retry when the lookup fails', () => {
    list.mockReturnValueOnce(throwError(() => new Error('down')));
    const { fixture, el, c } = setup();
    expect(el.querySelector('[role="alert"]')?.textContent).toContain("couldn't load the conversation");
    list.mockReturnValue(of({ items: [existing] }));
    c.load();
    fixture.detectChanges();
    expect(el.querySelector('.ticket-messages__open')).not.toBeNull();
  });

  it('starts the conversation with the ticket id and trimmed body, then opens it in the inbox', () => {
    create.mockReturnValue(of({ conversationId: 'c7' } as ConversationModel));
    const { c, navigate, type } = setup();
    type('  Hello Cara  ');
    c.submit();
    expect(create).toHaveBeenCalledWith({ body: { ticketId: 't1', body: 'Hello Cara' } });
    expect(toast.success).toHaveBeenCalled();
    expect(navigate).toHaveBeenCalledWith(['/messages', 'c7']);
  });

  it('blocks a double submit while the request is in flight', () => {
    const pending = new Subject<ConversationModel>();
    create.mockReturnValue(pending);
    const { c, el, fixture, type } = setup();
    type('Hello');
    c.submit();
    c.submit();
    fixture.detectChanges();
    expect(create).toHaveBeenCalledTimes(1);
    expect(el.querySelector<HTMLButtonElement>('form button[type="submit"]')!.disabled).toBe(true);
  });

  it('shows the server message and stays on the composer when starting fails', () => {
    create.mockReturnValue(throwError(() => ({ status: 400, error: { message: 'This candidate has no email address.' } })));
    const { c, el, fixture, navigate, type } = setup();
    type('Hello');
    c.submit();
    fixture.detectChanges();
    expect(el.querySelector('form [role="alert"]')?.textContent).toContain('This candidate has no email address.');
    expect(c.saving()).toBe(false);
    expect(navigate).not.toHaveBeenCalled();
    expect(el.querySelector<HTMLTextAreaElement>('textarea')!.value).toBe('Hello');
  });

  it('reloads for a different ticket', () => {
    const { fixture } = setup();
    list.mockClear();
    fixture.componentRef.setInput('ticketId', 't2');
    fixture.detectChanges();
    expect(list).toHaveBeenCalledWith({ ticketId: 't2', includeArchived: true });
  });
});
