import { DigestChannelConstants } from '../../../api/models/digest-channel-constants';
import { DigestSectionConstants } from '../../../api/models/digest-section-constants';
import { ScheduledDigestModel } from '../../../api/models/scheduled-digest-model';

/**
 * Chunk 63d: the words of the weekly digest settings, pure so they are unit tested without a component. A digest is "every Monday at 8:00 AM, send me my numbers": a day, an hour in a time zone, e-mail or a
 * chat channel, and the sections it holds. The page says in words (never colour alone) whether a digest is on, when the next one goes and why the last one did not.
 */

/** Monday first, as the desk's weeks run; the number is .NET's (0 = Sunday). */
export const DAY_CHOICES: { value: number; label: string }[] = [
  { value: 1, label: 'Monday' },
  { value: 2, label: 'Tuesday' },
  { value: 3, label: 'Wednesday' },
  { value: 4, label: 'Thursday' },
  { value: 5, label: 'Friday' },
  { value: 6, label: 'Saturday' },
  { value: 0, label: 'Sunday' },
];

export function dayName(day: number): string {
  return DAY_CHOICES.find((d) => d.value === day)?.label ?? 'Monday';
}

/** 0 to 23 as "12:00 AM" ... "11:00 PM". */
export function hourText(hour: number): string {
  const h12 = hour % 12 === 0 ? 12 : hour % 12;
  return `${h12}:00 ${hour < 12 ? 'AM' : 'PM'}`;
}

export const HOUR_CHOICES: { value: number; label: string }[] = Array.from({ length: 24 }, (_, hour) => ({ value: hour, label: hourText(hour) }));

export interface SectionChoice {
  value: DigestSectionConstants;
  label: string;
  help: string;
}

export const SECTION_CHOICES: SectionChoice[] = [
  { value: DigestSectionConstants.Desk, label: 'My desk', help: 'This week so far: submittals, interviews, offers and starts, against your target when you have one.' },
  { value: DigestSectionConstants.Queues, label: 'Queues', help: 'How many tickets are in each queue right now: the whole team\'s, as the Queues page shows them to you.' },
  { value: DigestSectionConstants.Spread, label: 'Spread', help: 'This week\'s spread. E-mail only: it is money and is never posted to a chat channel.' },
  { value: DigestSectionConstants.BookedGp, label: 'GP booked', help: 'Gross profit already booked for the next 13 weeks, and the upside if the assignments ending are extended. E-mail only: it is money and is never posted to a chat channel.' },
];

/** Chunk 64a: the sections that carry money (Spread, GP booked): they need View rates and View analytics and are sent by e-mail only. */
export function isMoneySection(section: DigestSectionConstants): boolean {
  return section === DigestSectionConstants.Spread || section === DigestSectionConstants.BookedGp;
}

export function sectionLabel(section: DigestSectionConstants): string {
  return SECTION_CHOICES.find((s) => s.value === section)?.label ?? section;
}

export function sectionsText(sections: DigestSectionConstants[]): string {
  const order = SECTION_CHOICES.map((s) => s.value);
  return [...sections].sort((a, b) => order.indexOf(a) - order.indexOf(b)).map(sectionLabel).join(', ');
}

/** The sections a viewer may pick: Spread and GP booked only with both permissions, and not for a chat digest; Queues only when they can work the queues. */
export function sectionChoices(options: { canIncludeSpread: boolean; canIncludeQueues: boolean }, channel: DigestChannelConstants): SectionChoice[] {
  return SECTION_CHOICES.filter(
    (s) =>
      (!isMoneySection(s.value) || (options.canIncludeSpread && channel === DigestChannelConstants.Email)) &&
      (s.value !== DigestSectionConstants.Queues || options.canIncludeQueues),
  );
}

/** "Mondays at 8:00 AM, America/Chicago". */
export function scheduleText(d: Pick<ScheduledDigestModel, 'dayOfWeek' | 'hour' | 'timeZone'>): string {
  return `${dayName(d.dayOfWeek)}s at ${hourText(d.hour)}, ${d.timeZone}`;
}

