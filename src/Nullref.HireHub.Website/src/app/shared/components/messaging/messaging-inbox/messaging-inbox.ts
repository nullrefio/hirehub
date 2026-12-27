import { ChangeDetectionStrategy, Component, DestroyRef, OnInit, computed, effect, inject, input, output, signal, untracked, viewChild } from '@angular/core';
import { Router } from '@angular/router';
import { Subscription } from 'rxjs';
import { ConversationListModel } from '../../../../api/models/conversation-list-model';
import { ConversationModel } from '../../../../api/models/conversation-model';
import { ToastService } from '../../../notifications/toast.service';
import { extractServerErrorMessage } from '../../../utils/http-error';
import { ButtonComponent } from '../../button/button';
import { CardComponent } from '../../card/card';
import { IconComponent } from '../../icon/icon';
import { SkeletonComponent } from '../../skeleton/skeleton';
import { ConversationListComponent } from '../conversation-list/conversation-list';
import { ConversationThreadComponent } from '../conversation-thread/conversation-thread';
import {
  MESSAGE_POLL_INTERVAL_MS,
  MessagingAdapter,
  PeerLinkFn,
  previewOf,
  sortByRecent,
} from '../messaging';

/**
 * The two-pane inbox shared by the recruiter and candidate sites: conversation list on the left,
 * the open thread on the right (a single pane below 900px). All API access goes through the
 * `adapter`. Opening a conversation marks it read once; the list and the open thread are
 * re-fetched every ~20s while the document is visible; after sending, the list re-sorts.
 *
 * Project an element with the `messaging-empty-action` attribute to add the call-to-action of the
 * empty state.
 */
