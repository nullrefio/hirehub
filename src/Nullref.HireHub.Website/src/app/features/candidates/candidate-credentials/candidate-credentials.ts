import { DatePipe } from '@angular/common';
import { Component, Input, OnInit, inject, signal, viewChild } from '@angular/core';
import { Permission } from '../../../core/auth/auth.models';
import { AuthService } from '../../../core/auth/auth.service';
import { CandidateCredentialModel } from '../../../api/models/candidate-credential-model';
import { CandidateCredentialStatusConstants } from '../../../api/models/candidate-credential-status-constants';
import { CredentialExpiryStateConstants } from '../../../api/models/credential-expiry-state-constants';
import { ButtonComponent } from '../../../shared/components/button/button';
import { FormFieldComponent } from '../../../shared/components/form-field/form-field';
import { SkeletonListComponent } from '../../../shared/components/skeleton/skeleton-list';
import { ToastService } from '../../../shared/notifications/toast.service';
import { extractServerErrorMessage } from '../../../shared/utils/http-error';
import { CandidateCredentialService } from '../candidate-credential.service';
import { CandidateLicenceMapComponent } from '../candidate-licence-map/candidate-licence-map';

/** The one label a status chip shows: an expiry problem outranks "Verified" / "Submitted" (a verified but expired document is "Expired"), like the app. */
export type CredentialChip = 'Verified' | 'Submitted' | 'Rejected' | 'Expiring' | 'Expired';

export function credentialChip(c: Pick<CandidateCredentialModel, 'status' | 'expiryState'>): CredentialChip {
  if (c.status === CandidateCredentialStatusConstants.Rejected) {
    return 'Rejected';
  }
  if (c.expiryState === CredentialExpiryStateConstants.Expired) {
    return 'Expired';
  }
  if (c.expiryState === CredentialExpiryStateConstants.Expiring) {
    return 'Expiring';
  }
  return c.status === CandidateCredentialStatusConstants.Verified ? 'Verified' : 'Submitted';
}

/**
 * The "Documents" tab of the candidate profile: the candidate's credential wallet (licences, certifications, health records they
 * uploaded from the mobile app). Staff can open the file (fetched as an authenticated blob and audited server-side), verify it,
 * or reject it with a reason the candidate reads in the app and in a notification. Verify and reject need EditCandidates; the
 * list and the file need ViewCandidates, which the whole profile already requires.
 */
@Component({
  selector: 'app-candidate-credentials',
  standalone: true,
  imports: [DatePipe, ButtonComponent, CandidateLicenceMapComponent, FormFieldComponent, SkeletonListComponent],
  templateUrl: './candidate-credentials.html',
  styleUrl: './candidate-credentials.scss',
})
export class CandidateCredentialsComponent implements OnInit {
  private readonly service = inject(CandidateCredentialService);
  private readonly toast = inject(ToastService);
  readonly auth = inject(AuthService);
  readonly Permission = Permission;

  @Input({ required: true }) candidateId!: string;

  readonly loading = signal(true);
  readonly failed = signal(false);
  readonly items = signal<CandidateCredentialModel[]>([]);
  /** Id of the credential with a request in flight, so its buttons are disabled and a double click cannot send twice. */
  readonly busyId = signal<string | null>(null);
  /** The credential whose reject form is open, and the reason typed so far. */
  readonly rejectingId = signal<string | null>(null);
  readonly reason = signal('');

  readonly chip = credentialChip;

  /** Chunk 53c: the "Licensed in" map above the wallet; reloaded after a verify or reject, since either can change which states count. */
  private readonly licenceMap = viewChild(CandidateLicenceMapComponent);

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.failed.set(false);
    this.service.list(this.candidateId).subscribe({
      next: (items) => {
        this.items.set(items);
        this.loading.set(false);
      },
      error: () => {
        this.failed.set(true);
        this.loading.set(false);
      },
    });
  }

  canReview(): boolean {
    return this.auth.hasPermission(Permission.EditCandidates);
  }

  /** "Expires 12 Mar 2027 (in 40 days)" style hint for the days left; empty when there is no expiry date. */
  daysLabel(c: CandidateCredentialModel): string {
    const days = c.daysUntilExpiry;
    if (days === null || days === undefined) {
      return '';
    }
    if (days < 0) {
      return `expired ${-days} ${-days === 1 ? 'day' : 'days'} ago`;
    }
    return days === 0 ? 'expires today' : `in ${days} ${days === 1 ? 'day' : 'days'}`;
  }

  sizeLabel(bytes: number): string {
    return bytes >= 1024 * 1024 ? `${(bytes / (1024 * 1024)).toFixed(1)} MB` : `${Math.max(Math.round(bytes / 1024), 1)} KB`;
  }

  openFile(c: CandidateCredentialModel): void {
    this.busyId.set(c.id);
    this.service.file(this.candidateId, c.id).subscribe({
      next: (blob) => {
        this.busyId.set(null);
        const url = URL.createObjectURL(blob);
        const anchor = document.createElement('a');
        anchor.href = url;
        anchor.target = '_blank';
        anchor.rel = 'noopener';
        anchor.download = c.fileName;
        anchor.click();
        // Give the new tab a moment to start reading it before the URL is released.
        setTimeout(() => URL.revokeObjectURL(url), 60_000);
      },
      error: () => {
        this.busyId.set(null);
        this.toast.error("Couldn't open the file. Please try again.");
      },
    });
  }

  verify(c: CandidateCredentialModel): void {
    if (this.busyId()) {
      return;
    }
    this.busyId.set(c.id);
    this.service.verify(this.candidateId, c.id).subscribe({
      next: (updated) => {
        this.busyId.set(null);
        this.replace(updated);
        this.licenceMap()?.load(true);
        this.toast.success(`${updated.typeName} verified. The candidate has been told.`);
      },
      error: (err) => {
        this.busyId.set(null);
        this.toast.error(extractServerErrorMessage(err, "Couldn't verify the document. Please try again."));
      },
    });
  }

  startReject(c: CandidateCredentialModel): void {
    this.rejectingId.set(c.id);
    this.reason.set('');
  }

  cancelReject(): void {
    this.rejectingId.set(null);
    this.reason.set('');
  }

  reject(c: CandidateCredentialModel): void {
    const reason = this.reason().trim();
    if (!reason || this.busyId()) {
      return;
    }
    this.busyId.set(c.id);
    this.service.reject(this.candidateId, c.id, reason).subscribe({
      next: (updated) => {
        this.busyId.set(null);
        this.cancelReject();
        this.replace(updated);
        this.licenceMap()?.load(true);
        this.toast.success(`${updated.typeName} sent back. The candidate has been told why.`);
      },
      error: (err) => {
        this.busyId.set(null);
        this.toast.error(extractServerErrorMessage(err, "Couldn't reject the document. Please try again."));
      },
    });
  }

  private replace(updated: CandidateCredentialModel): void {
    this.items.update((all) => all.map((x) => (x.id === updated.id ? updated : x)));
  }
}
