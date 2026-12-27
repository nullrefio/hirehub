import { Component, OnInit, computed, inject, input, output, signal } from '@angular/core';
import { catchError, forkJoin, of } from 'rxjs';
import { ClientCredentialRequirementModel } from '../../api/models/client-credential-requirement-model';
import { CredentialTypeModel } from '../../api/models/credential-type-model';
import { ButtonComponent } from '../../shared/components/button/button';
import {
  CredentialRequirementPickerComponent,
  RequirementChoices,
  applyRequirementChoice,
  requirementChoices,
  requirementInputs,
} from '../../shared/components/credential-requirement-picker/credential-requirement-picker';
import { HintComponent } from '../../shared/components/hint/hint';
import { SkeletonComponent } from '../../shared/components/skeleton/skeleton';
import { ToastService } from '../../shared/notifications/toast.service';
import { ClientService } from '../../shared/services/client.service';
import { extractServerErrorMessage } from '../../shared/utils/http-error';
import { JobCredentialRequirementService } from '../jobs/job-credential-requirement.service';

/**
 * The "Credentials" tab of a client page (Chunk 57c): what the client asks of every clinician it takes ("Mercy requires a background check consent"), and, read-only, what individual facilities ask on top
 * (each is edited in that facility's dialog). Every job at the client's facilities gets these added to its own list when readiness is worked out, so the board card's "n/m ready" pill, the move warning, the
 * Offer block and the ticket drawer all count them. Anyone signed in can read the tab; saving needs ManageClients (`canManage`), which the server checks too.
 */
@Component({
  selector: 'app-client-credentials',
  standalone: true,
  imports: [ButtonComponent, CredentialRequirementPickerComponent, HintComponent, SkeletonComponent],
  template: `
    @if (loading()) {
      <app-skeleton variant="block" height="6rem" />
    } @else if (loadError()) {
      <p class="client-credentials__error" role="alert" data-testid="client-credentials-error">Couldn't load the credential requirements.</p>
    } @else {
      <section class="client-credentials__section" aria-labelledby="client-credentials-h">
        <h2 id="client-credentials-h" class="client-credentials__heading">
          Asked of every clinician
          <app-hint title="Client requirements" guide="ins-readiness">
            These are added to the credentials each job at this client's facilities asks for. <strong>Required</strong> ones count towards "n/m ready" on the board; <strong>Nice to have</strong> ones are listed but not counted.
            Where a job lists the same document itself, the job's choice wins.
          </app-hint>
        </h2>
        @if (canManage() && types().length === 0) {
          <p class="client-credentials__empty" data-testid="client-credentials-no-types">There are no document types to choose from yet.</p>
        } @else if (canManage()) {
          <app-credential-requirement-picker [types]="types()" [value]="choices()" idPrefix="client-req-" (changed)="choose($event.typeId, $event.value)" />
          <div class="client-credentials__actions">
            <app-button [disabled]="saving() || !dirty()" (clicked)="save()" data-testid="client-credentials-save">{{ saving() ? 'Saving…' : 'Save requirements' }}</app-button>
          </div>
        } @else if (clientWide().length === 0) {
          <p class="client-credentials__empty" data-testid="client-credentials-empty">This client has no requirements of its own.</p>
        } @else {
          <ul class="client-credentials__list" data-testid="client-credentials-list">
            @for (r of clientWide(); track r.credentialTypeId) {
              <li>{{ r.typeName }} <span class="client-credentials__tag">{{ r.isRequired ? 'Required' : 'Nice to have' }}</span></li>
            }
          </ul>
        }
      </section>

      <section class="client-credentials__section" aria-labelledby="client-credentials-facilities-h">
        <h2 id="client-credentials-facilities-h" class="client-credentials__heading">Asked by a facility</h2>
        @if (facilityRows().length === 0) {
          <p class="client-credentials__empty" data-testid="client-credentials-no-facility-rows">No facility asks for anything extra.@if (canManage()) { Edit a facility on the Facilities tab to add its own.}</p>
        } @else {
          <table class="data-table" data-testid="client-credentials-facility-table">
            <thead><tr><th>Facility</th><th>Document</th><th>Asked as</th></tr></thead>
            <tbody>
              @for (r of facilityRows(); track r.facilityId + ':' + r.credentialTypeId) {
                <tr>
                  <td>{{ r.facilityName }}</td>
                  <td>{{ r.typeName }}</td>
                  <td>{{ r.isRequired ? 'Required' : 'Nice to have' }}</td>
                </tr>
              }
            </tbody>
          </table>
        }
      </section>
    }
  `,
  styles: [
    `
      .client-credentials__section {
        margin-bottom: 1.5rem;
      }
      .client-credentials__heading {
        margin: 0 0 0.5rem;
        font-size: 1rem;
      }
      .client-credentials__empty {
        margin: 0;
        color: var(--color-text-muted);
      }
      .client-credentials__error {
        color: var(--color-warning);
      }
      .client-credentials__list {
        margin: 0;
        padding-left: 1.25rem;
      }
      .client-credentials__tag {
        margin-left: 0.4rem;
        padding: 0 0.4rem;
        border: 1px solid var(--color-border);
        border-radius: 999px;
        font-size: 0.75rem;
        color: var(--color-text-muted);
      }
      .client-credentials__actions {
        display: flex;
        justify-content: flex-end;
      }
    `,
  ],
})
export class ClientCredentialsComponent implements OnInit {
  readonly clientId = input.required<string>();
  readonly canManage = input(false);
  /** Emitted after a save so the page can refresh the Summary's "Required credentials" figure. */
  readonly saved = output<void>();

