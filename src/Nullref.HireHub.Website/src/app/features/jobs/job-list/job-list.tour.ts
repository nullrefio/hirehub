import { PageTour } from '../../../shared/tours';

/** Page tour for Jobs (Help > "Tour this page"). Wording follows the walk-through guide. */
export const JOBS_TOUR: PageTour = {
  id: 'jobs',
  title: 'Jobs',
  steps: [
    {
      title: 'Jobs',
      body:
        "A job is an open position you're filling, usually for a client. Each job has its own kickoff, scorecard and cards on the board.",
    },
    {
      target: '[data-tour="jobs-new"]',
      title: 'Open a job',
      body:
        "Click <strong>New job</strong> and enter the title, description, location and pay range. The pipeline and the confidential setting can't be changed later.",
      placement: 'left',
    },
    {
      target: '[data-tour="jobs-list"]',
      title: 'Your jobs',
      body:
        'Click a title to agree the kickoff with the client and set up the interview scorecard. <strong>Edit</strong> changes the job details.',
    },
    {
      target: '[data-tour="jobs-publish"]',
      title: 'Getting it on your careers site',
      body:
        'For now, HireHub support publishes a job, closes it or marks it filled, and sets up its hiring team. Send them the job title.',
    },
  ],
};
