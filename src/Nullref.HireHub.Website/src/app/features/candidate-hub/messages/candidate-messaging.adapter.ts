import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { ConversationListModel } from '../../../api/models/conversation-list-model';
import { ConversationModel } from '../../../api/models/conversation-model';
import { MessageModel } from '../../../api/models/message-model';
import { CandidateMessageService } from '../../../api/services/candidate-message.service';
import { MessagingAdapter } from '../../../shared/components/messaging/messaging';

/**
 * Plugs the generated candidate-side `CandidateMessageService` (api/v1/candidate/messages) into
 * the shared inbox. The candidate is identified by the token (candidateAuthInterceptor), never by
 * anything sent in the request. Nothing is cached.
 */
@Injectable({ providedIn: 'root' })
export class CandidateMessagingAdapter implements MessagingAdapter {
  private readonly api = inject(CandidateMessageService);

  list(includeArchived: boolean): Observable<ConversationListModel[]> {
    return this.api.apiV1CandidateMessagesConversationsGet({ includeArchived }).pipe(map((r) => r.items ?? []));
  }

  get(conversationId: string): Observable<ConversationModel> {
    return this.api.apiV1CandidateMessagesConversationsConversationIdGet({ conversationId });
  }

  send(conversationId: string, body: string): Observable<MessageModel> {
    return this.api.apiV1CandidateMessagesConversationsConversationIdMessagesPost({ conversationId, body: { body } });
  }

  markRead(conversationId: string): Observable<unknown> {
    return this.api.apiV1CandidateMessagesConversationsConversationIdReadPut({ conversationId });
  }

  archive(conversationId: string, isArchived: boolean): Observable<unknown> {
    return this.api.apiV1CandidateMessagesConversationsConversationIdArchivePut({ conversationId, isArchived });
  }
}
