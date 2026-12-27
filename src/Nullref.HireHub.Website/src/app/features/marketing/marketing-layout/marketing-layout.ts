import { Component, DestroyRef, ElementRef, HostListener, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { filter } from 'rxjs';
import { AuthService } from '../../../core/auth/auth.service';
import { ThemeService } from '../../../core/theme/theme.service';
import { MkIconComponent } from '../shared/mk-icon';
import { BrandMarkComponent } from '../../../shared/components/brand-mark/brand-mark';
import { FOOTER_COLUMNS, LEGAL_LINKS, MAIN_NAV, MORE_NAV, MarketingLink } from '../shared/marketing-links';

export type MarketingNavLink = MarketingLink;

/**
 * Chrome for every public, pre-login page: the marketing pages, sign-in and signup.
 *
 * Registered in app.routes.ts as an empty-path parent BEFORE the AppShellComponent's own
 * empty-path parent. Angular's router backtracks out of an empty-path parent whose children
 * don't match, so '/board', '/admin', etc. still fall through to the app shell untouched.
 *
 * Career-site, apply, portal, scheduling and offer pages are deliberately NOT under this
 * layout: those are the tenant's own candidate-facing pages and must carry the tenant's
 * branding, not HireHub's.
 */
@Component({
  selector: 'app-marketing-layout',
  standalone: true,
  imports: [RouterOutlet, RouterLink, RouterLinkActive, MkIconComponent, BrandMarkComponent],
  templateUrl: './marketing-layout.html',
  styleUrl: './marketing-layout.scss',
})
export class MarketingLayoutComponent {
  readonly auth = inject(AuthService);
  readonly theme = inject(ThemeService);

  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  readonly menuOpen = signal(false);
  readonly moreOpen = signal(false);
  readonly year = new Date().getFullYear();

  /** Link lists live in shared/marketing-links.ts. */
  readonly nav: MarketingNavLink[] = MAIN_NAV;
  readonly moreNav: MarketingNavLink[] = MORE_NAV;
  readonly footerColumns = FOOTER_COLUMNS;
  readonly legalLinks = LEGAL_LINKS;

  constructor() {
    inject(Router)
      .events.pipe(
        filter((e) => e instanceof NavigationEnd),
        takeUntilDestroyed(inject(DestroyRef)),
      )
      .subscribe(() => {
        this.menuOpen.set(false);
        this.moreOpen.set(false);
      });
  }

  toggleMenu(): void {
    this.menuOpen.update((open) => !open);
  }

  toggleMore(): void {
    this.moreOpen.update((open) => !open);
  }

  @HostListener('document:keydown.escape')
  closeMore(): void {
    this.moreOpen.set(false);
  }

  /** Click outside the "More" dropdown closes it. */
  @HostListener('document:click', ['$event'])
  onDocumentClick(event: Event): void {
    if (!this.moreOpen()) return;
    const wrap = this.host.nativeElement.querySelector('.mk-more');
    if (wrap && !wrap.contains(event.target as Node)) this.moreOpen.set(false);
  }
}
