import { Component, Injector, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { Subject, debounceTime } from 'rxjs';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ClientModel } from '../../api/models/client-model';
import { ClientScorecardListModel } from '../../api/models/client-scorecard-list-model';
import { AnalyticsService } from '../../api/services/analytics.service';
import { Permission } from '../../core/auth/auth.models';
import { AuthService } from '../../core/auth/auth.service';
import { ButtonComponent } from '../../shared/components/button/button';
import { HintComponent } from '../../shared/components/hint/hint';
import { IconComponent } from '../../shared/components/icon/icon';
import { PaginatorComponent } from '../../shared/components/paginator/paginator';
import { ToggleComponent } from '../../shared/components/toggle/toggle';
import { SkeletonTableComponent } from '../../shared/components/skeleton/skeleton-table';
import { ClientService } from '../../shared/services/client.service';
import { DEFAULT_PAGE_SIZE } from '../../shared/utils/paging';
import { ClientFormDialogComponent } from './client-form-dialog';
import { addDays, isoDay } from '../analytics/flow/date-range';
import { kindLabel } from './client-labels';
import { SCORECARD_DEFAULT_PRESET, SCORECARD_PRESETS, ScorecardPreset } from './client-scorecard/client-scorecard-model';
import { ClientScorecardsTableComponent } from './client-scorecards/client-scorecards-table';
import { PageHelpComponent } from '../../shared/components/page-help/page-help';

/** Chunk 65a: the two views of the client list. */
export type ClientListView = 'list' | 'scorecards';

/**
 * The clients an agency sells to (Chunk 57a): one row per client (a link to its page) with its kind, facilities, open jobs and active placements. Everyone signed in can read the list;
 * adding or editing a client, its facilities and its contacts needs ManageClients (the server enforces it; the buttons are hidden without it).
 * Retired clients are hidden unless asked for, and marked "Retired" in words when shown.
 */
@Component({
  selector: 'app-client-list',
  standalone: true,
  imports: [PageHelpComponent, FormsModule, RouterLink, ButtonComponent, HintComponent, IconComponent, PaginatorComponent, SkeletonTableComponent, ToggleComponent, ClientFormDialogComponent, ClientScorecardsTableComponent],
  templateUrl: './client-list.html',
  styleUrl: './client-list.scss',
})
export class ClientListComponent {
  private readonly service = inject(ClientService);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  // Looked up when the Scorecards view first loads, so the list alone never needs the analytics client.
  private readonly injector = inject(Injector);

  get canManage(): boolean {
    return this.auth.hasPermission(Permission.ManageClients);
  }
  /** Chunk 65a: the Scorecards view and its toggle are for ViewAnalytics only; the server enforces it too. */
  get canViewAnalytics(): boolean {
    return this.auth.hasPermission(Permission.ViewAnalytics);
  }
  readonly kindLabel = kindLabel;

  readonly view = signal<ClientListView>('list');
  readonly presets = SCORECARD_PRESETS;
  readonly preset = signal<ScorecardPreset>(SCORECARD_DEFAULT_PRESET);
  readonly scorecards = signal<ClientScorecardListModel | null>(null);
  readonly scorecardsLoading = signal(false);
  readonly scorecardsError = signal(false);
  /** The range the loaded scorecards are for, so switching views back and forth loads once per range. */
  private loadedPreset: ScorecardPreset | null = null;
  private scorecardRequest = 0;
  readonly showScorecards = computed(() => this.view() === 'scorecards' && this.canViewAnalytics);

  readonly loading = signal(true);
  readonly loadError = signal(false);
  readonly clients = signal<ClientModel[]>([]);
  readonly totalItems = signal(0);
  readonly totalPages = signal(0);
  readonly pageNumber = signal(1);
  readonly pageSize = signal(DEFAULT_PAGE_SIZE);
  readonly search = signal('');
  readonly includeInactive = signal(false);
  /** `undefined` closed; `null` creating; a record editing. */
  readonly editing = signal<ClientModel | null | undefined>(undefined);

  private readonly searchTyped = new Subject<string>();

  constructor() {
    this.searchTyped.pipe(debounceTime(250), takeUntilDestroyed()).subscribe((text) => {
      this.search.set(text);
      this.pageNumber.set(1);
      this.load();
    });
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.service
      .list({ search: this.search(), includeInactive: this.includeInactive(), pageNumber: this.pageNumber(), pageSize: this.pageSize() })
      .subscribe({
        next: (page) => {
          this.clients.set(page.items);
          this.totalItems.set(page.totalItems);
          this.totalPages.set(page.totalPages);
          this.loadError.set(false);
          this.loading.set(false);
        },
        error: () => {
          this.loadError.set(true);
          this.loading.set(false);
        },
      });
  }

  setView(view: ClientListView): void {
    if (view === this.view() || (view === 'scorecards' && !this.canViewAnalytics)) return;
    this.view.set(view);
    if (view === 'scorecards') this.loadScorecards();
  }

  setPreset(days: ScorecardPreset): void {
    if (days === this.preset()) return;
    this.preset.set(days);
    this.loadScorecards();
  }

  /** Loads the scorecards once per range; a failure can be retried with `force`. */
  loadScorecards(force = false): void {
    if (!force && this.loadedPreset === this.preset() && this.scorecards()) return;
    const id = ++this.scorecardRequest;
    const to = isoDay(new Date());
    const from = addDays(to, -(this.preset() - 1));
    this.scorecardsLoading.set(true);
    this.scorecardsError.set(false);
    this.injector.get(AnalyticsService).apiV1AnalyticsClientScorecardsGet({ from, to }).subscribe({
      next: (res) => {
        if (id !== this.scorecardRequest) return;
        this.scorecards.set(res);
        this.loadedPreset = this.preset();
        this.scorecardsLoading.set(false);
      },
      error: () => {
        if (id !== this.scorecardRequest) return;
        this.scorecardsError.set(true);
        this.scorecardsLoading.set(false);
      },
    });
  }

  onSearch(text: string): void {
    this.searchTyped.next(text);
  }

  toggleInactive(value: boolean): void {
    this.includeInactive.set(value);
    this.pageNumber.set(1);
    this.load();
  }

  goToPage(page: number): void {
    this.pageNumber.set(page);
    this.load();
  }

  changePageSize(size: number): void {
    this.pageSize.set(size);
    this.pageNumber.set(1);
    this.load();
  }

  clientSaved(saved: ClientModel): void {
    const created = this.editing() === null;
    this.editing.set(undefined);
    this.load();
    // A new client opens straight on its page, on the Facilities tab, since a client with none cannot take a job.
    if (created) {
      void this.router.navigate(['/clients', saved.id], { queryParams: { tab: 'facilities' } });
    }
  }
}
