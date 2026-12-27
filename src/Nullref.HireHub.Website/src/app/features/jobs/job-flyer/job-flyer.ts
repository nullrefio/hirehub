import { Component, DestroyRef, computed, effect, inject, signal } from '@angular/core';
import { Title } from '@angular/platform-browser';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { AuthService } from '../../../core/auth/auth.service';
import { ButtonComponent } from '../../../shared/components/button/button';
import { formatCompensationRange } from '../../../shared/utils/compensation';
import { CareersService, PublicCompanyModel, PublicJobDetailModel } from '../../careers/careers.service';
import { QrCodeService } from './qr-code.service';
import { PageHelpComponent } from '../../../shared/components/page-help/page-help';

export type FlyerPaper = 'a4' | 'letter';

/** The flyer's summary is capped so the sheet never overflows onto a second page. */
export const FLYER_SUMMARY_MAX = 400;

const BODY_PRINT_CLASS = 'flyer-printing';
const PAGE_STYLE_ID = 'flyer-page-size';

/** Trims to at most `max` characters, cutting at a word boundary and adding an ellipsis. */
export function capText(text: string | null | undefined, max: number): string | null {
  const t = (text ?? '').replace(/\s+/g, ' ').trim();
  if (!t) return null;
  if (t.length <= max) return t;
  const cut = t.slice(0, max - 1);
  const lastSpace = cut.lastIndexOf(' ');
  return (lastSpace > max * 0.6 ? cut.slice(0, lastSpace) : cut).replace(/[\s,.;:!-]+$/, '') + '…';
}

/**
 * Printable one-page job flyer with a QR code (Chunk 49c), at `/jobs/:id/flyer`, staff-only (ManageJobs, like the
 * job list that links here). It is built from the job's PUBLIC career-site data, so it shows exactly what a
 * candidate would see and can only be produced for a job that is publicly visible (posted, open, not
 * confidential); anything else 404s from the public API and the page says so instead of printing a dead QR code.
 *
 * QR target: always the career-site job page with `?src=flyer`, never the job's `externalUrl`. For a job an
 * integration client owns, that page shows "Apply on {source}", so the scan still ends on the client's site, but
 * through HireHub's page (the printed link stays stable if the client's URL changes, and HireHub applies
 * nothing to the external URL). The apply page reads `src=flyer` and reports the application as "Flyer / QR".
 */
@Component({
  selector: 'app-job-flyer',
  standalone: true,
  imports: [PageHelpComponent, RouterLink, ButtonComponent],
  templateUrl: './job-flyer.html',
  styleUrl: './job-flyer.scss',
})
export class JobFlyerComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly auth = inject(AuthService);
  private readonly careers = inject(CareersService);
  private readonly qr = inject(QrCodeService);
  private readonly title = inject(Title);

  readonly jobId = this.route.snapshot.paramMap.get('id')!;
  readonly tenantSlug = this.auth.currentUser()?.tenantSlug ?? '';

  readonly job = signal<PublicJobDetailModel | null>(null);
  readonly company = signal<PublicCompanyModel | null>(null);
  readonly loading = signal(true);
  readonly unavailable = signal(false);
  readonly paper = signal<FlyerPaper>('letter');

  /** The URL the QR code encodes. */
  readonly qrUrl = computed(
    () => `${this.origin()}/careers/${this.tenantSlug}/jobs/${this.jobId}?src=flyer`,
  );
  /** The URL printed under the QR code: same page, without the scheme or tracking query, so it is short to type. */
  readonly shortUrl = computed(() => this.qrUrl().replace(/^https?:\/\//, '').replace(/\?.*$/, ''));
  readonly symbol = computed(() => this.qr.symbol(this.qrUrl()));

  readonly isExternal = computed(() => !!this.job()?.externalUrl);
  readonly details = computed(() => {
    const j = this.job();
    if (!j) return [];
    return [j.location, j.employmentType, j.shift].map((x) => x?.trim()).filter((x): x is string => !!x);
  });
  readonly pay = computed(() => {
    const j = this.job();
    return j ? formatCompensationRange(j) : null;
  });
  /** The job summary; falls back to the description's opening when no summary was entered. */
  readonly blurb = computed(() => {
    const j = this.job();
    return j ? capText(j.summary?.trim() || j.description, FLYER_SUMMARY_MAX) : null;
  });
  readonly callToAction = computed(() =>
    this.isExternal()
      ? 'Scan to see the job and apply'
      : 'Scan to apply — takes under 5 minutes',
  );

  constructor() {
    document.body.classList.add(BODY_PRINT_CLASS);
    const previousTitle = this.title.getTitle();
    inject(DestroyRef).onDestroy(() => {
      document.body.classList.remove(BODY_PRINT_CLASS);
      document.getElementById(PAGE_STYLE_ID)?.remove();
      this.title.setTitle(previousTitle);
    });

    // The paper size is a print-time setting (@page cannot be bound from a template), so it lives in one <style> tag.
    effect(() => {
      let style = document.getElementById(PAGE_STYLE_ID);
      if (!style) {
        style = document.createElement('style');
        style.id = PAGE_STYLE_ID;
        document.head.appendChild(style);
      }
      style.textContent = `@page { size: ${this.paper() === 'a4' ? 'A4' : 'letter'}; margin: 0; }`;
    });

    // The PDF file name Chrome suggests comes from the document title.
    effect(() => {
      const j = this.job();
      if (j) this.title.setTitle(`Flyer - ${j.title}`);
    });

    if (!this.tenantSlug) {
      this.unavailable.set(true);
      this.loading.set(false);
      return;
    }
    this.careers.getCompany(this.tenantSlug).subscribe({
      next: (c) => this.company.set(c),
      error: () => {
        // Branding is optional; the flyer still prints without the logo.
      },
    });
    this.careers.getJob(this.tenantSlug, this.jobId).subscribe({
      next: (j) => {
        this.job.set(j);
        this.loading.set(false);
      },
      error: () => {
        this.unavailable.set(true);
        this.loading.set(false);
      },
    });
  }

  setPaper(paper: FlyerPaper): void {
    this.paper.set(paper);
  }

  print(): void {
    window.print();
  }

  private origin(): string {
    return window.location.origin;
  }
}
