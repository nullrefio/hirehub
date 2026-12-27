import { Component, DestroyRef, ElementRef, HostListener, computed, effect, inject, signal, viewChild } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { filter, map, finalize } from 'rxjs';
import { AuthService } from '../../auth/auth.service';
import { ThemeService } from '../../theme/theme.service';
import { ButtonComponent } from '../../../shared/components/button/button';
import { Permission } from '../../auth/auth.models';
import { ADMIN_DENIED_MESSAGE } from '../../auth/admin-access';
import { PageSkeletonComponent } from '../../../shared/components/skeleton/page-skeleton';
import { NavigationPendingService } from '../navigation-pending.service';
import { IconComponent } from '../../../shared/components/icon/icon';
import { BrandMarkComponent } from '../../../shared/components/brand-mark/brand-mark';
import { HelpPreferencesService } from '../../../shared/tours/help-preferences.service';
import { PageHelpService } from '../../../shared/help/page-help.service';
import { TourService } from '../../../shared/tours/tour.service';
import { ToastService } from '../../../shared/notifications/toast.service';
import { MessageUnreadService } from '../../../features/messages/message-unread.service';
import { ModalComponent } from '../../../shared/components/modal/modal';
import { FormFieldComponent } from '../../../shared/components/form-field/form-field';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { extractServerErrorMessage } from '../../../shared/utils/http-error';
import { StaffLandingPageConstants } from '../../../api/models/staff-landing-page-constants';

/** Admin sub-sections shown in the sidebar while the URL is under /admin (relative to /admin). */
export const ADMIN_NAV_ITEMS = [
  { path: 'custom-fields', label: 'Custom Fields', icon: 'sliders' },
  { path: 'users', label: 'Users', icon: 'users' },
  { path: 'targets', label: 'Targets', icon: 'target' },
  { path: 'company', label: 'Company', icon: 'building' },
  { path: 'outcome-reasons', label: 'Outcome Reasons', icon: 'flag' },
  { path: 'email-templates', label: 'Email Templates', icon: 'mail' },
  { path: 'offer-letter-templates', label: 'Offer Letter Templates', icon: 'file-text' },
  { path: 'offer-decline-reasons', label: 'Offer Decline Reasons', icon: 'file-x' },
  { path: 'cancellation-reasons', label: 'Cancellation Reasons', icon: 'x' },
  { path: 'pipelines', label: 'Pipelines', icon: 'filter' },
  { path: 'automations', label: 'Automations', icon: 'zap' },
  { path: 'notifications', label: 'Slack & Teams', icon: 'message-square' },
  { path: 'record-keeping', label: 'Record Keeping', icon: 'archive' },
  { path: 'application-integrity', label: 'Application Integrity', icon: 'shield-check' },
  { path: 'api-tokens', label: 'API Tokens', icon: 'key' },
  { path: 'integrations', label: 'Integrations', icon: 'plug' },
  { path: 'source-spend', label: 'Source Spend', icon: 'dollar-sign' },
] as const;

/**
 * App shell: a fixed left sidebar (brand, grouped navigation, user/session
 * controls) plus a router outlet for page content. Individual pages
 * render inside `.shell__content` and are expected to use the shared
 * `.page` / `.page-header` classes from styles.scss for consistent
 * gutters instead of managing their own top-level padding.
 */
@Component({
  selector: 'app-shell',
  standalone: true,
  imports: [RouterOutlet, RouterLink, RouterLinkActive, ButtonComponent, IconComponent, PageSkeletonComponent, BrandMarkComponent, ModalComponent, FormFieldComponent, ReactiveFormsModule],
  templateUrl: './app-shell.html',
  styleUrl: './app-shell.scss',
})
export class AppShellComponent {
  readonly Permission = Permission;
  readonly adminDeniedMessage = ADMIN_DENIED_MESSAGE;
  readonly auth = inject(AuthService);
  readonly theme = inject(ThemeService);
  readonly navPending = inject(NavigationPendingService);
  private readonly router = inject(Router);
  readonly adminNavItems = ADMIN_NAV_ITEMS;
  readonly tours = inject(TourService);
  readonly help = inject(HelpPreferencesService);
  readonly pageHelp = inject(PageHelpService);
  private readonly toast = inject(ToastService);
  readonly unread = inject(MessageUnreadService);
  private readonly fb = inject(FormBuilder);

  readonly showEditUserModal = signal(false);
  readonly editFirstName = signal('');
  readonly editLastName = signal('');
  /** The start page chosen in Edit profile (Chunk 55a): where a sign-in lands. */
  readonly editLandingPage = signal<StaffLandingPageConstants>(StaffLandingPageConstants.Desk);
  readonly landingPageChoices = [
    { value: StaffLandingPageConstants.Desk, label: 'My Desk' },
    { value: StaffLandingPageConstants.Board, label: 'Board' },
  ];
  readonly savingProfile = signal(false);

  constructor() {
    // The Messages badge polls only while the caller may read messages (ViewCandidates).
    effect(() => {
      if (this.auth.hasPermission(Permission.ViewCandidates)) {
        this.unread.start();
      } else {
        this.unread.stop();
      }
    });
    inject(DestroyRef).onDestroy(() => this.unread.stop());
  }

  /**
   * Mobile drawer (<= 800px): the sidebar is hidden off-canvas until the top-bar menu button opens
   * it. Closes on any navigation, the backdrop, the close button or Escape. Has no effect on wider
   * screens, where the sidebar is always shown.
   */
  readonly navOpen = signal(false);
  private readonly sidebar = viewChild<ElementRef<HTMLElement>>('sidebar');

