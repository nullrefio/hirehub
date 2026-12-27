import { Routes } from '@angular/router';
import { AppShellComponent } from './core/layout/app-shell/app-shell';
import { authGuard } from './core/guards/auth.guard';
import { roleGuard } from './core/guards/role.guard';
import { candidateSessionGuard } from './core/guards/candidate-session.guard';
import { Permission } from './core/auth/auth.models';
import { ADMIN_ACCESS_PERMISSIONS } from './core/auth/admin-access';
import { candidateMessagesMatcher, staffMessagesMatcher } from './shared/components/messaging/messaging-routes';

export const routes: Routes = [
  {
    // Public marketing site + sign-in/signup, all sharing MarketingLayoutComponent's header and
    // footer. Empty-path parent: when no child matches (e.g. '/board'), the router backtracks and
    // tries the AppShellComponent parent further down. Candidate-facing tenant pages (careers,
    // portal, scheduling, offers) stay outside this layout on purpose -- they carry the tenant's
    // brand, not HireHub's. See features/marketing/marketing-layout/marketing-layout.ts.
    path: '',
    loadComponent: () =>
      import('./features/marketing/marketing-layout/marketing-layout').then(
        (m) => m.MarketingLayoutComponent,
      ),
    children: [
      {
        path: '',
        pathMatch: 'full',
        title: 'HireHub | Applicant tracking for small teams',
        loadComponent: () =>
          import('./features/marketing/home/home').then((m) => m.HomeComponent),
      },
      {
        path: 'product',
        title: 'Product | HireHub',
        loadComponent: () =>
          import('./features/marketing/product/product').then((m) => m.ProductComponent),
      },
      {
        path: 'why-hirehub',
        title: 'Why HireHub',
        loadComponent: () => import('./features/marketing/why/why').then((m) => m.WhyComponent),
      },
      {
        path: 'who-its-for',
        title: "Who it's for | HireHub",
        loadComponent: () => import('./features/marketing/who/who').then((m) => m.WhoComponent),
      },
      {
        path: 'security',
        title: 'Security & compliance | HireHub',
        loadComponent: () =>
          import('./features/marketing/security/security').then((m) => m.SecurityComponent),
      },
      {
        path: 'candidate-experience',
        title: 'Candidate experience | HireHub',
        loadComponent: () =>
          import('./features/marketing/candidate-experience/candidate-experience').then((m) => m.CandidateExperienceComponent),
      },
      {
        path: 'reporting',
        title: 'Reporting | HireHub',
        loadComponent: () =>
          import('./features/marketing/reporting/reporting').then((m) => m.ReportingComponent),
      },
      {
        path: 'compliance',
        title: 'Compliance | HireHub',
        loadComponent: () =>
          import('./features/marketing/compliance/compliance').then((m) => m.ComplianceComponent),
      },
      {
        path: 'integrations',
        title: 'Integrations & API | HireHub',
        loadComponent: () =>
          import('./features/marketing/integrations/integrations').then((m) => m.IntegrationsComponent),
      },
      {
        path: 'healthcare',
        title: 'Healthcare hiring | HireHub',
        loadComponent: () =>
          import('./features/marketing/healthcare/healthcare').then((m) => m.HealthcareComponent),
      },
      {
        path: 'ai',
        title: 'Our AI stance | HireHub',
        loadComponent: () =>
          import('./features/marketing/ai/ai').then((m) => m.AiComponent),
      },
      {
        path: 'about',
        title: 'About | HireHub',
        loadComponent: () =>
          import('./features/marketing/about/about').then((m) => m.AboutComponent),
      },
      {
        path: 'contact',
        title: 'Contact | HireHub',
        loadComponent: () =>
          import('./features/marketing/contact/contact').then((m) => m.ContactComponent),
      },
      {
        path: 'changelog',
        title: 'Changelog | HireHub',
        loadComponent: () =>
          import('./features/marketing/changelog/changelog').then((m) => m.ChangelogComponent),
      },
      {
        path: 'switch',
        title: 'Switch to HireHub',
        loadComponent: () =>
          import('./features/marketing/switch/switch').then((m) => m.SwitchComponent),
      },
      {
        path: 'terms',
        title: 'Terms of service (draft) | HireHub',
        data: { legal: 'terms' },
        loadComponent: () =>
          import('./features/marketing/legal/legal-page').then((m) => m.LegalPageComponent),
      },
      {
        path: 'privacy',
        title: 'Privacy policy (draft) | HireHub',
        data: { legal: 'privacy' },
        loadComponent: () =>
          import('./features/marketing/legal/legal-page').then((m) => m.LegalPageComponent),
      },
      {
        path: 'privacy-app',
        title: 'Privacy policy: mobile app (draft) | HireHub',
        data: { legal: 'privacy-app' },
        loadComponent: () =>
          import('./features/marketing/legal/legal-page').then((m) => m.LegalPageComponent),
      },
      {
        path: 'cookies',
        title: 'Cookie policy (draft) | HireHub',
        data: { legal: 'cookies' },
        loadComponent: () =>
          import('./features/marketing/legal/legal-page').then((m) => m.LegalPageComponent),
      },
      {
        path: 'dpa',
        title: 'Data processing addendum (draft) | HireHub',
        data: { legal: 'dpa' },
        loadComponent: () =>
          import('./features/marketing/legal/legal-page').then((m) => m.LegalPageComponent),
      },
      {
        path: 'demo',
        title: 'Live demo | HireHub',
        loadComponent: () => import('./features/marketing/demo/demo').then((m) => m.DemoComponent),
      },
      {
        path: 'login',
        title: 'Sign in | HireHub',
        loadComponent: () =>
          import('./features/auth/login/login').then((m) => m.LoginComponent),
      },
      {
        path: 'create-tenant',
        title: 'Create your workspace | HireHub',
        loadComponent: () =>
          import('./features/tenant/create-tenant/create-tenant').then(
            (m) => m.CreateTenantComponent,
          ),
      },
      { path: 'signup', redirectTo: 'create-tenant' },
    ],
  },
  {
    path: 'careers/:tenantSlug',
    loadComponent: () =>
      import('./features/careers/job-list/job-list').then((m) => m.JobListComponent),
  },
  {
    // Chunk 49a: the iframe widget (public/embed/hirehub-jobs.js). No layout, no chrome.
    path: 'careers/:tenantSlug/embed',
    title: 'Open positions',
    loadComponent: () =>
      import('./features/careers/embed/careers-embed').then((m) => m.CareersEmbedComponent),
  },
  {
    path: 'careers/:tenantSlug/jobs/:jobId',
    loadComponent: () =>
      import('./features/careers/job-detail/job-detail').then((m) => m.JobDetailComponent),
  },
  {
    path: 'careers/:tenantSlug/jobs/:jobId/apply',
    loadComponent: () =>
      import('./features/careers/apply/apply').then((m) => m.ApplyComponent),
  },
  {
    path: 'careers/:tenantSlug/my',
    title: 'Check my applications',
    loadComponent: () =>
      import('./features/candidate-hub/sign-in/sign-in').then((m) => m.CandidateSignInComponent),
  },
  {
    path: 'set-password/:tenantSlug',
    title: 'Choose your password',
    loadComponent: () =>
      import('./features/set-password/set-password').then((m) => m.SetPasswordComponent),
  },
  {
    path: 'act/:tenantSlug',
    title: 'Review request',
    loadComponent: () =>
      import('./features/staff-action/staff-action').then((m) => m.StaffActionComponent),
  },
  {
    path: 'careers/:tenantSlug/my/verify',
    title: 'Sign in',
    loadComponent: () =>
      import('./features/candidate-hub/verify/verify').then((m) => m.CandidateVerifyComponent),
  },
  {
    path: 'careers/:tenantSlug/my/applications',
    title: 'My applications',
    canActivate: [candidateSessionGuard],
    loadComponent: () =>
      import('./features/candidate-hub/applications/applications').then(
        (m) => m.CandidateApplicationsComponent,
      ),
  },
  {
    // "Message the recruiter" for one application: ?ticketId=. Declared before the matcher route
    // below so 'new' is never read as a conversation id.
    path: 'careers/:tenantSlug/my/messages/new',
    title: 'Message the recruiter',
    canActivate: [candidateSessionGuard],
    loadComponent: () =>
      import('./features/candidate-hub/message-new/message-new').then(
        (m) => m.CandidateMessageNewComponent,
      ),
  },
  {
    // careers/:tenantSlug/my/messages and careers/:tenantSlug/my/messages/:conversationId as ONE
    // route (a matcher), so opening a conversation does not rebuild the inbox.
    matcher: candidateMessagesMatcher,
    title: 'Messages',
    canActivate: [candidateSessionGuard],
    loadComponent: () =>
      import('./features/candidate-hub/messages/messages').then((m) => m.CandidateMessagesComponent),
  },
  {
    path: 'careers/:tenantSlug/portal/:token',
    loadComponent: () =>
      import('./features/portal/candidate-portal').then((m) => m.CandidatePortalComponent),
  },
  {
    path: 'portal/:tenantSlug/:token',
    loadComponent: () =>
      import('./features/portal/candidate-portal').then((m) => m.CandidatePortalComponent),
  },
  {
    path: 'careers/:tenantSlug/scheduling/:token',
    loadComponent: () =>
      import('./features/scheduling/scheduling').then((m) => m.SchedulingComponent),
  },
  {
    path: 'scheduling/:tenantSlug/:token',
    loadComponent: () =>
      import('./features/scheduling/scheduling').then((m) => m.SchedulingComponent),
  },
  {
    path: 'careers/:tenantSlug/offers/:token',
    loadComponent: () =>
      import('./features/offers/offer-acceptance').then((m) => m.OfferAcceptanceComponent),
  },
  {
    path: 'offers/:tenantSlug/:token',
    loadComponent: () =>
      import('./features/offers/offer-acceptance').then((m) => m.OfferAcceptanceComponent),
  },
  {
    // First-run setup wizard (Chunk 48). Deliberately OUTSIDE AppShellComponent: until the workspace is set up there is nothing
    // in the main menu to use, so the wizard brings its own step menu and takes the whole window. Finishing or skipping goes to
    // /board, which is inside the shell, so the normal left menu appears again. Every call it makes needs ManageCompanySettings
    // (setup/status, company), so the route needs it too.
    path: 'setup',
    title: 'Set up HireHub',
    canActivate: [authGuard, roleGuard],
    data: {
      permissions: [Permission.ManageCompanySettings],
    },
    loadComponent: () => import('./features/setup/setup').then((m) => m.SetupComponent),
  },
  {
    // TV wallboard (Chunk 63e). Deliberately OUTSIDE AppShellComponent: a screen on a wall takes the whole window, with no menu. authGuard only: GET wallboard needs a signed-in staff user and no permission, and the server
    // decides what it carries (counts and staff names; a candidate's name only when the company allows it).
    path: 'wallboard',
    title: 'Wallboard | HireHub',
    canActivate: [authGuard],
    loadComponent: () => import('./features/wallboard/wallboard').then((m) => m.WallboardComponent),
  },
  {
    // Kiosk wallboard (follow-up to 63e): the same page for a TV with no sign-in, `/wallboard/:tenantSlug#k=TOKEN`. No guard: the token in the URL fragment is the credential, sent to the API as the X-Kiosk-Token header.
    path: 'wallboard/:tenantSlug',
    title: 'Wallboard | HireHub',
    loadComponent: () => import('./features/wallboard/wallboard').then((m) => m.WallboardComponent),
  },
  {
    path: '',
    component: AppShellComponent,
    children: [
      {
        // My Desk (Chunk 55a): the default page after a staff sign-in. authGuard only: GET desk/me needs a signed-in user and no permission, and the server leaves out what the caller may not see.
        path: 'desk',
        title: 'My Desk',
        canActivate: [authGuard],
        loadComponent: () => import('./features/desk/desk').then((m) => m.DeskComponent),
      },
      {
        // Clients (Chunk 57a): authGuard only. GET clients needs a signed-in staff user and no permission; the add/edit buttons need ManageClients and the server enforces it.
        path: 'clients',
        title: 'Clients',
        canActivate: [authGuard],
        loadComponent: () => import('./features/clients/client-list').then((m) => m.ClientListComponent),
      },
      {
        // The client page (Chunk 57b): Summary / Facilities / Contacts / Jobs / Placements. Same gate as the list: authGuard only; the server limits the summary to what the viewer may see.
        path: 'clients/:id',
        title: 'Client',
        canActivate: [authGuard],
        loadComponent: () => import('./features/clients/client-page').then((m) => m.ClientPageComponent),
      },
      {
        // The Submittals list (Chunk 58b): authGuard only, like the board it follows. GET submittals is the job-scoped board gate on the server, which returns only the tickets the viewer may see.
        path: 'submittals',
        title: 'Submittals',
        canActivate: [authGuard],
        loadComponent: () => import('./features/submittals/submittals-page').then((m) => m.SubmittalsPageComponent),
      },
      {
        // The Queues page (Chunk 60b): authGuard only, like the board it follows. The queues endpoints are the job-scoped board gate on the server, which returns only the tickets the viewer may see.
        path: 'queues',
        title: 'Queues',
        canActivate: [authGuard],
        loadComponent: () => import('./features/queues/queues-page').then((m) => m.QueuesPageComponent),
      },
      {
        // The Calendar (Chunk 61): authGuard only, like Queues. The calendar endpoints are the job-scoped board gate on the server, which returns only the events the viewer may see (assignments and credential expiries also need ViewCandidates there).
        path: 'calendar',
        title: 'Calendar',
        canActivate: [authGuard],
        loadComponent: () => import('./features/calendar/calendar-page').then((m) => m.CalendarPageComponent),
      },
      {
        // Hotlists (Chunk 59b): authGuard only. The server decides which lists and which entries the caller may see (a private list of someone else is a 404).
        path: 'hotlists',
        title: 'Hotlists',
        canActivate: [authGuard],
        loadComponent: () => import('./features/hotlists/hotlist-list').then((m) => m.HotlistListComponent),
      },
      {
        path: 'hotlists/:id',
        title: 'Hotlist',
        canActivate: [authGuard],
        loadComponent: () => import('./features/hotlists/hotlist-detail').then((m) => m.HotlistDetailComponent),
      },
      {
        path: 'board',
        title: 'Board',
        canActivate: [authGuard],
        loadComponent: () => import('./features/board/board').then((m) => m.BoardComponent),
      },
      {
        // Stalled-candidate SLA digest deep link (TIER0-CHUNK18-SPEC.md -- StaleCandidateAlertService
        // builds "{AppBaseUrl}/tickets/{ticketId}" links; this is that route). Reuses
        // BoardComponent itself rather than a separate single-ticket page -- board.ts reads the
        // ticketId route param and auto-opens TicketDetailComponent for it once the board's own
        // (already visibility-scoped) GET /tickets/board fetch resolves. Same authorization as
        // 'board' above -- authGuard only, no roleGuard/permissions -- since it is the same page.
        path: 'tickets/:ticketId',
        title: 'Board',
        canActivate: [authGuard],
        loadComponent: () => import('./features/board/board').then((m) => m.BoardComponent),
      },
      {
        // "Refer a candidate" (TIER0-CHUNK14-SPEC.md §0 Decision 7, Chunk 14 Part B) --
        // deliberately gated by authGuard ONLY -- no roleGuard, no `data: { permissions }` at
        // all. POST /candidates/refer is [Authorize] + [HasPermissionSkipValidate]
        // server-side: ANY authenticated user, regardless of role or permissions, must be
        // able to reach this page -- that is the entire point of an employee referral
        // program. This is the first route in this app with that shape -- do not "fix" this
        // by adding roleGuard/permissions back in.
        path: 'refer',
        title: 'Refer a candidate',
        canActivate: [authGuard],
        loadComponent: () =>
          import('./features/referrals/refer-candidate/refer-candidate').then(
            (m) => m.ReferCandidateComponent,
          ),
      },
      {
        // Recruiter inbox: /messages and /messages/:conversationId as ONE route (a matcher), so
        // opening a conversation does not rebuild the inbox. Reading needs ViewCandidates.
        matcher: staffMessagesMatcher,
        title: 'Messages',
        canActivate: [authGuard, roleGuard],
        data: {
          permissions: [Permission.ViewCandidates],
        },
        loadComponent: () => import('./features/messages/messages').then((m) => m.MessagesComponent),
      },
      {
        path: 'analytics',
        title: 'Analytics',
        canActivate: [authGuard, roleGuard],
        data: {
          permissions: [Permission.ViewAnalytics],
        },
        loadComponent: () =>
          import('./features/analytics/analytics').then((m) => m.AnalyticsComponent),
      },
      {
        // Chunk 53b: credential expiry radar (stacked weekly bar chart + table). Reading needs ViewCandidates; the reminder button is shown for EditCandidates.
        path: 'credential-expiries',
        title: 'Credential expiries',
        canActivate: [authGuard, roleGuard],
        data: {
          permissions: [Permission.ViewCandidates],
        },
        loadComponent: () =>
          import('./features/credentials/expiry-radar/expiry-radar').then((m) => m.ExpiryRadarComponent),
      },
      {
        // Chunk 54b: assignment timeline (Gantt). Reading needs ViewCandidates; the drag-to-extend handle is shown for EditCandidates.
        path: 'assignments/timeline',
        title: 'Assignment timeline',
        canActivate: [authGuard, roleGuard],
        data: {
          permissions: [Permission.ViewCandidates],
        },
        loadComponent: () =>
          import('./features/assignments/timeline/assignment-timeline').then((m) => m.AssignmentTimelineComponent),
      },
      {
        // Chunk 54c: ending-soon redeployment queue. Reading needs ViewCandidates; adding to a pipeline and logging an outcome are EditCandidates (the server checks both).
        path: 'assignments/ending-soon',
        title: 'Ending soon',
        canActivate: [authGuard, roleGuard],
        data: {
          permissions: [Permission.ViewCandidates],
        },
        loadComponent: () =>
          import('./features/assignments/ending-soon/ending-soon').then((m) => m.EndingSoonComponent),
      },
      {
        path: 'ghosted',
        title: 'Ghosted candidates',
        canActivate: [authGuard, roleGuard],
        data: {
          permissions: [Permission.ViewCandidates],
        },
        loadComponent: () =>
          import('./features/ghosted/ghosted').then((m) => m.GhostedComponent),
      },
      {
        // Tenant-wide offer-approvals queue (staff-facing follow-up to Chunk 11B's own
        // offer-builder/status-timeline piece, 2026-09-25) -- every currently-PendingApproval
        // Offer across every job the caller can see. Gated on ApproveOffer alone, same shape as
        // 'ghosted' above.
        path: 'approvals',
        title: 'Offer approvals',
        canActivate: [authGuard, roleGuard],
        data: {
          permissions: [Permission.ApproveOffer],
        },
        loadComponent: () =>
          import('./features/approvals/approvals').then((m) => m.ApprovalsComponent),
      },
      {
        // Comparable-positions compliance lookup (TIER0-CHUNK21-SPEC.md §0 Decision 15/16,
        // Website/AGENTS.md's Chunk 21 design notes). Deliberately a top-level route, not
        // nested under 'admin' -- see features/record-keeping/comparable-positions/
        // comparable-positions.ts's own doc comment for why.
        path: 'comparable-positions',
        title: 'Comparable positions',
        canActivate: [authGuard, roleGuard],
        data: {
          permissions: [Permission.ViewAuditLog],
        },
        loadComponent: () =>
          import('./features/record-keeping/comparable-positions/comparable-positions').then(
            (m) => m.ComparablePositionsComponent,
          ),
      },
      {
        // Staff-facing candidate list (TIER0-CHUNK14-SPEC.md Part A) — a real gap this session
        // confirmed by direct investigation: Website/AGENTS.md's Chunk 14 design note claimed
        // this could "reuse the existing candidate list/grid", which turned out to be false
        // (no such page existed anywhere in this app before this route). Placed before
        // 'candidates/:id' since it's the more specific literal segment, though Angular
        // resolves these two patterns unambiguously by segment count either way.
        path: 'candidates',
        title: 'Candidates',
        canActivate: [authGuard, roleGuard],
        data: {
          permissions: [Permission.ViewCandidates],
        },
        loadComponent: () =>
          import('./features/candidates/candidate-list/candidate-list').then(
            (m) => m.CandidateListComponent,
          ),
        // The profile is a popup dialog rendered by the list's <router-outlet>, so the list stays
        // visible behind it and the URL (/candidates/:id) remains deep-linkable.
        children: [
          {
            path: ':id',
            loadComponent: () =>
              import('./features/candidates/candidate-profile/candidate-profile').then(
                (m) => m.CandidateProfileComponent,
              ),
          },
        ],
      },
      {
        path: 'jobs',
        title: 'Jobs',
        canActivate: [authGuard, roleGuard],
        data: {
          permissions: [Permission.ManageJobs],
        },
        loadComponent: () =>
          import('./features/jobs/job-list/job-list').then((m) => m.JobListComponent),
        // The create/edit form is a popup dialog rendered by the list's <router-outlet>.
        children: [
          {
            path: 'new',
            title: 'New job',
            loadComponent: () =>
              import('./features/jobs/job-form/job-form').then((m) => m.JobFormComponent),
          },
          {
            path: ':id/edit',
            title: 'Edit job',
            loadComponent: () =>
              import('./features/jobs/job-form/job-form').then((m) => m.JobFormComponent),
          },
        ],
      },
      {
        // Chunk 49c: printable job flyer with a QR code. Same gate as the job list that links to it.
        path: 'jobs/:id/flyer',
        title: 'Job flyer',
        canActivate: [authGuard, roleGuard],
        data: {
          permissions: [Permission.ManageJobs],
        },
        loadComponent: () =>
          import('./features/jobs/job-flyer/job-flyer').then((m) => m.JobFlyerComponent),
      },
      {
        path: 'jobs/:id/scorecard',
        title: 'Job scorecard',
        canActivate: [authGuard, roleGuard],
        data: {
          permissions: [Permission.ManageJobs],
        },
        loadComponent: () =>
          import('./features/jobs/job-scorecard/job-scorecard').then(
            (m) => m.JobScorecardComponent,
          ),
      },
      {
        // Interview-kit builder for one InterviewPanel (TIER0-CHUNK11-SPEC.md §0 Decision 5).
        // Keyed by both ticketId and panelId — InterviewKitController's own route is keyed
        // purely by panelId, but this page also needs the ticket's jobId (for the job's
        // scorecard) and the ticket-scoped coverage-count endpoint, neither reachable from
        // panelId alone client-side. Gated on ManageJobs to match InterviewKitController's own
        // write gate (Create/Update).
        path: 'tickets/:ticketId/interview-panels/:panelId/kit',
        title: 'Interview kit',
        canActivate: [authGuard, roleGuard],
        data: {
          permissions: [Permission.ManageJobs],
        },
        loadComponent: () =>
          import('./features/interview-kits/kit-builder/kit-builder').then(
            (m) => m.KitBuilderComponent,
          ),
      },
      {
        // The caller's own scorecard submission for that kit. Gated on SubmitScorecard to
        // match ScorecardSubmissionController's "mine" write actions.
        path: 'tickets/:ticketId/interview-panels/:panelId/kit/submission',
        title: 'Scorecard',
        canActivate: [authGuard, roleGuard],
        data: {
          permissions: [Permission.SubmitScorecard],
        },
        loadComponent: () =>
          import('./features/interview-kits/scorecard-submission/scorecard-submission-form').then(
            (m) => m.ScorecardSubmissionFormComponent,
          ),
      },
      {
        // The submission review list. Gated on [SubmitScorecard, ViewScorecards] — roleGuard
        // passes on ANY match, matching ScorecardSubmissionController.List's own
        // [HasPermission(SubmitScorecard, ViewScorecards)] OR-gate.
        path: 'tickets/:ticketId/interview-panels/:panelId/kit/submissions',
        title: 'Scorecard submissions',
        canActivate: [authGuard, roleGuard],
        data: {
          permissions: [Permission.SubmitScorecard, Permission.ViewScorecards],
        },
        loadComponent: () =>
          import('./features/interview-kits/submission-review/submission-review').then(
            (m) => m.SubmissionReviewComponent,
          ),
      },
      {
        path: 'admin',
        title: 'Admin',
        canActivate: [authGuard, roleGuard],
        // Shared with AuthService.canAccessAdmin and the shell's Admin link (single source of truth).
        data: { permissions: ADMIN_ACCESS_PERMISSIONS },
        loadComponent: () =>
          import('./features/admin/admin-layout/admin-layout').then(
            (m) => m.AdminLayoutComponent,
          ),
        loadChildren: () => import('./features/admin/admin.routes').then((m) => m.ADMIN_ROUTES),
      },
    ],
  },
  {
    path: '**',
    redirectTo: '',
  },
];
