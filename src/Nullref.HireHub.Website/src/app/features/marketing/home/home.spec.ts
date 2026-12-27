import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AuthService } from '../../../core/auth/auth.service';
import { HomeComponent } from './home';

describe('HomeComponent', () => {
  function render(authenticated: boolean): HTMLElement {
    TestBed.configureTestingModule({
      imports: [HomeComponent],
      providers: [
        provideRouter([]),
        { provide: AuthService, useValue: { isAuthenticated: signal(authenticated) } },
      ],
    });
    const fixture = TestBed.createComponent(HomeComponent);
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }

  it('pitches the product and offers workspace creation and the demo to anonymous visitors', () => {
    const el = render(false);
    expect(el.querySelector('h1')?.textContent).toContain('Hire like your best');
    expect(el.querySelector('h1 .mk-hl')).not.toBeNull();
    expect(el.querySelector('a[href="/create-tenant"]')).not.toBeNull();
    expect(el.querySelector('a[href="/demo"]')?.textContent).toContain('Explore the live demo');
    expect(el.querySelector('a[href="/login"]')).toBeNull();
    expect(el.querySelector('a[href="/board"]')).toBeNull();
  });

  it('links signed-in users to the board instead of signup', () => {
    const el = render(true);
    expect(el.querySelector('a[href="/board"]')).not.toBeNull();
    expect(el.querySelector('a[href="/create-tenant"]')).toBeNull();
  });

  it('shows the static hero board mock with no billing copy', () => {
    const el = render(false);
    expect(el.querySelector('app-product-preview .mk-mock__bar')?.textContent).toContain('23 candidates');
    expect(el.querySelector('.pv__drop')?.textContent).toContain('Drop to send offer');
    expect(el.textContent).not.toMatch(/pricing|free|credit card|trial|plan\b/i);
  });

  it('links to the product page', () => {
    const el = render(false);
    expect(el.querySelector('a[href="/product"]')).not.toBeNull();
  });

  it('links the highlight cards and spotlights to their feature pages', () => {
    const el = render(false);
    for (const path of ['/candidate-experience', '/reporting', '/compliance']) {
      expect(el.querySelector(`a.mk-card--link[href="${path}"]`), path).not.toBeNull();
    }
    expect(el.querySelectorAll('a[href="/candidate-experience"]').length).toBeGreaterThanOrEqual(2);
    expect(el.querySelectorAll('a[href="/reporting"]').length).toBeGreaterThanOrEqual(2);
  });
});
