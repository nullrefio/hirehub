import { Component, computed, inject, signal } from '@angular/core';
import { finalize } from 'rxjs';
import { DigestChannelConstants } from '../../../api/models/digest-channel-constants';
import { DigestOptionsModel } from '../../../api/models/digest-options-model';
import { DigestSectionConstants } from '../../../api/models/digest-section-constants';
import { ScheduledDigestModel } from '../../../api/models/scheduled-digest-model';
import { ButtonComponent } from '../../../shared/components/button/button';
import { CardComponent } from '../../../shared/components/card/card';
import { FormFieldComponent } from '../../../shared/components/form-field/form-field';
import { HintComponent } from '../../../shared/components/hint/hint';
import { ModalComponent } from '../../../shared/components/modal/modal';
import { ToastService } from '../../../shared/notifications/toast.service';
import { ConfirmService } from '../../../shared/services/confirm.service';
import { extractServerErrorMessage } from '../../../shared/utils/http-error';
import { DigestService } from './digest.service';
import {
  DAY_CHOICES,
  DigestForm,
  HOUR_CHOICES,
  deliveryText,
  formOf,
  lastText,
  nextText,
  newForm,
  scheduleText,
  sectionChoices,
  sectionsText,
  toggleSection,
  validateForm,
  withChannel,
  zoneChoices,
} from './digest-view';

/** The browser's IANA time zone, or null when it cannot be read. */
function browserZone(): string | null {
  try {
    return Intl.DateTimeFormat().resolvedOptions().timeZone || null;
  } catch {
    return null;
  }
}

/**
 * Chunk 63d: the weekly digest settings on My Desk. "Every Monday at 8:00 AM, send me my numbers": up to ten digests, each a day and hour in a time zone, e-mail to you or a Slack / Teams channel, and the sections
 * it holds (My desk, Queues and, with View Rates and View Analytics, Spread by e-mail only). It loads only when opened. A digest is always the caller's own; "Send now" sends it at once without using up the week's slot.
 */
@Component({
  selector: 'app-digest-settings',
  standalone: true,
  imports: [ButtonComponent, CardComponent, FormFieldComponent, HintComponent, ModalComponent],
  templateUrl: './digest-settings.html',
  styleUrl: './digest-settings.scss',
})
export class DigestSettingsComponent {
  private readonly api = inject(DigestService);
  private readonly toast = inject(ToastService);
  private readonly confirm = inject(ConfirmService);

