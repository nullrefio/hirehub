import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { AuthService } from '../../auth/auth.service';
import { Permission } from '../../auth/auth.models';
import { ThemeService } from '../../theme/theme.service';
import { StaffLandingPageConstants } from '../../../api/models/staff-landing-page-constants';
import { of } from 'rxjs';
import { AppShellComponent, ADMIN_NAV_ITEMS } from './app-shell';
import { HelpPreferencesService } from '../../../shared/tours/help-preferences.service';
import { TourService } from '../../../shared/tours/tour.service';
import { ToastService } from '../../../shared/notifications/toast.service';
import { MessageUnreadService } from '../../../features/messages/message-unread.service';

@Component({ template: 'stub' })
class StubComponent {}

const unread = { count: signal(0), start: vi.fn(), stop: vi.fn(), refresh: vi.fn() };

describe('AppShellComponent admin menu swap', () => {
  const auth = {
    hasPermission: () => true,
    hasAnyPermission: () => true,
    canAccessAdmin: () => true,
    currentUser: () => null,
    logout: vi.fn(),
  };

  async function create(url: string) {
    TestBed.configureTestingModule({
      providers: [
        { provide: AuthService, useValue: auth },
        { provide: ThemeService, useValue: { theme: () => 'light', toggle: vi.fn() } },
        { provide: MessageUnreadService, useValue: unread },
        provideRouter([
          {
            path: '',
            component: AppShellComponent,
            children: [
              { path: 'board', component: StubComponent },
              { path: 'admin', children: [{ path: 'users', component: StubComponent }, { path: 'company', component: StubComponent }] },
            ],
          },
        ]),
      ],
    });
    const harness = await RouterTestingHarness.create(url);
    const el = harness.routeNativeElement as HTMLElement;
    return { harness, el, router: TestBed.inject(Router) };
  }

  const navLabels = (el: HTMLElement) =>
    Array.from(el.querySelectorAll('nav a')).map((a) => a.textContent?.trim());

  it('shows the main menu (with an Admin entry) outside /admin', async () => {
    const { el } = await create('/board');
    expect(el.querySelector('nav[aria-label="Main"]')).not.toBeNull();
    expect(el.querySelector('nav[aria-label="Admin"]')).toBeNull();
    expect(navLabels(el)).toContain('Admin');
  });

  it('puts My Desk first in the Recruiting group', async () => {
    const { el } = await create('/board');
    const labels = navLabels(el);
    expect(labels[0]).toBe('My Desk');
    expect(labels[1]).toBe('Board');
    expect(el.querySelector('[data-testid="nav-desk"]')?.getAttribute('href')).toBe('/desk');
  });

  it('lists Queues right after the Board for every signed-in user', async () => {
    const { el } = await create('/board');
    const labels = navLabels(el);
    expect(labels.indexOf('Queues')).toBe(labels.indexOf('Board') + 1);
    expect(el.querySelector('[data-testid="nav-queues"]')?.getAttribute('href')).toBe('/queues');
  });

  it('lists Calendar right after Queues for every signed-in user', async () => {
    const { el } = await create('/board');
    const labels = navLabels(el);
    expect(labels.indexOf('Calendar')).toBe(labels.indexOf('Queues') + 1);
    expect(el.querySelector('[data-testid="nav-calendar"]')?.getAttribute('href')).toBe('/calendar');
  });

  it('lists Clients in the Recruiting group for every signed-in user', async () => {
    const { el } = await create('/board');
    expect(navLabels(el)).toContain('Clients');
    expect(el.querySelector('[data-testid="nav-clients"]')?.getAttribute('href')).toBe('/clients');
  });

  it('lists Submittals next to Clients for every signed-in user', async () => {
    const { el } = await create('/board');
    const labels = navLabels(el);
    expect(labels.indexOf('Submittals')).toBe(labels.indexOf('Clients') + 1);
    expect(el.querySelector('[data-testid="nav-submittals"]')?.getAttribute('href')).toBe('/submittals');
  });

  it('lists Hotlists right after Submittals for every signed-in user', async () => {
    const { el } = await create('/board');
    const labels = navLabels(el);
    expect(labels.indexOf('Hotlists')).toBe(labels.indexOf('Submittals') + 1);
    expect(el.querySelector('[data-testid="nav-hotlists"]')?.getAttribute('href')).toBe('/hotlists');
  });

  it('replaces the main menu with the admin menu when /admin is opened directly', async () => {
    const { el } = await create('/admin/users');
    expect(el.querySelector('nav[aria-label="Main"]')).toBeNull();
    const admin = el.querySelector('nav[aria-label="Admin"]')!;
    expect(admin).not.toBeNull();
    expect(navLabels(el)).toEqual(['Back', ...ADMIN_NAV_ITEMS.map((i) => i.label)]);
    expect(admin.querySelector('a.is-active')?.textContent?.trim()).toBe('Users');
    expect(admin.querySelector('a[aria-label="Back to main menu"]')).not.toBeNull();
  });

  it('swaps back to the main menu when the back arrow leaves /admin', async () => {
    const { harness, el } = await create('/admin/company');
    (el.querySelector('a[aria-label="Back to main menu"]') as HTMLElement).click();
    await harness.fixture.whenStable();
    harness.detectChanges();
    expect(el.querySelector('nav[aria-label="Admin"]')).toBeNull();
    expect(el.querySelector('nav[aria-label="Main"]')).not.toBeNull();
  });
});

