import { Observable } from 'rxjs';
import { ConversationListModel } from '../../../api/models/conversation-list-model';
import { ConversationModel } from '../../../api/models/conversation-model';
import { ConversationParticipantModel } from '../../../api/models/conversation-participant-model';
import { MessageModel } from '../../../api/models/message-model';

/** Client-side cap on a message (the API allows 10000). */
export const MESSAGE_MAX_LENGTH = 3000;

/** How often the open thread and the list are re-fetched while the tab is visible. */
export const MESSAGE_POLL_INTERVAL_MS = 20_000;

/** Mirrors Conversation.LastMessagePreview's max length on the server. */
export const MESSAGE_PREVIEW_LENGTH = 200;

/**
 * The seam between the shared messaging components and a side's generated API client. The staff
 * site plugs in `MessageService`, the candidate site `CandidateMessageService`; the components
 * themselves never know which one they are talking to.
 */
export interface MessagingAdapter {
  list(includeArchived: boolean): Observable<ConversationListModel[]>;
  get(conversationId: string): Observable<ConversationModel>;
  send(conversationId: string, body: string): Observable<MessageModel>;
  markRead(conversationId: string): Observable<unknown>;
  archive(conversationId: string, isArchived: boolean): Observable<unknown>;
}

/** Router commands for a participant's profile (or null when there is none to link to). */
export type PeerLinkFn = (peer: ConversationParticipantModel) => unknown[] | null;

interface HasParticipants {
  participants: ConversationParticipantModel[];
  subject?: string | null;
}

/** The other party in a two-party thread. */
export function peerOf(conversation: HasParticipants): ConversationParticipantModel | null {
  return conversation.participants.find((p) => !p.isSelf) ?? null;
}

export function peerName(conversation: HasParticipants): string {
  return peerOf(conversation)?.displayName ?? conversation.subject ?? 'Conversation';
}

export function initialOf(conversation: HasParticipants): string {
  return peerName(conversation).slice(0, 1).toUpperCase();
}

export function previewOf(body: string): string {
  const text = body.trim();
  return text.length <= MESSAGE_PREVIEW_LENGTH ? text : text.slice(0, MESSAGE_PREVIEW_LENGTH);
}

/** Parses an API timestamp; a value with no zone designator is treated as UTC. */
export function parseTimestamp(value: string | null | undefined): Date | null {
  if (!value) {
    return null;
  }
  const hasZone = /(?:Z|[+-]\d{2}:?\d{2})$/i.test(value);
  const date = new Date(hasZone ? value : `${value}Z`);
  return Number.isNaN(date.getTime()) ? null : date;
}

/** "h:mm AM/PM" for today, otherwise "Sep 9". Empty for an invalid value. */
export function formatMessageTime(value: string | null | undefined, now: Date = new Date()): string {
  const date = parseTimestamp(value);
  if (!date) {
    return '';
  }
  const sameDay =
    date.getFullYear() === now.getFullYear() &&
    date.getMonth() === now.getMonth() &&
    date.getDate() === now.getDate();
  return sameDay
    ? date.toLocaleTimeString('en-US', { hour: 'numeric', minute: '2-digit' })
    : date.toLocaleDateString('en-US', { month: 'short', day: 'numeric' });
}

/** Most recent activity first. */
export function sortByRecent(list: ConversationListModel[]): ConversationListModel[] {
  const time = (c: ConversationListModel) => parseTimestamp(c.lastMessageTimestamp)?.getTime() ?? 0;
  return [...list].sort((a, b) => time(b) - time(a));
}

/** Whether the signed-in party has archived this thread. */
export function isArchivedForSelf(conversation: { participants: ConversationParticipantModel[] }): boolean {
  return conversation.participants.find((p) => p.isSelf)?.isArchived ?? false;
}
