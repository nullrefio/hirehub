import { SetupStatus } from '../../shared/models/setup';

export type SetupStepId = 'company' | 'policies' | 'roles' | 'pipelines' | 'defaults' | 'review' | 'job' | 'post' | 'team';

/** The two headings the wizard's step menu groups the steps under. */
export type SetupStepGroup = 'Workspace' | 'Go live';

export interface SetupStep {
  id: SetupStepId;
  /** Which menu heading the step sits under (and what "Step 1 of 8 · Workspace" names). */
  group: SetupStepGroup;
  /** Short label for the step indicator and the "Getting started" card. */
  title: string;
  /** Whether the backend's status says the step is done. Every flag is computed server-side from existing data, so the
   * wizard has no progress state of its own to lose. */
  done: (status: SetupStatus) => boolean;
}

export const SETUP_STEPS: readonly SetupStep[] = [
  { id: 'company', group: 'Workspace', title: 'Your company', done: (s) => s.companyProfileDone },
  // The five starter steps (policies to review) have no flag of their own: "Set up my workspace" on the review step is what creates the pipelines,
  // so a pipeline other than the seeded default (pipelineReady) is the only trace they leave. Until then they are not done.
  { id: 'policies', group: 'Workspace', title: 'Company policies', done: (s) => s.pipelineReady },
  { id: 'roles', group: 'Workspace', title: 'Roles', done: (s) => s.pipelineReady },
  { id: 'pipelines', group: 'Workspace', title: 'Hiring pipelines', done: (s) => s.pipelineReady },
  { id: 'defaults', group: 'Workspace', title: 'Included defaults', done: (s) => s.pipelineReady },
  { id: 'review', group: 'Workspace', title: 'Review and apply', done: (s) => s.pipelineReady },
  { id: 'job', group: 'Go live', title: 'Your first job', done: (s) => s.firstJobCreated },
  { id: 'post', group: 'Go live', title: 'Post it', done: (s) => s.firstJobPosted },
  { id: 'team', group: 'Go live', title: 'Bring your team', done: (s) => s.teammateAdded },
];

/** How many of the wizard's steps the status says are done. */
export function stepsDone(status: SetupStatus): number {
  return SETUP_STEPS.filter((step) => step.done(status)).length;
}

export function isSetupComplete(status: SetupStatus): boolean {
  return stepsDone(status) === SETUP_STEPS.length;
}

/** Where the wizard resumes: the first step that is not done, or the last step when everything is. */
export function firstIncompleteStep(status: SetupStatus): number {
  const index = SETUP_STEPS.findIndex((step) => !step.done(status));
  return index === -1 ? SETUP_STEPS.length - 1 : index;
}

/** The menu's groups in order, each with the indexes (into SETUP_STEPS) of its steps. */
export function stepGroups(): { name: SetupStepGroup; indexes: number[] }[] {
  const groups: { name: SetupStepGroup; indexes: number[] }[] = [];
  SETUP_STEPS.forEach((step, index) => {
    const last = groups[groups.length - 1];
    if (last && last.name === step.group) {
      last.indexes.push(index);
    } else {
      groups.push({ name: step.group, indexes: [index] });
    }
  });
  return groups;
}

/** Rough minutes per remaining step, for the "About 6 min left" line under the progress bar (8 steps is about 6 minutes). */
const MINUTES_PER_STEP = 0.75;

/** "About 6 min left" while steps remain, "All done" once none do. */
export function timeLeftLabel(done: number, total: number = SETUP_STEPS.length): string {
  const remaining = Math.max(total - done, 0);
  return remaining === 0 ? 'All done' : `About ${Math.max(Math.ceil(remaining * MINUTES_PER_STEP), 1)} min left`;
}
