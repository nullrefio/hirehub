import { Component, computed, effect, inject, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ClientKindConstants } from '../../../api/models/client-kind-constants';
import { ClientModel } from '../../../api/models/client-model';
import { FacilityModel } from '../../../api/models/facility-model';
import { Permission } from '../../../core/auth/auth.models';
import { AuthService } from '../../../core/auth/auth.service';
import { ClientService } from '../../services/client.service';
import { extractServerErrorMessage } from '../../utils/http-error';
import { ButtonComponent } from '../button/button';

/** One client's facilities, in the order the picker lists them. */
export interface FacilityGroup {
  clientId: string;
  clientName: string;
  facilities: FacilityModel[];
}

const NEW_CLIENT = '__new__';
let nextPickerId = 0;

/**
 * Groups facilities by client (client name, then facility name) after filtering by what was typed: it matches the facility name, the client name or the city, ignoring case.
 * Pure, so the grouping is unit-tested without a component.
 */
export function groupFacilities(facilities: FacilityModel[], query: string): FacilityGroup[] {
  const q = query.trim().toLowerCase();
  const matches = q
    ? facilities.filter((f) => [f.name, f.clientName, f.city ?? ''].some((text) => text.toLowerCase().includes(q)))
    : facilities;
  const groups = new Map<string, FacilityGroup>();
  for (const f of matches) {
    const group = groups.get(f.clientId) ?? { clientId: f.clientId, clientName: f.clientName, facilities: [] };
    group.facilities.push(f);
    groups.set(f.clientId, group);
  }
  return [...groups.values()]
    .sort((a, b) => a.clientName.localeCompare(b.clientName))
    .map((g) => ({ ...g, facilities: [...g.facilities].sort((a, b) => a.name.localeCompare(b.name)) }));
}

/**
 * Searchable facility picker, grouped by client (Chunk 57a). Type to filter, arrow keys and Enter to choose, Escape to close. "No facility" clears the choice.
 * Someone who holds ManageClients also gets "+ New facility": pick an existing client (or type a new client's name) and a facility name, and the facility is created and chosen at once.
 *
 * It is controlled by the host: pass the chosen facility's id as `value` and listen to `facilityChange` (the whole record, or null for "no facility").
 * `legacyName` is the facility text an older job or placement carries without a facility record; it is shown (with a note that it is not linked yet) until a facility is picked.
 * Retired facilities are not offered, but a retired facility that is already chosen stays shown by name.
 */
@Component({
  selector: 'app-facility-picker',
  standalone: true,
  imports: [FormsModule, ButtonComponent],
  templateUrl: './facility-picker.html',
  styleUrl: './facility-picker.scss',
})
export class FacilityPickerComponent {
  private readonly service = inject(ClientService);
  private readonly auth = inject(AuthService);

  readonly value = input<string | null | undefined>(null);
  readonly legacyName = input<string | null | undefined>(null);
  readonly disabled = input(false);
  readonly label = input('Facility');
  /** True draws the label and `hint` above and below the box, in the form-field style (the picker cannot sit inside app-form-field: that wraps everything in a label, and a click on an option would re-focus the box and reopen the list). */
  readonly showLabel = input(false);
  readonly hint = input<string | null>(null);

  readonly facilityChange = output<FacilityModel | null>();

  private readonly pickerId = nextPickerId++;
  protected readonly listId = `facility-picker-list-${this.pickerId}`;
  protected readonly inputId = `facility-picker-input-${this.pickerId}`;
  protected readonly newClient = NEW_CLIENT;

  readonly facilities = signal<FacilityModel[]>([]);
  readonly loading = signal(true);
  readonly loadError = signal(false);
  readonly open = signal(false);
  readonly query = signal('');
  readonly activeIndex = signal(-1);

  readonly creating = signal(false);
  readonly clients = signal<ClientModel[]>([]);
  readonly createClientId = signal('');
  readonly createClientName = signal('');
  readonly createFacilityName = signal('');
  readonly createSaving = signal(false);
  readonly createError = signal<string | null>(null);

  get canCreate(): boolean {
    return this.auth.hasPermission(Permission.ManageClients);
  }

