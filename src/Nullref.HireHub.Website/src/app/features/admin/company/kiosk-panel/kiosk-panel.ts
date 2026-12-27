import { DatePipe } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
import { AuthService } from '../../../../core/auth/auth.service';
import { WallboardKioskStatusModel } from '../../../../api/models/wallboard-kiosk-status-model';
import { ButtonComponent } from '../../../../shared/components/button/button';
import { CardComponent } from '../../../../shared/components/card/card';
import { ConfirmService } from '../../../../shared/services/confirm.service';
import { ToastService } from '../../../../shared/notifications/toast.service';
import { kioskLink } from '../../../wallboard/kiosk-link';
import { WallboardService } from '../../../wallboard/wallboard.service';

/**
 * "Wallboard kiosk link" (follow-up to Chunk 63e): a revocable link that lets a TV show the wallboard with no sign-in. Generate makes it, Regenerate replaces it (the old link stops at once), Revoke switches it off; the last two ask first.
 * The link, token included, is shown ONCE, right after it is made, with a Copy button: the server keeps only a hash and cannot show it again, and the panel forgets it when the page is left.
 */
@Component({
  selector: 'app-kiosk-panel',
  standalone: true,
  imports: [ButtonComponent, CardComponent, DatePipe],
  templateUrl: './kiosk-panel.html',
  styleUrl: './kiosk-panel.scss',
})
export class KioskPanelComponent {
  private readonly api = inject(WallboardService);
  private readonly auth = inject(AuthService);
  private readonly confirmService = inject(ConfirmService);
  private readonly toast = inject(ToastService);

  readonly slug = this.auth.currentUser()?.tenantSlug ?? '';
  readonly origin = location.origin;

  readonly status = signal<WallboardKioskStatusModel | null>(null);
  readonly loadFailed = signal(false);
  readonly busy = signal(false);
  /** The freshly made link; the only place the token ever exists in the page. */
  readonly link = signal<string | null>(null);

  constructor() {
    this.api.kioskStatus().subscribe({
      next: (status) => this.status.set(status),
      error: () => this.loadFailed.set(true),
    });
  }

  async generate(): Promise<void> {
    if (this.busy() || !this.slug) {
      return;
    }
    const replacing = this.status()?.isActive === true;
    if (
      replacing &&
      !(await this.confirmService.confirm({
        title: 'Regenerate the kiosk link?',
        message: 'The current link stops working at once, so every screen using it goes blank until you give it the new link.',
        confirmLabel: 'Regenerate',
        destructive: true,
      }))
    ) {
      return;
    }

    this.busy.set(true);
    this.api.createKioskToken().subscribe({
      next: (made) => {
        this.busy.set(false);
        this.link.set(kioskLink(this.origin, this.slug, made.token));
        this.status.set({ isActive: true, createdAt: made.createdAt });
      },
      error: () => {
        this.busy.set(false);
        this.toast.error("Couldn't make the kiosk link. Please try again.");
      },
    });
  }

  async revoke(): Promise<void> {
    if (this.busy()) {
      return;
    }
    if (
      !(await this.confirmService.confirm({
        title: 'Revoke the kiosk link?',
        message: 'The link stops working at once and any screen using it goes blank. You can make a new one later.',
        confirmLabel: 'Revoke',
        destructive: true,
      }))
    ) {
      return;
    }

    this.busy.set(true);
    this.api.revokeKioskToken().subscribe({
      next: () => {
        this.busy.set(false);
        this.link.set(null);
        this.status.set({ isActive: false });
        this.toast.success('Kiosk link revoked.');
      },
      error: () => {
        this.busy.set(false);
        this.toast.error("Couldn't revoke the kiosk link. Please try again.");
      },
    });
  }

  async copy(): Promise<void> {
    const link = this.link();
    if (!link) {
      return;
    }
    try {
      if (!navigator.clipboard) {
        throw new Error('Clipboard unavailable');
      }
      await navigator.clipboard.writeText(link);
      this.toast.success('Link copied');
    } catch {
      this.toast.error('Could not copy the link -- select it and copy it manually.');
    }
  }
}
