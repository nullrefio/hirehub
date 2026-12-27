import { TestBed } from '@angular/core/testing';
import { firstValueFrom, of } from 'rxjs';
import { CandidateMessageService } from '../../../api/services/candidate-message.service';
import { CandidateMessagingAdapter } from './candidate-messaging.adapter';

describe('CandidateMessagingAdapter', () => {
  const api = {
    apiV1CandidateMessagesConversationsGet: vi.fn(),
    apiV1CandidateMessagesConversationsConversationIdGet: vi.fn(),
    apiV1CandidateMessagesConversationsConversationIdMessagesPost: vi.fn(),
    apiV1CandidateMessagesConversationsConversationIdReadPut: vi.fn(),
    apiV1CandidateMessagesConversationsConversationIdArchivePut: vi.fn(),
  };

  function create() {
    for (const fn of Object.values(api)) fn.mockReset().mockReturnValue(of({}));
    TestBed.configureTestingModule({ providers: [{ provide: CandidateMessageService, useValue: api }] });
    return TestBed.inject(CandidateMessagingAdapter);
  }

  it('unwraps the list and passes includeArchived', async () => {
    const adapter = create();
    api.apiV1CandidateMessagesConversationsGet.mockReturnValue(of({ items: [{ conversationId: 'c1' }] }));
    expect(await firstValueFrom(adapter.list(false))).toEqual([{ conversationId: 'c1' }]);
    expect(api.apiV1CandidateMessagesConversationsGet).toHaveBeenCalledWith({ includeArchived: false });
  });

  it('maps the per-conversation operations onto the generated candidate client; nothing identifies the candidate in the request', () => {
    const adapter = create();
    adapter.get('c1').subscribe();
    adapter.send('c1', 'hi').subscribe();
    adapter.markRead('c1').subscribe();
    adapter.archive('c1', false).subscribe();
    expect(api.apiV1CandidateMessagesConversationsConversationIdGet).toHaveBeenCalledWith({ conversationId: 'c1' });
    expect(api.apiV1CandidateMessagesConversationsConversationIdMessagesPost).toHaveBeenCalledWith({ conversationId: 'c1', body: { body: 'hi' } });
    expect(api.apiV1CandidateMessagesConversationsConversationIdReadPut).toHaveBeenCalledWith({ conversationId: 'c1' });
    expect(api.apiV1CandidateMessagesConversationsConversationIdArchivePut).toHaveBeenCalledWith({ conversationId: 'c1', isArchived: false });
  });
});
