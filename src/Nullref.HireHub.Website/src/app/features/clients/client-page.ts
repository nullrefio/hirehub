import { DatePipe } from '@angular/common';
import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { forkJoin } from 'rxjs';
import { ClientContactModel } from '../../api/models/client-contact-model';
import { ClientModel } from '../../api/models/client-model';
import { FacilityModel } from '../../api/models/facility-model';
import { SummaryModel } from '../../api/models/summary-model';
import { Permission } from '../../core/auth/auth.models';
import { AuthService } from '../../core/auth/auth.service';
import { ButtonComponent } from '../../shared/components/button/button';
import { IconComponent } from '../../shared/components/icon/icon';
import { SkeletonComponent } from '../../shared/components/skeleton/skeleton';
import { SummaryCardsComponent } from '../../shared/components/summary-cards/summary-cards';
import { SubmittalListComponent } from '../submittals/submittal-list';
import { ClientService } from '../../shared/services/client.service';
import { clientScopeParams } from '../../shared/utils/client-scope';
import { ClientScorecardComponent } from './client-scorecard/client-scorecard';
import { ClientCredentialsComponent } from './client-credentials';
import { AddToHotlistDialogComponent } from '../hotlists/add-to-hotlist-dialog';
import { ContactFormDialogComponent } from './contact-form-dialog';
import { FacilityFormDialogComponent } from './facility-form-dialog';
import { contactName, facilityPlace, kindLabel, roleLabel } from './client-labels';

export type ClientTab = 'summary' | 'facilities' | 'contacts' | 'credentials' | 'jobs' | 'placements' | 'submittals';

export const CLIENT_TABS: { id: ClientTab; label: string }[] = [
  { id: 'summary', label: 'Summary' },
  { id: 'facilities', label: 'Facilities' },
  { id: 'contacts', label: 'Contacts' },
  { id: 'credentials', label: 'Credentials' },
  { id: 'jobs', label: 'Jobs' },
  { id: 'placements', label: 'Placements' },
  { id: 'submittals', label: 'Submittals' },
];

/** The tab named by `?tab=`, or Summary when it is missing or not one of ours. */
export function readClientTab(value: string | null | undefined): ClientTab {
  return CLIENT_TABS.find((t) => t.id === value)?.id ?? 'summary';
}

/**
 * One client's page (Chunk 57b), at `/clients/:id`: Summary / Facilities / Contacts / Credentials (57c) / Jobs / Placements / Submittals (58b). It replaces the 57a dialog. Everyone signed in can read it; adding and editing facilities
 * and contacts needs ManageClients (`canManage`) and the server enforces it too. The Summary, Jobs and Placements tabs come from one `GET clients/{id}/summary` call, which already leaves out
 * what the viewer may not see (a confidential job). Retired facilities and contacts are listed after the active ones, marked with the word "Retired" rather than colour alone.
 */
@Component({
  selector: 'app-client-page',
  standalone: true,
  imports: [DatePipe, RouterLink, ClientScorecardComponent, ButtonComponent, IconComponent, SkeletonComponent, SummaryCardsComponent, SubmittalListComponent, ClientCredentialsComponent, FacilityFormDialogComponent, ContactFormDialogComponent, AddToHotlistDialogComponent],
  templateUrl: './client-page.html',
  styleUrl: './client-page.scss',
})
export class ClientPageComponent implements OnInit {
  private readonly service = inject(ClientService);
  private readonly auth = inject(AuthService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);

  readonly clientId = this.route.snapshot.paramMap.get('id') ?? '';
  readonly tabs = CLIENT_TABS;
  readonly activeTab = signal<ClientTab>(readClientTab(this.route.snapshot.queryParamMap?.get('tab')));

