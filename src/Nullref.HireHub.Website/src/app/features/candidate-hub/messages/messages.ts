import { Component, OnInit, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router } from '@angular/router';
import { map } from 'rxjs';
import { CandidateHubMeModel } from '../../../api/models/candidate-hub-me-model';
import { CandidateHubService } from '../../../api/services/candidate-hub.service';
import { CandidateMessageService } from '../../../api/services/candidate-message.service';
import { ButtonComponent } from '../../../shared/components/button/button';
import { MessagingInboxComponent } from '../../../shared/components/messaging/messaging-inbox/messaging-inbox';
import { CandidateHubHeaderComponent } from '../hub-header/hub-header';
import { CandidateMessagingAdapter } from './candidate-messaging.adapter';

/**
 * The candidate's inbox (`careers/:tenantSlug/my/messages[/:conversationId]`), branded with the
 * tenant's colour like the applications page. Conversations are started from an application card.
 */
@Component({
  selector: 'app-candidate-messages',
  standalone: true,
  imports: [ButtonComponent, CandidateHubHeaderComponent, MessagingInboxComponent],
  templateUrl: './messages.html',
  styleUrl: './messages.scss',
})
export class CandidateMessagesComponent implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly hub = inject(CandidateHubService);
  private readonly messageApi = inject(CandidateMessageService);
  readonly adapter = inject(CandidateMessagingAdapter);

  readonly tenantSlug = this.route.snapshot.paramMap.get('tenantSlug')!;
  readonly basePath = ['/careers', this.tenantSlug, 'my', 'messages'];
  readonly conversationId = toSignal(
    this.route.paramMap.pipe(map((params) => params.get('conversationId'))),
    { initialValue: this.route.snapshot.paramMap.get('conversationId') },
  );

  readonly me = signal<CandidateHubMeModel | null>(null);
  readonly unread = signal(0);

  ngOnInit(): void {
    this.hub.apiV1CandidateMeGet().subscribe({ next: (me) => this.me.set(me), error: () => undefined });
    this.refreshUnread();
  }

  refreshUnread(): void {
    this.messageApi.apiV1CandidateMessagesUnreadCountGet().subscribe({
      next: (r) => this.unread.set(r.count ?? 0),
      error: () => undefined,
    });
  }

  goToApplications(): void {
    void this.router.navigate(['/careers', this.tenantSlug, 'my', 'applications']);
  }
}
