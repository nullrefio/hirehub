import { Component, inject } from '@angular/core';
import { ThemeService } from '../../../core/theme/theme.service';

/**
 * Small floating light/dark switch for the public candidate pages (careers, apply, portal, hub, scheduling,
 * offers), which have no header of their own to hold one. The choice is shared with the rest of the app
 * through ThemeService (same localStorage key).
 */
@Component({
  selector: 'app-theme-toggle',
  standalone: true,
  templateUrl: './theme-toggle.html',
  styleUrl: './theme-toggle.scss',
})
export class ThemeToggleComponent {
  protected readonly theme = inject(ThemeService);
}