  readonly groups = computed(() => groupFacilities(this.facilities(), this.query()));
  /** The options in the order they are listed, for the arrow keys. */
  readonly options = computed(() => this.groups().flatMap((g) => g.facilities));
  readonly selected = computed(() => {
    const id = this.value();
    return id ? (this.facilities().find((f) => f.id === id) ?? null) : null;
  });
  /** What the box shows when it is not being typed in. */
  readonly selectedLabel = computed(() => {
    const s = this.selected();
    if (s) return `${s.name} (${s.clientName})`;
    return this.value() ? (this.legacyName() ?? '') : '';
  });
  readonly unlinked = computed(() => !this.value() && !!this.legacyName()?.trim());
  readonly shownText = computed(() => (this.open() ? this.query() : this.value() ? this.selectedLabel() : (this.legacyName() ?? '')));

  constructor() {
    this.service.allFacilities(false).subscribe({
      next: (items) => {
        this.facilities.set(items);
        this.loading.set(false);
      },
      error: () => {
        this.loadError.set(true);
        this.loading.set(false);
      },
    });
    // Keep the highlighted option inside the list as the filter narrows it.
    effect(() => {
      const count = this.options().length;
      if (this.activeIndex() >= count) this.activeIndex.set(count - 1);
    });
  }

  protected optionId(facility: FacilityModel): string {
    return `${this.listId}-${facility.id}`;
  }

  protected activeDescendant(): string | null {
    const f = this.options()[this.activeIndex()];
    return f ? this.optionId(f) : null;
  }

  protected isActive(facility: FacilityModel): boolean {
    return this.options()[this.activeIndex()]?.id === facility.id;
  }

  openList(): void {
    if (this.disabled() || this.open()) return;
    this.query.set('');
    this.activeIndex.set(-1);
    this.open.set(true);
  }

  closeList(): void {
    this.open.set(false);
  }

  onInput(text: string): void {
    this.open.set(true);
    this.query.set(text);
    this.activeIndex.set(text.trim() ? 0 : -1);
  }

  onKeydown(event: KeyboardEvent): void {
    const count = this.options().length;
    switch (event.key) {
      case 'ArrowDown':
        event.preventDefault();
        if (!this.open()) this.openList();
        this.activeIndex.set(count === 0 ? -1 : (this.activeIndex() + 1) % count);
        break;
      case 'ArrowUp':
        event.preventDefault();
        if (!this.open()) this.openList();
        this.activeIndex.set(count === 0 ? -1 : (this.activeIndex() - 1 + count) % count);
        break;
      case 'Enter': {
        const option = this.options()[this.activeIndex()];
        if (this.open() && option) {
          event.preventDefault();
          this.choose(option);
        }
        break;
      }
      case 'Escape':
        if (this.open()) {
          event.stopPropagation();
          this.closeList();
        }
        break;
    }
  }

  choose(facility: FacilityModel | null): void {
    this.closeList();
    this.facilityChange.emit(facility);
  }

  startCreate(): void {
    this.createError.set(null);
    this.createFacilityName.set(this.query().trim());
    this.createClientName.set('');
    this.createClientId.set('');
    this.creating.set(true);
    this.closeList();
    this.service.list({ pageSize: 100 }).subscribe({
      next: (page) => {
        this.clients.set(page.items);
        if (!this.createClientId()) this.createClientId.set(page.items.length === 0 ? NEW_CLIENT : page.items[0].id);
      },
      error: () => {
        this.createClientId.set(NEW_CLIENT);
      },
    });
  }

  cancelCreate(): void {
    this.creating.set(false);
  }

  createValid(): boolean {
    if (!this.createFacilityName().trim()) return false;
    return this.createClientId() === NEW_CLIENT ? !!this.createClientName().trim() : !!this.createClientId();
  }

  saveCreate(): void {
    if (this.createSaving() || !this.createValid()) return;
    this.createSaving.set(true);
    this.createError.set(null);
    const facilityModel = { name: this.createFacilityName().trim(), isActive: true };
    const withClient = (clientId: string) =>
      this.service.createFacility(clientId, facilityModel).subscribe({
        next: (facility) => {
          this.facilities.update((list) => [...list.filter((f) => f.id !== facility.id), facility]);
          this.createSaving.set(false);
          this.creating.set(false);
          this.facilityChange.emit(facility);
        },
        error: (err: unknown) => {
          this.createSaving.set(false);
          this.createError.set(extractServerErrorMessage(err, "Couldn't add the facility."));
        },
      });
    if (this.createClientId() === NEW_CLIENT) {
      this.service.create({ name: this.createClientName().trim(), kind: ClientKindConstants.Other, isActive: true }).subscribe({
        next: (client) => withClient(client.id),
        error: (err: unknown) => {
          this.createSaving.set(false);
          this.createError.set(extractServerErrorMessage(err, "Couldn't add the client."));
        },
      });
    } else {
      withClient(this.createClientId());
    }
  }
}