  readonly loading = signal(true);
  readonly notFound = signal(false);
  readonly loadError = signal(false);
  readonly client = signal<ClientModel | null>(null);
  readonly summary = signal<SummaryModel | null>(null);
  readonly facilities = signal<FacilityModel[]>([]);
  readonly contacts = signal<ClientContactModel[]>([]);
  /** `undefined` closed; `null` adding; a record editing. */
  readonly editingFacility = signal<FacilityModel | null | undefined>(undefined);
  readonly editingContact = signal<ClientContactModel | null | undefined>(undefined);
  /** Chunk 59b: the contact being added to a hotlist. */
  readonly hotlistContactId = signal<string | null>(null);
  readonly activeFacilities = computed(() => this.facilities().filter((f) => f.isActive));

  readonly kindLabel = kindLabel;
  readonly roleLabel = roleLabel;
  readonly contactName = contactName;
  readonly facilityPlace = facilityPlace;

  get canViewAnalytics(): boolean {
    return this.auth.hasPermission(Permission.ViewAnalytics);
  }
  get canManage(): boolean {
    return this.auth.hasPermission(Permission.ManageClients);
  }

  ngOnInit(): void {
    this.reload();
  }

  reload(): void {
    this.service.get(this.clientId).subscribe({
      next: (client) => {
        this.client.set(client);
        this.loadRest();
      },
      error: (err) => {
        this.loading.set(false);
        if (err?.status === 404) this.notFound.set(true);
        else this.loadError.set(true);
      },
    });
  }

  private loadRest(): void {
    forkJoin({
      facilities: this.service.facilities(this.clientId, true),
      contacts: this.service.contacts(this.clientId, true),
      summary: this.service.summary(this.clientId),
    }).subscribe({
      next: ({ facilities, contacts, summary }) => {
        this.facilities.set(sortActiveFirst(facilities));
        this.contacts.set(sortActiveFirst(contacts));
        this.summary.set(summary);
        this.loadError.set(false);
        this.loading.set(false);
      },
      error: () => {
        this.loading.set(false);
        this.loadError.set(true);
      },
    });
  }

  selectTab(tab: ClientTab): void {
    this.activeTab.set(tab);
    void this.router.navigate([], { relativeTo: this.route, queryParams: { tab: tab === 'summary' ? null : tab }, queryParamsHandling: 'merge', replaceUrl: true });
  }

  /** Arrow keys, Home and End move between the tabs, as the tab pattern expects. */
  onTabKeydown(event: KeyboardEvent): void {
    const index = CLIENT_TABS.findIndex((t) => t.id === this.activeTab());
    const last = CLIENT_TABS.length - 1;
    const moves: Record<string, number> = { ArrowRight: (index + 1) % CLIENT_TABS.length, ArrowLeft: (index - 1 + CLIENT_TABS.length) % CLIENT_TABS.length, Home: 0, End: last };
    const next = moves[event.key];
    if (next === undefined) return;
    event.preventDefault();
    this.selectTab(CLIENT_TABS[next].id);
    (event.currentTarget as HTMLElement | null)?.querySelector<HTMLElement>(`#client-tab-${CLIENT_TABS[next].id}`)?.focus();
  }

  /** Query parameters that narrow the jobs list to one facility of this client. */
  facilityJobParams(facility: FacilityModel): Record<string, string> {
    return { ...clientScopeParams({ clientId: this.clientId, name: this.client()?.name ?? null }), facilityId: facility.id };
  }

  facilitySaved(): void {
    this.editingFacility.set(undefined);
    this.reload();
  }

  /** The Credentials tab saved: only the Summary's "Required credentials" figure changed. */
  refreshSummary(): void {
    this.service.summary(this.clientId).subscribe({ next: (summary) => this.summary.set(summary) });
  }

  contactSaved(): void {
    this.editingContact.set(undefined);
    this.reload();
  }
}

/** Active records first; the order the server sent is kept inside each group. */
function sortActiveFirst<T extends { isActive: boolean }>(items: T[]): T[] {
  return [...items.filter((x) => x.isActive), ...items.filter((x) => !x.isActive)];
}
