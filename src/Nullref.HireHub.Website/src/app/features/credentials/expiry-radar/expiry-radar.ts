import { HttpErrorResponse } from '@angular/common/http';
import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { CandidateCredentialStatusConstants } from '../../../api/models/candidate-credential-status-constants';
import { CredentialExpiryRadarModel } from '../../../api/models/credential-expiry-radar-model';
import { ExpiringCredentialModel } from '../../../api/models/expiring-credential-model';
import { Permission } from '../../../core/auth/auth.models';
import { AuthService } from '../../../core/auth/auth.service';
import { shortDate } from '../../../shared/components/charts/chart-scale';
import { StackedBarChartComponent } from '../../../shared/components/charts/stacked-bar-chart/stacked-bar-chart';
import { ButtonComponent } from '../../../shared/components/button/button';
import { CardComponent } from '../../../shared/components/card/card';
import { HintComponent } from '../../../shared/components/hint/hint';
import { SkeletonComponent } from '../../../shared/components/skeleton/skeleton';
import { CredentialRadarService } from './credential-radar.service';
import {
  RadarSortKey,
  SortDirection,
  buildRadarChart,
  cooldownHoursAgo,
  describeRadar,
  gpAtRiskLine,
  gpAtRiskText,
  expiryText,
  groupLabel,
  reminderErrorMessage,
  rowsForSelection,
  selectionLabel,
  sortRows,
  statusText,
} from './expiry-radar-model';
import { PageHelpComponent } from '../../../shared/components/page-help/page-help';

export const HORIZONS = [
  { days: 30, label: 'Next 30 days' },
  { days: 60, label: 'Next 60 days' },
  { days: 90, label: 'Next 90 days' },
  { days: 180, label: 'Next 180 days' },
];

/**
 * Chunk 53b "Credential expiries" (Candidates group of the sidebar): whose credentials expire in the coming weeks, as a stacked bar chart (one bar per week, stacked by kind of
 * credential, with an "Already expired" bar at the left and the current week marked) over a sortable table. Clicking a bar filters the table to that bar; the reminder button
 * sends the candidate the same renewal reminder the daily job sends. The chart is counts only (no rates, so no small-N rule applies) and carries a text summary, a data table and
 * per-bar labels. Reading needs ViewCandidates (the route), reminding needs EditCandidates; the server enforces both and applies job visibility.
 */
@Component({
  selector: 'app-expiry-radar',
  standalone: true,
  imports: [PageHelpComponent, FormsModule, RouterLink, ButtonComponent, CardComponent, HintComponent, SkeletonComponent, StackedBarChartComponent],
  templateUrl: './expiry-radar.html',
  styleUrl: './expiry-radar.scss',
})
export class ExpiryRadarComponent {
  private readonly api = inject(CredentialRadarService);
  private readonly auth = inject(AuthService);

  readonly horizons = HORIZONS;
  readonly days = signal(90);
  readonly mineOnly = signal(false);
  readonly radar = signal<CredentialExpiryRadarModel | null>(null);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly selectedKey = signal<string | null>(null);
  readonly sortKey = signal<RadarSortKey>('expiresOn');
  readonly sortDirection = signal<SortDirection>('asc');
  readonly sending = signal<string[]>([]);
  readonly notice = signal<{ kind: 'success' | 'error'; text: string } | null>(null);
  /** Moved forward when a reminder is sent so the cool-down text is right without waiting for a reload. */
  readonly now = signal(new Date());

  readonly canRemind = computed(() => this.auth.hasPermission(Permission.EditCandidates));
  readonly chart = computed(() => {
    const radar = this.radar();
    return radar ? buildRadarChart(radar) : null;
  });
  readonly summary = computed(() => {
    const radar = this.radar();
    return radar ? describeRadar(radar) : '';
  });
  /** Chunk 64b: "$X GP at risk on live assignments", only when the server sent the money. */
  readonly gpLine = computed(() => {
    const radar = this.radar();
    return radar ? gpAtRiskLine(radar) : null;
  });
  readonly selectedLabel = computed(() => {
    const radar = this.radar();
    return radar ? selectionLabel(radar, this.selectedKey()) : null;
  });
  readonly visibleRows = computed(() => {
    const radar = this.radar();
    return radar ? sortRows(rowsForSelection(radar, this.selectedKey()), this.sortKey(), this.sortDirection()) : [];
  });
  readonly columns: { key: RadarSortKey; label: string }[] = [
    { key: 'name', label: 'Candidate' },
    { key: 'credentialType', label: 'Credential' },
    { key: 'category', label: 'Kind' },
    { key: 'expiresOn', label: 'Expires' },
    { key: 'status', label: 'Review' },
    { key: 'lastReminderAt', label: 'Last reminder' },
    { key: 'activeTicketJob', label: 'Live application' },
  ];

