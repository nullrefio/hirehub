import { PageTour } from '../../../shared/tours';

/**
 * The one admin tour that starts by itself: /admin lands on Custom Fields, so the setup roadmap
 * (walk-through "Setup roadmap" and A1-A12) is registered here. The admin menu lives in the app
 * shell, so the roadmap steps are centered rather than pointing at menu items.
 */
export const ADMIN_SETUP_TOUR: PageTour = {
  id: 'admin-setup',
  title: 'Admin setup',
  autoStart: true,
  steps: [
    {
      title: 'Welcome to Admin',
      body: "This is where you set up your workspace. You don't need every screen on day one. Here's the order that works, using the <strong>Admin</strong> menu on the left.",
    },
    {
      title: 'Required: the basics',
      body: '1. <strong>Company</strong>: profile and switches<br>2. <strong>Users</strong>: your team and their roles<br>3. <strong>Custom Fields</strong>: facts you track on every card<br>4. <strong>Email Templates</strong>',
    },
    {
      title: 'Required: rejections and offers',
      body: "5. <strong>Outcome Reasons</strong>: nobody can reject a candidate until one exists.<br>6. <strong>Offer Letter Templates</strong> (an offer can't be sent without one) and <strong>Offer Decline Reasons</strong>.",
    },
    {
      title: 'Optional, when you are ready',
      body: '<strong>Pipelines</strong>: checks and actions on stage moves.<br><strong>Automations</strong>: "when X happens, do Y".<br><strong>Record Keeping</strong> and <strong>Application Integrity</strong>: retention and spam.',
    },
    {
      target: '[data-tour="custom-fields-new"]',
      title: 'You are on Custom Fields',
      body: 'Add the facts your agency asks about every candidate, such as notice period or desired pay rate. Click <strong>New field</strong> to add one.',
      placement: 'left',
    },
    {
      title: 'Help is always here',
      body: 'Click any <strong>?</strong> for a short explanation. <strong>Help › Tour this page</strong> replays a page\'s tour, and <strong>Help</strong> also opens the full walk-through guide.',
    },
  ],
};
