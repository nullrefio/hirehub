import { DatePipe } from '@angular/common';
import { Component, effect, inject, input, signal, untracked } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { ConversationListModel } from '../../../api/models/conversation-list-model';
import { MessageService } from '../../../api/services/message.service';
import { ButtonComponent } from '../../../shared/components/button/button';
import { MESSAGE_MAX_LENGTH } from '../../../shared/components/messaging/messaging';
import { SkeletonListComponent } from '../../../shared/components/skeleton/skeleton-list';
import { ToastService } from '../../../shared/notifications/toast.service';
import { extractServerErrorMessage } from '../../../shared/utils/http-error';

/**
 * The Messages tab of the ticket slide-out. Looks up the conversation about this ticket (the
 * candidacy) once the tab has been opened: if there is one, links to it in the inbox; if not,
 * offers a first-message composer that starts it (the API needs a body) and then opens the
 * thread at /messages/:id.
 */
@Component({
  selector: 'app-ticket-messages',
  standalone: true,
  imports: [DatePipe, RouterLink, ButtonComponent, SkeletonListComponent],
  templateUrl: './ticket-messages.html',
  styleUrl: './ticket-messages.scss',
})
export class TicketMessagesComponent {
  private readonly api = inject(MessageService);
  private readonly router = inject(Router);
  private readonly toast = inject(ToastService);

  readonly ticketId = input.required<string>();
  /** The candidate's email once known: `undefined` while loading, empty/null when missing. */
  readonly candidateEmail = input<string | null | undefined>(undefined);
  /** EditCandidates: starting a conversation is a write. */
  readonly canStart = input(false);

  readonly maxLength = MESSAGE_MAX_LENGTH;
  readonly loading = signal(true);
  readonly failed = signal(false);
  readonly conversation = signal<ConversationListModel | null>(null);
  readonly draft = signal('');
  readonly saving = signal(false);
  readonly sendError = signal<string | null>(null);

  constructor() {
    effect(() => {
      const ticketId = this.ticketId();
      untracked(() => this.load(ticketId));
    });
  }

  load(ticketId: string = this.ticketId()): void {
    this.loading.set(true);
    this.failed.set(false);
    this.conversation.set(null);
    this.draft.set('');
    this.sendError.set(null);
    this.api.apiV1MessagesConversationsGet({ ticketId, includeArchived: true }).subscribe({
      next: (r) => {
        if (this.ticketId() !== ticketId) {
          return;
        }
        this.conversation.set(r.items?.[0] ?? null);
        this.loading.set(false);
      },
      error: () => {
        if (this.ticketId() !== ticketId) {
          return;
        }
        this.failed.set(true);
        this.loading.set(false);
      },
    });
  }

  onInput(event: Event): void {
    this.draft.set((event.target as HTMLTextAreaElement).value);
  }

  submit(event?: Event): void {
    event?.preventDefault();
    const body = this.draft().trim();
    if (this.saving() || !body || !this.canStart()) {
      return;
    }
    this.saving.set(true);
    this.sendError.set(null);
    this.api.apiV1MessagesConversationsPost({ body: { ticketId: this.ticketId(), body } }).subscribe({
      next: (created) => {
        this.saving.set(false);
        this.draft.set('');
        this.toast.success('Message sent.');
        void this.router.navigate(['/messages', created.conversationId]);
      },
      error: (err: unknown) => {
        this.sendError.set(extractServerErrorMessage(err, 'Could not send the message.'));
        this.saving.set(false);
      },
    });
  }
}
