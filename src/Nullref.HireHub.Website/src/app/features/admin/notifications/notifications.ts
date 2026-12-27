import { DatePipe } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { catchError, finalize, of } from 'rxjs';
import { ChatEventKindConstants } from '../../../api/models/chat-event-kind-constants';
import { ChatProviderConstants } from '../../../api/models/chat-provider-constants';
import { ButtonComponent } from '../../../shared/components/button/button';
import { FormFieldComponent } from '../../../shared/components/form-field/form-field';
import { HintComponent } from '../../../shared/components/hint/hint';
import { IconComponent } from '../../../shared/components/icon/icon';
import { ModalComponent } from '../../../shared/components/modal/modal';
import { SkeletonTableComponent } from '../../../shared/components/skeleton/skeleton-table';
import { ChatChannel } from '../../../shared/models/chat-channel';
import { ToastService } from '../../../shared/notifications/toast.service';
import { ChatChannelService } from '../../../shared/services/chat-channel.service';
import { ConfirmService } from '../../../shared/services/confirm.service';
import { extractServerErrorMessage } from '../../../shared/utils/http-error';
import { PageHelpComponent } from '../../../shared/components/page-help/page-help';

/** Event kinds a channel can subscribe to, with the label shown to admins. */
export const CHAT_EVENT_OPTIONS: readonly { kind: ChatEventKindConstants; label: string }[] = [
  { kind: ChatEventKindConstants.NewApplication, label: 'New application' },
  { kind: ChatEventKindConstants.FeedbackOverdue, label: 'Interview feedback overdue' },
  { kind: ChatEventKindConstants.OfferAwaitingApproval, label: 'Offer awaiting approval' },
  { kind: ChatEventKindConstants.OfferAccepted, label: 'Offer accepted' },
  { kind: ChatEventKindConstants.OfferDeclined, label: 'Offer declined' },
  { kind: ChatEventKindConstants.CandidateHired, label: 'Candidate hired' },
];

/**
 * Admin page for Slack and Microsoft Teams channels (Chunk 50b), gated by ManageCompanySettings
 * at the parent 'admin' route. The webhook URL is a secret: it is write-only here, the list only
 * ever shows the API's short hint, and a blank URL on edit keeps the saved one.
 */
@Component({
  selector: 'app-notifications',
  standalone: true,
  imports: [PageHelpComponent, ReactiveFormsModule, DatePipe, IconComponent, ButtonComponent, ModalComponent, FormFieldComponent, SkeletonTableComponent, HintComponent],
  templateUrl: './notifications.html',
  styleUrl: './notifications.scss',
})
export class NotificationsComponent {
  private readonly fb = inject(FormBuilder);
  private readonly chatService = inject(ChatChannelService);
  private readonly toastService = inject(ToastService);
  private readonly confirmService = inject(ConfirmService);

  readonly providers = [ChatProviderConstants.Slack, ChatProviderConstants.Teams] as const;
  readonly eventOptions = CHAT_EVENT_OPTIONS;
  readonly loading = signal(true);
  readonly channels = signal<ChatChannel[]>([]);
  readonly showForm = signal(false);
  readonly saving = signal(false);
  readonly editingId = signal<string | null>(null);
  /** Id of the channel whose test message is in flight. */
  readonly testingId = signal<string | null>(null);
  /** Event kinds ticked in the open form. */
  readonly selectedEvents = signal<ChatEventKindConstants[]>([]);

  readonly form = this.fb.nonNullable.group({
    name: ['', Validators.required],
    provider: [ChatProviderConstants.Slack as ChatProviderConstants, Validators.required],
    webhookUrl: [''],
    includeCandidateNames: [true],
    isActive: [true],
  });

  constructor() {
    this.chatService
      .list()
      .pipe(catchError(() => of<ChatChannel[]>([])))
      .subscribe((channels) => {
        this.channels.set(channels);
        this.loading.set(false);
      });
  }

  eventLabel(kind: ChatEventKindConstants): string {
    return this.eventOptions.find((o) => o.kind === kind)?.label ?? kind;
  }

