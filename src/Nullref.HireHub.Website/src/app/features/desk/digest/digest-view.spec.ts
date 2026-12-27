import { DigestChannelConstants as C } from '../../../api/models/digest-channel-constants';
import { DigestSectionConstants as S } from '../../../api/models/digest-section-constants';
import { ScheduledDigestModel } from '../../../api/models/scheduled-digest-model';
import {
  DAY_CHOICES,
  HOUR_CHOICES,
  SECTION_CHOICES,
  dayName,
  deliveryText,
  formOf,
  hourText,
  lastText,
  momentText,
  newForm,
  nextText,
  scheduleText,
  sectionLabel,
  sectionChoices,
  sectionsText,
  toggleSection,
  validateForm,
  withChannel,
  zoneChoices,
} from './digest-view';

const digest: ScheduledDigestModel = {
  id: 'd1', dayOfWeek: 1, hour: 8, timeZone: 'America/Chicago', channel: C.Email, sections: [S.Queues, S.Desk], isActive: true, nextSendAt: '2026-10-05T13:00:00Z',
};

describe('digest view (Chunk 63d)', () => {
  it('lists Monday first and Sunday last, with .NET day numbers', () => {
    expect(DAY_CHOICES.map((d) => d.label)).toEqual(['Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday', 'Sunday']);
    expect(DAY_CHOICES[6].value).toBe(0);
    expect(dayName(0)).toBe('Sunday');
    expect(dayName(5)).toBe('Friday');
  });

  it('writes an hour on a 12-hour clock', () => {
    expect(hourText(0)).toBe('12:00 AM');
    expect(hourText(8)).toBe('8:00 AM');
    expect(hourText(12)).toBe('12:00 PM');
    expect(hourText(16)).toBe('4:00 PM');
    expect(hourText(23)).toBe('11:00 PM');
    expect(HOUR_CHOICES).toHaveLength(24);
  });

  it('says the schedule, the delivery and the sections in words', () => {
    expect(scheduleText(digest)).toBe('Mondays at 8:00 AM, America/Chicago');
    expect(deliveryText(digest)).toBe('E-mailed to you');
    expect(deliveryText({ channel: C.Chat, chatChannelId: 'c1', chatChannelName: '#recruiting' })).toBe('Posted in #recruiting');
    expect(deliveryText({ channel: C.Chat, chatChannelId: 'c1', chatChannelName: null })).toBe('Posted in a chat channel that no longer exists');
    expect(sectionsText(digest.sections)).toBe('My desk, Queues');
  });

  it('shows the next send on the digest\'s own clock, and says when it is off', () => {
    expect(momentText('2026-10-05T13:00:00Z', 'America/Chicago')).toContain('8:00 AM');
    expect(nextText(digest)).toMatch(/^Next: Mon, Oct 5, 8:00 AM$/);
    expect(nextText({ ...digest, isActive: false })).toBe('Switched off');
    expect(nextText({ ...digest, nextSendAt: null })).toBe('Next: not scheduled');
  });

  it('falls back to UTC for a zone the browser does not know', () => {
    expect(momentText('2026-10-05T13:00:00Z', 'Nowhere/Land')).toContain('1:00 PM');
  });

  it('reports the last send, or why it did not go out', () => {
    expect(lastText({ lastSentAt: null, lastError: null, timeZone: 'UTC' })).toBeNull();
    expect(lastText({ lastSentAt: '2026-09-28T13:00:00Z', lastError: null, timeZone: 'America/Chicago' })).toBe('Last sent Mon, Sep 28, 8:00 AM');
    expect(lastText({ lastSentAt: '2026-09-28T13:00:00Z', lastError: 'The e-mail could not be sent.', timeZone: 'UTC' })).toBe('The last one did not go out: The e-mail could not be sent.');
  });

  it('offers the spread only with both permissions and only for e-mail, and queues only when they can be worked', () => {
    const both = { canIncludeSpread: true, canIncludeQueues: true };
    expect(sectionChoices(both, C.Email).map((s) => s.value)).toEqual([S.Desk, S.Queues, S.Spread, S.BookedGp]);
    expect(sectionChoices(both, C.Chat).map((s) => s.value)).toEqual([S.Desk, S.Queues]);
    expect(sectionChoices({ canIncludeSpread: false, canIncludeQueues: true }, C.Email).map((s) => s.value)).toEqual([S.Desk, S.Queues]);
    expect(sectionChoices({ canIncludeSpread: false, canIncludeQueues: false }, C.Email).map((s) => s.value)).toEqual([S.Desk]);
  });

  it('treats GP booked like the spread: offered with the money permissions, for e-mail only, labelled and ordered after the spread (Chunk 64a)', () => {
    expect(sectionLabel(S.BookedGp)).toBe('GP booked');
    expect(sectionsText([S.BookedGp, S.Desk, S.Spread])).toBe('My desk, Spread, GP booked');
    expect(sectionChoices({ canIncludeSpread: true, canIncludeQueues: false }, C.Chat).map((s) => s.value)).toEqual([S.Desk]);
    expect(sectionChoices({ canIncludeSpread: false, canIncludeQueues: true }, C.Email).map((s) => s.value)).not.toContain(S.BookedGp);
    expect(SECTION_CHOICES.find((s) => s.value === S.BookedGp)?.help).toContain('E-mail only');
  });

  it('puts the browser zone first and never repeats a zone', () => {
    const zones = zoneChoices('Europe/Berlin', 'America/Chicago');
    expect(zones[0]).toBe('Europe/Berlin');
    expect(zones).toContain('America/Chicago');
    expect(new Set(zones).size).toBe(zones.length);
    expect(zoneChoices(null)[0]).toBe('UTC');
  });

  it('starts a new digest on Monday at 8 with the desk and the queues, by e-mail', () => {
    const f = newForm('America/Denver');
    expect(f).toMatchObject({ dayOfWeek: 1, hour: 8, timeZone: 'America/Denver', channel: C.Email, chatChannelId: '', isActive: true });
    expect(f.sections).toEqual([S.Desk, S.Queues]);
  });

  it('turns a digest back into a form', () => {
    expect(formOf({ ...digest, channel: C.Chat, chatChannelId: 'c1' })).toMatchObject({ dayOfWeek: 1, channel: C.Chat, chatChannelId: 'c1', sections: [S.Queues, S.Desk] });
  });

  it('checks the form in words', () => {
    const ok = newForm('UTC');
    expect(validateForm(ok)).toBeNull();
    expect(validateForm({ ...ok, sections: [] })).toBe('Pick at least one section.');
    expect(validateForm({ ...ok, channel: C.Chat, chatChannelId: '' })).toBe('Pick the chat channel.');
    expect(validateForm({ ...ok, channel: C.Chat, chatChannelId: 'c1', sections: [S.Spread] })).toBe('The spread is only sent by e-mail.');
    expect(validateForm({ ...ok, channel: C.Chat, chatChannelId: 'c1', sections: [S.BookedGp] })).toBe('GP booked is only sent by e-mail.');
    expect(validateForm({ ...ok, timeZone: '' })).toBe('Pick a time zone.');
  });

  it('drops the spread when switching to chat, and the channel when switching back', () => {
    const f = { ...newForm('UTC'), sections: [S.Desk, S.Spread, S.BookedGp] };
    const chat = withChannel(f, C.Chat);
    expect(chat.sections).toEqual([S.Desk]);
    const back = withChannel({ ...chat, chatChannelId: 'c1' }, C.Email);
    expect(back.chatChannelId).toBe('');
    expect(back.sections).toEqual([S.Desk]);
  });

  it('adds and removes a section without repeating it', () => {
    const f = newForm('UTC');
    expect(toggleSection(f, S.Desk, true).sections.filter((s) => s === S.Desk)).toHaveLength(1);
    expect(toggleSection(f, S.Queues, false).sections).toEqual([S.Desk]);
    expect(toggleSection(f, S.Spread, true).sections).toContain(S.Spread);
  });
});
