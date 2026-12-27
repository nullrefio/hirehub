import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { ConversationListModel } from '../../api/models/conversation-list-model';
import { ConversationModel } from '../../api/models/conversation-model';
import { MessageModel } from '../../api/models/message-model';
import { MessageService } from '../../api/services/message.service';
import { MessagingAdapter } from '../../shared/components/messaging/messaging';

/** Plugs the generated recruiter-side `MessageService` (api/v1/messages) into the shared inbox. */
@Injectable({ providedIn: 'root' })
export class StaffMessagingAdapter implements MessagingAdapter {
  private readonly api = inject(MessageService);

  list(includeArchived: boolean): Observable<ConversationListModel[]> {
    return this.api.apiV1MessagesConversationsGet({ includeArchived }).pipe(map((r) => r.items ?? []));
  }

  get(conversationId: string): Observable<ConversationModel> {
    return this.api.apiV1MessagesConversationsConversationIdGet({ conversationId });
  }

  send(conversationId: string, body: string): Observable<MessageModel> {
    return this.api.apiV1MessagesConversationsConversationIdMessagesPost({ conversationId, body: { body } });
  }

  markRead(conversationId: string): Observable<unknown> {
    return this.api.apiV1MessagesConversationsConversationIdReadPut({ conversationId });
  }

  archive(conversationId: string, isArchived: boolean): Observable<unknown> {
    return this.api.apiV1MessagesConversationsConversationIdArchivePut({ conversationId, isArchived });
  }
}