  readonly open = signal(false);
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);
  readonly rows = signal<ScheduledDigestModel[]>([]);
  readonly options = signal<DigestOptionsModel | null>(null);

  readonly showForm = signal(false);
  readonly editing = signal<ScheduledDigestModel | null>(null);
  readonly form = signal<DigestForm>(newForm('UTC'));
  readonly formError = signal<string | null>(null);
  readonly saving = signal(false);
  readonly sendingId = signal<string | null>(null);
  /** The result of the last "Send now", in words, next to the digest it was for. */
  readonly sendNotice = signal<{ id: string; text: string } | null>(null);

  readonly dayChoices = DAY_CHOICES;
  readonly hourChoices = HOUR_CHOICES;
  readonly scheduleText = scheduleText;
  readonly deliveryText = deliveryText;
  readonly sectionsText = sectionsText;
  readonly nextText = nextText;
  readonly lastText = lastText;
  readonly Email = DigestChannelConstants.Email;
  readonly Chat = DigestChannelConstants.Chat;

  readonly canAddMore = computed(() => this.rows().length < (this.options()?.maxDigests ?? 10));
  readonly hasChannels = computed(() => (this.options()?.channels.length ?? 0) > 0);
  readonly zones = computed(() => zoneChoices(browserZone(), this.form().timeZone));
  readonly sections = computed(() => {
    const o = this.options();
    return o ? sectionChoices(o, this.form().channel) : [];
  });

  toggle(): void {
    const next = !this.open();
    this.open.set(next);
    if (next && !this.options()) this.load();
  }

  load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.api.options().subscribe({
      next: (options) => {
        this.options.set(options);
        this.api.list().subscribe({
          next: (rows) => {
            this.rows.set(rows);
            this.loading.set(false);
          },
          error: (err) => this.fail(err),
        });
      },
      error: (err) => this.fail(err),
    });
  }

  private fail(err: unknown): void {
    this.error.set(extractServerErrorMessage(err, 'Could not load your digests.'));
    this.loading.set(false);
  }

  private reload(): void {
    this.api.list().subscribe({ next: (rows) => this.rows.set(rows) });
  }

  startCreate(): void {
    this.editing.set(null);
    this.form.set(newForm(browserZone() ?? 'UTC'));
    this.formError.set(null);
    this.showForm.set(true);
  }

  startEdit(row: ScheduledDigestModel): void {
    this.editing.set(row);
    this.form.set(formOf(row));
    this.formError.set(null);
    this.showForm.set(true);
  }

  cancel(): void {
    this.showForm.set(false);
    this.editing.set(null);
  }

  setDay(event: Event): void {
    this.form.update((f) => ({ ...f, dayOfWeek: Number((event.target as HTMLSelectElement).value) }));
  }

  setHour(event: Event): void {
    this.form.update((f) => ({ ...f, hour: Number((event.target as HTMLSelectElement).value) }));
  }

  setZone(event: Event): void {
    this.form.update((f) => ({ ...f, timeZone: (event.target as HTMLSelectElement).value }));
  }

  setChannel(event: Event): void {
    this.form.update((f) => withChannel(f, (event.target as HTMLSelectElement).value as DigestChannelConstants));
  }

  setChatChannel(event: Event): void {
    this.form.update((f) => ({ ...f, chatChannelId: (event.target as HTMLSelectElement).value }));
  }

  setSection(section: DigestSectionConstants, event: Event): void {
    this.form.update((f) => toggleSection(f, section, (event.target as HTMLInputElement).checked));
  }

  setActive(event: Event): void {
    this.form.update((f) => ({ ...f, isActive: (event.target as HTMLInputElement).checked }));
  }

  hasSection(section: DigestSectionConstants): boolean {
    return this.form().sections.includes(section);
  }

  submit(): void {
    if (this.saving()) return;
    const f = this.form();
    const problem = validateForm(f);
    this.formError.set(problem);
    if (problem) return;

    const payload = { ...f, chatChannelId: f.channel === DigestChannelConstants.Chat ? f.chatChannelId : null };
    const editing = this.editing();
    this.saving.set(true);
    const request = editing ? this.api.update(editing.id, payload) : this.api.create(payload);
    request.pipe(finalize(() => this.saving.set(false))).subscribe({
      next: () => {
        this.toast.success(editing ? 'Digest updated.' : 'Digest added.');
        this.cancel();
        this.reload();
      },
      error: (err) => this.formError.set(extractServerErrorMessage(err, editing ? "Couldn't update the digest. Please try again." : "Couldn't add the digest. Please try again.")),
    });
  }

  async remove(row: ScheduledDigestModel): Promise<void> {
    if (!(await this.confirm.confirmDelete(`weekly digest on ${scheduleText(row)}`))) return;
    this.api.delete(row.id).subscribe({
      next: () => {
        this.toast.success('Digest removed.');
        this.reload();
      },
      error: (err) => this.toast.error(extractServerErrorMessage(err, "Couldn't remove the digest. Please try again.")),
    });
  }

  sendNow(row: ScheduledDigestModel): void {
    if (this.sendingId()) return;
    this.sendingId.set(row.id);
    this.sendNotice.set(null);
    this.api
      .sendNow(row.id)
      .pipe(finalize(() => this.sendingId.set(null)))
      .subscribe({
        next: (result) => {
          this.sendNotice.set({ id: row.id, text: result.sent ? 'Sent just now.' : `Not sent: ${result.error ?? 'it could not be sent.'}` });
          this.reload();
        },
        error: (err) => this.sendNotice.set({ id: row.id, text: `Not sent: ${extractServerErrorMessage(err, 'it could not be sent.')}` }),
      });
  }
}
