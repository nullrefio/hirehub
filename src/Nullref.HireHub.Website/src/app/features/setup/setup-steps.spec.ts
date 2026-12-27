import { SetupStatus } from '../../shared/models/setup';
import { SETUP_STEPS, firstIncompleteStep, isSetupComplete, stepGroups, stepsDone, timeLeftLabel } from './setup-steps';

const status = (over: Partial<SetupStatus> = {}): SetupStatus => ({
  companyProfileDone: false,
  pipelineReady: false,
  firstJobCreated: false,
  firstJobPosted: false,
  teammateAdded: false,
  ...over,
});

describe('setup steps', () => {
  it('has the steps in wizard order, the five starter steps between company and first job', () => {
    expect(SETUP_STEPS.map((s) => s.id)).toEqual(['company', 'policies', 'roles', 'pipelines', 'defaults', 'review', 'job', 'post', 'team']);
  });

  it('maps each step to its own status flag', () => {
    const flags: [string, Partial<SetupStatus>][] = [
      ['company', { companyProfileDone: true }],
      ['job', { firstJobCreated: true }],
      ['post', { firstJobPosted: true }],
      ['team', { teammateAdded: true }],
    ];
    for (const [id, over] of flags) {
      const step = SETUP_STEPS.find((s) => s.id === id)!;
      expect(step.done(status()), id).toBe(false);
      expect(step.done(status(over)), id).toBe(true);
      expect(stepsDone(status(over)), id).toBe(1);
    }
  });

  it('marks the five starter steps done together, once a pipeline beyond the seeded default exists', () => {
    for (const id of ['policies', 'roles', 'pipelines', 'defaults', 'review']) {
      const step = SETUP_STEPS.find((x) => x.id === id)!;
      expect(step.done(status()), id).toBe(false);
      expect(step.done(status({ pipelineReady: true })), id).toBe(true);
    }
    expect(stepsDone(status({ pipelineReady: true }))).toBe(5);
  });

  it('counts done steps and knows when setup is complete', () => {
    expect(stepsDone(status())).toBe(0);
    expect(isSetupComplete(status())).toBe(false);
    expect(stepsDone(status({ companyProfileDone: true, firstJobCreated: true, teammateAdded: true }))).toBe(3);
    const all = status({ companyProfileDone: true, pipelineReady: true, firstJobCreated: true, firstJobPosted: true, teammateAdded: true });
    expect(stepsDone(all)).toBe(SETUP_STEPS.length);
    expect(isSetupComplete(all)).toBe(true);
  });

  describe('firstIncompleteStep (where the wizard resumes)', () => {
    it('starts at the first step for a brand-new tenant', () => {
      expect(firstIncompleteStep(status())).toBe(0);
    });

    it('resumes after the steps that are done', () => {
      expect(firstIncompleteStep(status({ companyProfileDone: true }))).toBe(1);
      expect(firstIncompleteStep(status({ companyProfileDone: true, pipelineReady: true }))).toBe(6);
      expect(firstIncompleteStep(status({ companyProfileDone: true, pipelineReady: true, firstJobCreated: true }))).toBe(7);
    });

    it('resumes at the first gap, not the first step after the last done one', () => {
      expect(firstIncompleteStep(status({ pipelineReady: true, firstJobCreated: true }))).toBe(0);
      expect(firstIncompleteStep(status({ companyProfileDone: true, firstJobCreated: true }))).toBe(1);
    });

    it('stays on the last step when everything is done', () => {
      const all = status({ companyProfileDone: true, pipelineReady: true, firstJobCreated: true, firstJobPosted: true, teammateAdded: true });
      expect(firstIncompleteStep(all)).toBe(SETUP_STEPS.length - 1);
    });
  });

  it('groups the menu as Workspace (company and the five starter steps) then Go live (job, post, team)', () => {
    expect(stepGroups()).toEqual([
      { name: 'Workspace', indexes: [0, 1, 2, 3, 4, 5] },
      { name: 'Go live', indexes: [6, 7, 8] },
    ]);
  });

  it('estimates the time left from the steps still to do', () => {
    expect(timeLeftLabel(0)).toBe('About 7 min left');
    expect(timeLeftLabel(5)).toBe('About 3 min left');
    expect(timeLeftLabel(8)).toBe('About 1 min left');
    expect(timeLeftLabel(9)).toBe('All done');
  });
});
