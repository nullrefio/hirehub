import { DatePipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { catchError, of, switchMap } from 'rxjs';
import { Permission } from '../../../core/auth/auth.models';
import { AuthService } from '../../../core/auth/auth.service';
import { ButtonComponent } from '../../../shared/components/button/button';
import { FileDropzoneComponent } from '../../../shared/components/file-dropzone/file-dropzone';
import { ModalComponent } from '../../../shared/components/modal/modal';
import { SkeletonComponent } from '../../../shared/components/skeleton/skeleton';
import { SkeletonListComponent } from '../../../shared/components/skeleton/skeleton-list';
import { FormFieldComponent } from '../../../shared/components/form-field/form-field';
import {
  Candidate,
  CandidateNote,
  CandidateTimelineEvent,
  ParsedResumeFields,
} from '../../../shared/models/candidate';
import { ToastService } from '../../../shared/notifications/toast.service';
import { ConfirmService } from '../../../shared/services/confirm.service';
import { US_TILE_GRID } from '../../../shared/components/us-state-map/us-state-map-model';
import { homeAreaText } from '../../../shared/utils/home-distance';
import { extractServerErrorMessage } from '../../../shared/utils/http-error';
import { CandidateService } from '../candidate.service';
import { CandidateAvailabilityComponent } from '../candidate-availability/candidate-availability';
import { CandidateCredentialsComponent } from '../candidate-credentials/candidate-credentials';
import { CandidateAssignmentsComponent } from '../../assignments/candidate-assignments';
import { HintComponent } from '../../../shared/components/hint/hint';
import { PageHelpComponent } from '../../../shared/components/page-help/page-help';

export type CandidateTab = 'details' | 'tags' | 'notes' | 'timeline' | 'credentials' | 'assignments' | 'availability';

/**
 * Candidate profile, shown as a popup dialog over the candidate list (routed as a child of
 * `candidates`, rendered in the list's <router-outlet>). Its five sections — details (contact info +
 * resume), tags, notes, timeline, documents (the credential wallet) — are tabs inside the dialog. (Website/AGENTS.md Chunk 8 design notes; backend already shipped in
 * Chunk 8/13 — CandidateController/CandidateService). Reachable from a ticket's detail panel
 * (`ticket-detail.html`'s "Candidate" field, now a link). Gated at the route level by
 * Permission.ViewCandidates (app.routes.ts); the write actions here (tags/notes/resume/contact
 * update) additionally require EditCandidates server-side — a 403 there simply fails the
 * individual call via the toast service, since this page has no separate concept of a read-only
 * mode.
 *
 * Four tabs: details (contact info + resume), tags, notes, timeline. There is no full
 * edit-candidate form here — the only path that writes firstName/lastName/email/phone is the
 * confirm-before-apply resume-parsed-autofill prompt below, never an auto-apply.
 */
@Component({
  selector: 'app-candidate-profile',
  standalone: true,
  imports: [CandidateAvailabilityComponent, CandidateAssignmentsComponent, CandidateCredentialsComponent, PageHelpComponent, HintComponent, RouterLink, DatePipe, ButtonComponent, FileDropzoneComponent, ModalComponent, FormFieldComponent, SkeletonComponent, SkeletonListComponent],
  templateUrl: './candidate-profile.html',
  styleUrl: './candidate-profile.scss',
})
export class CandidateProfileComponent {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly candidateService = inject(CandidateService);
  private readonly toastService = inject(ToastService);
  private readonly confirmService = inject(ConfirmService);
  private readonly auth = inject(AuthService);

  private readonly candidateId = this.route.snapshot.paramMap.get('id')!;

  readonly tabs: { id: CandidateTab; label: string }[] = [
    { id: 'details', label: 'Details' },
    { id: 'tags', label: 'Tags' },
    { id: 'notes', label: 'Notes' },
    { id: 'timeline', label: 'Timeline' },
    { id: 'credentials', label: 'Documents' },
    { id: 'assignments', label: 'Assignments' },
    { id: 'availability', label: 'Availability' },
  ];
  readonly activeTab = signal<CandidateTab>('details');

  readonly candidate = signal<Candidate | null>(null);
  readonly modalTitle = computed(() => {
    const c = this.candidate();
    return c ? `${c.firstName} ${c.lastName}` : 'Candidate';
  });
  readonly loading = signal(true);
  /** Notes and timeline load separately from the candidate header. */
  readonly notesLoading = signal(true);
  readonly timelineLoading = signal(true);
  readonly notFound = signal(false);

  readonly notes = signal<CandidateNote[]>([]);
  readonly timeline = signal<CandidateTimelineEvent[]>([]);

  readonly newNoteBody = signal('');
  readonly addingNote = signal(false);

  readonly newTag = signal('');
  readonly addingTag = signal(false);

  readonly uploadingResume = signal(false);
  /** File currently shown in the resume dropzone; reset to null once its upload settles. */
  readonly resumeFile = signal<File | null>(null);
  readonly resumeUploadError = signal<string | null>(null);
  readonly parsedFieldsPrompt = signal<ParsedResumeFields | null>(null);
  readonly applyingParsedFields = signal(false);

  // --- Chunk 68a: Home location (city, state, ZIP; never a street address) ---
  /** Every state and DC by name, as the candidate list's filter offers them. */
  readonly stateOptions = [...US_TILE_GRID].sort((a, b) => a.name.localeCompare(b.name));
  readonly homeEditing = signal(false);
  readonly homeCity = signal('');
  readonly homeState = signal('');
  readonly homeZip = signal('');
  readonly savingHome = signal(false);
  /** The server's 422 message, shown inline in the form. */
  readonly homeError = signal<string | null>(null);

  canEditHome(): boolean {
    return this.auth.hasPermission(Permission.EditCandidates);
  }

  /** "Gresham, OR 97030"; empty when nothing is recorded. */
  homeText(c: Candidate): string {
    return [homeAreaText(c.homeCity, c.homeState), c.homePostalCode?.trim()].filter((p) => !!p).join(' ');
  }

  /** What the Home location block says about the map point. Only when a ZIP is recorded. */
  homeStatus(c: Candidate): string | null {
    if (!c.homePostalCode) return null;
    return c.hasHomePoint ? 'Location known' : 'ZIP not found: location unknown';
  }

  startEditHome(): void {
    const c = this.candidate();
    if (!c) return;
    this.homeCity.set(c.homeCity ?? '');
    this.homeState.set(c.homeState ?? '');
    this.homeZip.set(c.homePostalCode ?? '');
    this.homeError.set(null);
    this.homeEditing.set(true);
  }

  cancelEditHome(): void {
    this.homeEditing.set(false);
    this.homeError.set(null);
  }

  saveHome(): void {
    if (this.savingHome()) return;
    this.savingHome.set(true);
    this.homeError.set(null);
    this.candidateService
      .setHomeLocation(this.candidateId, {
        homeCity: this.homeCity().trim() || null,
        homeState: this.homeState() || null,
        homePostalCode: this.homeZip().trim() || null,
      })
      .subscribe({
        next: (updated) => {
          this.savingHome.set(false);
          this.candidate.set(updated);
          this.homeEditing.set(false);
          this.toastService.success('Home location saved.');
        },
        error: (err) => {
          this.savingHome.set(false);
          this.homeError.set(extractServerErrorMessage(err, "Couldn't save the home location. Please try again."));
        },
      });
  }

  /** The parsed home fields, for the resume prompt's row. */
  parsedHomeText(p: ParsedResumeFields): string {
    return [homeAreaText(p.homeCity, p.homeState), p.homePostalCode?.trim()].filter((x) => !!x).join(' ');
  }

  constructor() {
    this.candidateService.get(this.candidateId).subscribe({
      next: (candidate) => {
        this.candidate.set(candidate);
        this.loading.set(false);
      },
      error: () => {
        this.notFound.set(true);
        this.loading.set(false);
      },
    });

    // Notes/timeline are secondary — a failure to load either shouldn't block showing the
    // candidate header.
    this.candidateService
      .getNotes(this.candidateId)
      .pipe(catchError(() => of<CandidateNote[]>([])))
      .subscribe((notes) => {
        this.notes.set(notes);
        this.notesLoading.set(false);
      });

    this.candidateService
      .getTimeline(this.candidateId)
      .pipe(catchError(() => of<CandidateTimelineEvent[]>([])))
      .subscribe((events) => {
        this.timeline.set(events);
        this.timelineLoading.set(false);
      });
  }

  /** Count badge on a tab (0 hides it). */
  tabCount(tab: CandidateTab): number {
    switch (tab) {
      case 'tags':
        return this.candidate()?.tags.length ?? 0;
      case 'notes':
        return this.notes().length;
      default:
        return 0;
    }
  }

  close(): void {
    this.router.navigate(['/candidates']);
  }

  /** Notes come back oldest-first from the API; reverse for reverse-chronological display. */
  notesForDisplay(): CandidateNote[] {
    return [...this.notes()].reverse();
  }

  resumeLabel(): string {
    return this.candidate()?.resumeFileName || 'resume';
  }

  addNote(): void {
    const body = this.newNoteBody().trim();
    if (!body || this.addingNote()) {
      return;
    }

    this.addingNote.set(true);
    this.candidateService.addNote(this.candidateId, body).subscribe({
      next: (note) => {
        this.addingNote.set(false);
        this.newNoteBody.set('');
        // Prepend locally so the reverse-chronological list shows it first — no need to refetch.
        this.notes.set([...this.notes(), note]);
      },
      error: () => {
        this.addingNote.set(false);
        this.toastService.error("Couldn't add note. Please try again.");
      },
    });
  }

  addTag(): void {
    const tag = this.newTag().trim();
    if (!tag || this.addingTag()) {
      return;
    }

    this.addingTag.set(true);
    this.candidateService.addTag(this.candidateId, tag).subscribe({
      next: (updated) => {
        this.addingTag.set(false);
        this.newTag.set('');
        this.candidate.set(updated);
      },
      error: () => {
        this.addingTag.set(false);
        this.toastService.error("Couldn't add tag. Please try again.");
      },
    });
  }

  async removeTag(tag: string): Promise<void> {
    if (!(await this.confirmService.confirmDelete(`tag "${tag}"`))) {
      return;
    }
    this.candidateService.removeTag(this.candidateId, tag).subscribe({
      next: (updated) => this.candidate.set(updated),
      error: () => this.toastService.error("Couldn't remove tag. Please try again."),
    });
  }

  /** The dropzone already enforced the .pdf/.doc/.docx type; null means the file was removed. */
  onResumeFileSelected(file: File | null): void {
    this.resumeFile.set(file);
    if (!file) {
      return;
    }

    this.uploadingResume.set(true);
    this.resumeUploadError.set(null);
    this.candidateService.uploadResume(this.candidateId, file).subscribe({
      next: (result) => {
        this.uploadingResume.set(false);
        this.candidate.set(result.candidate);
        // Back to the empty dropzone (it also clears the native input, so the same file can be re-picked).
        this.resumeFile.set(null);

        const parsed = result.parsedFields;
        const hasAnyField = !!(parsed?.firstName || parsed?.lastName || parsed?.email || parsed?.phone || parsed?.homeCity || parsed?.homeState || parsed?.homePostalCode);
        this.parsedFieldsPrompt.set(hasAnyField ? parsed! : null);
      },
      error: () => {
        this.uploadingResume.set(false);
        this.resumeFile.set(null);
        this.resumeUploadError.set("Couldn't upload resume. Please try again.");
      },
    });
  }

  downloadResume(): void {
    const candidate = this.candidate();
    if (!candidate?.resumeUrl) {
      return;
    }

    this.candidateService.downloadResume(this.candidateId).subscribe({
      next: (blob) => {
        const url = URL.createObjectURL(blob);
        const anchor = document.createElement('a');
        anchor.href = url;
        anchor.download = candidate.resumeFileName || 'resume';
        anchor.click();
        URL.revokeObjectURL(url);
      },
      error: () => this.toastService.error("Couldn't download resume. Please try again."),
    });
  }

  /** Merges the parsed fields over the candidate's current contact info — only for fields the
   * parse actually returned, never nulling out a field the candidate already had — and sends a
   * full PUT (UpdateCandidateModel has no partial-update semantics). Never auto-applied; this is
   * only reachable by the user clicking "Use these details" on the confirm prompt. */
  applyParsedFields(): void {
    const candidate = this.candidate();
    const parsed = this.parsedFieldsPrompt();
    if (!candidate || !parsed) {
      return;
    }

    this.applyingParsedFields.set(true);
    const hasHome = !!(parsed.homeCity || parsed.homeState || parsed.homePostalCode);
    this.candidateService
      .update(this.candidateId, {
        firstName: parsed.firstName || candidate.firstName,
        lastName: parsed.lastName || candidate.lastName,
        email: parsed.email || candidate.email,
        phone: parsed.phone || candidate.phone,
        source: candidate.source,
        resumeUrl: candidate.resumeUrl,
      })
      .pipe(
        // Chunk 68a (D7): the home location has its own endpoint (a full PUT of the contact fields must not be able to clear it).
        // Parsed values win, the current ones fill the rest, so accepting never clears a field.
        switchMap((updated) =>
          hasHome
            ? this.candidateService.setHomeLocation(this.candidateId, {
                homeCity: parsed.homeCity || updated.homeCity,
                homeState: parsed.homeState || updated.homeState,
                homePostalCode: parsed.homePostalCode || updated.homePostalCode,
              })
            : of(updated),
        ),
      )
      .subscribe({
        next: (updated) => {
          this.applyingParsedFields.set(false);
          this.candidate.set(updated);
          this.parsedFieldsPrompt.set(null);
          this.toastService.success('Contact info updated from resume.');
        },
        error: (err) => {
          this.applyingParsedFields.set(false);
          this.toastService.error(extractServerErrorMessage(err, "Couldn't update contact info. Please try again."));
        },
      });
  }

  dismissParsedFields(): void {
    this.parsedFieldsPrompt.set(null);
  }

  timelineBadgeLabel(eventType: CandidateTimelineEvent['eventType']): string {
    switch (eventType) {
      case 'Created':
        return 'Created';
      case 'SourceChanged':
        return 'Source';
      case 'Applied':
        return 'Applied';
      case 'StageChanged':
        return 'Stage';
      default:
        return eventType;
    }
  }
}
