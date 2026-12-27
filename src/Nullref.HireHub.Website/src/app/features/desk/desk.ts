import { Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { DeskModel } from '../../api/models/desk-model';
import { CardComponent } from '../../shared/components/card/card';
import { KpiTileComponent } from '../../shared/components/charts/kpi-tile/kpi-tile';
import { HintComponent } from '../../shared/components/hint/hint';
import { SkeletonComponent } from '../../shared/components/skeleton/skeleton';
import { extractServerErrorMessage } from '../../shared/utils/http-error';
import { DigestSettingsComponent } from './digest/digest-settings';
import { DeskService } from './desk.service';
import { COUNTING_RULES_FOOTER, bookedGpTile, clearToStartTile, METRIC_ORDER, METRIC_TEXT, credentialsTile, metricTiles, spreadTile, todoGroups, todoHeadline, weekSummary, weekTable, weekTargets } from './desk-view';
import { PageHelpComponent } from '../../shared/components/page-help/page-help';

/** The browser's IANA time zone, or null when it cannot be read; the server then uses UTC for the week edges. */
export function browserTimeZone(): string | null {
  try {
    return Intl.DateTimeFormat().resolvedOptions().timeZone || null;
  } catch {
    return null;
  }
}

/**
 * Chunk 55a "My Desk": the default page after a staff sign-in. Four counts for the week with a 12-week sparkline each (Submittals, Interviews, Offers, Starts), an Expiring credentials tile when
 * the caller may see candidates, and a to-do list built from the queues that already exist (stalled, scorecards owed, unread messages, assignments ending soon).
 * Chunk 63d adds the weekly digest settings at the bottom (loaded only when opened). Everything is the caller's own and comes from one call; the server leaves out what the caller may not see and the page simply shows less. Counts only, never a rate.
 */
@Component({
  selector: 'app-desk',
  standalone: true,
  imports: [PageHelpComponent, RouterLink, CardComponent, DigestSettingsComponent, HintComponent, KpiTileComponent, SkeletonComponent],
  templateUrl: './desk.html',
  styleUrl: './desk.scss',
})
export class DeskComponent {
  private readonly api = inject(DeskService);

  readonly model = signal<DeskModel | null>(null);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly showTable = signal(false);
  readonly showRules = signal(false);

  readonly metricOrder = METRIC_ORDER;
  readonly metricText = METRIC_TEXT;
  readonly rulesFooter = COUNTING_RULES_FOOTER;

  readonly tiles = computed(() => {
    const m = this.model();
    return m ? metricTiles(m) : [];
  });
  readonly credentials = computed(() => {
    const c = this.model()?.credentials;
    return c ? credentialsTile(c) : null;
  });
  readonly spread = computed(() => {
    const sp = this.model()?.spread;
    return sp ? spreadTile(sp) : null;
  });
  readonly clearToStart = computed(() => {
    const c = this.model()?.clearToStart;
    return c ? clearToStartTile(c) : null;
  });
  readonly bookedGp = computed(() => {
    const gp = this.model()?.bookedGp;
    return gp ? bookedGpTile(gp) : null;
  });
  readonly summary = computed(() => {
    const m = this.model();
    return m ? weekSummary(m) : '';
  });
  readonly groups = computed(() => {
    const m = this.model();
    return m ? todoGroups(m) : [];
  });
  readonly headline = computed(() => todoHeadline(this.model()?.todoTotal ?? 0));
  readonly targets = computed(() => {
    const m = this.model();
    return m ? weekTargets(m) : [];
  });
  readonly table = computed(() => {
    const m = this.model();
    return m ? weekTable(m) : [];
  });

  constructor() {
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.api.get(browserTimeZone()).subscribe({
      next: (m) => {
        this.model.set(m);
        this.loading.set(false);
      },
      error: (err) => {
        this.error.set(extractServerErrorMessage(err, 'Could not load your desk.'));
        this.loading.set(false);
      },
    });
  }
}
