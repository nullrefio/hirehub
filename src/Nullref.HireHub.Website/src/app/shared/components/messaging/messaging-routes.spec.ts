import { UrlSegment } from '@angular/router';
import { candidateMessagesMatcher, staffMessagesMatcher } from './messaging-routes';

const segs = (...parts: string[]) => parts.map((p) => new UrlSegment(p, {}));

describe('messaging route matchers', () => {
  it('matches the staff inbox with and without a conversation id', () => {
    expect(staffMessagesMatcher(segs('messages'))?.posParams).toBeUndefined();
    expect(staffMessagesMatcher(segs('messages', 'c1'))?.posParams?.['conversationId'].path).toBe('c1');
  });

  it('does not match other staff URLs', () => {
    expect(staffMessagesMatcher(segs('board'))).toBeNull();
    expect(staffMessagesMatcher(segs('messages', 'c1', 'x'))).toBeNull();
    expect(staffMessagesMatcher([])).toBeNull();
  });

  it('matches the candidate inbox with the tenant slug and an optional conversation id', () => {
    const inbox = candidateMessagesMatcher(segs('careers', 'acme', 'my', 'messages'));
    expect(inbox?.posParams?.['tenantSlug'].path).toBe('acme');
    expect(inbox?.posParams?.['conversationId']).toBeUndefined();
    const thread = candidateMessagesMatcher(segs('careers', 'acme', 'my', 'messages', 'c1'));
    expect(thread?.posParams?.['conversationId'].path).toBe('c1');
  });

  it('does not match other candidate URLs', () => {
    expect(candidateMessagesMatcher(segs('careers', 'acme', 'my', 'applications'))).toBeNull();
    expect(candidateMessagesMatcher(segs('careers', 'acme', 'my'))).toBeNull();
    expect(candidateMessagesMatcher(segs('careers', 'acme', 'jobs', 'messages'))).toBeNull();
    expect(candidateMessagesMatcher(segs('careers', 'acme', 'my', 'messages', 'c1', 'x'))).toBeNull();
  });
});