describe('AppShellComponent help menu', () => {
  const auth = {
    hasPermission: () => true,
    hasAnyPermission: () => true,
    canAccessAdmin: () => true,
    currentUser: () => null,
    logout: vi.fn(),
  };
  const prefs = { hintsEnabled: signal(true), setHintsEnabled: vi.fn(), resetTips: vi.fn() };
  const toast = { success: vi.fn() };

  async function create() {
    TestBed.configureTestingModule({
      providers: [
        { provide: AuthService, useValue: auth },
        { provide: ThemeService, useValue: { theme: () => 'light', toggle: vi.fn() } },
        { provide: MessageUnreadService, useValue: unread },
        { provide: HelpPreferencesService, useValue: prefs },
        { provide: ToastService, useValue: toast },
        provideRouter([{ path: '', component: AppShellComponent, children: [{ path: 'board', component: StubComponent }] }]),
      ],
    });
    const harness = await RouterTestingHarness.create('/board');
    const el = harness.routeNativeElement as HTMLElement;
    const helpButton = el.querySelector('button[aria-haspopup="menu"]') as HTMLButtonElement;
    const open = () => {
      helpButton.click();
      harness.detectChanges();
      return el.querySelector('[role="menu"]') as HTMLElement;
    };
    return { harness, el, helpButton, open, tours: TestBed.inject(TourService) };
  }

  const item = (menu: HTMLElement, text: string) =>
    Array.from(menu.querySelectorAll<HTMLElement>('[role^="menuitem"]')).find((i) => i.textContent?.includes(text))!;

  beforeEach(() => {
    prefs.hintsEnabled.set(true);
    vi.clearAllMocks();
  });

  it('opens and closes the menu from the Help button (and on Escape / outside click)', async () => {
    const { harness, el, helpButton, open } = await create();
    expect(helpButton.getAttribute('aria-expanded')).toBe('false');
    expect(open()).not.toBeNull();
    expect(helpButton.getAttribute('aria-expanded')).toBe('true');
    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));
    harness.detectChanges();
    expect(el.querySelector('[role="menu"]')).toBeNull();
    open();
    document.body.click();
    harness.detectChanges();
    expect(el.querySelector('[role="menu"]')).toBeNull();
  });

  it('disables "Tour this page" without a registered tour and starts it when there is one', async () => {
    const { harness, open, tours } = await create();
    let menu = open();
    expect((item(menu, 'Tour this page') as HTMLButtonElement).disabled).toBe(true);
    const start = vi.spyOn(tours, 'start').mockReturnValue(true);
    tours.register({ id: 'p', title: 'P', steps: [{ title: 'x', body: 'y' }] });
    harness.detectChanges();
    menu = (harness.routeNativeElement as HTMLElement).querySelector("[role=\"menu\"]") as HTMLElement;
    const tourItem = item(menu, 'Tour this page') as HTMLButtonElement;
    expect(tourItem.disabled).toBe(false);
    tourItem.click();
    expect(start).toHaveBeenCalled();
  });

  it('toggles hints, resets tips with a toast, and links to the guide', async () => {
    const { harness, open } = await create();
    const menu = open();
    const hints = item(menu, 'Show hints');
    expect(hints.getAttribute('aria-checked')).toBe('true');
    hints.click();
    expect(prefs.setHintsEnabled).toHaveBeenCalledWith(false);
    const guide = item(menu, 'Open the full guide') as HTMLAnchorElement;
    expect(guide.getAttribute('href')).toBe('/help/hirehub-walkthrough.html');
    expect(guide.target).toBe('_blank');
    item(menu, 'Reset tips').click();
    harness.detectChanges();
    expect(prefs.resetTips).toHaveBeenCalled();
    expect(toast.success).toHaveBeenCalled();
  });
});

