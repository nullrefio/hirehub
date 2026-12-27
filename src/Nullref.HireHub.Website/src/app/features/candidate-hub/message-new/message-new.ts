import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { forkJoin } from 'rxjs';
import { CandidateApplicationModel } from '../../../api/models/candidate-application-model';
import { CandidateHubMeModel } from '../../../api/models/candidate-hub-me-model';
import { CandidateHubService } from '../../../api/services/candidate-hub.service';
import { CandidateMessageService } from '../../../api/services/candidate-message.service';
import { ButtonComponent } from '../../../shared/components/button/button';
import { CardComponent } from '../../../shared/components/card/card';
import { MESSAGE_MAX_LENGTH } from '../../../shared/components/messaging/messaging';
import { SkeletonComponent } from '../../../shared/components/skeleton/skeleton';
import { extractServerErrorMessage } from '../../../shared/utils/http-error';
import { CandidateHubHeaderComponent } from '../hub-header/hub-header';

/**
 * "Message the recruiter" for one application (`careers/:tenantSlug/my/messages/new?ticketId=`).
 * If a conversation about that application already exists the candidate is sent straight to it;
 * otherwise this is the first-message form. The API needs a body to start a conversation (and
 * posts into the existing thread if there already is one), so the flow is compose -> POST ->
 * open the thread.
 */
@Component({
  selector: 'app-candidate-message-new',
  standalone: true,
  imports: [RouterLink, ButtonComponent, CardComponent, SkeletonComponent, CandidateHubHeaderComponent],
  templateUrl: './message-new.html',
  styleUrl: './message-new.scss',
})
export class CandidateMessageNewComponent implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly hub = inject(CandidateHubService);
  private readonly messageApi = inject(CandidateMessageService);

  readonly tenantSlug = this.route.snapshot.paramMap.get('tenantSlug')!;
  readonly ticketId = this.route.snapshot.queryParamMap.get('ticketId');
  readonly maxLength = MESSAGE_MAX_LENGTH;

  readonly me = signal<CandidateHubMeModel | null>(null);
  readonly application = signal<CandidateApplicationModel | null>(null);
  readonly loading = signal(true);
  readonly loadError = signal<string | null>(null);
  readonly draft = signal('');
  readonly saving = signal(false);
  readonly sendError = signal<string | null>(null);

  readonly canSend = computed(() => this.draft().trim().length > 0);

  ngOnInit(): void {
    if (!this.ticketId) {
      this.loading.set(false);
      this.loadError.set('No application was specified. Open one of your applications and choose Message the recruiter.');
      return;
    }
    const ticketId = this.ticketId;
    forkJoin({
      me: this.hub.apiV1CandidateMeGet(),
      applications: this.hub.apiV1CandidateApplicationsGet(),
      existing: this.messageApi.apiV1CandidateMessagesConversationsGet({ ticketId, includeArchived: true }),
    }).subscribe({
      next: ({ me, applications, existing }) => {
        this.me.set(me);
        const thread = existing.items?.[0];
        if (thread) {
          void this.openThread(thread.conversationId);
          return;
        }
        const app = (applications.items ?? []).find((a) => a.ticketId === ticketId) ?? null;
        this.application.set(app);
        if (!app) {
          this.loadError.set('We could not find that application.');
        }
        this.loading.set(false);
      },
      error: () => {
        this.loadError.set('Something went wrong loading this page. Please try again.');
        this.loading.set(false);
      },
    });
  }

  onInput(event: Event): void {
    this.draft.set((event.target as HTMLTextAreaElement).value);
  }

  submit(event?: Event): void {
    event?.preventDefault();
    const body = this.draft().trim();
    if (this.saving() || !body || !this.ticketId) {
      return;
    }
    this.saving.set(true);
    this.sendError.set(null);
    this.messageApi.apiV1CandidateMessagesConversationsPost({ body: { ticketId: this.ticketId, body } }).subscribe({
      next: (conversation) => {
        void this.openThread(conversation.conversationId);
      },
      error: (err: unknown) => {
        this.sendError.set(extractServerErrorMessage(err, 'Sending the message failed. Please try again.'));
        this.saving.set(false);
      },
    });
  }

  cancel(): void {
    void this.router.navigate(['/careers', this.tenantSlug, 'my', 'applications']);
  }

  private openThread(conversationId: string): Promise<boolean> {
    return this.router.navigate(['/careers', this.tenantSlug, 'my', 'messages', conversationId], { replaceUrl: true });
  }
}
