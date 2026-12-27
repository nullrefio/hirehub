import { Route } from '@angular/router';
import { ADMIN_ROUTES } from './admin.routes';

const paths = ADMIN_ROUTES.map((r) => r.path);
const lazy = ADMIN_ROUTES.filter((r) => r.loadComponent);

describe('ADMIN_ROUTES', () => {
  it('has unique paths', () => {
    expect(new Set(paths).size).toBe(paths.length);
  });

  it('redirects the empty path to custom-fields with full matching', () => {
    const root = ADMIN_ROUTES.find((r) => r.path === '') as Route;
    expect(root.redirectTo).toBe('custom-fields');
    expect(root.pathMatch).toBe('full');
  });

  it('declares every admin section', () => {
    expect(paths).toEqual(
      expect.arrayContaining([
        'custom-fields',
        'users',
        'company',
        'outcome-reasons',
        'email-templates',
        'offer-letter-templates',
        'offer-decline-reasons',
        'cancellation-reasons',
        'pipelines',
        'automations',
        'notifications',
        'record-keeping',
        'application-integrity',
        'api-tokens',
        'targets',
        'integrations',
        'source-spend',
      ]),
    );
    expect(lazy).toHaveLength(17);
  });

  it('leaves permission gating to the parent /admin route (no per-child guards)', () => {
    for (const r of ADMIN_ROUTES) {
      expect(r.canActivate).toBeUndefined();
    }
  });

  it.each(lazy.map((r) => [r.path, r] as const))('lazy-loads a component for %s', async (_path, route) => {
    const component = await route.loadComponent!();
    expect(typeof component).toBe('function');
  });
});
