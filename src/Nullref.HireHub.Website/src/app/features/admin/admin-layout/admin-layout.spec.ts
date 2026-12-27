import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { AdminLayoutComponent } from './admin-layout';

@Component({ template: 'stub-content' })
class StubComponent {}

describe('AdminLayoutComponent', () => {
  async function create(url = '/admin/users') {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([
          {
            path: 'admin',
            component: AdminLayoutComponent,
            children: [{ path: 'users', component: StubComponent }],
          },
        ]),
      ],
    });
    const harness = await RouterTestingHarness.create(url);
    return { el: harness.routeNativeElement as HTMLElement };
  }

  it('only hosts the routed page; the admin menu lives in the app shell sidebar', async () => {
    const { el } = await create();
    expect(el.querySelector('router-outlet')).not.toBeNull();
    expect(el.querySelector('nav')).toBeNull();
    expect(el.textContent).toContain('stub-content');
  });
});