  eventsText(channel: ChatChannel): string {
    return channel.events.length ? channel.events.map((k) => this.eventLabel(k)).join(', ') : 'None';
  }

  isEventSelected(kind: ChatEventKindConstants): boolean {
    return this.selectedEvents().includes(kind);
  }

  toggleEvent(kind: ChatEventKindConstants, checked: boolean): void {
    this.selectedEvents.update((cur) =>
      checked ? (cur.includes(kind) ? cur : [...cur, kind]) : cur.filter((k) => k !== kind),
    );
  }

  startCreate(): void {
    this.editingId.set(null);
    this.form.reset({ name: '', provider: ChatProviderConstants.Slack, webhookUrl: '', includeCandidateNames: true, isActive: true });
    this.selectedEvents.set([]);
    this.showForm.set(true);
  }

  startEdit(channel: ChatChannel): void {
    this.editingId.set(channel.id);
    this.form.reset({
      name: channel.name,
      provider: channel.provider,
      webhookUrl: '',
      includeCandidateNames: channel.includeCandidateNames,
      isActive: channel.isActive,
    });
    this.selectedEvents.set([...channel.events]);
    this.showForm.set(true);
  }

  cancel(): void {
    this.showForm.set(false);
    this.editingId.set(null);
  }

  submit(): void {
    const editingId = this.editingId();
    const raw = this.form.getRawValue();
    const url = raw.webhookUrl.trim();
    if (this.form.invalid || (!editingId && !url)) {
      this.form.markAllAsTouched();
      if (!editingId && !url) this.toastService.error('Paste the webhook URL for this channel.');
      return;
    }
    if (this.saving()) return;
    this.saving.set(true);

    const payload = {
      name: raw.name.trim(),
      provider: raw.provider,
      webhookUrl: url || null,
      events: this.selectedEvents(),
      includeCandidateNames: raw.includeCandidateNames,
      isActive: raw.isActive,
    };

    if (editingId) {
      this.chatService.update(editingId, payload).pipe(finalize(() => this.saving.set(false))).subscribe({
        next: (updated) => {
          this.channels.update((list) => list.map((c) => (c.id === updated.id ? updated : c)));
          this.toastService.success('Channel updated.');
          this.cancel();
        },
        error: (err) => this.toastService.error(extractServerErrorMessage(err, "Couldn't update channel. Please try again.")),
      });
      return;
    }

    this.chatService.create(payload).pipe(finalize(() => this.saving.set(false))).subscribe({
      next: (created) => {
        this.channels.update((list) => [...list, created]);
        this.toastService.success('Channel created.');
        this.cancel();
      },
      error: (err) => this.toastService.error(extractServerErrorMessage(err, "Couldn't create channel. Please try again.")),
    });
  }

  sendTest(channel: ChatChannel): void {
    if (this.testingId()) return;
    this.testingId.set(channel.id);
    this.chatService.test(channel.id).pipe(finalize(() => this.testingId.set(null))).subscribe({
      next: (result) => {
        this.channels.update((list) => list.map((c) => (c.id === result.channel.id ? result.channel : c)));
        if (result.succeeded) {
          this.toastService.success(`Test message sent to "${channel.name}".`);
        } else {
          this.toastService.error(result.error || `The test message to "${channel.name}" failed.`);
        }
      },
      error: (err) => this.toastService.error(extractServerErrorMessage(err, "Couldn't send the test message. Please try again.")),
    });
  }

  async remove(channel: ChatChannel): Promise<void> {
    if (!(await this.confirmService.confirmDelete(`channel "${channel.name}"`))) return;
    const previous = this.channels();
    this.channels.update((list) => list.filter((c) => c.id !== channel.id));
    this.chatService.delete(channel.id).subscribe({
      next: () => this.toastService.success(`Deleted "${channel.name}".`),
      error: (err) => {
        this.channels.set(previous);
        this.toastService.error(extractServerErrorMessage(err, `Couldn't delete "${channel.name}". Please try again.`));
      },
    });
  }
}
