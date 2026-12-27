import { PageTour } from '../../shared/tours';

/** Page tour for The board (Help > "Tour this page"). Wording follows the walk-through guide. */
export const BOARD_TOUR: PageTour = {
  id: 'board',
  title: 'The board',
  autoStart: true,
  steps: [
    {
      title: 'Welcome to the board',
      body:
        'Each column is a stage and each card is one candidate on one job. People who apply on your careers site appear as new cards in the first column.',
    },
    {
      target: '[data-tour="board-search"]',
      title: 'Find a card',
      body:
        'Search by candidate name or job title. Tick <strong>Flagged only</strong> to review applications that might be spam.',
    },
    {
      target: '[data-tour="board-assignees"]',
      title: 'Filter by assignee',
      body:
        'Click your initials to see just your cards. The dashed circle shows cards nobody is assigned to yet.',
    },
    {
      target: '[data-tour="board-columns"]',
      title: 'Move candidates',
      body:
        'Drag a card to another column, or click it to open its details. Moving to <strong>Rejected</strong> or <strong>Withdrawn</strong> asks for a reason first.',
      placement: 'top',
    },
    {
      target: '[data-tour="board-workflow"]',
      title: 'Explain the workflow',
      body:
        '<strong>Explain workflow</strong> opens a diagram of the stages and the moves your pipeline allows. Drop targets a card cannot move to are refused.',
    },
    {
      target: '[data-tour="board-select"]',
      title: 'Move many at once',
      body:
        '<strong>Select tickets</strong> lets you tick cards to <strong>Compare</strong> two to four candidates or add them to a hotlist, and, if you may move candidates, move up to 200 cards to one stage, optionally emailing each candidate a template.',
    },
    {
      title: 'Help is always here',
      body:
        'Click any <strong>?</strong> for a short explanation. You can replay this tour or turn hints off from the Help menu.',
    },
  ],
};
