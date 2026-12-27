import { PageTour } from '../../../shared/tours';

/** Page tour for Kickoff and scorecard (Help > "Tour this page"). Wording follows the walk-through guide. */
export const JOB_SCORECARD_TOUR: PageTour = {
  id: 'job-scorecard',
  title: 'Kickoff and scorecard',
  steps: [
    {
      title: "A job's page",
      body:
        "This page holds the job's kickoff, its posting history and the scorecard interviewers use.",
    },
    {
      target: '[data-tour="scorecard-kickoff"]',
      title: 'Agree the brief',
      body:
        'Click <strong>Create kickoff</strong> and write down the objectives (how many hires, by when) and the must-have qualifications agreed with the client.',
    },
    {
      target: '[data-tour="scorecard-signoff"]',
      title: 'Sign off',
      body:
        'The hiring manager, recruiter and coordinator each sign. A button only works for the person who holds that role on this job.',
    },
    {
      target: '[data-tour="scorecard-posting"]',
      title: 'Posting history',
      body:
        'A record of the title, location and pay range each time the job was published to your careers site.',
    },
    {
      target: '[data-tour="scorecard-scorecard"]',
      title: 'Build the scorecard',
      body:
        'Add up to 4 categories with up to 6 attributes each. Interview kits are built from this list, so set it up before the first interview.',
    },
  ],
};
