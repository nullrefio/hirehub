import { StageMilestoneConstants } from '../../../api/models/stage-milestone-constants';
import { SummaryModel } from '../../../api/models/summary-model';
import { SummaryScopeConstants } from '../../../api/models/summary-scope-constants';
import { buildSummaryCards, milestoneLabel, noReplyText, stageDonutInputs, stageSentence } from './summary-model';

function summary(extra: Partial<SummaryModel> = {}): SummaryModel {
  return {
    scope: SummaryScopeConstants.Client,
    scopeId: 'c1',
    name: 'Mercy Health',
    openJobCount: 2,
    openOpeningCount: 5,
    activeCandidateCount: 9,
    candidatesByStage: [
      { milestone: StageMilestoneConstants.Screen, count: 3 },
      { milestone: StageMilestoneConstants.ClientSubmitted, count: 6 },
    ],
    activePlacementCount: 1,
    endingSoonCount: 1,
    endingSoonDays: 28,
    submittalsAwaitingCount: 4,
    submittalsNoReplyCount: 2,
    noReplyAfterHours: 48,
    requiredCredentialCount: 3,
    jobs: [],
    jobsTruncated: false,
    placements: [],
    placementsTruncated: false,
    ...extra,
  };
}

describe('summary model', () => {
  it('labels the client-submitted stage in words', () => {
    expect(milestoneLabel('ClientSubmitted')).toBe('Submitted to client');
    expect(milestoneLabel('Mystery')).toBe('Mystery');
  });

  it('turns the stage counts into donut inputs in the order sent', () => {
    expect(stageDonutInputs(summary()).map((x) => [x.label, x.value])).toEqual([['Screen', 3], ['Submitted to client', 6]]);
  });

  it('makes a client card a link narrowed to the client', () => {
    const cards = buildSummaryCards(summary());
    const jobs = cards.find((c) => c.key === 'open-jobs')!;
    expect(jobs.link).toBe('/jobs');
    expect(jobs.linkParams).toEqual({ clientId: 'c1', clientName: 'Mercy Health', open: '1' });
    expect(cards.find((c) => c.key === 'candidates')!.link).toBe('/board');
    expect(cards.find((c) => c.key === 'placements')!.link).toBe('/assignments/timeline');
    expect(cards.find((c) => c.key === 'ending-soon')!.linkParams).toEqual({ clientId: 'c1', clientName: 'Mercy Health' });
  });

  it('says whose requirements the credentials card counts: the client\'s and its facilities\' as well as the jobs\'', () => {
    const client = buildSummaryCards(summary()).find((c) => c.key === 'credentials')!;
    expect(client.value).toBe(3);
    expect(client.caption).toBe('types asked for');
    expect(client.note).toBe('By its open jobs, the client and its facilities');
    const job = buildSummaryCards(summary({ scope: SummaryScopeConstants.Job, requiredCredentialCount: 1 })).find((c) => c.key === 'credentials')!;
    expect(job.caption).toBe('type asked for');
    expect(job.note).toBe('By the job, its facility and its client');
  });

  it('says how many submittals have had no reply, in days', () => {
    const card = buildSummaryCards(summary()).find((c) => c.key === 'submittals')!;
    expect(card.value).toBe(4);
    expect(card.note).toBe('2 with no reply for over 2 days');
    expect(buildSummaryCards(summary({ submittalsNoReplyCount: 0 })).find((c) => c.key === 'submittals')!.note).toBeNull();
  });

  it('opens the Submittals list on the rows a client\'s card counts: waiting for the client, at this client', () => {
    const card = buildSummaryCards(summary()).find((c) => c.key === 'submittals')!;
    expect(card.link).toBe('/submittals');
    expect(card.linkParams).toEqual({ clientId: 'c1', clientName: 'Mercy Health', awaiting: '1' });
  });

  it('keeps a job\'s submittals card a plain number: the list cannot be narrowed to one job', () => {
    const card = buildSummaryCards(summary({ scope: SummaryScopeConstants.Job, scopeId: 'j1', name: 'ICU RN' })).find((c) => c.key === 'submittals')!;
    expect(card.link).toBeNull();
    expect(card.linkParams).toBeNull();
  });

  it('names the company\'s no-reply window in whole days, or in hours when it is not a whole number of days', () => {
    expect(noReplyText(48)).toBe('2 days');
    expect(noReplyText(24)).toBe('1 day');
    expect(noReplyText(72)).toBe('3 days');
    expect(noReplyText(36)).toBe('36 hours');
    expect(noReplyText(12)).toBe('12 hours');
    expect(noReplyText(1)).toBe('1 hour');
    const note = buildSummaryCards(summary({ noReplyAfterHours: 12 })).find((c) => c.key === 'submittals')!.note;
    expect(note).toBe('2 with no reply for over 12 hours');
  });

  it('has no open-jobs card for a job, and links to the job scorecard rather than a wider list', () => {
    const cards = buildSummaryCards(summary({ scope: SummaryScopeConstants.Job, scopeId: 'j1', name: 'ICU RN' }));
    expect(cards.some((c) => c.key === 'open-jobs')).toBe(false);
    expect(cards.find((c) => c.key === 'candidates')!.link).toBe('/jobs/j1/scorecard');
    expect(cards.find((c) => c.key === 'placements')!.link).toBeNull();
  });

  it('writes one sentence for the donut', () => {
    expect(stageSentence(summary())).toBe('9 candidates are in progress across 2 stages; the most (6) are at Submitted to client.');
    expect(stageSentence(summary({ activeCandidateCount: 0, candidatesByStage: [] }))).toBe('No candidates are in progress.');
  });
});
