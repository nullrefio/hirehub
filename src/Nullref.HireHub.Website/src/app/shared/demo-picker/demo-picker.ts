import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { catchError, forkJoin, of, switchMap } from 'rxjs';
import { DemoCandidateLinkModel } from '../../api/models/demo-candidate-link-model';
import { DemoStaffAccountModel } from '../../api/models/demo-staff-account-model';
import { PublicCandidateAuthService } from '../../api/services/public-candidate-auth.service';
import { PublicDemoService } from '../../api/services/public-demo.service';
import { AuthService } from '../../core/auth/auth.service';
import { landingRoute } from '../../core/auth/landing';
import { ButtonComponent } from '../components/button/button';

/**
 * The two seeded demo tenants and their public career-site slugs. The slug is derived from the
 * company name by the tenant provisioning SlugGenerator (lower-case, non-alphanumerics -> "-"),
 * see Nullref.HireHub.MockData/Catalog/DemoTenants.cs. Hard-coded on purpose: this is demo-only.
 */
export const DEMO_TENANTS: readonly { name: string; slug: string }[] = [
  { name: 'Brightwater Analytics', slug: 'brightwater-analytics' },
  { name: 'Cedar Grove Health', slug: 'cedar-grove-health' },
];

export type DemoTab = 'staff' | 'candidates';

export interface DemoCandidateGroup {
  name: string;
  slug: string;
  /** Null when the demo-links call failed (404 when the demo flag is off, or any other error). */
  links: DemoCandidateLinkModel[] | null;
}

export interface DemoStaffGroup {
  tenantSlug: string;
  tenantName: string;
  accounts: DemoStaffAccountModel[];
}

/**
 * Pick-and-click demo sign-in (NEW-FEATURES-PLAN.md Chunk 47): staff persona cards grouped by demo
 * company (click = signed in as that person; no email or password is ever shown or typed), and the
 * sample-candidate magic links. Each group hides itself when its endpoint answers 404 (the server
 * flag is off) or fails, so a production build shows nothing. Rendered by the /demo page.
 */
@Component({
  selector: 'app-demo-picker',
  standalone: true,
  imports: [RouterLink, ButtonComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './demo-picker.html',
  styleUrl: './demo-picker.scss',
})
export class DemoPickerComponent {
  private readonly demo = inject(PublicDemoService);
  private readonly candidateAuth = inject(PublicCandidateAuthService);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  readonly staffLoading = signal(true);
  /** Empty when the staff-accounts call 404s or fails -- the staff group is then not rendered. */
  readonly staffGroups = signal<DemoStaffGroup[]>([]);
  readonly signingInKey = signal<string | null>(null);
  readonly signInError = signal<string | null>(null);

  readonly candidateLoading = signal(true);
  readonly candidateGroups = signal<DemoCandidateGroup[]>(
    DEMO_TENANTS.map((t) => ({ ...t, links: null })),
  );
  /** False when every tenant's demo-links call failed: the candidate group is then not rendered. */
  readonly candidatesAvailable = computed(() => this.candidateGroups().some((g) => g.links !== null));

  /** The tab the visitor chose; see {@link activeTab} for what is actually shown. */
  private readonly selectedTab = signal<DemoTab>('staff');
  /** Tabs only appear when both groups are available; otherwise the lone group just shows. */
  readonly showTabs = computed(() => this.staffGroups().length > 0 && this.candidatesAvailable());
  readonly activeTab = computed<DemoTab>(() => {
    if (this.staffGroups().length === 0) {
      return 'candidates';
    }
    if (!this.candidatesAvailable()) {
      return 'staff';
    }
    return this.selectedTab();
  });

  private candidateInFlight = false;

  constructor() {
    this.loadStaff();
    this.loadCandidateLinks();
  }

  private loadStaff(): void {
    this.demo
      .apiV1PublicDemoStaffAccountsGet()
      .pipe(catchError(() => of<DemoStaffAccountModel[]>([])))
      .subscribe((accounts) => {
        const groups: DemoStaffGroup[] = [];
        for (const account of accounts) {
          let group = groups.find((g) => g.tenantSlug === account.tenantSlug);
          if (!group) {
            group = { tenantSlug: account.tenantSlug, tenantName: account.tenantName, accounts: [] };
            groups.push(group);
          }
          group.accounts.push(account);
        }
        this.staffGroups.set(groups);
        this.staffLoading.set(false);
      });
  }

  selectTab(tab: DemoTab): void {
    this.selectedTab.set(tab);
  }

  /** Arrow keys / Home / End move between the tabs (WAI-ARIA tabs pattern). */
  onTabKeydown(event: KeyboardEvent): void {
    const order: DemoTab[] = ['staff', 'candidates'];
    const i = order.indexOf(this.activeTab());
    let next: DemoTab | null = null;
    if (event.key === 'ArrowRight' || event.key === 'ArrowLeft') {
      next = order[(i + 1) % order.length];
    } else if (event.key === 'Home') {
      next = order[0];
    } else if (event.key === 'End') {
      next = order[order.length - 1];
    }
    if (next) {
      event.preventDefault();
      this.selectedTab.set(next);
      (event.currentTarget as HTMLElement).querySelector<HTMLElement>(`#demo-tab-${next}`)?.focus();
    }
  }

  /** Signs in as the persona, stores the session exactly like the password form does
   *  (AuthService.establishSession) and opens the user's start page (My Desk unless they chose the board). */
  signIn(account: DemoStaffAccountModel): void {
    if (this.signingInKey() !== null) {
      return;
    }
    this.signingInKey.set(account.key);
    this.signInError.set(null);
    this.demo
      .apiV1PublicDemoStaffLoginPost({ body: { key: account.key } })
      .pipe(switchMap((response) => this.auth.establishSession(response)))
      .subscribe({
        next: (user) => {
          this.signingInKey.set(null);
          this.router.navigate([landingRoute(user)]);
        },
        error: (err: HttpErrorResponse) => {
          this.signingInKey.set(null);
          this.signInError.set(
            err.status === 0
              ? 'Could not reach the server. Check your connection and try again.'
              : 'That demo sign-in is not available right now. Please try again.',
          );
        },
      });
  }

  /**
   * (Re)fetches sample candidate sign-in links, one independent call per demo tenant. Tokens are
   * single-use and minted fresh per call, so this only runs on load and on the Refresh button.
   */
  loadCandidateLinks(): void {
    if (this.candidateInFlight) {
      return;
    }
    this.candidateInFlight = true;
    this.candidateLoading.set(true);
    forkJoin(
      DEMO_TENANTS.map((t) =>
        this.candidateAuth
          .apiV1PublicTenantSlugCandidateAuthDemoLinksGet({ tenantSlug: t.slug })
          .pipe(catchError(() => of(null))),
      ),
    ).subscribe((results) => {
      this.candidateGroups.set(DEMO_TENANTS.map((t, i) => ({ ...t, links: results[i] })));
      this.candidateInFlight = false;
      this.candidateLoading.set(false);
    });
  }
}
