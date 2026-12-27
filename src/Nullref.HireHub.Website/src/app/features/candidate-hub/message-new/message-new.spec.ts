import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap, provideRouter } from '@angular/router';
import { NEVER, Subject, of, throwError } from 'rxjs';
import { CandidateApplicationModel } from '../../../api/models/candidate-application-model';
import { CandidateHubMeModel } from '../../../api/models/candidate-hub-me-model';
import { ConversationModel } from '../../../api/models/conversation-model';
import { StageKindConstants } from '../../../api/models/stage-kind-constants';
import { CandidateHubService } from '../../../api/services/candidate-hub.service';
import { CandidateMessageService } from '../../../api/services/candidate-message.service';
import { CandidateMessageNewComponent } from './message-new';

const me: CandidateHubMeModel = {
  firstName: 'Jo',
  email: 'jo@example.com',
  companyName: 'Acme',
  companyLogoUrl: null,
  companyPrimaryColorHex: null,
  tenantSlug: 'acme',
};

const app = (over: Partial<CandidateApplicationModel> = {}): CandidateApplicationModel => ({
  jobTitle: 'Senior Engineer',
  appliedAt: '2026-09-01T10:00:00Z',
  stageLabel: 'Interviewing',
  stageKind: StageKindConstants.Active,
  enteredStageAt: '2026-09-10T10:00:00Z',
  contactName: 'Rita Recruiter',
  pendingActions: [],
  ticketId: 't1',
  ...over,
});

describe('CandidateMessageNewComponent', () => {
  const getMe = vi.fn();
  const getApps = vi.fn();
  const listConversations = vi.fn();
  const createConversation = vi.fn();

  function create(query: Record<string, string> = { ticketId: 't1' }) {
    TestBed.configureTestingModule({
      imports: [CandidateMessageNewComponent],
      providers: [
        provideRouter([]),
        {
          provide: ActivatedRoute,
          useValue: { snapshot: { paramMap: convertToParamMap({ tenantSlug: 'acme' }), queryParamMap: convertToParamMap(query) } },
        },
        { provide: CandidateHubService, useValue: { apiV1CandidateMeGet: getMe, apiV1CandidateApplicationsGet: getApps } },
        {
          provide: CandidateMessageService,
          useValue: { apiV1CandidateMessagesConversationsGet: listConversations, apiV1CandidateMessagesConversationsPost: createConversation },
        },
      ],
    });
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    const fixture = TestBed.createComponent(CandidateMessageNewComponent);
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
    getMe.mockReset().mockReturnValue(of(me));
    getApps.mockReset().mockReturnValue(of({ items: [app(), app({ ticketId: 't2', jobTitle: 'Designer' })] }));
    listConversations.mockReset().mockReturnValue(of({ items: [] }));
    createConversation.mockReset();
  });

  it('shows the application and the recruiter it goes to, looked up by ticket id', () => {
    const { el } = create();
    expect(listConversations).toHaveBeenCalledWith({ ticketId: 't1', includeArchived: true });
    expect(el.querySelector('.hub-new__job')?.textContent?.trim()).toBe('Senior Engineer');
    expect(el.querySelector('.hub-new__to')?.textContent).toContain('Rita Recruiter');
    expect(el.querySelector('.hub-new__count')?.textContent?.trim()).toBe('0/3000 characters');
  });

  it('falls back to "The recruiting team" without a contact name', () => {
    getApps.mockReturnValue(of({ items: [app({ contactName: null })] }));
    const { el } = create();
    expect(el.querySelector('.hub-new__to')?.textContent).toContain('The recruiting team');
  });

  it('goes straight to the existing conversation about that application', () => {
    listConversations.mockReturnValue(of({ items: [{ conversationId: 'c9' }] }));
    const { navigate, el } = create();
    expect(navigate).toHaveBeenCalledWith(['/careers', 'acme', 'my', 'messages', 'c9'], { replaceUrl: true });
    expect(el.querySelector('form')).toBeNull();
  });

  it('errors without a ticketId and when the application is not the candidate\'s', () => {
    const missing = create({});
    expect(missing.el.querySelector('[role="alert"]')?.textContent).toContain('No application was specified');
    expect(listConversations).not.toHaveBeenCalled();
    TestBed.resetTestingModule();
    const unknown = create({ ticketId: 'other' });
    expect(unknown.el.querySelector('[role="alert"]')?.textContent).toContain('could not find that application');
  });

  it('shows a load error when the requests fail, and a skeleton while loading', () => {
    getApps.mockReturnValue(throwError(() => new Error('down')));
    const failed = create();
    expect(failed.el.querySelector('[role="alert"]')).not.toBeNull();
    TestBed.resetTestingModule();
    getApps.mockReturnValue(NEVER);
    const loading = create();
    expect(loading.el.querySelector('[aria-busy="true"]')).not.toBeNull();
  });

  it('posts the trimmed message with the ticket id (never an email) and opens the new thread', () => {
    createConversation.mockReturnValue(of({ conversationId: 'c1' } as ConversationModel));
    const { c, navigate, type } = create();
    type('  Hello there  ');
    c.submit();
    expect(createConversation).toHaveBeenCalledWith({ body: { ticketId: 't1', body: 'Hello there' } });
    expect(navigate).toHaveBeenCalledWith(['/careers', 'acme', 'my', 'messages', 'c1'], { replaceUrl: true });
  });

  it('cannot send an empty message', () => {
    const { c, el, type } = create();
    expect(el.querySelector<HTMLButtonElement>('form button[type="submit"]')!.disabled).toBe(true);
    type('   ');
    c.submit();
    expect(createConversation).not.toHaveBeenCalled();
  });

  it('blocks a double submit while the request is in flight', () => {
    const pending = new Subject<ConversationModel>();
    createConversation.mockReturnValue(pending);
    const { c, el, fixture, type } = create();
    type('Hello');
    c.submit();
    c.submit();
    fixture.detectChanges();
    expect(createConversation).toHaveBeenCalledTimes(1);
    expect(c.saving()).toBe(true);
    expect(el.querySelector<HTMLButtonElement>('form button[type="submit"]')!.disabled).toBe(true);
  });

  it('shows the server message and allows another try when sending fails', () => {
    createConversation.mockReturnValue(throwError(() => ({ status: 400, error: { message: 'No recruiter is available for this application yet.' } })));
    const { c, el, fixture, navigate, type } = create();
    type('Hello');
    c.submit();
    fixture.detectChanges();
    expect(el.querySelector('form [role="alert"]')?.textContent).toContain('No recruiter is available for this application yet.');
    expect(c.saving()).toBe(false);
    expect(navigate).not.toHaveBeenCalled();
    createConversation.mockReturnValue(of({ conversationId: 'c1' } as ConversationModel));
    c.submit();
    expect(createConversation).toHaveBeenCalledTimes(2);
  });

  it('cancel returns to the applications', () => {
    const { c, navigate } = create();
    c.cancel();
    expect(navigate).toHaveBeenCalledWith(['/careers', 'acme', 'my', 'applications']);
  });
});
