import { Component, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router } from '@angular/router';
import { map } from 'rxjs';
import { ConversationModel } from '../../api/models/conversation-model';
import { ConversationParticipantModel } from '../../api/models/conversation-participant-model';
import { ButtonComponent } from '../../shared/components/button/button';
import { MessagingInboxComponent } from '../../shared/components/messaging/messaging-inbox/messaging-inbox';
import { MessageUnreadService } from './message-unread.service';
import { StaffMessagingAdapter } from './staff-messaging.adapter';
import { PageHelpComponent } from '../../shared/components/page-help/page-help';

/**
 * Recruiter inbox (`/messages`, `/messages/:conversationId`). Conversations are started from a
 * card's Messages tab on the board, so this page only lists and answers them.
 */
@Component({
  selector: 'app-messages',
  standalone: true,
  imports: [PageHelpComponent, ButtonComponent, MessagingInboxComponent],
  templateUrl: './messages.html',
  styleUrl: './messages.scss',
})
export class MessagesComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly unread = inject(MessageUnreadService);
  readonly adapter = inject(StaffMessagingAdapter);

  readonly basePath = ['/messages'];
  readonly conversationId = toSignal(
    this.route.paramMap.pipe(map((params) => params.get('conversationId'))),
    { initialValue: this.route.snapshot?.paramMap.get('conversationId') ?? null },
  );

  /** The candidate's profile popup lives at /candidates/:id. */
  readonly peerLink = (peer: ConversationParticipantModel): unknown[] | null =>
    peer.candidateId ? ['/candidates', peer.candidateId] : null;

  /** /tickets/:ticketId opens the board with that card's slide-out. */
  readonly ticketLink = (conversation: ConversationModel): unknown[] | null =>
    conversation.ticketId ? ['/tickets', conversation.ticketId] : null;

  onUnreadChanged(): void {
    this.unread.refresh();
  }

  goToBoard(): void {
    void this.router.navigate(['/board']);
  }
}
