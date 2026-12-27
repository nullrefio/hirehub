import { Component, ElementRef, HostListener, computed, inject, signal, viewChild } from '@angular/core';
import { DomSanitizer, SafeResourceUrl } from '@angular/platform-browser';
import { AuthService } from '../../../../core/auth/auth.service';
import { ButtonComponent } from '../../../../shared/components/button/button';
import { CardComponent } from '../../../../shared/components/card/card';
import { FormFieldComponent } from '../../../../shared/components/form-field/form-field';
import { ToastService } from '../../../../shared/notifications/toast.service';
import { EMBED_MAX_LIMIT, EmbedTheme, parseEmbedLimit, parseEmbedTheme } from '../../../careers/embed/embed-options';

/**
 * "Embed your jobs on your website" (Chunk 49a): options, a live preview of the widget and the
 * copyable snippet. The preview is the real /careers/:slug/embed page in an iframe.
 */
@Component({
  selector: 'app-embed-jobs-panel',
  standalone: true,
  imports: [ButtonComponent, CardComponent, FormFieldComponent],
  templateUrl: './embed-jobs-panel.html',
  styleUrl: './embed-jobs-panel.scss',
})
export class EmbedJobsPanelComponent {
  private readonly auth = inject(AuthService);
  private readonly sanitizer = inject(DomSanitizer);
  private readonly toast = inject(ToastService);

  readonly maxLimit = EMBED_MAX_LIMIT;
  readonly slug = this.auth.currentUser()?.tenantSlug ?? '';
  readonly origin = location.origin;

  readonly limit = signal(5);
  readonly theme = signal<EmbedTheme>('auto');
  readonly previewHeight = signal(200);

  private readonly preview = viewChild<ElementRef<HTMLIFrameElement>>('preview');

  readonly snippet = computed(
    () =>
      `<div data-hirehub-jobs="${this.slug}" data-limit="${this.limit()}" data-theme="${this.theme()}"></div>\n` +
      `<script async src="${this.origin}/embed/hirehub-jobs.js"></script>`,
  );

  /** Same-origin URL built only from the signed-in tenant's slug and validated option values. */
  readonly previewUrl = computed<SafeResourceUrl>(() =>
    this.sanitizer.bypassSecurityTrustResourceUrl(
      `${this.origin}/careers/${encodeURIComponent(this.slug)}/embed?limit=${this.limit()}&theme=${this.theme()}`,
    ),
  );

  setLimit(raw: string): void {
    this.limit.set(parseEmbedLimit(raw));
  }

  setTheme(raw: string): void {
    this.theme.set(parseEmbedTheme(raw));
  }

  @HostListener('window:message', ['$event'])
  onMessage(event: MessageEvent): void {
    const frame = this.preview()?.nativeElement;
    const data = event.data as { type?: unknown; height?: unknown } | null;
    if (
      !frame ||
      event.source !== frame.contentWindow ||
      event.origin !== this.origin ||
      data?.type !== 'hirehub:height' ||
      typeof data.height !== 'number' ||
      !Number.isFinite(data.height)
    ) {
      return;
    }
    this.previewHeight.set(Math.min(Math.max(Math.ceil(data.height), 40), 2000));
  }

  async copy(): Promise<void> {
    try {
      if (!navigator.clipboard) {
        throw new Error('Clipboard unavailable');
      }
      await navigator.clipboard.writeText(this.snippet());
      this.toast.success('Snippet copied');
    } catch {
      this.toast.error('Could not copy the snippet -- select it and copy it manually.');
    }
  }
}
