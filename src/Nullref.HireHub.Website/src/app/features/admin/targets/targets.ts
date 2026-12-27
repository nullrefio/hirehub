import { Component, computed, inject, signal } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { catchError, finalize, of } from 'rxjs';
import { ButtonComponent } from '../../../shared/components/button/button';
import { FormFieldComponent } from '../../../shared/components/form-field/form-field';
import { HintComponent } from '../../../shared/components/hint/hint';
import { IconComponent } from '../../../shared/components/icon/icon';
import { ModalComponent } from '../../../shared/components/modal/modal';
import { SkeletonTableComponent } from '../../../shared/components/skeleton/skeleton-table';
import { ToastService } from '../../../shared/notifications/toast.service';
import { ConfirmService } from '../../../shared/services/confirm.service';
import { extractServerErrorMessage } from '../../../shared/utils/http-error';
import { AuthService } from '../../../core/auth/auth.service';
import { Permission } from '../../../core/auth/auth.models';
import { isoDay } from '../../analytics/flow/date-range';
import { RecruiterTargetMetricConstants } from '../../../api/models/recruiter-target-metric-constants';
import { RecruiterTargetModel } from '../../../api/models/recruiter-target-model';
import { AppUser } from '../../../shared/models/user';
import { UserService } from '../users/user.service';
import { TargetsService } from './targets.service';
import { dateText, metricChoices, metricLabel, mondayOf, perWeekText, statusMark, statusText, validateTarget, whoText } from './targets-view';

/**
 * Chunk 62b: Admin > Targets. Weekly targets for the four counted numbers (and spread, with View Rates), for the team as a whole (the default) or one recruiter, from a date. A personal target replaces the team default
 * for that number; a later row replaces an earlier one and the history stays; 0 means no target from that date. My Desk and the Team tab read the target in force; with no targets they look as they always did.
 * Needs ManageUsers (the API enforces it; the page shows the refusal in words).
 */
@Component({
  selector: 'app-targets',
  standalone: true,
  imports: [ButtonComponent, FormFieldComponent, HintComponent, IconComponent, ModalComponent, SkeletonTableComponent],
  templateUrl: './targets.html',
  styleUrl: './targets.scss',
})
export class TargetsComponent {
  private readonly targets = inject(TargetsService);
  private readonly users = inject(UserService);
  private readonly auth = inject(AuthService);
  private readonly toast = inject(ToastService);
  private readonly confirm = inject(ConfirmService);

  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly rows = signal<RecruiterTargetModel[]>([]);
  readonly people = signal<AppUser[]>([]);

  readonly showForm = signal(false);
  readonly saving = signal(false);
  /** Set while editing an existing row (its person and number cannot change); null while adding. */
  readonly editing = signal<RecruiterTargetModel | null>(null);
  readonly formWho = signal<string>('');
  readonly formMetric = signal<RecruiterTargetMetricConstants>(RecruiterTargetMetricConstants.Submittals);
  readonly formPerWeek = signal<number | null>(null);
  readonly formFrom = signal<string>('');
  readonly formError = signal<string | null>(null);

  readonly canViewRates = this.auth.hasPermission(Permission.ViewRates);
  readonly choices = metricChoices(this.canViewRates);
  readonly metricLabel = metricLabel;
  readonly perWeekText = perWeekText;
  readonly whoText = whoText;
  readonly statusText = statusText;
  readonly statusMark = statusMark;
  readonly dateText = dateText;

  readonly activePeople = computed(() => this.people().filter((p) => p.isActive).sort((a, b) => `${a.lastName} ${a.firstName}`.localeCompare(`${b.lastName} ${b.firstName}`)));
  /** While editing, the row's own person stays in the list even if they have since been deactivated. */
  readonly whoChoices = computed(() => {
    const editing = this.editing();
    const active = this.activePeople();
    if (editing?.userId && !active.some((p) => p.userId === editing.userId)) {
      const gone = this.people().find((p) => p.userId === editing.userId);
      return gone ? [...active, gone] : active;
    }
    return active;
  });
  readonly choiceHelp = computed(() => this.choices.find((c) => c.value === this.formMetric())?.help ?? '');
  readonly isSpread = computed(() => this.formMetric() === RecruiterTargetMetricConstants.Spread);

  constructor() {
    this.load();
    this.users
      .list()
      .pipe(catchError(() => of<AppUser[]>([])))
      .subscribe((people) => this.people.set(people));
  }

  load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.targets.list().subscribe({
      next: (rows) => {
        this.rows.set(rows);
        this.loading.set(false);
      },
      error: (err: HttpErrorResponse) => {
        this.rows.set([]);
        this.error.set(err?.status === 403 ? 'Targets need the Manage Users permission.' : 'The targets could not be loaded. Try again.');
        this.loading.set(false);
      },
    });
  }

  startCreate(): void {
    this.editing.set(null);
    this.formWho.set('');
    this.formMetric.set(RecruiterTargetMetricConstants.Submittals);
    this.formPerWeek.set(null);
    this.formFrom.set(mondayOf(isoDay(new Date())));
    this.formError.set(null);
    this.showForm.set(true);
  }

  startEdit(row: RecruiterTargetModel): void {
    this.editing.set(row);
    this.formWho.set(row.userId ?? '');
    this.formMetric.set(row.metric);
    this.formPerWeek.set(row.perWeek);
    this.formFrom.set(row.effectiveFrom);
    this.formError.set(null);
    this.showForm.set(true);
  }

  cancel(): void {
    this.showForm.set(false);
    this.editing.set(null);
  }

  onWho(event: Event): void {
    this.formWho.set((event.target as HTMLSelectElement).value);
  }

  onMetric(event: Event): void {
    this.formMetric.set((event.target as HTMLSelectElement).value as RecruiterTargetMetricConstants);
  }

  onFrom(event: Event): void {
    this.formFrom.set((event.target as HTMLInputElement).value);
  }

  onPerWeek(event: Event): void {
    const raw = (event.target as HTMLInputElement).value;
    this.formPerWeek.set(raw === '' ? null : Number(raw));
  }

  submit(): void {
    if (this.saving()) return;
    const problem = validateTarget(this.formMetric(), this.formPerWeek(), this.formFrom());
    this.formError.set(problem);
    if (problem) return;

    const perWeek = this.formPerWeek() as number;
    const editing = this.editing();
    this.saving.set(true);

    const request = editing
      ? this.targets.update(editing.id, { perWeek, effectiveFrom: this.formFrom() })
      : this.targets.create({ userId: this.formWho() || null, metric: this.formMetric(), perWeek, effectiveFrom: this.formFrom() });

    request.pipe(finalize(() => this.saving.set(false))).subscribe({
      next: () => {
        this.toast.success(editing ? 'Target updated.' : 'Target added.');
        this.cancel();
        this.load();   // statuses (in force / replaced) of the other rows can change, so read them all again
      },
      error: (err) => this.formError.set(extractServerErrorMessage(err, editing ? "Couldn't update the target. Please try again." : "Couldn't add the target. Please try again.")),
    });
  }

  async remove(row: RecruiterTargetModel): Promise<void> {
    const label = `${metricLabel(row.metric).toLowerCase()} target for ${whoText(row)} from ${dateText(row.effectiveFrom)}`;
    if (!(await this.confirm.confirmDelete(label))) return;

    this.targets.delete(row.id).subscribe({
      next: () => {
        this.toast.success('Target removed.');
        this.load();
      },
      error: (err) => this.toast.error(extractServerErrorMessage(err, "Couldn't remove the target. Please try again.")),
    });
  }
}
