import { PageTour } from '../../../shared/tours';

export const USERS_TOUR: PageTour = {
  id: 'admin-users',
  title: 'Users and roles',
  steps: [
    {
      target: '[data-tour="users-new"]',
      title: 'Add a team member',
      body: 'Click <strong>New user</strong> and enter their name, work email, a temporary password and one or more roles.',
      placement: 'left',
    },
    {
      title: 'No invitation email yet',
      body: "HireHub doesn't email new users. Give each person their sign-in email and temporary password yourself, for example by phone or chat.",
    },
    {
      target: '[data-tour="users-roles"]',
      title: 'Roles add up',
      body: '<strong>Admin</strong> can do everything. <strong>Recruiter</strong> works candidates, jobs and the board, including rejecting with a reason and emailing with templates. <strong>Manager</strong> sees the board and moves cards. Tick several roles to combine them: only Admin fills in scorecards and makes offers.',
    },
    {
      target: '[data-tour="users-actions"]',
      title: 'Change roles later',
      body: "Click the pencil next to a person to change their roles. Custom roles, or changing what a role can do, aren't in the app yet.",
      placement: 'left',
    },
  ],
};
