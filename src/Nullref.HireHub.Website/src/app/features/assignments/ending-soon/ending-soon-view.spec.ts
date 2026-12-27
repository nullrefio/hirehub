import { RedeployOutcomeConstants } from '../../../api/models/redeploy-outcome-constants';
import { makeItem, makeMatch, makeOutcome, makeQueue } from './ending-soon-fixtures';
import {
  OUTCOME_CHOICES,
  addLabel,
  daysLeftText,
  describeQueue,
  isHandled,
  lastOutcomeText,
  noteError,
  outcomeLabel,
  reasonLine,
  urgencyLabel,
  urgencyOf,
  visibleItems,
} from './ending-soon-view';

describe('ending-soon-view', () => {
  it('writes the days left in words, including the last day', () => {
    expect(daysLeftText(0)).toBe('Last day today');
    expect(daysLeftText(1)).toBe('1 day left');
    expect(daysLeftText(21)).toBe('21 days left');
  });

  it('gives urgency a name as well as a level, with the edges at 7 and 14 days', () => {
    expect([urgencyOf(0), urgencyOf(7), urgencyOf(8), urgencyOf(14), urgencyOf(15)]).toEqual(['now', 'now', 'soon', 'soon', 'later']);
    expect(urgencyLabel(7)).toBe('This week');
    expect(urgencyLabel(14)).toBe('Next two weeks');
    expect(urgencyLabel(28)).toBe('Later');
  });

  it('joins the reasons into one line and names the person and job on the add button', () => {
    const match = makeMatch();
    expect(reasonLine(match)).toBe('ICU • TX licence • Starts 3 days after the end date');
    expect(addLabel(makeItem(), match)).toBe('Add Ada Nurse to the pipeline for ICU RN days at Oak Valley');
    expect(addLabel(makeItem(), makeMatch({ facility: null }))).toBe('Add Ada Nurse to the pipeline for ICU RN days');
  });

  it('offers the three outcomes with their words', () => {
    expect(OUTCOME_CHOICES.map((c) => c.label)).toEqual(['Not interested', 'Extending', 'Placed elsewhere']);
    expect(outcomeLabel(RedeployOutcomeConstants.PlacedElsewhere)).toBe('Placed elsewhere');
  });

  it('describes the last outcome with the day, who and the note, and nothing when there is none', () => {
    expect(lastOutcomeText(null)).toBeNull();
    expect(lastOutcomeText(makeOutcome())).toBe('Not interested on 2026-10-02 by Rae Recruiter: Wants a break');
    expect(lastOutcomeText(makeOutcome({ note: '  ', recordedByName: null, outcome: RedeployOutcomeConstants.Extending }))).toBe('Extending on 2026-10-02');
  });

  it('hides the ones with an outcome only when asked', () => {
    const handled = makeItem({ assignmentId: 'h', lastOutcome: makeOutcome() });
    const open = makeItem({ assignmentId: 'o' });
    expect(isHandled(handled)).toBe(true);
    expect(isHandled(open)).toBe(false);
    expect(visibleItems([handled, open], false).map((i) => i.assignmentId)).toEqual(['h', 'o']);
    expect(visibleItems([handled, open], true).map((i) => i.assignmentId)).toEqual(['o']);
  });

  it('summarises the queue in one sentence', () => {
    expect(describeQueue(makeQueue({ items: [], days: 14 }))).toBe('No assignments end in the next 14 days.');
    expect(describeQueue(makeQueue())).toBe('2 assignments end in the next 28 days; 1 of them has a matching open job.');
    const q = makeQueue({ items: [makeItem()] });
    expect(describeQueue(q)).toBe('1 assignment ends in the next 28 days; each has at least one matching open job.');
    expect(describeQueue(makeQueue({ items: [makeItem({ matches: [] })] }))).toBe('1 assignment ends in the next 28 days; none has a matching open job yet.');
  });

  it('limits the note to 500 characters', () => {
    expect(noteError('x'.repeat(500))).toBeNull();
    expect(noteError('x'.repeat(501))).toContain('500');
  });
});
