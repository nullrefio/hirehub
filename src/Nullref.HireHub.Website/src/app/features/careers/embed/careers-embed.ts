import {
  Component,
  DestroyRef,
  ElementRef,
  afterEveryRender,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { ActivatedRoute } from '@angular/router';
import { CareersService, PublicCompanyModel, PublicJobModel } from '../careers.service';
import { formatCompensationRange } from '../../../shared/utils/compensation';
import { parseEmbedColor, parseEmbedLimit, parseEmbedTheme } from './embed-options';

/**
 * The careers widget (Chunk 49a): a compact open-jobs list meant to live inside an iframe on the
 * customer's own website (loader: public/embed/hirehub-jobs.js). Outside every layout. Anonymous;
 * reads only the public career-site endpoints, so it shows exactly what /careers/:slug shows.
 *
 * Security notes: all job text is bound with interpolation (escaped by Angular, never innerHTML);
 * job links are built from the route slug and a job id and open the career site in a new tab, so an
 * externally managed job's own URL is never linked from here; query options are validated (see
 * embed-options.ts); the only thing posted to the parent is the document height.
 */
@Component({
  selector: 'app-careers-embed',
  standalone: true,
  templateUrl: './careers-embed.html',
  styleUrl: './careers-embed.scss',
})
export class CareersEmbedComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly careers = inject(CareersService);

  readonly tenantSlug = this.route.snapshot.paramMap.get('tenantSlug')!;
  private readonly query = this.route.snapshot.queryParamMap;

  readonly limit = parseEmbedLimit(this.query.get('limit'));
  readonly theme = parseEmbedTheme(this.query.get('theme'));
  private readonly accentParam = parseEmbedColor(this.query.get('accent'));

  readonly jobs = signal<PublicJobModel[]>([]);
  readonly company = signal<PublicCompanyModel | null>(null);
  readonly loading = signal(true);
  readonly unavailable = signal(false);

  readonly visibleJobs = computed(() => this.jobs().slice(0, this.limit));
  readonly hiddenCount = computed(() => Math.max(0, this.jobs().length - this.limit));
  /** ?accent= wins, then the company's own colour; both must be a valid hex colour. */
  readonly accent = computed(
    () => this.accentParam ?? parseEmbedColor(this.company()?.primaryColorHex),
  );

  private readonly root = viewChild<ElementRef<HTMLElement>>('root');
  private lastHeight = -1;

  constructor() {
    this.applyPageChrome();

    this.careers.getCompany(this.tenantSlug).subscribe({
      next: (company) => this.company.set(company),
      error: () => undefined, // branding is optional; the list decides availability
    });
    this.careers.listJobs(this.tenantSlug).subscribe({
      next: (jobs) => {
        this.jobs.set(jobs);
        this.loading.set(false);
      },
      error: () => {
        this.unavailable.set(true);
        this.loading.set(false);
      },
    });

    // After every render, and when the box changes size (fonts, wrapping), tell the parent page.
    afterEveryRender(() => this.postHeight());
    const el = document.body;
    if (typeof ResizeObserver !== 'undefined') {
      const observer = new ResizeObserver(() => this.postHeight());
      observer.observe(el);
      inject(DestroyRef).onDestroy(() => observer.disconnect());
    }
  }

  jobUrl(job: PublicJobModel): string {
    return `${location.origin}/careers/${encodeURIComponent(this.tenantSlug)}/jobs/${encodeURIComponent(job.id)}`;
  }

  get allJobsUrl(): string {
    return `${location.origin}/careers/${encodeURIComponent(this.tenantSlug)}`;
  }

  formatCompensation(job: PublicJobModel): string | null {
    return formatCompensationRange(job);
  }

  /** Sets the theme and a transparent page background for the lifetime of the widget. */
  private applyPageChrome(): void {
    const html = document.documentElement;
    const body = document.body;
    const prevTheme = html.getAttribute('data-theme');
    const prevBackground = body.style.background;
    const dark =
      this.theme === 'dark' ||
      (this.theme === 'auto' && !!window.matchMedia?.('(prefers-color-scheme: dark)').matches);
    if (dark) {
      html.setAttribute('data-theme', 'dark');
    } else {
      html.removeAttribute('data-theme');
    }
    body.style.background = 'transparent';
    inject(DestroyRef).onDestroy(() => {
      if (prevTheme === null) html.removeAttribute('data-theme');
      else html.setAttribute('data-theme', prevTheme);
      body.style.background = prevBackground;
    });
  }

  private postHeight(): void {
    const root = this.root()?.nativeElement;
    if (!root || window.parent === window) return;
    const height = Math.ceil(root.getBoundingClientRect().height);
    if (height === this.lastHeight) return;
    this.lastHeight = height;
    // The payload is a number only, so '*' leaks nothing; the loader checks event.source.
    window.parent.postMessage({ type: 'hirehub:height', height }, '*');
  }
}
