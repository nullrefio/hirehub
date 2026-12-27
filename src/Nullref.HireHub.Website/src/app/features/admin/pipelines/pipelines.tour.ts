import { PageTour } from '../../../shared/tours';

/** Transitions, rules and effects, using the walk-through's two A9 examples. */
export const PIPELINES_TOUR: PageTour = {
  id: 'admin-pipelines',
  title: 'Pipeline workflow',
  steps: [
    {
      target: '[data-tour="pipelines-select"]',
      title: 'Optional: rules between stages',
      body: 'Every workspace starts with the Default pipeline. Without transitions, a card can move from any stage to any other. You only need this screen to add checks or actions to moves.',
    },
    {
      target: '[data-tour="pipelines-new-transition"]',
      title: 'A transition is one move',
      body: 'For example Screening → Interview. Choose <strong>(Any stage)</strong> as From to cover every route into a stage. Moves without a transition stay allowed.',
      placement: 'left',
    },
    {
      title: 'Rules check, effects act',
      body: 'A <strong>rule</strong> is checked before the move and can block it. An <strong>effect</strong> runs after the move. Open <strong>Rules &amp; effects</strong> on a transition to add them.',
    },
    {
      title: 'Example: send the interview invite',
      body: 'New transition Screening → Interview. Then <strong>Rules &amp; effects › Add effect</strong>: kind <strong>SendEmail</strong>, template "Interview invitation". Each move into Interview from Screening now emails the candidate.',
    },
    {
      title: 'Example: no offer without feedback',
      body: 'New transition Interview → Offer. <strong>Add rule</strong>: kind <strong>MinScorecards</strong>, minimum 1, plus a friendly error message. The move stays blocked until a scorecard is submitted.',
    },
    {
      title: 'Stages themselves',
      body: "Adding, renaming or reordering stages isn't in the app yet. Ask HireHub support; new stages then appear here and on the board automatically.",
    },
  ],
};
