import { MessagePartyTypeConstants } from '../../../../api/models/message-party-type-constants';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { ConversationModel } from '../../../../api/models/conversation-model';
import { ConversationThreadComponent } from './conversation-thread';

const conversation = (over: Partial<ConversationModel> = {}): ConversationModel => ({
  conversationId: 'c1',
  subject: 'Senior Engineer',
  jobTitle: 'Senior Engineer',
  isArchived: false,
  ticketId: 't1',
  lastMessageTimestamp: '2020-01-05T10:00:00Z',
  participants: [
    { partyId: 'me', partyType: MessagePartyTypeConstants.Staff, displayName: 'Me Recruiter', isSelf: true, isArchived: false },
    { partyId: 'them', partyType: MessagePartyTypeConstants.Candidate, displayName: 'Cara Candidate', isSelf: false, isArchived: false, candidateId: 'cand-1' },
  ],
  messages: [
    { messageId: 'm1', conversationId: 'c1', senderPartyId: 'them', senderDisplayName: 'Cara Candidate', body: 'Hello\nthere', sentTimestamp: '2020-01-04T10:00:00Z', isMine: false, canDelete: false },
    { messageId: 'm2', conversationId: 'c1', senderPartyId: 'me', senderDisplayName: 'Me Recruiter', body: 'Hi Cara', sentTimestamp: '2020-01-05T10:00:00Z', isMine: true, canDelete: true },
  ],
  ...over,
});

