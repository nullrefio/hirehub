import { PageTour } from '../../shared/tours';

/** Page tour for Recruiting analytics (Help > "Tour this page"). Wording follows the walk-through guide. */
export const ANALYTICS_TOUR: PageTour = {
  id: 'analytics',
  title: 'Recruiting analytics',
  steps: [
    {
      title: 'Recruiting analytics',
      body:
        "Reports on your funnel, sources, speed and current pipeline. They're grouped three ways, so only compare numbers within the same group.",
    },
    {
      target: '[data-tour="analytics-filters"]',
      title: 'Choose what to report on',
      body:
        'Pick one job or All Requisitions, and a date range. <strong>Default 90 Days</strong> resets the dates.',
    },
    {
      target: '[data-tour="analytics-tabs"]',
      title: 'Reports, Flow and Stage time',
      body:
        '<strong>Flow</strong> shows how many candidates sat in each stage on each day, so you can see a queue building. <strong>Stage time</strong> shows how long each candidate stayed in one stage. Both use one job and their own dates.',
    },
    {
      target: '[data-tour="analytics-cohort"]',
      title: 'Cohort reports',
      body:
        'Follow candidates from the date they entered the pipeline. <em>Insufficient data</em> means the group is too small for a fair percentage.',
    },
    {
      target: '[data-tour="analytics-activity"]',
      title: 'Activity reports',
      body:
        'Count events such as hires by the date they happened: time to fill, time to hire, hires over time and interviewer load.',
    },
    {
      target: '[data-tour="analytics-snapshot"]',
      title: 'Snapshot reports',
      body:
        "The board as it is right now, including who has waited too long in a stage. The date range doesn't apply here.",
    },
  ],
};