  openNav(): void {
    this.navOpen.set(true);
    queueMicrotask(() => this.sidebar()?.nativeElement.querySelector<HTMLElement>('a, button')?.focus());
  }

  closeNav(restoreFocus = false): void {
    if (!this.navOpen()) {
      return;
    }
    this.navOpen.set(false);
    if (restoreFocus) {
      document.querySelector<HTMLElement>('[data-testid="shell-menu-toggle"]')?.focus();
    }
  }

  /** Sidebar-footer Help menu (tour this page, hints on/off, reset tips, full guide). */
  readonly helpOpen = signal(false);
  private readonly helpWrap = viewChild<ElementRef<HTMLElement>>('helpWrap');
  private readonly helpButton = viewChild<ElementRef<HTMLButtonElement>>('helpButton');

  /**
   * True while the URL is under /admin: the sidebar then shows the admin menu in place of the
   * main menu. Derived from the URL, so a direct load of an /admin URL shows it too, and leaving
   * /admin (the back arrow, or any other navigation) restores the main menu.
   */
  private readonly url = toSignal(
    this.router.events.pipe(
      filter((e): e is NavigationEnd => e instanceof NavigationEnd),
      map((e) => e.urlAfterRedirects),
    ),
    { initialValue: this.router.url },
  );
  readonly inAdmin = computed(() => /^\/admin(?:[/?#]|$)/.test(this.url()));

  private readonly closeNavOnNavigate = effect(() => {
    this.url();
    this.navOpen.set(false);
  });

  readonly userInitials = computed(() => {
    const user = this.auth.currentUser();
    if (!user) {
      return '';
    }
    const first = user.firstName?.charAt(0) ?? '';
    const last = user.lastName?.charAt(0) ?? '';
    return (first + last).toUpperCase() || user.email.charAt(0).toUpperCase();
  });

  toggleHelp(): void {
    this.helpOpen.update((open) => !open);
    if (this.helpOpen()) {
      queueMicrotask(() => this.menuItems()[0]?.focus());
    }
  }

  closeHelp(restoreFocus = false): void {
    this.helpOpen.set(false);
    if (restoreFocus) {
      this.helpButton()?.nativeElement.focus();
    }
  }

  tourThisPage(): void {
    this.closeHelp();
    this.tours.start();
  }

  aboutThisPage(): void {
    this.closeHelp();
    this.pageHelp.openCurrent();
  }

  toggleHints(): void {
    this.help.setHintsEnabled(!this.help.hintsEnabled());
  }

  resetTips(): void {
    this.help.resetTips();
    this.closeHelp(true);
    this.toast.success('Tips reset: hints are on and page tours will show again.');
  }

  @HostListener('document:click', ['$event'])
  onDocumentClick(event: MouseEvent): void {
    const wrap = this.helpWrap()?.nativeElement;
    if (this.helpOpen() && wrap && !wrap.contains(event.target as Node)) {
      this.closeHelp();
    }
  }

  @HostListener('document:keydown', ['$event'])
  onDocumentKeydown(event: KeyboardEvent): void {
    if (event.key === 'Escape' && this.navOpen() && !this.helpOpen()) {
      this.closeNav(true);
      return;
    }
    if (!this.helpOpen()) {
      return;
    }
    if (event.key === 'Escape') {
      this.closeHelp(true);
      return;
    }
    if (event.key !== 'ArrowDown' && event.key !== 'ArrowUp') {
      return;
    }
    const items = this.menuItems();
    if (!items.length) {
      return;
    }
    event.preventDefault();
    const current = items.indexOf(document.activeElement as HTMLElement);
    const step = event.key === 'ArrowDown' ? 1 : -1;
    items[(current + step + items.length) % items.length].focus();
  }

  private menuItems(): HTMLElement[] {
    const wrap = this.helpWrap()?.nativeElement;
    return wrap
      ? Array.from(wrap.querySelectorAll<HTMLElement>('[role^="menuitem"]:not([disabled])'))
      : [];
  }

  /** Touch/keyboard fallback for the disabled Admin link's hover text. */
  explainAdminDenied(): void {
    this.toast.info(ADMIN_DENIED_MESSAGE);
  }

  logout(): void {
    this.auth.logout();
    this.router.navigate(['/login']);
  }

  startEditProfile(): void {
    const user = this.auth.currentUser();
    if (user) {
      this.editFirstName.set(user.firstName || '');
      this.editLastName.set(user.lastName || '');
      this.editLandingPage.set(user.landingPage ?? StaffLandingPageConstants.Desk);
      this.showEditUserModal.set(true);
    }
  }

  cancelEditProfile(): void {
    this.showEditUserModal.set(false);
  }

  saveProfile(): void {
    const user = this.auth.currentUser();
    if (!user || this.savingProfile()) {
      return;
    }

    const firstName = this.editFirstName().trim();
    const lastName = this.editLastName().trim();

    if (!firstName || !lastName) {
      this.toast.error('First name and last name are required.');
      return;
    }

    this.savingProfile.set(true);
    // The start page is sent only when it changed, so a name-only save leaves the request body as it was.
    const landingPage = this.editLandingPage();
    const landingChanged = landingPage !== (user.landingPage ?? StaffLandingPageConstants.Desk);
    const save$ = landingChanged ? this.auth.updateProfile(firstName, lastName, landingPage) : this.auth.updateProfile(firstName, lastName);
    save$
      .pipe(finalize(() => this.savingProfile.set(false)))
      .subscribe({
        next: () => {
          this.showEditUserModal.set(false);
          this.toast.success('Profile updated.');
        },
        error: (err) => this.toast.error(extractServerErrorMessage(err, 'Could not update your profile.')),
      });
  }
}
