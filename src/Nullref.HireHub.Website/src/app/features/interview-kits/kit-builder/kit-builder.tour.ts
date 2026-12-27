import { PageTour } from '../../../shared/tours';

/** Page tour for Interview kit (Help > "Tour this page"). Wording follows the walk-through guide. */
export const KIT_BUILDER_TOUR: PageTour = {
  id: 'interview-kit',
  title: 'Interview kit',
  steps: [
    {
      title: 'Interview kit',
      body:
        'A kit tells one interview panel what to cover. Each interviewer then fills in a scorecard based on it.',
    },
    {
      target: '[data-tour="kit-focus"]',
      title: 'Focus attributes',
      body:
        "Tick up to 6 attributes from the job's scorecard. The <em>covered by other panels</em> badge helps you spread topics across interviews.",
    },
    {
      target: '[data-tour="kit-questions"]',
      title: 'Custom questions',
      body:
        'Add your own questions, and optionally tag each one to the attribute it tests.',
    },
    {
      target: '[data-tour="kit-actions"]',
      title: 'Save and share',
      body:
        "Click <strong>Create kit</strong>, then send interviewers the link behind <strong>Fill out your scorecard</strong>. This page isn't in the side menu.",
      placement: 'top',
    },
  ],
};
