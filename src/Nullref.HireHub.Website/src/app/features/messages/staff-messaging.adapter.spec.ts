import { TestBed } from '@angular/core/testing';
import { firstValueFrom, of } from 'rxjs';
import { MessageService } from '../../api/services/message.service';
import { StaffMessagingAdapter } from './staff-messaging.adapter';

describe('StaffMessagingAdapter', () => {
  const api = {
    apiV1MessagesConversationsGet: vi.fn(),
    apiV1MessagesConversationsConversationIdGet: vi.fn(),
    apiV1MessagesConversationsConversationIdMessagesPost: vi.fn(),
    apiV1MessagesConversationsConversationIdReadPut: vi.fn(),
    apiV1MessagesConversationsConversationIdArchivePut: vi.fn(),
  };

  function create() {
    for (const fn of Object.values(api)) fn.mockReset().mockReturnValue(of({}));
    TestBed.configureTestingModule({ providers: [{ provide: MessageService, useValue: api }] });
    return TestBed.inject(StaffMessagingAdapter);
  }

  it('unwraps the list and passes includeArchived', async () => {
    const adapter = create();
    api.apiV1MessagesConversationsGet.mockReturnValue(of({ items: [{ conversationId: 'c1' }] }));
    expect(await firstValueFrom(adapter.list(true))).toEqual([{ conversationId: 'c1' }]);
    expect(api.apiV1MessagesConversationsGet).toHaveBeenCalledWith({ includeArchived: true });
    api.apiV1MessagesConversationsGet.mockReturnValue(of({}));
    expect(await firstValueFrom(adapter.list(false))).toEqual([]);
  });

  it('maps the per-conversation operations onto the generated client', () => {
    const adapter = create();
    adapter.get('c1').subscribe();
    adapter.send('c1', 'hi').subscribe();
    adapter.markRead('c1').subscribe();
    adapter.archive('c1', true).subscribe();
    expect(api.apiV1MessagesConversationsConversationIdGet).toHaveBeenCalledWith({ conversationId: 'c1' });
    expect(api.apiV1MessagesConversationsConversationIdMessagesPost).toHaveBeenCalledWith({ conversationId: 'c1', body: { body: 'hi' } });
    expect(api.apiV1MessagesConversationsConversationIdReadPut).toHaveBeenCalledWith({ conversationId: 'c1' });
    expect(api.apiV1MessagesConversationsConversationIdArchivePut).toHaveBeenCalledWith({ conversationId: 'c1', isArchived: true });
  });
});