describe('ConversationThreadComponent', () => {
  function create(inputs: Record<string, unknown> = {}) {
    TestBed.configureTestingModule({ imports: [ConversationThreadComponent], providers: [provideRouter([])] });
    const fixture = TestBed.createComponent(ConversationThreadComponent);
    fixture.componentRef.setInput('backLink', ['/messages']);
    fixture.componentRef.setInput('conversation', conversation());
    for (const [k, v] of Object.entries(inputs)) fixture.componentRef.setInput(k, v);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    const textarea = () => el.querySelector<HTMLTextAreaElement>('textarea')!;
    const type = (text: string) => {
      textarea().value = text;
      textarea().dispatchEvent(new Event('input'));
      fixture.detectChanges();
    };
    const sent: string[] = [];
    fixture.componentInstance.sendMessage.subscribe((t) => sent.push(t));
    return { fixture, el, textarea, type, sent };
  }

  it('renders my bubbles on the right and theirs with the sender name, time inside the bubble', () => {
    const { el } = create();
    const rows = el.querySelectorAll('.msg-row');
    expect(rows[0].classList.contains('msg-row--theirs')).toBe(true);
    expect(rows[0].querySelector('.msg-sender')?.textContent?.trim()).toBe('Cara Candidate');
    expect(rows[1].classList.contains('msg-row--mine')).toBe(true);
    expect(rows[1].querySelector('.msg-sender')).toBeNull();
    expect(rows[1].querySelector('.msg-bubble .msg-bubble__time')?.textContent?.trim()).toBe('Jan 5');
    expect(rows[0].querySelector('.msg-bubble__text')?.textContent).toBe('Hello\nthere');
  });

  it('renders the header: name, subject (job title only when different), profile and card links', () => {
    const { fixture, el } = create({
      peerLink: (p: { candidateId?: string | null }) => ['/candidates', p.candidateId],
      ticketLink: (c: ConversationModel) => ['/tickets', c.ticketId],
    });
    expect(el.querySelector('.msg-head__name h2')?.textContent?.trim()).toBe('Cara Candidate');
    expect(el.querySelector('.msg-head__subject')?.textContent?.trim()).toBe('Senior Engineer');
    expect(el.querySelectorAll('.msg-head__text p')).toHaveLength(1);
    expect(el.querySelector('.msg-head__icon-link')?.getAttribute('href')).toBe('/candidates/cand-1');
    expect(el.querySelector('.msg-head__action')?.getAttribute('href')).toBe('/tickets/t1');
    fixture.componentRef.setInput('conversation', conversation({ jobTitle: 'Engineering', subject: 'Custom subject' }));
    fixture.detectChanges();
    expect(el.querySelectorAll('.msg-head__text p')).toHaveLength(2);
  });

  it('shows the empty-thread text, the loading skeleton and the error state', () => {
    const empty = create({ conversation: conversation({ messages: [] }) });
    expect(empty.el.textContent).toContain('No messages yet. Say hello!');
    TestBed.resetTestingModule();
    const loading = create({ conversation: null, loading: true });
    expect(loading.el.querySelector('[aria-busy="true"]')).not.toBeNull();
    TestBed.resetTestingModule();
    const failed = create({ conversation: null, error: 'Loading the conversation failed.' });
    expect(failed.el.querySelector('[role="alert"]')?.textContent).toContain('Loading the conversation failed.');
    expect(failed.el.querySelector('.msg-state__link')?.getAttribute('href')).toBe('/messages');
  });

  it('disables Send until there is text, shows the counter, and emits the trimmed text on submit', () => {
    const { el, type, sent } = create();
    const send = () => el.querySelector<HTMLButtonElement>('form button[type="submit"]')!;
    expect(send().disabled).toBe(true);
    expect(el.querySelector('.msg-composer__count')?.textContent?.trim()).toBe('0/3000 characters');
    type('  hello  ');
    expect(send().disabled).toBe(false);
    expect(el.querySelector('.msg-composer__count')?.textContent?.trim()).toBe('9/3000 characters');
    el.querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
    expect(sent).toEqual(['hello']);
  });

  it('Enter sends, Shift+Enter does not', () => {
    const { textarea, type, sent } = create();
    type('line one');
    const shift = new KeyboardEvent('keydown', { key: 'Enter', shiftKey: true, cancelable: true });
    textarea().dispatchEvent(shift);
    expect(shift.defaultPrevented).toBe(false);
    expect(sent).toEqual([]);
    const enter = new KeyboardEvent('keydown', { key: 'Enter', cancelable: true });
    textarea().dispatchEvent(enter);
    expect(enter.defaultPrevented).toBe(true);
    expect(sent).toEqual(['line one']);
  });

  it('does not emit while sending and disables the controls', () => {
    const { fixture, el, type, sent } = create();
    type('hello');
    fixture.componentRef.setInput('sending', true);
    fixture.detectChanges();
    fixture.componentInstance.submit();
    expect(sent).toEqual([]);
    expect(el.querySelector<HTMLTextAreaElement>('textarea')!.disabled).toBe(true);
    expect(el.querySelector<HTMLButtonElement>('form button[type="submit"]')!.disabled).toBe(true);
  });

  it('shows the send error under the composer', () => {
    const { el } = create({ sendError: 'Sending the message failed.' });
    expect(el.querySelector('.msg-composer__error')?.textContent).toContain('Sending the message failed.');
  });

  it('clears the draft when the container says so and when another conversation opens', () => {
    const { fixture, textarea, type } = create();
    type('draft');
    fixture.componentInstance.clearComposer();
    fixture.detectChanges();
    expect(textarea().value).toBe('');
    type('another draft');
    fixture.componentRef.setInput('conversation', conversation({ conversationId: 'c2' }));
    fixture.detectChanges();
    expect(fixture.componentInstance.draft()).toBe('');
  });

  it('emits the archive toggle for the signed-in participant', () => {
    const { fixture, el } = create();
    const emitted: boolean[] = [];
    fixture.componentInstance.archiveChanged.subscribe((v) => emitted.push(v));
    el.querySelector<HTMLButtonElement>('.icon-btn')!.click();
    expect(emitted).toEqual([true]);
    fixture.componentRef.setInput(
      'conversation',
      conversation({ participants: [{ partyId: 'me', partyType: MessagePartyTypeConstants.Staff, displayName: 'Me', isSelf: true, isArchived: true }] }),
    );
    fixture.detectChanges();
    expect(el.querySelector('.icon-btn')?.getAttribute('aria-label')).toBe('Unarchive conversation');
    el.querySelector<HTMLButtonElement>('.icon-btn')!.click();
    expect(emitted).toEqual([true, false]);
  });
});
