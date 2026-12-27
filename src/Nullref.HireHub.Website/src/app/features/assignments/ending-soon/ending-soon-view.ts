import { EndingSoonAssignmentModel } from '../../../api/models/ending-soon-assignment-model';
import { EndingSoonModel } from '../../../api/models/ending-soon-model';
import { RedeployMatchModel } from '../../../api/models/redeploy-match-model';
import { RedeployOutcomeConstants } from '../../../api/models/redeploy-outcome-constants';
import { RedeployOutcomeModel } from '../../../api/models/redeploy-outcome-model';

/**
 * Pure helpers for the ending-soon queue (Chunk 54c). Nothing here touches Angular, the clock or the network, so the words on the page are unit-tested without a component.
 * Urgency is always written out ("This week"); the page never relies on colour alone.
 */

export type Urgency = 'now' | 'soon' | 'later';

export const LOOK_AHEADS = [
  { days: 14, label: '14 days' },
  { days: 28, label: '28 days' },
  { days: 60, label: '60 days' },
  { days: 90, label: '90 days' },
];

/** The three answers a recruiter can log. `Extending` also opens the extend dialog; it never extends by itself. */
export const OUTCOME_CHOICES: { value: RedeployOutcomeConstants; label: string; hint: string }[] = [
  { value: RedeployOutcomeConstants.NotInterested, label: 'Not interested', hint: 'They do not want another assignment right now.' },
  { value: RedeployOutcomeConstants.Extending, label: 'Extending', hint: 'They are staying on. You will pick the new end date next.' },
  { value: RedeployOutcomeConstants.PlacedElsewhere, label: 'Placed elsewhere', hint: 'They already have their next assignment.' },
];

export const NOTE_MAX_LENGTH = 500;

export function outcomeLabel(outcome: RedeployOutcomeConstants): string {
  return OUTCOME_CHOICES.find((c) => c.value === outcome)?.label ?? String(outcome);
}

/** "Last day today", "1 day left", "12 days left". */
export function daysLeftText(daysLeft: number): string {
  if (daysLeft <= 0) return 'Last day today';
  return daysLeft === 1 ? '1 day left' : `${daysLeft} days left`;
}

export function urgencyOf(daysLeft: number): Urgency {
  if (daysLeft <= 7) return 'now';
  if (daysLeft <= 14) return 'soon';
  return 'later';
}

export function urgencyLabel(daysLeft: number): string {
  const u = urgencyOf(daysLeft);
  return u === 'now' ? 'This week' : u === 'soon' ? 'Next two weeks' : 'Later';
}

/** The reasons of one match as a single readable line: "ICU • TX licence • Nights". */
export function reasonLine(match: RedeployMatchModel): string {
  return match.reasons.join(' • ');
}

/** The sentence a screen reader hears for one "Add to pipeline" button. */
export function addLabel(item: EndingSoonAssignmentModel, match: RedeployMatchModel): string {
  return `Add ${item.candidateName} to the pipeline for ${match.title}${match.facility ? ' at ' + match.facility : ''}`;
}

/** "Not interested on 2 Oct: asked again in spring" (the date is the day part of the ISO stamp; the note is optional). */
export function lastOutcomeText(outcome: RedeployOutcomeModel | null | undefined): string | null {
  if (!outcome) return null;
  const day = outcome.recordedAt.slice(0, 10);
  const who = outcome.recordedByName ? ` by ${outcome.recordedByName}` : '';
  const note = outcome.note?.trim() ? `: ${outcome.note.trim()}` : '';
  return `${outcomeLabel(outcome.outcome)} on ${day}${who}${note}`;
}

/** An assignment someone has already followed up on. */
export function isHandled(item: EndingSoonAssignmentModel): boolean {
  return !!item.lastOutcome;
}

export function visibleItems(items: EndingSoonAssignmentModel[], hideHandled: boolean): EndingSoonAssignmentModel[] {
  return hideHandled ? items.filter((i) => !isHandled(i)) : items;
}

/** One sentence for the top of the page. */
export function describeQueue(model: EndingSoonModel, shown: EndingSoonAssignmentModel[] = model.items): string {
  const total = shown.length;
  if (total === 0) return `No assignments end in the next ${model.days} days.`;
  const withJobs = shown.filter((i) => i.matches.length > 0).length;
  const people = total === 1 ? '1 assignment ends' : `${total} assignments end`;
  const jobs = withJobs === 0 ? 'none has a matching open job yet' : withJobs === total ? 'each has at least one matching open job' : `${withJobs} of them ${withJobs === 1 ? 'has' : 'have'} a matching open job`;
  return `${people} in the next ${model.days} days; ${jobs}.`;
}

/** What the note box allows: at most 500 characters. Returns an error sentence or null. */
export function noteError(note: string): string | null {
  return note.length > NOTE_MAX_LENGTH ? `Keep the note to ${NOTE_MAX_LENGTH} characters or fewer.` : null;
}