export function deliveryText(d: Pick<ScheduledDigestModel, 'channel' | 'chatChannelId' | 'chatChannelName'>): string {
  if (d.channel === DigestChannelConstants.Email) return 'E-mailed to you';
  return d.chatChannelName ? `Posted in ${d.chatChannelName}` : 'Posted in a chat channel that no longer exists';
}

/** A moment shown on the digest's own clock ("Mon, Oct 5, 8:00 AM"), UTC when the zone is not known to the browser. */
export function momentText(iso: string, timeZone: string): string {
  const options: Intl.DateTimeFormatOptions = { weekday: 'short', month: 'short', day: 'numeric', hour: 'numeric', minute: '2-digit' };
  try {
    return new Date(iso).toLocaleString('en-US', { ...options, timeZone });
  } catch {
    return new Date(iso).toLocaleString('en-US', { ...options, timeZone: 'UTC' });
  }
}

export function nextText(d: Pick<ScheduledDigestModel, 'isActive' | 'nextSendAt' | 'timeZone'>): string {
  if (!d.isActive) return 'Switched off';
  return d.nextSendAt ? `Next: ${momentText(d.nextSendAt, d.timeZone)}` : 'Next: not scheduled';
}

export function lastText(d: Pick<ScheduledDigestModel, 'lastSentAt' | 'lastError' | 'timeZone'>): string | null {
  if (d.lastError) return `The last one did not go out: ${d.lastError}`;
  return d.lastSentAt ? `Last sent ${momentText(d.lastSentAt, d.timeZone)}` : null;
}

/** The browser's zone first (when it can be read), then a short list of common ones; no repeats. */
export function zoneChoices(browserZone: string | null, current?: string | null): string[] {
  const common = ['UTC', 'America/New_York', 'America/Chicago', 'America/Denver', 'America/Phoenix', 'America/Los_Angeles', 'America/Anchorage', 'Pacific/Honolulu', 'Europe/London', 'Europe/Paris', 'Asia/Kolkata', 'Australia/Sydney'];
  return [...new Set([browserZone, current, ...common].filter((z): z is string => !!z))];
}

export interface DigestForm {
  dayOfWeek: number;
  hour: number;
  timeZone: string;
  channel: DigestChannelConstants;
  chatChannelId: string;
  sections: DigestSectionConstants[];
  isActive: boolean;
}

export function newForm(timeZone: string): DigestForm {
  return {
    dayOfWeek: 1,
    hour: 8,
    timeZone,
    channel: DigestChannelConstants.Email,
    chatChannelId: '',
    sections: [DigestSectionConstants.Desk, DigestSectionConstants.Queues],
    isActive: true,
  };
}

export function formOf(d: ScheduledDigestModel): DigestForm {
  return {
    dayOfWeek: d.dayOfWeek,
    hour: d.hour,
    timeZone: d.timeZone,
    channel: d.channel,
    chatChannelId: d.chatChannelId ?? '',
    sections: [...d.sections],
    isActive: d.isActive,
  };
}

/** The first thing wrong with the form, in words, or null. The server checks the same rules again. */
export function validateForm(form: DigestForm): string | null {
  if (form.sections.length === 0) return 'Pick at least one section.';
  if (form.channel === DigestChannelConstants.Chat && !form.chatChannelId) return 'Pick the chat channel.';
  if (form.channel === DigestChannelConstants.Chat && form.sections.includes(DigestSectionConstants.Spread)) return 'The spread is only sent by e-mail.';
  if (form.channel === DigestChannelConstants.Chat && form.sections.includes(DigestSectionConstants.BookedGp)) return 'GP booked is only sent by e-mail.';
  if (!form.timeZone) return 'Pick a time zone.';
  return null;
}

/** Switching to chat drops the money sections, Spread and GP booked (they are never posted); switching back does not bring it back. */
export function withChannel(form: DigestForm, channel: DigestChannelConstants): DigestForm {
  return {
    ...form,
    channel,
    chatChannelId: channel === DigestChannelConstants.Chat ? form.chatChannelId : '',
    sections: channel === DigestChannelConstants.Chat ? form.sections.filter((s) => !isMoneySection(s)) : form.sections,
  };
}

export function toggleSection(form: DigestForm, section: DigestSectionConstants, on: boolean): DigestForm {
  const without = form.sections.filter((s) => s !== section);
  return { ...form, sections: on ? [...without, section] : without };
}
