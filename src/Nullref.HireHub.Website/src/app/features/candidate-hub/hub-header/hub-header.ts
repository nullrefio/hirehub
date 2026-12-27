import { Component, inject, input } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { CandidateHubMeModel } from '../../../api/models/candidate-hub-me-model';
import { CandidateSessionService } from '../../../core/candidate/candidate-session.service';
import { ButtonComponent } from '../../../shared/components/button/button';

/**
 * Branded header of the candidate hub's messaging pages: company logo and name, the
 * Applications / Messages links (with an unread badge) and Sign out. The applications page keeps
 * its own greeting header and only borrows the same link/badge markup.
 */
@Component({
  selector: 'app-candidate-hub-header',
  standalone: true,
  imports: [RouterLink, ButtonComponent],
  templateUrl: './hub-header.html',
  styleUrl: './hub-header.scss',
})
export class CandidateHubHeaderComponent {
  private readonly router = inject(Router);
  private readonly session = inject(CandidateSessionService);

  readonly me = input<CandidateHubMeModel | null>(null);
  readonly tenantSlug = input.required<string>();
  readonly active = input<'applications' | 'messages'>('messages');
  readonly unread = input(0);

  signOut(): void {
    this.session.signOut();
    void this.router.navigate(['/careers', this.tenantSlug(), 'my']);
  }
}
