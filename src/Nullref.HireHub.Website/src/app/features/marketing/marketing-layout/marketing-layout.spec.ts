import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AuthService } from '../../../core/auth/auth.service';
import { ThemeService } from '../../../core/theme/theme.service';
import { MarketingLayoutComponent } from './marketing-layout';

describe('MarketingLayoutComponent', () => {
  const toggle = vi.fn();

  function render(authenticated: boolean) {
    TestBed.configureTestingModule({
      imports: [MarketingLayoutComponent],
      providers: [
        provideRouter([]),
        { provide: AuthService, useValue: { isAuthenticated: signal(authenticated) } },
        { provide: ThemeService, useValue: { theme: signal('light'), toggle } },
      ],
    });
    const fixture = TestBed.createComponent(MarketingLayoutComponent);
    fixture.detectChanges();
    return { fixture, el: fixture.nativeElement as HTMLElement };
  }

  beforeEach(() => toggle.mockReset());

  it('renders every public nav link', () => {
    const { el } = render(false);
    for (const path of ['/product', '/why-hirehub', '/who-its-for', '/security']) {
      expect(el.querySelector(`.mk-nav a[href="${path}"]`)).not.toBeNull();
    }
  });

  it('shows sign in and create workspace to anonymous visitors', () => {
    const { el } = render(false);
    const header = el.querySelector('.mk-header') as HTMLElement;
    expect(header.querySelector('a[href="/login"]')).not.toBeNull();
    expect(header.querySelector('a[href="/create-tenant"]')).not.toBeNull();
    expect(header.querySelector('a[href="/board"]')).toBeNull();
  });

  it('shows "Open HireHub" to signed-in users', () => {
    const { el } = render(true);
    const header = el.querySelector('.mk-header') as HTMLElement;
    expect(header.querySelector('a[href="/board"]')?.textContent).toContain('Open HireHub');
    expect(header.querySelector('a[href="/create-tenant"]')).toBeNull();
  });

  it('toggles the theme', () => {
    const { el } = render(false);
    (el.querySelector('button[aria-label="Switch to dark theme"]') as HTMLButtonElement).click();
    expect(toggle).toHaveBeenCalledTimes(1);
  });

  it('opens and closes the mobile menu', () => {
    const { fixture, el } = render(false);
    expect(el.querySelector('#mk-mobile-nav')).toBeNull();
    fixture.componentInstance.toggleMenu();
    fixture.detectChanges();
    expect(el.querySelector('#mk-mobile-nav')).not.toBeNull();
    fixture.componentInstance.toggleMenu();
    fixture.detectChanges();
    expect(el.querySelector('#mk-mobile-nav')).toBeNull();
  });

  it('points the footer "Live demo" link at /demo, not the sign-in form', () => {
    const { el } = render(false);
    const footer = el.querySelector('footer')!;
    const demo = Array.from(footer.querySelectorAll('a')).find((a) => a.textContent?.trim() === 'Live demo');
    expect(demo?.getAttribute('href')).toBe('/demo');
  });

  it('lists the walkthrough guide under Get started in the footer, opening in a new tab', () => {
    const { el } = render(false);
    const guide = el.querySelector('footer a[href="/help/hirehub-walkthrough.html"]') as HTMLAnchorElement;
    expect(guide).not.toBeNull();
    expect(guide.target).toBe('_blank');
    expect(guide.rel).toContain('noopener');
  });

  it('keeps the More menu closed until opened, then lists the new pages', () => {
    const { fixture, el } = render(false);
    expect(el.querySelector('#mk-more-menu')).toBeNull();
    (el.querySelector('.mk-more__btn') as HTMLButtonElement).click();
    fixture.detectChanges();
    const menu = el.querySelector('#mk-more-menu')!;
    for (const path of ['/candidate-experience', '/reporting', '/integrations', '/healthcare', '/compliance', '/ai', '/demo']) {
      expect(menu.querySelector(`a[href="${path}"]`), path).not.toBeNull();
    }
    expect(el.querySelector('.mk-more__btn')!.getAttribute('aria-expanded')).toBe('true');
    const guide = menu.querySelector('a[href="/help/hirehub-walkthrough.html"]') as HTMLAnchorElement;
    expect(guide, 'walkthrough guide').not.toBeNull();
    expect(guide.target).toBe('_blank');
    expect(guide.rel).toContain('noopener');
  });

  it('closes the More menu on Escape and on an outside click', () => {
    const { fixture, el } = render(false);
    const btn = el.querySelector('.mk-more__btn') as HTMLButtonElement;
    btn.click();
    fixture.detectChanges();
    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));
    fixture.detectChanges();
    expect(el.querySelector('#mk-more-menu')).toBeNull();

    btn.click();
    fixture.detectChanges();
    expect(el.querySelector('#mk-more-menu')).not.toBeNull();
    (el.querySelector('.mk-main') as HTMLElement).click();
    fixture.detectChanges();
    expect(el.querySelector('#mk-more-menu')).toBeNull();
  });

  it('lists the new pages in the mobile menu too', () => {
    const { fixture, el } = render(false);
    fixture.componentInstance.toggleMenu();
    fixture.detectChanges();
    const mobile = el.querySelector('#mk-mobile-nav')!;
    expect(mobile.querySelector('a[href="/reporting"]')).not.toBeNull();
    expect(mobile.querySelector('a[href="/demo"]')).not.toBeNull();
  });

  it('links every configured footer column and the live demo', () => {
    const { el } = render(false);
    const footer = el.querySelector('footer')!;
    for (const path of ['/candidate-experience', '/reporting', '/integrations', '/healthcare', '/compliance', '/ai', '/demo']) {
      expect(footer.querySelector(`a[href="${path}"]`), path).not.toBeNull();
    }
    expect(footer.querySelectorAll('.mk-footer__col').length).toBe(4);
  });

  it('renders the legal row and the Company column', () => {
    const { el } = render(false);
    const legal = el.querySelector('nav[aria-label="Legal"]')!;
    for (const path of ['/terms', '/privacy', '/cookies', '/dpa']) {
      expect(legal.querySelector(`a[href="${path}"]`), path).not.toBeNull();
    }
    const footer = el.querySelector('footer')!;
    for (const path of ['/about', '/contact', '/changelog', '/why-hirehub', '/careers/brightwater-analytics']) {
      expect(footer.querySelector(`a[href="${path}"]`), path).not.toBeNull();
    }
  });
});
