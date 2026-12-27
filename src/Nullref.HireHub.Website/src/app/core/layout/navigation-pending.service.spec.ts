import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { NavigationPendingService } from './navigation-pending.service';

@Component({ standalone: true, template: '' })
class DummyComponent {}

describe('NavigationPendingService', () => {
  let router: Router;
  let service: NavigationPendingService;
  let release: () => void;

  beforeEach(async () => {
    const slow = new Promise<boolean>((resolve) => (release = () => resolve(true)));
    TestBed.configureTestingModule({
      providers: [
        provideRouter([
          { path: 'board', component: DummyComponent },
          { path: 'jobs', component: DummyComponent, children: [{ path: 'new', component: DummyComponent }] },
          { path: 'slow', component: DummyComponent, canActivate: [() => slow] },
          { path: 'admin', component: DummyComponent, children: [{ path: 'a', component: DummyComponent }, { path: 'b', component: DummyComponent }] },
        ]),
      ],
    });
    router = TestBed.inject(Router);
    service = TestBed.inject(NavigationPendingService);
    await router.navigateByUrl('/board');
  });

  it('is pending while navigating to a different top-level screen, then clears', async () => {
    const nav = router.navigateByUrl('/slow');
    expect(service.isPending([], 1)).toBe(true);
    release();
    await nav;
    expect(service.isPending([], 1)).toBe(false);
  });

  it('is not pending for child-route navigation under the same top-level screen', async () => {
    await router.navigateByUrl('/jobs');
    const nav = router.navigateByUrl('/jobs/new');
    expect(service.isPending([], 1)).toBe(false);
    await nav;
  });

  it('tracks admin sub-section changes only within the admin prefix', async () => {
    await router.navigateByUrl('/admin/a');
    const nav = router.navigateByUrl('/admin/b');
    expect(service.isPending(['admin'], 1)).toBe(true);
    expect(service.isPending([], 1)).toBe(false);
    await nav;
    expect(service.isPending(['admin'], 1)).toBe(false);
  });
});
