import { ChangeDetectionStrategy, Component, ElementRef, effect, input, linkedSignal, output, viewChild } from '@angular/core';
import { RouterLink } from '@angular/router';
import { ConversationModel } from '../../../../api/models/conversation-model';
import { ButtonComponent } from '../../button/button';
import { IconComponent } from '../../icon/icon';
import { SkeletonComponent } from '../../skeleton/skeleton';
import {
  formatMessageTime,
  initialOf,
  isArchivedForSelf,
  MESSAGE_MAX_LENGTH,
  peerName,
  peerOf,
  PeerLinkFn,
} from '../messaging';

/**
 * One conversation: header (avatar, name, optional profile / card links, subject), the message
 * bubbles (mine right and primary-coloured, theirs left with the sender's name), and the pill
 * composer. Enter sends, Shift+Enter inserts a newline. Purely presentational: the container
 * owns loading, sending and the API (see MessagingInboxComponent).
 */
@Component({
  selector: 'app-conversation-thread',
  standalone: true,
  imports: [RouterLink, ButtonComponent, IconComponent, SkeletonComponent],
  templateUrl: './conversation-thread.html',
  styleUrl: './conversation-thread.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ConversationThreadComponent {
  readonly conversation = input<ConversationModel | null>(null);
  readonly loading = input(false);
  readonly error = input<string | null>(null);
  readonly sending = input(false);
  readonly sendError = input<string | null>(null);
  readonly archiving = input(false);
  /** Where the mobile back arrow and the error state's button go. */
  readonly backLink = input.required<unknown[]>();
  readonly peerLink = input<PeerLinkFn | null>(null);
  /** Router commands for "View card" (staff side only). */
  readonly ticketLink = input<((conversation: ConversationModel) => unknown[] | null) | null>(null);

  readonly sendMessage = output<string>();
  readonly archiveChanged = output<boolean>();

  readonly maxLength = MESSAGE_MAX_LENGTH;
  readonly initialOf = initialOf;
  readonly peerName = peerName;
  readonly peerOf = peerOf;
  readonly isArchivedForSelf = isArchivedForSelf;
  readonly time = (value: string) => formatMessageTime(value);

  /** The composer text; resets whenever a different conversation is shown. */
  readonly draft = linkedSignal<string | undefined, string>({
    source: () => this.conversation()?.conversationId,
    computation: () => '',
  });

  private readonly bottom = viewChild<ElementRef<HTMLElement>>('bottom');

  constructor() {
    // Keep the newest message in view when a thread opens or grows.
    effect((onCleanup) => {
      const conversation = this.conversation();
      void conversation?.conversationId;
      void conversation?.messages.length;
      const timer = setTimeout(() => this.bottom()?.nativeElement.scrollIntoView?.({ block: 'nearest' }));
      onCleanup(() => clearTimeout(timer));
    });
  }

  profileRoute(conversation: ConversationModel): unknown[] | null {
    const peer = peerOf(conversation);
    const fn = this.peerLink();
    return peer && fn ? fn(peer) : null;
  }

  cardRoute(conversation: ConversationModel): unknown[] | null {
    return this.ticketLink()?.(conversation) ?? null;
  }

  showJobTitle(conversation: ConversationModel): boolean {
    return !!conversation.jobTitle && conversation.jobTitle !== conversation.subject;
  }

  onInput(event: Event): void {
    this.draft.set((event.target as HTMLTextAreaElement).value);
  }

  onKeydown(event: KeyboardEvent): void {
    if (event.key === 'Enter' && !event.shiftKey && !event.isComposing) {
      event.preventDefault();
      this.submit();
    }
  }

  submit(event?: Event): void {
    event?.preventDefault();
    const text = this.draft().trim();
    if (!text || this.sending()) {
      return;
    }
    this.sendMessage.emit(text);
  }

  /** Called by the container once the API accepted the message. */
  clearComposer(): void {
    this.draft.set('');
  }
}
