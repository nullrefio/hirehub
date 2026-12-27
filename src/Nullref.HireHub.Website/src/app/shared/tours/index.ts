/**
 * In-app help: page tours + per-user help preferences. Example for a page component:
 *
 *   import { PageTour, usePageTour } from '../../shared/tours';
 *
 *   const JOBS_TOUR: PageTour = {
 *     id: 'jobs', title: 'Jobs', autoStart: true,
 *     steps: [
 *       { title: 'Your jobs', body: 'Every open and draft role lives here.' },           // centered
 *       { target: '[data-tour="new-job"]', title: 'New job', body: 'Start a <strong>posting</strong>.', placement: 'left' },
 *     ],
 *   };
 *
 *   export class JobListComponent {
 *     constructor() { usePageTour(JOBS_TOUR); }
 *   }
 *
 *   <button data-tour="new-job">New job</button>
 *   <h2>Stages <app-hint title="Stages" guide="b1">What a stage is.</app-hint></h2>   // import HintComponent
 */
export * from './tour.model';
export { TourService, usePageTour, OPEN_DIALOG_SELECTOR, TOUR_AUTOSTART_DELAY_MS } from './tour.service';
export { HelpPreferencesService } from './help-preferences.service';
export { placeBeside } from './placement';
