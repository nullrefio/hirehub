import { Routes } from '@angular/router';

export const ADMIN_ROUTES: Routes = [
  {
    path: '',
    redirectTo: 'custom-fields',
    pathMatch: 'full',
  },
  {
    path: 'custom-fields',
    title: 'Custom Fields',
    loadComponent: () =>
      import('./custom-fields/custom-fields').then((m) => m.CustomFieldsComponent),
  },
  {
    path: 'users',
    title: 'Users',
    loadComponent: () => import('./users/users').then((m) => m.UsersComponent),
  },
  {
    path: 'company',
    title: 'Company',
    loadComponent: () => import('./company/company').then((m) => m.CompanyComponent),
  },
  {
    path: 'outcome-reasons',
    title: 'Outcome Reasons',
    loadComponent: () =>
      import('./outcome-reasons/outcome-reasons').then((m) => m.OutcomeReasonsComponent),
  },
  {
    path: 'email-templates',
    title: 'Email Templates',
    loadComponent: () =>
      import('./email-templates/email-templates').then((m) => m.EmailTemplatesComponent),
  },
  {
    path: 'offer-letter-templates',
    title: 'Offer Letter Templates',
    loadComponent: () =>
      import('./offer-letter-templates/offer-letter-templates').then(
        (m) => m.OfferLetterTemplatesComponent,
      ),
  },
  {
    path: 'offer-decline-reasons',
    title: 'Offer Decline Reasons',
    loadComponent: () =>
      import('./offer-decline-reasons/offer-decline-reasons').then(
        (m) => m.OfferDeclineReasonsComponent,
      ),
  },
  {
    path: 'cancellation-reasons',
    title: 'Cancellation Reasons',
    loadComponent: () =>
      import('./cancellation-reasons/cancellation-reasons').then((m) => m.CancellationReasonsComponent),
  },
  {
    path: 'pipelines',
    title: 'Pipelines',
    loadComponent: () => import('./pipelines/pipelines').then((m) => m.PipelinesComponent),
  },
  {
    path: 'automations',
    title: 'Automations',
    loadComponent: () =>
      import('./automations/automations').then((m) => m.AutomationsComponent),
  },
  {
    path: 'notifications',
    title: 'Slack & Teams',
    loadComponent: () =>
      import('./notifications/notifications').then((m) => m.NotificationsComponent),
  },
  {
    path: 'record-keeping',
    title: 'Record Keeping',
    loadComponent: () =>
      import('./record-keeping/record-keeping').then((m) => m.RecordKeepingComponent),
  },
  {
    path: 'application-integrity',
    title: 'Application Integrity',
    loadComponent: () =>
      import('./application-integrity/application-integrity').then(
        (m) => m.ApplicationIntegrityComponent,
      ),
  },
  {
    path: 'api-tokens',
    title: 'API Tokens',
    loadComponent: () => import('./api-tokens/api-tokens').then((m) => m.ApiTokensComponent),
  },
  {
    path: 'targets',
    title: 'Targets',
    loadComponent: () => import('./targets/targets').then((m) => m.TargetsComponent),
  },
  {
    path: 'integrations',
    title: 'Integrations',
    loadComponent: () =>
      import('./integrations/integrations').then((m) => m.IntegrationsComponent),
  },
  {
    path: 'source-spend',
    title: 'Source Spend',
    loadComponent: () => import('./source-spend/source-spend').then((m) => m.SourceSpendComponent),
  },
];
