import { PageTour } from '../../../shared/tours';

/** Page tour for Candidates (Help > "Tour this page"). Wording follows the walk-through guide. */
export const CANDIDATES_TOUR: PageTour = {
  id: 'candidates',
  title: 'Candidates',
  steps: [
    {
      title: 'Candidates',
      body:
        "Every person in your workspace, including people who aren't on any board. Each person has one record, however many jobs they apply to.",
    },
    {
      target: '[data-tour="candidates-search"]',
      title: 'Search and filter',
      body:
        "Search by name or email. Tick <strong>In talent pool only</strong> to see people who aren't applying for anything right now.",
    },
    {
      target: '[data-tour="candidates-table"]',
      title: 'Tag and open',
      body:
        'Tick rows to tag several people at once. Click a name to open their profile: contact details, resume, tags, notes and timeline.',
    },
    {
      target: '[data-tour="candidates-csv"]',
      title: 'Import and export',
      body:
        "Export the list as CSV, or import up to 500 people per file. Imported and referred people join the talent pool, not a job's board.",
      placement: 'left',
    },
  ],
};