  private readonly clients = inject(ClientService);
  private readonly typeService = inject(JobCredentialRequirementService);
  private readonly toast = inject(ToastService);

  readonly loading = signal(true);
  readonly loadError = signal(false);
  readonly saving = signal(false);
  readonly types = signal<CredentialTypeModel[]>([]);
  readonly rows = signal<ClientCredentialRequirementModel[]>([]);
  /** The client-wide picks being edited, and what they were when loaded (to know when there is something to save). */
  readonly choices = signal<RequirementChoices>({});
  private readonly original = signal<RequirementChoices>({});

  readonly clientWide = computed(() => this.rows().filter((r) => !r.facilityId));
  readonly facilityRows = computed(() => this.rows().filter((r) => !!r.facilityId));
  readonly dirty = computed(() => JSON.stringify(sortKeys(this.choices())) !== JSON.stringify(sortKeys(this.original())));

  ngOnInit(): void {
    forkJoin({
      rows: this.clients.credentialRequirements(this.clientId()),
      types: this.typeService.types().pipe(catchError(() => of<CredentialTypeModel[]>([]))),
    }).subscribe({
      next: ({ rows, types }) => {
        this.types.set(types);
        this.apply(rows);
        this.loading.set(false);
      },
      error: () => {
        this.loading.set(false);
        this.loadError.set(true);
      },
    });
  }

  choose(typeId: string, value: string): void {
    this.choices.set(applyRequirementChoice(this.choices(), typeId, value));
  }

  save(): void {
    if (this.saving() || !this.dirty()) return;
    this.saving.set(true);
    this.clients.replaceCredentialRequirements(this.clientId(), null, requirementInputs(this.choices())).subscribe({
      next: (rows) => {
        this.saving.set(false);
        this.apply(rows);
        this.toast.success('Requirements saved.');
        this.saved.emit();
      },
      error: (err: unknown) => {
        this.saving.set(false);
        this.toast.error(extractServerErrorMessage(err, "Couldn't save the requirements."));
      },
    });
  }

  private apply(rows: ClientCredentialRequirementModel[]): void {
    this.rows.set(rows);
    const own = requirementChoices(rows.filter((r) => !r.facilityId));
    this.choices.set(own);
    this.original.set(own);
  }
}

function sortKeys(choices: RequirementChoices): [string, string][] {
  return Object.entries(choices).sort(([a], [b]) => a.localeCompare(b));
}
