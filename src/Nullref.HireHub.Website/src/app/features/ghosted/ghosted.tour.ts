import { PageTour } from '../../shared/tours';

/** Page tour for Ghosted candidates (Help > "Tour this page"). Wording follows the walk-through guide. */
export const GHOSTED_TOUR: PageTour = {
  id: 'ghosted',
  title: 'Ghosted candidates',
  steps: [
    {
      title: 'Close the loop',
      body:
        'Not hearing back is the most common candidate complaint. This list shows rejected or withdrawn candidates nobody has emailed yet.',
    },
    {
      target: '[data-tour="ghosted-table"]',
      title: "Who's waiting",
      body:
        "<strong>Days ghosted</strong> is how long they've been in Rejected or Withdrawn without an email. Open the board, find their card and send an email from its Emails tab.",
    },
    {
      title: 'Keep it empty',
      body:
        "Any email sent from the card removes them from this list. If it's always empty, check that an admin has turned on <strong>Surface ghosted candidates</strong> in Admin &gt; Company.",
    },
  ],
};
