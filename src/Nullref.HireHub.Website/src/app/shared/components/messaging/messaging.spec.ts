import { MessagePartyTypeConstants } from '../../../api/models/message-party-type-constants';
import { ConversationListModel } from '../../../api/models/conversation-list-model';
import { ConversationParticipantModel } from '../../../api/models/conversation-participant-model';
import {
  formatMessageTime,
  initialOf,
  isArchivedForSelf,
  MESSAGE_PREVIEW_LENGTH,
  parseTimestamp,
  peerName,
  peerOf,
  previewOf,
  sortByRecent,
} from './messaging';

const participant = (over: Partial<ConversationParticipantModel> = {}): ConversationParticipantModel => ({
  partyId: 'p1',
  partyType: MessagePartyTypeConstants.Staff,
  displayName: 'Rita Recruiter',
  isSelf: false,
  isArchived: false,
  ...over,
});

const row = (id: string, ts: string): ConversationListModel => ({
  conversationId: id,
  subject: '',
  isArchived: false,
  lastMessageTimestamp: ts,
  participants: [],
  unreadCount: 0,
});

describe('messaging helpers', () => {
  it('finds the other participant and derives the name and initial', () => {
    const c = { participants: [participant({ isSelf: true, displayName: 'Me' }), participant({ displayName: 'ana Lee' })], subject: 'Engineer' };
    expect(peerOf(c)?.displayName).toBe('ana Lee');
    expect(peerName(c)).toBe('ana Lee');
    expect(initialOf(c)).toBe('A');
  });

  it('falls back to the subject, then "Conversation", when there is no other participant', () => {
    expect(peerName({ participants: [participant({ isSelf: true })], subject: 'Engineer' })).toBe('Engineer');
    expect(peerName({ participants: [], subject: null })).toBe('Conversation');
  });

  it('formats today as a time and other days as a short date', () => {
    const now = new Date(2026, 8, 29, 15, 0, 0);
    expect(formatMessageTime(new Date(2026, 8, 29, 9, 5, 0).toISOString(), now)).toBe('9:05 AM');
    expect(formatMessageTime(new Date(2026, 8, 9, 9, 5, 0).toISOString(), now)).toBe('Sep 9');
    expect(formatMessageTime('not a date', now)).toBe('');
    expect(formatMessageTime(null, now)).toBe('');
  });

  it('treats a timestamp without a zone as UTC, and keeps an explicit offset', () => {
    expect(parseTimestamp('2026-09-29T10:00:00')?.toISOString()).toBe('2026-09-29T10:00:00.000Z');
    expect(parseTimestamp('2026-09-29T10:00:00+02:00')?.toISOString()).toBe('2026-09-29T08:00:00.000Z');
    expect(parseTimestamp('2026-09-29T10:00:00Z')?.toISOString()).toBe('2026-09-29T10:00:00.000Z');
  });

  it('sorts most recent activity first without mutating the input', () => {
    const list = [row('a', '2026-09-01T00:00:00Z'), row('b', '2026-09-03T00:00:00Z'), row('c', '2026-09-02T00:00:00Z')];
    expect(sortByRecent(list).map((r) => r.conversationId)).toEqual(['b', 'c', 'a']);
    expect(list.map((r) => r.conversationId)).toEqual(['a', 'b', 'c']);
  });

  it('trims and caps the preview', () => {
    expect(previewOf('  hi  ')).toBe('hi');
    expect(previewOf('x'.repeat(500))).toHaveLength(MESSAGE_PREVIEW_LENGTH);
  });

  it('reads the archive flag of the signed-in participant only', () => {
    expect(isArchivedForSelf({ participants: [participant({ isArchived: true }), participant({ isSelf: true, isArchived: false })] })).toBe(false);
    expect(isArchivedForSelf({ participants: [participant({ isSelf: true, isArchived: true })] })).toBe(true);
  });
});