describe('AppShellComponent Messages nav item', () => {
  let allowed: boolean;
  const auth = {
    hasPermission: (p: Permission) => allowed && p === Permission.ViewCandidates,
    hasAnyPermission: () => false,
    canAccessAdmin: () => false,
    currentUser: () => null,
    logout: vi.fn(),
  };

  async function create() {
    TestBed.configureTestingModule({
      providers: [
        { provide: AuthService, useValue: auth },
        { provide: ThemeService, useValue: { theme: () => 'light', toggle: vi.fn() } },
        { provide: MessageUnreadService, useValue: unread },
        provideRouter([{ path: '', component: AppShellComponent, children: [{ path: 'board', component: StubComponent }] }]),
      ],
    });
    const harness = await RouterTestingHarness.create('/board');
    return { harness, el: harness.routeNativeElement as HTMLElement };
  }

  const messagesLink = (el: HTMLElement) =>
    Array.from(el.querySelectorAll<HTMLAnchorElement>('nav a')).find((a) => a.textContent?.includes('Messages'));

  beforeEach(() => {
    allowed = true;
    unread.count.set(0);
    unread.start.mockClear();
    unread.stop.mockClear();
  });

  it('shows Messages under Recruiting with no badge when nothing is unread, and starts the unread poll', async () => {
    const { el } = await create();
    const link = messagesLink(el)!;
    expect(link.getAttribute('href')).toBe('/messages');
    expect(link.querySelector('.shell__nav-badge')).toBeNull();
    expect(unread.start).toHaveBeenCalled();
  });

  it('shows the unread count badge, capped at 99+', async () => {
    unread.count.set(4);
    const { harness, el } = await create();
    expect(messagesLink(el)!.querySelector('.shell__nav-badge')?.textContent?.trim()).toBe('4');
    unread.count.set(250);
    harness.detectChanges();
    expect(messagesLink(el)!.querySelector('.shell__nav-badge')?.textContent?.trim()).toBe('99+');
  });

  it('hides Messages and stops polling without ViewCandidates', async () => {
    allowed = false;
    const { el } = await create();
    expect(messagesLink(el)).toBeUndefined();
    expect(unread.start).not.toHaveBeenCalled();
    expect(unread.stop).toHaveBeenCalled();
  });
});

