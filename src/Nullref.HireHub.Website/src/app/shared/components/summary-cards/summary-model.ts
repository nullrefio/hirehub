import { SummaryModel } from '../../../api/models/summary-model';
import { StageMilestoneConstants } from '../../../api/models/stage-milestone-constants';
import { SummaryScopeConstants } from '../../../api/models/summary-scope-constants';
import { clientScopeParams } from '../../utils/client-scope';
import { DonutInput } from '../charts/donut-model';

/**
 * Chunk 57b: the pure view-model behind the Summary tab of a client and of a job (no Angular, so it is unit tested on its own). Every number becomes a card; a card that can be followed
 * carries the page and query it opens, so "every number is a link" is decided here in one place. Where a destination cannot yet be narrowed to the thing (the credential list, a
 * job's board), the card is a plain number, never a link to a wider list that would contradict it.
 */
export interface SummaryCard {
  key: string;
  label: string;
  value: number;
  caption: string;
  note: string | null;
  link: string | null;
  linkParams: Record<string, string> | null;
}

/** Words for each funnel stage. The wire name is the C# enum name; the sentence shown to people is not. */
export const MILESTONE_LABELS: Record<string, string> = {
  [StageMilestoneConstants.Sourced]: 'Sourced',
  [StageMilestoneConstants.Applied]: 'Applied',
  [StageMilestoneConstants.ApplicationReview]: 'Application review',
  [StageMilestoneConstants.Screen]: 'Screen',
  [StageMilestoneConstants.Assessment]: 'Assessment',
  [StageMilestoneConstants.ClientSubmitted]: 'Submitted to client',
  [StageMilestoneConstants.Interview]: 'Interview',
  [StageMilestoneConstants.Onsite]: 'Onsite',
  [StageMilestoneConstants.Offer]: 'Offer',
  [StageMilestoneConstants.Hired]: 'Hired',
  [StageMilestoneConstants.Archived]: 'Archived',
};

export function milestoneLabel(milestone: string): string {
  return MILESTONE_LABELS[milestone] ?? milestone;
}

/** The donut's inputs, in the funnel order the server sent. */
export function stageDonutInputs(summary: SummaryModel): DonutInput[] {
  return summary.candidatesByStage.map((s) => ({ key: s.milestone, label: milestoneLabel(s.milestone), value: s.count }));
}

function plural(n: number, one: string, many: string): string {
  return n === 1 ? one : many;
}

/** The company's no-reply window in words: whole days from a day up ("2 days"), hours under that or when it is not a whole number of days ("36 hours"). */
export function noReplyText(hours: number): string {
  if (hours >= 24 && hours % 24 === 0) {
    const days = hours / 24;
    return `${days} ${plural(days, 'day', 'days')}`;
  }
  return `${hours} ${plural(hours, 'hour', 'hours')}`;
}

/** The cards of the Summary tab, in reading order. */
export function buildSummaryCards(summary: SummaryModel): SummaryCard[] {
  const isClient = summary.scope === SummaryScopeConstants.Client;
  const scope = isClient ? clientScopeParams({ clientId: summary.scopeId, name: summary.name }) : null;
  const jobLink = isClient ? '/jobs' : null;
  const scorecard = !isClient ? `/jobs/${summary.scopeId}/scorecard` : null;

  const cards: SummaryCard[] = [];
  if (isClient) {
    cards.push({
      key: 'open-jobs',
      label: 'Open jobs',
      value: summary.openJobCount,
      caption: plural(summary.openJobCount, 'job', 'jobs'),
      note: null,
      link: jobLink,
      linkParams: scope ? { ...scope, open: '1' } : null,
    });
  }
  cards.push({
    key: 'openings',
    label: 'Open openings',
    value: summary.openOpeningCount,
    caption: plural(summary.openOpeningCount, 'position to fill', 'positions to fill'),
    note: null,
    link: isClient ? jobLink : scorecard,
    linkParams: isClient && scope ? { ...scope, open: '1' } : null,
  });
  cards.push({
    key: 'candidates',
    label: 'Live candidates',
    value: summary.activeCandidateCount,
    caption: plural(summary.activeCandidateCount, 'candidate in progress', 'candidates in progress'),
    note: null,
    link: isClient ? '/board' : scorecard,
    linkParams: scope,
  });
  cards.push({
    key: 'submittals',
    label: 'Submittals awaiting feedback',
    value: summary.submittalsAwaitingCount,
    caption: plural(summary.submittalsAwaitingCount, 'candidate waiting on the client', 'candidates waiting on the client'),
    note: summary.submittalsNoReplyCount > 0 ? `${summary.submittalsNoReplyCount} with no reply for over ${noReplyText(summary.noReplyAfterHours)}` : null,
    // 58b: a client's card opens the Submittals list on exactly the rows it counts (waiting for the client, at this client). A job's has no list narrowed to one job, so it stays a number.
    link: isClient ? '/submittals' : null,
    linkParams: scope ? { ...scope, awaiting: '1' } : null,
  });
  cards.push({
    key: 'placements',
    label: 'Active placements',
    value: summary.activePlacementCount,
    caption: plural(summary.activePlacementCount, 'person working now', 'people working now'),
    note: null,
    link: isClient ? '/assignments/timeline' : null,
    linkParams: scope,
  });
  cards.push({
    key: 'ending-soon',
    label: 'Ending soon',
    value: summary.endingSoonCount,
    caption: `in ${summary.endingSoonDays} days`,
    note: null,
    link: isClient ? '/assignments/ending-soon' : null,
    linkParams: scope,
  });
  cards.push({
    key: 'credentials',
    label: 'Required credentials',
    value: summary.requiredCredentialCount,
    caption: plural(summary.requiredCredentialCount, 'type asked for', 'types asked for'),
    note: isClient ? 'By its open jobs, the client and its facilities' : 'By the job, its facility and its client',
    link: '/credential-expiries',
    linkParams: null,
  });
  return cards;
}

/** One sentence for the donut: what it shows, and the biggest group. */
export function stageSentence(summary: SummaryModel): string {
  const stages = summary.candidatesByStage.filter((s) => s.count > 0);
  if (stages.length === 0) return 'No candidates are in progress.';
  const biggest = stages.reduce((a, b) => (b.count > a.count ? b : a));
  const total = summary.activeCandidateCount;
  return `${total} ${plural(total, 'candidate is', 'candidates are')} in progress across ${stages.length} ${plural(stages.length, 'stage', 'stages')}; the most (${biggest.count}) are at ${milestoneLabel(biggest.milestone)}.`;
}