@Component({
  selector: 'app-messaging-inbox',
  standalone: true,
  imports: [
    ButtonComponent,
    CardComponent,
    IconComponent,
    SkeletonComponent,
    ConversationListComponent,
    ConversationThreadComponent,
  ],
  templateUrl: './messaging-inbox.html',
  styleUrl: './messaging-inbox.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class MessagingInboxComponent implements OnInit {
  readonly adapter = input.required<MessagingAdapter>();
  /** The open conversation (the route's `:conversationId`), if any. */
  readonly conversationId = input<string | null>(null);
  /** Router commands of the inbox root; rows link to `[...basePath, id]`. */
  readonly basePath = input.required<unknown[]>();
  readonly peerLink = input<PeerLinkFn | null>(null);
  readonly ticketLink = input<((conversation: ConversationModel) => unknown[] | null) | null>(null);
  readonly emptyTitle = input('No conversations yet');
  readonly emptyBody = input('');

  /** Emitted after the server marked a conversation read (so a badge elsewhere can refresh). */
  readonly unreadChanged = output<void>();

  private readonly router = inject(Router);
  private readonly toast = inject(ToastService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly thread = viewChild(ConversationThreadComponent);

  readonly conversations = signal<ConversationListModel[] | null>(null);
  readonly listError = signal<string | null>(null);
  readonly includeArchived = signal(false);

  readonly conversation = signal<ConversationModel | null>(null);
  readonly threadLoading = signal(false);
  readonly threadError = signal<string | null>(null);
  readonly sending = signal(false);
  readonly sendError = signal<string | null>(null);
  readonly archiving = signal(false);

  readonly hasSelection = computed(() => !!this.conversationId());
  readonly isEmptyInbox = computed(
    () => this.conversations()?.length === 0 && !this.hasSelection() && !this.includeArchived(),
  );

  private threadSub?: Subscription;
  private listSub?: Subscription;

  constructor() {
    effect(() => {
      const id = this.conversationId();
      untracked(() => this.openConversation(id));
    });
  }

  ngOnInit(): void {
    this.loadList();
    const timer = setInterval(() => this.poll(), MESSAGE_POLL_INTERVAL_MS);
    this.destroyRef.onDestroy(() => {
      clearInterval(timer);
      this.threadSub?.unsubscribe();
      this.listSub?.unsubscribe();
    });
  }

  loadList(): void {
    this.listError.set(null);
    this.listSub?.unsubscribe();
    this.listSub = this.adapter()
      .list(this.includeArchived())
      .subscribe({
        next: (items) => this.conversations.set(this.applyOpenThread(items)),
        error: (err: unknown) => {
          this.listError.set(extractServerErrorMessage(err, 'Loading your messages failed.'));
        },
      });
  }

  toggleArchived(): void {
    this.includeArchived.update((v) => !v);
    this.loadList();
  }

  onSend(text: string): void {
    const current = this.conversation();
    if (!current || this.sending()) {
      return;
    }
    this.sending.set(true);
    this.sendError.set(null);
    this.adapter()
      .send(current.conversationId, text)
      .subscribe({
        next: (message) => {
          if (this.conversation()?.conversationId === current.conversationId) {
            this.conversation.update((c) =>
              c && {
                ...c,
                messages: [...c.messages, message],
                lastMessagePreview: previewOf(message.body),
                lastMessageTimestamp: message.sentTimestamp,
              },
            );
            this.thread()?.clearComposer();
          }
          this.conversations.update((list) =>
            list &&
            sortByRecent(
              list.map((item) =>
                item.conversationId === current.conversationId
                  ? {
                      ...item,
                      lastMessagePreview: previewOf(message.body),
                      lastMessageTimestamp: message.sentTimestamp,
                      unreadCount: 0,
                    }
                  : item,
              ),
            ),
          );
          this.sending.set(false);
        },
        error: (err: unknown) => {
          this.sendError.set(extractServerErrorMessage(err, 'Sending the message failed.'));
          this.sending.set(false);
        },
      });
  }

  onArchive(isArchived: boolean): void {
    const current = this.conversation();
    if (!current || this.archiving()) {
      return;
    }
    this.archiving.set(true);
    this.adapter()
      .archive(current.conversationId, isArchived)
      .subscribe({
        next: () => {
          this.archiving.set(false);
          this.conversation.update((c) =>
            c && { ...c, participants: c.participants.map((p) => (p.isSelf ? { ...p, isArchived } : p)) },
          );
          if (isArchived && !this.includeArchived()) {
            this.conversations.update((list) => list && list.filter((i) => i.conversationId !== current.conversationId));
            void this.router.navigate(this.basePath());
          } else {
            this.conversations.update(
              (list) => list && list.map((i) => (i.conversationId === current.conversationId ? { ...i, isArchived } : i)),
            );
          }
          this.toast.success(isArchived ? 'Conversation archived.' : 'Conversation restored.');
          this.unreadChanged.emit();
        },
        error: (err: unknown) => {
          this.archiving.set(false);
          this.toast.error(extractServerErrorMessage(err, 'Could not update the conversation.'));
        },
      });
  }

  private openConversation(id: string | null): void {
    this.threadSub?.unsubscribe();
    this.conversation.set(null);
    this.threadError.set(null);
    this.sendError.set(null);
    this.sending.set(false);
    if (!id) {
      this.threadLoading.set(false);
      return;
    }
    this.threadLoading.set(true);
    this.threadSub = this.adapter()
      .get(id)
      .subscribe({
        next: (conversation) => {
          this.conversation.set(conversation);
          this.threadLoading.set(false);
          // Once per opened conversation, whether or not it has unread messages.
          this.markRead(id);
        },
        error: (err: unknown) => {
          this.threadError.set(extractServerErrorMessage(err, 'Loading the conversation failed.'));
          this.threadLoading.set(false);
        },
      });
  }

  /** Fire and forget: a failure just leaves the badge up until the next poll. */
  private markRead(id: string): void {
    this.adapter()
      .markRead(id)
      .subscribe({
        next: () => {
          this.conversations.update(
            (list) => list && list.map((i) => (i.conversationId === id ? { ...i, unreadCount: 0 } : i)),
          );
          this.unreadChanged.emit();
        },
        error: () => undefined,
      });
  }

  /** The thread being looked at never shows an unread count. */
  private applyOpenThread(items: ConversationListModel[]): ConversationListModel[] {
    const open = this.conversationId();
    return open ? items.map((i) => (i.conversationId === open ? { ...i, unreadCount: 0 } : i)) : items;
  }

  private poll(): void {
    if (document.visibilityState !== 'visible') {
      return;
    }
    this.adapter()
      .list(this.includeArchived())
      .subscribe({ next: (items) => this.conversations.set(this.applyOpenThread(items)), error: () => undefined });

    const id = this.conversationId();
    const before = this.conversation();
    if (!id || !before || before.conversationId !== id || this.sending()) {
      return;
    }
    this.adapter()
      .get(id)
      .subscribe({
        next: (fresh) => {
          if (this.conversationId() !== id || this.sending()) {
            return;
          }
          const known = this.conversation();
          const changed =
            !known ||
            known.messages.length !== fresh.messages.length ||
            known.messages.at(-1)?.messageId !== fresh.messages.at(-1)?.messageId;
          if (!changed) {
            return;
          }
          this.conversation.set(fresh);
          if (fresh.messages.some((m) => !m.isMine && !known?.messages.some((k) => k.messageId === m.messageId))) {
            this.markRead(id);
          }
        },
        error: () => undefined,
      });
  }
}