  constructor() {
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.error.set(null);
    const recruiter = this.mineOnly() ? this.auth.currentUser()?.userId : null;
    this.api.getExpiring(this.days(), recruiter).subscribe({
      next: (radar) => {
        this.radar.set(radar);
        // A bar that no longer exists (a shorter horizon) clears the filter instead of leaving an empty table.
        const key = this.selectedKey();
        if (key !== null && selectionLabel(radar, key) === null) this.selectedKey.set(null);
        this.loading.set(false);
      },
      error: () => {
        this.radar.set(null);
        this.error.set('The credential expiries could not be loaded. Try again.');
        this.loading.set(false);
      },
    });
  }

  onDaysChange(days: number): void {
    this.days.set(Number(days));
    this.load();
  }

  onMineChange(value: boolean): void {
    this.mineOnly.set(value);
    this.load();
  }

  onBarSelect(key: string | null): void {
    this.selectedKey.set(key);
  }

  clearSelection(): void {
    this.selectedKey.set(null);
  }

  sortBy(key: RadarSortKey): void {
    if (this.sortKey() === key) {
      this.sortDirection.set(this.sortDirection() === 'asc' ? 'desc' : 'asc');
    } else {
      this.sortKey.set(key);
      this.sortDirection.set('asc');
    }
  }

  ariaSort(key: RadarSortKey): 'ascending' | 'descending' | 'none' {
    return this.sortKey() !== key ? 'none' : this.sortDirection() === 'asc' ? 'ascending' : 'descending';
  }

  date(iso: string): string {
    return shortDate(iso);
  }

  expiry(row: ExpiringCredentialModel): string {
    return expiryText(row.daysUntilExpiry);
  }

  gpAtRisk(row: ExpiringCredentialModel): string {
    return gpAtRiskText(row);
  }

  status(row: ExpiringCredentialModel): string {
    return statusText(row.status);
  }

  isVerified(row: ExpiringCredentialModel): boolean {
    return row.status === CandidateCredentialStatusConstants.Verified;
  }

  kind(row: ExpiringCredentialModel): string {
    return groupLabel(row.group);
  }

  /** Hours since the last reminder while still inside the 24-hour cool-down, else null. */
  cooldown(row: ExpiringCredentialModel): number | null {
    return cooldownHoursAgo(row.lastReminderAt, this.now());
  }

  lastReminder(row: ExpiringCredentialModel): string {
    if (!row.lastReminderAt) return 'Never';
    const hours = this.cooldown(row);
    return hours !== null ? (hours === 0 ? 'Less than an hour ago' : `${hours} h ago`) : shortDate(row.lastReminderAt.slice(0, 10));
  }

  isSending(row: ExpiringCredentialModel): boolean {
    return this.sending().includes(row.credentialId);
  }

  reminderTitle(row: ExpiringCredentialModel): string {
    const hours = this.cooldown(row);
    return hours !== null ? `Already reminded ${hours === 0 ? 'less than an hour' : `${hours} h`} ago; try again tomorrow` : `Send ${row.name} a reminder to renew their ${row.credentialType}`;
  }

  remind(row: ExpiringCredentialModel): void {
    if (this.isSending(row) || this.cooldown(row) !== null) return;
    this.sending.update((ids) => [...ids, row.credentialId]);
    this.notice.set(null);
    this.api.sendRenewalReminder(row.credentialId).subscribe({
      next: (result) => {
        this.radar.update((radar) =>
          radar ? { ...radar, items: radar.items.map((r) => (r.credentialId === result.credentialId ? { ...r, lastReminderAt: result.lastReminderAt } : r)) } : radar,
        );
        this.now.set(new Date());
        this.sending.update((ids) => ids.filter((id) => id !== row.credentialId));
        this.notice.set({
          kind: 'success',
          text: `Reminder sent to ${row.name} about their ${row.credentialType}${result.emailSent ? ' (by email as well)' : ''}.`,
        });
      },
      error: (err: HttpErrorResponse) => {
        this.sending.update((ids) => ids.filter((id) => id !== row.credentialId));
        this.notice.set({ kind: 'error', text: reminderErrorMessage(err?.error, err?.status) });
      },
    });
  }
}
