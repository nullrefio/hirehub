import { Component, inject } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { PageSkeletonComponent } from '../../../shared/components/skeleton/page-skeleton';
import { NavigationPendingService } from '../../../core/layout/navigation-pending.service';

/**
 * Host for the admin sub-routes. The admin menu itself is rendered by the app shell sidebar in
 * place of the main menu while the URL is under /admin (see `AppShellComponent.inAdmin`).
 */
@Component({
  selector: 'app-admin-layout',
  standalone: true,
  imports: [RouterOutlet, PageSkeletonComponent],
  templateUrl: './admin-layout.html',
  styleUrl: './admin-layout.scss',
})
export class AdminLayoutComponent {
  readonly navPending = inject(NavigationPendingService);
  readonly adminPrefix = ['admin'];
}
