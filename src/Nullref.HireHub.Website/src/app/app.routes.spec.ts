import { Route } from '@angular/router';
import { Permission } from './core/auth/auth.models';
import { authGuard } from './core/guards/auth.guard';
import { candidateSessionGuard } from './core/guards/candidate-session.guard';
import { roleGuard } from './core/guards/role.guard';
import { ADMIN_ROUTES } from './features/admin/admin.routes';
import { routes } from './app.routes';
import { candidateMessagesMatcher, staffMessagesMatcher } from './shared/components/messaging/messaging-routes';

const shell = routes.find((r) => r.path === '' && r.component) as Route;
const shellChildren = shell.children ?? [];
const child = (path: string) => shellChildren.find((r) => r.path === path) as Route;

describe('app routes', () => {
  it('has a single wildcard route last, redirecting to the home page', () => {
    const last = routes[routes.length - 1];
    expect(last.path).toBe('**');
    expect(last.redirectTo).toBe('');
    expect(routes.filter((r) => r.path === '**')).toHaveLength(1);
  });

  it('has no duplicate paths among top-level or shell child routes', () => {
    const top = routes.filter((r) => !r.component).map((r) => r.path);
    expect(new Set(top).size).toBe(top.length);
    const kids = shellChildren.map((r) => r.path);
    expect(new Set(kids).size).toBe(kids.length);
  });

  it('serves the marketing site, sign-in and signup under the marketing layout, unguarded', () => {
    const layout = routes.find((r) => r.path === '' && r.children && r.loadComponent) as Route;
    expect(layout).toBeDefined();
    expect(layout.canActivate).toBeUndefined();
    // Must come before the app shell's own empty-path parent so '/' resolves to the home page.
    expect(routes.indexOf(layout)).toBeLessThan(routes.indexOf(shell));
    const kids = layout.children ?? [];
    for (const p of ['', 'product', 'why-hirehub', 'who-its-for', 'security', 'demo', 'login', 'create-tenant',
      'candidate-experience', 'reporting', 'compliance', 'integrations', 'healthcare', 'ai',
      'about', 'contact', 'changelog', 'switch', 'terms', 'privacy', 'privacy-app', 'cookies', 'dpa']) {
      const r = kids.find((x) => x.path === p && x.loadComponent) as Route;
      expect(r, p).toBeDefined();
      expect(r.canActivate, p).toBeUndefined();
      expect(r.title, p).toBeTruthy();
    }
    expect(kids.find((x) => x.path === '')?.pathMatch).toBe('full');
    expect(kids.find((x) => x.path === 'signup')?.redirectTo).toBe('create-tenant');
  });

  it('serves the tenant-branded candidate pages without guards or marketing chrome', () => {
    const publicPaths = [
      'careers/:tenantSlug',
      'careers/:tenantSlug/jobs/:jobId',
      'careers/:tenantSlug/jobs/:jobId/apply',
      'careers/:tenantSlug/portal/:token',
      'portal/:tenantSlug/:token',
      'careers/:tenantSlug/scheduling/:token',
      'scheduling/:tenantSlug/:token',
      'careers/:tenantSlug/offers/:token',
      'offers/:tenantSlug/:token',
    ];
    for (const p of publicPaths) {
      const r = routes.find((x) => x.path === p && x.loadComponent) as Route;
      expect(r, p).toBeDefined();
      expect(r.canActivate, p).toBeUndefined();
    }
  });

  it('puts every authenticated route under the app shell', () => {
    expect(shell.component).toBeDefined();
    for (const r of shellChildren) {
      expect(r.canActivate, r.path).toContain(authGuard);
    }
  });

  it('gates the plain-authenticated routes with authGuard only', () => {
    for (const p of ['desk', 'board', 'queues', 'calendar', 'clients', 'clients/:id', 'submittals', 'hotlists', 'hotlists/:id', 'tickets/:ticketId', 'refer']) {
      const r = child(p);
      expect(r.canActivate).toEqual([authGuard]);
      expect(r.data).toBeUndefined();
    }
  });

  it('serves the kiosk wallboard (token in the URL fragment) without a guard, outside the app shell', () => {
    const kiosk = routes.find((r) => r.path === 'wallboard/:tenantSlug') as Route;
    expect(kiosk, 'top-level kiosk wallboard route').toBeDefined();
    expect(kiosk.canActivate).toBeUndefined();
    expect(shellChildren.some((r) => r.path === 'wallboard/:tenantSlug')).toBe(false);
    expect(routes.indexOf(kiosk)).toBeLessThan(routes.indexOf(shell));
  });

  it('serves the wallboard full-window, outside the app shell, for any signed-in staff user', () => {
    const board = routes.find((r) => r.path === 'wallboard') as Route;
    expect(board, 'top-level wallboard route').toBeDefined();
    expect(shellChildren.some((r) => r.path === 'wallboard')).toBe(false);
    expect(board.canActivate).toEqual([authGuard]);
    expect(board.data).toBeUndefined();
  });

  it('serves the setup wizard full-window, outside the app shell, for admins only', () => {
    const setup = routes.find((r) => r.path === 'setup') as Route;
    expect(setup, 'top-level setup route').toBeDefined();
    expect(shellChildren.some((r) => r.path === 'setup')).toBe(false);
    expect(setup.canActivate).toEqual([authGuard, roleGuard]);
    expect(setup.data?.['permissions']).toEqual([Permission.ManageCompanySettings]);
  });

  it('adds roleGuard plus a non-empty permission list to every other shell route', () => {
    const plain = ['desk', 'board', 'queues', 'calendar', 'clients', 'clients/:id', 'submittals', 'hotlists', 'hotlists/:id', 'tickets/:ticketId', 'refer'];
    for (const r of shellChildren.filter((x) => !plain.includes(x.path!))) {
      expect(r.canActivate, r.path).toEqual([authGuard, roleGuard]);
      const perms = r.data?.['permissions'] as Permission[];
      expect(perms?.length, r.path).toBeGreaterThan(0);
      for (const p of perms) expect(Object.values(Permission)).toContain(p);
    }
  });

  it.each([
    ['analytics', [Permission.ViewAnalytics]],
    ['ghosted', [Permission.ViewCandidates]],
    ['credential-expiries', [Permission.ViewCandidates]],
    ['assignments/timeline', [Permission.ViewCandidates]],
    ['assignments/ending-soon', [Permission.ViewCandidates]],
    ['approvals', [Permission.ApproveOffer]],
    ['comparable-positions', [Permission.ViewAuditLog]],
    ['candidates', [Permission.ViewCandidates]],
    ['jobs', [Permission.ManageJobs]],
    ['jobs/:id/scorecard', [Permission.ManageJobs]],
    ['tickets/:ticketId/interview-panels/:panelId/kit', [Permission.ManageJobs]],
    ['tickets/:ticketId/interview-panels/:panelId/kit/submission', [Permission.SubmitScorecard]],
    [
      'tickets/:ticketId/interview-panels/:panelId/kit/submissions',
      [Permission.SubmitScorecard, Permission.ViewScorecards],
    ],
  ])('requires the expected permissions on %s', (path, expected) => {
    expect(child(path).data?.['permissions']).toEqual(expected);
  });

  it('gates /admin on every admin-management permission plus ExtendOffer', () => {
    const perms = child('admin').data?.['permissions'] as Permission[];
    expect(perms).toEqual(
      expect.arrayContaining([
        Permission.ManageUsers,
        Permission.ManageRoles,
        Permission.ManageCustomFields,
        Permission.ManageCompanySettings,
        Permission.ManageOutcomeReasons,
        Permission.ManagePipelines,
        Permission.ManageAutomations,
        Permission.ManageRecordRetention,
        Permission.ManageApplicationIntegrity,
        Permission.ExtendOffer,
      ]),
    );
    expect(new Set(perms).size).toBe(perms.length);
  });

  it('lazy-loads the admin layout and its children routes', async () => {
    const admin = child('admin');
    expect(typeof (await admin.loadComponent!())).toBe('function');
    expect(await admin.loadChildren!()).toBe(ADMIN_ROUTES);
  });

  it('nests the popup dialog routes under their guarded list routes', () => {
    // The candidate profile and job form are popup dialogs rendered in the list page's
    // <router-outlet>, so they inherit the list route's guards and permissions.
    const candidateIds = child('candidates').children ?? [];
    expect(candidateIds.map((r) => r.path)).toEqual([':id']);
    const jobDialogs = child('jobs').children ?? [];
    expect(jobDialogs.map((r) => r.path)).toEqual(['new', ':id/edit']);
    expect(child('candidates/:id')).toBeUndefined();
    expect(child('jobs/new')).toBeUndefined();
    expect(child('jobs/:id/edit')).toBeUndefined();
  });

  it('resolves every lazy component in the table to a class', async () => {
    const all = [...routes, ...shellChildren].filter((r) => r.loadComponent);
    expect(all.length).toBeGreaterThan(20);
    for (const r of all) {
      expect(typeof (await r.loadComponent!()), r.path).toBe('function');
    }
  });

  it('serves the candidate hub outside the shells; only the applications page needs a candidate session', () => {
    const find = (p: string) => routes.find((r) => r.path === p) as Route;
    expect(find('careers/:tenantSlug/my').loadComponent).toBeDefined();
    expect(find('careers/:tenantSlug/my').canActivate).toBeUndefined();
    expect(find('careers/:tenantSlug/my/verify').loadComponent).toBeDefined();
    expect(find('careers/:tenantSlug/my/verify').canActivate).toBeUndefined();
    const apps = find('careers/:tenantSlug/my/applications');
    expect(apps.loadComponent).toBeDefined();
    expect(apps.canActivate).toEqual([candidateSessionGuard]);
    expect(shellChildren.some((r) => r.path?.includes('/my'))).toBe(false);
  });
  it('serves the recruiter inbox as one matcher route under the shell, gated on ViewCandidates', async () => {
    const r = shellChildren.find((x) => x.matcher === staffMessagesMatcher) as Route;
    expect(r).toBeDefined();
    expect(r.path).toBeUndefined();
    expect(r.canActivate).toEqual([authGuard, roleGuard]);
    expect(r.data?.['permissions']).toEqual([Permission.ViewCandidates]);
    expect(typeof (await r.loadComponent!())).toBe('function');
  });

  it('serves the candidate inbox behind the candidate session: the literal /new route first, then one matcher route', async () => {
    const isNew = (r: Route) => r.path === 'careers/:tenantSlug/my/messages/new';
    const isInbox = (r: Route) => r.matcher === candidateMessagesMatcher;
    const fresh = routes.find(isNew) as Route;
    const inbox = routes.find(isInbox) as Route;
    expect(fresh.canActivate).toEqual([candidateSessionGuard]);
    expect(inbox.canActivate).toEqual([candidateSessionGuard]);
    expect(routes.findIndex(isNew)).toBeLessThan(routes.findIndex(isInbox));
    expect(typeof (await fresh.loadComponent!())).toBe('function');
    expect(typeof (await inbox.loadComponent!())).toBe('function');
    expect(shellChildren.some(isInbox)).toBe(false);
  });
});