describe('AppShellComponent Admin link access state', () => {
  const info = vi.fn();

  async function create(canAccessAdmin: boolean) {
    TestBed.configureTestingModule({
      providers: [
        {
          provide: AuthService,
          useValue: {
            hasPermission: () => false,
            hasAnyPermission: () => false,
            canAccessAdmin: () => canAccessAdmin,
            currentUser: () => null,
            logout: vi.fn(),
          },
        },
        { provide: ThemeService, useValue: { theme: () => 'light', toggle: vi.fn() } },
        { provide: MessageUnreadService, useValue: unread },
        { provide: ToastService, useValue: { info, success: vi.fn(), error: vi.fn() } },
        provideRouter([
          {
            path: '',
            component: AppShellComponent,
            children: [{ path: 'board', component: StubComponent }],
          },
        ]),
      ],
    });
    const harness = await RouterTestingHarness.create('/board');
    return harness.routeNativeElement as HTMLElement;
  }

  beforeEach(() => info.mockClear());

  it('renders an enabled, navigable Admin link for a user who can access admin', async () => {
    const el = await create(true);
    const link = el.querySelector('a[href="/admin"]') as HTMLElement;
    expect(link).not.toBeNull();
    expect(link.textContent?.trim()).toBe('Admin');
    expect(el.querySelector('[data-testid="admin-link-disabled"]')).toBeNull();
  });

  it('renders a disabled Admin control with the privileges hover text for a Recruiter-like user', async () => {
    const el = await create(false);
    expect(el.querySelector('a[href="/admin"]')).toBeNull();
    const link = el.querySelector('[data-testid="admin-link-disabled"]') as HTMLElement;
    expect(link).not.toBeNull();
    expect(link.textContent?.trim()).toBe('Admin');
    expect(link.getAttribute('aria-disabled')).toBe('true');
    expect(link.getAttribute('title')).toBe("You don't have admin privileges.");
    expect(link.hasAttribute('href')).toBe(false);
    const describedBy = link.getAttribute('aria-describedby')!;
    expect(el.querySelector(`#${describedBy}`)?.textContent?.trim()).toBe("You don't have admin privileges.");
  });

  it('explains why via a toast when the disabled Admin control is clicked (touch fallback)', async () => {
    const el = await create(false);
    (el.querySelector('[data-testid="admin-link-disabled"]') as HTMLElement).click();
    expect(info).toHaveBeenCalledWith("You don't have admin privileges.");
  });
});

describe('AppShellComponent start page (Chunk 55a)', () => {
  function create(landingPage?: StaffLandingPageConstants) {
    const user = { userId: 'u', email: 'a@b.io', firstName: 'Ada', lastName: 'Lee', tenantId: 't', tenantSlug: 's', roleList: [], permissions: [], landingPage };
    const updateProfile = vi.fn(() => of(user));
    TestBed.configureTestingModule({
      providers: [
        { provide: AuthService, useValue: { hasPermission: () => true, hasAnyPermission: () => true, canAccessAdmin: () => true, currentUser: () => user, updateProfile, logout: vi.fn() } },
        { provide: ThemeService, useValue: { theme: () => 'light', toggle: vi.fn() } },
        { provide: MessageUnreadService, useValue: unread },
        provideRouter([]),
      ],
    });
    const fixture = TestBed.createComponent(AppShellComponent);
    fixture.detectChanges();
    return { c: fixture.componentInstance, updateProfile };
  }

  it('offers the desk as the start page when none is stored', () => {
    const { c } = create();
    c.startEditProfile();
    expect(c.editLandingPage()).toBe(StaffLandingPageConstants.Desk);
  });

  it('saves a name-only change without touching the start page', () => {
    const { c, updateProfile } = create(StaffLandingPageConstants.Board);
    c.startEditProfile();
    c.editFirstName.set('Grace');
    c.saveProfile();
    expect(updateProfile).toHaveBeenCalledWith('Grace', 'Lee');
  });

  it('sends the start page when it was changed', () => {
    const { c, updateProfile } = create();
    c.startEditProfile();
    c.editLandingPage.set(StaffLandingPageConstants.Board);
    c.saveProfile();
    expect(updateProfile).toHaveBeenCalledWith('Ada', 'Lee', StaffLandingPageConstants.Board);
  });
});
