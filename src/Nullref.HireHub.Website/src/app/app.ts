import { Component, computed, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterOutlet } from '@angular/router';
import { filter, map } from 'rxjs';
import { ThemeService } from './core/theme/theme.service';
import { ThemeToggleComponent } from './shared/components/theme-toggle/theme-toggle';
import { ConfirmDialogComponent } from './shared/components/confirm-dialog/confirm-dialog';
import { ToastHostComponent } from './shared/notifications/toast-host';
import { TourOverlayComponent } from './shared/tours/tour-overlay/tour-overlay';

@Component({
  selector: 'app-root',
  standalone: true,
  imports: [RouterOutlet, ThemeToggleComponent, ToastHostComponent, ConfirmDialogComponent, TourOverlayComponent],
  templateUrl: './app.html',
  styleUrl: './app.scss',
})
export class App {
  /**
   * Instantiated here (not only in the app shell / marketing layout / setup wizard) so the stored theme
   * is applied on every route, including the public candidate pages (scheduling, offer acceptance, portal, careers).
   */
  private readonly theme = inject(ThemeService);
  private readonly router = inject(Router);

  private readonly url = toSignal(
    this.router.events.pipe(
      filter((e): e is NavigationEnd => e instanceof NavigationEnd),
      map((e) => e.urlAfterRedirects),
    ),
    { initialValue: this.router.url },
  );

  /** The public candidate pages have no header with a theme switch, so they get a floating one. */
  protected readonly showThemeToggle = computed(() => /^\/(careers|portal|scheduling|offers)(\/|\?|$)/.test(this.url()));
}
