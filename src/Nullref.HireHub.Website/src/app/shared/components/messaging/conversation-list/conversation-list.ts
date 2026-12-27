import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { ConversationListModel } from '../../../../api/models/conversation-list-model';
import { IconComponent } from '../../icon/icon';
import { formatMessageTime, initialOf, peerName, peerOf, PeerLinkFn } from '../messaging';

/**
 * Presentational list of conversation rows for the messaging inbox: a circular initial avatar,
 * the other party's name and the time of the last message, the italic subject, and a preview
 * line (bold, with a count pill, while unread). Each row links to `[...basePath, conversationId]`.
 * When `peerLink` yields a route for the other party, a small link on the avatar opens their
 * profile in a new tab.
 */
@Component({
  selector: 'app-conversation-list',
  standalone: true,
  imports: [RouterLink, IconComponent],
  templateUrl: './conversation-list.html',
  styleUrl: './conversation-list.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ConversationListComponent {
  readonly conversations = input.required<ConversationListModel[]>();
  readonly selectedId = input<string | null>(null);
  readonly basePath = input.required<unknown[]>();
  readonly peerLink = input<PeerLinkFn | null>(null);

  readonly initialOf = initialOf;
  readonly peerName = peerName;
  readonly time = (value: string) => formatMessageTime(value);

  linkFor(conversationId: string): unknown[] {
    return [...this.basePath(), conversationId];
  }

  profileRoute(conversation: ConversationListModel): unknown[] | null {
    const peer = peerOf(conversation);
    const fn = this.peerLink();
    return peer && fn ? fn(peer) : null;
  }
}
