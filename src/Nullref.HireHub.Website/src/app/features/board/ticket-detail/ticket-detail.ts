import { DatePipe, NgTemplateOutlet } from '@angular/common';
import {
  Component,
  ElementRef,
  EventEmitter,
  Input,
  OnChanges,
  Output,
  computed,
  effect,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { catchError, of } from 'rxjs';
import { SkeletonListComponent } from '../../../shared/components/skeleton/skeleton-list';
import { TicketMessagesComponent } from '../ticket-messages/ticket-messages';
import { ButtonComponent } from '../../../shared/components/button/button';
import { IconComponent, IconName } from '../../../shared/components/icon/icon';
import { FormFieldComponent } from '../../../shared/components/form-field/form-field';
import { KanbanCardTicket } from '../../../shared/components/kanban-card/kanban-card';
import { SlaClock, slaClock } from '../../../shared/components/kanban-card/sla-clock';
import { OutcomeReasonPromptComponent } from '../../../shared/components/outcome-reason-prompt/outcome-reason-prompt';
import { Candidate } from '../../../shared/models/candidate';
import { CustomField } from '../../../shared/models/custom-field';
import { EmailTemplate } from '../../../shared/models/email-template';
import { Pipeline, PipelineStage, StageMilestone } from '../../../shared/models/pipeline';
import { AvailableTransition } from '../../../shared/models/workflow';
import { CredentialReadinessReasonConstants } from '../../../api/models/credential-readiness-reason-constants';
import { CredentialRequirementSourceConstants } from '../../../api/models/credential-requirement-source-constants';
import { TicketCredentialChecklistModel } from '../../../api/models/ticket-credential-checklist-model';
import { AssignmentPanelComponent } from '../../assignments/assignment-panel';
import { SubmitToClientDialogComponent } from '../../submittals/submit-to-client-dialog';
import { SubmittalPanelComponent } from '../../submittals/submittal-panel';
import { SubmittalDetailsModel } from '../../../api/models/submittal-details-model';
import { PipelineService } from '../../../shared/services/pipeline.service';
import { EmailTemplateService } from '../../../shared/services/email-template.service';
import { TicketLookupService, LookupOption } from '../../../shared/services/ticket-lookup.service';
import { extractServerErrorMessage } from '../../../shared/utils/http-error';
import { DEFAULT_END_TIME, DEFAULT_START_TIME, ScheduleRequest, dateTimeValue } from '../../../shared/utils/schedule-request';
import {
  SendTicketEmailPayload,
  Ticket,
  TicketEmail,
  TicketStageTransition,
} from '../../../shared/models/ticket';
import { InterviewPanel, SaveInterviewPanelPayload } from '../../../shared/models/interview-panel';
import {
  InterviewSlotOffer,
  SaveInterviewSlotOfferPayload,
} from '../../../shared/models/interview-slot-offer';
import { JobRoleActor } from '../../../shared/models/job-role-actor';
import {
  Offer,
  OfferLetterTemplateOption,
  SaveOfferPayload,
} from '../../../shared/models/offer';
import { JobRoleActorService } from '../../../shared/services/job-role-actor.service';
import { JobRoleConstants } from '../../../api/models/job-role-constants';
import { InterviewPanelStatusConstants } from '../../../api/models/interview-panel-status-constants';
import { InterviewSlotOfferStatusConstants } from '../../../api/models/interview-slot-offer-status-constants';
import { OfferStatusConstants } from '../../../api/models/offer-status-constants';
import { StageKindConstants } from '../../../api/models/stage-kind-constants';
import { CandidateService } from '../../candidates/candidate.service';
import { CareersService } from '../../careers/careers.service';
import { CustomFieldService } from '../../admin/custom-fields/custom-field.service';
import { TicketService } from '../ticket.service';
import { TicketDistanceModel } from '../../../api/models/ticket-distance-model';
import { localChipText, localChipTitle, ticketDistanceLine } from '../../../shared/utils/home-distance';
import { ToastService } from '../../../shared/notifications/toast.service';
import { AuthService } from '../../../core/auth/auth.service';
import { Permission } from '../../../core/auth/auth.models';
import { HintComponent } from '../../../shared/components/hint/hint';
import { PageHelpComponent } from '../../../shared/components/page-help/page-help';

/** A "Move to stage" click targeting a Rejected/Withdrawn stage, held here until the
 * outcome-reason prompt is confirmed or cancelled — mirrors board.ts's own PendingStageMove for
 * the drag-and-drop path. */
interface PendingStageMove {
  targetStageId: string;
  stageKind: StageKindConstants.Rejected | StageKindConstants.Withdrawn;
}

/** {{token}} → substituted value, matching the fixed four-token allow-list
 * (EmailTemplateTokens.Allowed server-side, TIER0-CHUNK9-SPEC.md §0 Decision 5). Whitespace
 * inside the braces is tolerated, matching the server's own token regex. */
const TOKEN_PATTERN = /\{\{\s*([a-zA-Z0-9_.]+)\s*\}\}/g;

/**
 * Ticket detail panel opened from a kanban card. Candidate/role/stage are read-only here
 * (Candidate/Job are foreign keys resolved for display only; the stage changes only through the
 * dedicated drag-and-drop PATCH .../stage endpoint, which is the one path that writes history)
 * — Title, assignee, and custom field values are the editable fields, saved together through
 * `TicketService.update` (PUT /tickets/{id}).
 *
 * The panel also shows the ticket's stage history, read from the append-only transition log,
 * and — TIER0-CHUNK9-SPEC.md §8 — lets a caller send a candidate-facing email from a template
 * or ad hoc, with a live client-side preview of the token substitution, and shows the log of
 * emails already sent from this ticket.
 */
export type TicketDetailTab = 'details' | 'stage' | 'emails' | 'messages' | 'interviews' | 'offer';

@Component({
  selector: 'app-ticket-detail',
  standalone: true,
  imports: [PageHelpComponent, 
    HintComponent,
    ReactiveFormsModule,
    DatePipe,
    NgTemplateOutlet,
    IconComponent,
    RouterLink,
    ButtonComponent,
    FormFieldComponent,
    OutcomeReasonPromptComponent,
    SkeletonListComponent,
    TicketMessagesComponent,
    AssignmentPanelComponent,
    SubmittalPanelComponent,
    SubmitToClientDialogComponent,
  ],
  templateUrl: './ticket-detail.html',
  styleUrl: './ticket-detail.scss',
})
export class TicketDetailComponent implements OnChanges {
  @Input({ required: true }) ticket!: KanbanCardTicket;
  /** Set by board.ts only for the one panel auto-opened from a /tickets/:ticketId deep link
   * (TIER0-CHUNK18-SPEC.md's SLA digest email) -- false/absent for every normal card-click open,
   * where nothing should scroll. When true, the panel scrolls itself to "Stage history" once that
   * section renders, so "advance them or reject them" (the digest's own instruction) is one click
   * away. */
  @Input() scrollToHistory = false;
  /** Chunk 61: set when the ticket was opened from a Calendar drop. The panel opens on the Interviews section with the direct-booking form (panel) or the self-scheduling offer builder (offer) already open and the day filled in
   * (09:00 to 10:00 local; the scheduler adjusts it). Only read when a different ticket is opened, so a refresh after a save never reopens the form. */
  @Input() scheduleRequest: ScheduleRequest | null = null;
  @Output() closed = new EventEmitter<void>();
  @Output() saved = new EventEmitter<Ticket>();

  /** Template-ref query for the "Stage history" heading (ticket-detail.html) -- undefined until
   * `@if (history().length > 0)` renders it, which is exactly the signal this needs: the effect
   * below fires once that element actually exists. */
  /** Sections of the slide-out, shown as a vertical stack of collapsible headers (one open at a
   * time). Every panel stays in the DOM (toggled with [hidden]) so unsaved edits and in-flight
   * loaded state survive collapsing and re-opening a section. */
  private readonly allTabs: { id: TicketDetailTab; label: string; icon: IconName }[] = [
    { id: 'details', label: 'Details', icon: 'id-card' },
    { id: 'stage', label: 'Stage', icon: 'stages' },
    { id: 'emails', label: 'Emails', icon: 'mail' },
    { id: 'messages', label: 'Messages', icon: 'message-square' },
    { id: 'interviews', label: 'Interviews', icon: 'calendar' },
    { id: 'offer', label: 'Offer', icon: 'briefcase' },
  ];
  /** Messages is only offered to callers who may read conversations (ViewCandidates). */
  get tabs(): { id: TicketDetailTab; label: string; icon: IconName }[] {
    return this.auth.hasPermission(Permission.ViewCandidates)
      ? this.allTabs
      : this.allTabs.filter((t) => t.id !== 'messages');
  }
  tabMeta(id: TicketDetailTab): { id: TicketDetailTab; label: string; icon: IconName } {
    return this.allTabs.find((t) => t.id === id)!;
  }
  /** The one expanded section, or null when every section is collapsed. */
  readonly activeTab = signal<TicketDetailTab | null>('details');
  /** The Messages panel is created the first time its section is opened (it fetches on creation)
   * and then stays in the DOM like every other panel, so a half-written first message survives. */
  readonly messagesOpened = signal(false);

  /** Count badge on a section header (0 hides it). */
  tabCount(tab: TicketDetailTab): number {
    switch (tab) {
      case 'stage':
        return this.history().length;
      case 'emails':
        return this.emails().length;
      case 'interviews':
        return this.interviewPanels().length + this.interviewSlotOffers().length;
      case 'offer':
        return this.jobOffers().length;
      default:
        return 0;
    }
  }

  /** Opens a section (collapsing the previous one). */
  selectTab(tab: TicketDetailTab, focus = false): void {
    this.activeTab.set(tab);
    if (tab === 'messages') {
      this.messagesOpened.set(true);
    }
    if (focus) {
      queueMicrotask(() => document.getElementById('ticket-tab-' + tab)?.focus());
    }
  }

  /** Header click: opens a collapsed section, collapses the open one. */
  toggleTab(tab: TicketDetailTab): void {
    if (this.activeTab() === tab) {
      this.activeTab.set(null);
    } else {
      this.selectTab(tab);
    }
  }

  /** Up/Down/Home/End move focus between section headers (WAI-ARIA accordion pattern); Enter and
   * Space toggle natively because the header is a button. */
  onTabKeydown(event: KeyboardEvent): void {
    const ids = this.tabs.map((t) => t.id);
    const i = ids.indexOf((event.currentTarget as HTMLElement).id.replace('ticket-tab-', '') as TicketDetailTab);
    let next: number;
    switch (event.key) {
      case 'ArrowDown':
        next = (i + 1) % ids.length;
        break;
      case 'ArrowUp':
        next = (i - 1 + ids.length) % ids.length;
        break;
      case 'Home':
        next = 0;
        break;
      case 'End':
        next = ids.length - 1;
        break;
      default:
        return;
    }
    event.preventDefault();
    document.getElementById('ticket-tab-' + ids[next])?.focus();
  }

  private readonly historyHeading = viewChild<ElementRef<HTMLElement>>('historyHeading');

  private readonly fb = inject(FormBuilder);
  private readonly customFieldService = inject(CustomFieldService);
  private readonly ticketService = inject(TicketService);
  private readonly toastService = inject(ToastService);
  private readonly lookup = inject(TicketLookupService);
  private readonly pipelineService = inject(PipelineService);
  private readonly candidateService = inject(CandidateService);
  private readonly emailTemplateService = inject(EmailTemplateService);
  /** The public company endpoint, not GET /company: that one needs ManageCompanySettings, so it 403s for recruiters and managers. */
  private readonly careersService = inject(CareersService);
  private readonly jobRoleActorService = inject(JobRoleActorService);
  private readonly authService = inject(AuthService);
  /** Public (not `private`) -- the template reads `auth.hasPermission(...)` directly for the
   * Offer section's permission-gated actions, the same pattern job-scorecard.ts's own
   * `readonly auth = inject(AuthService)` establishes elsewhere in this app. Aliases the same
   * instance as authService above rather than injecting twice. */
  readonly auth = this.authService;
  readonly Permission = Permission;

  /** Permission gates for this panel's actions, mirroring what each endpoint requires
   * (TicketController): Update / SendEmail / interview panels / slot offers need EditCandidates;
   * MoveStage needs MoveTicketStage; the kit builder route needs ManageJobs. Methods rather than
   * `computed`s so they always read the live user. Read-only information stays visible. */
  canEditCandidates(): boolean {
    return this.auth.hasPermission(Permission.EditCandidates);
  }

  canMoveStage(): boolean {
    return this.auth.hasPermission(Permission.MoveTicketStage);
  }

  canBuildKit(): boolean {
    return this.auth.hasPermission(Permission.ManageJobs);
  }

  readonly customFields = signal<CustomField[]>([]);
  readonly saving = signal(false);

  // Per-section loading flags: the drawer opens instantly with the ticket it was handed, while
  // each async section shows a skeleton until its own request settles (success or error).
  readonly historyLoading = signal(true);
  readonly transitionsLoading = signal(true);

  /** Chunk 53a: "Credentials for this job". Null while loading, when the job requires nothing the viewer can see, or when the call fails
   * (the section simply does not render, since the checklist is a convenience on top of the stage list). */
  /** Chunk 68a: "Lives in Gresham, OR · about 12 mi from the facility". Null until loaded, without ViewCandidates, or when the call fails (the line just is not shown). */
  readonly distanceLine = signal<string | null>(null);
  /** Chunk 68c: the Local chip (same wording in the header and above the offer), only while the server says the candidate is local. */
  readonly localChip = signal<{ text: string; title: string } | null>(null);
  readonly credentialChecklist = signal<TicketCredentialChecklistModel | null>(null);
  /** Chunk 57c: where a requirement comes from, said only when it is not the job's own list ("from the client": chase the client's item, not the job's). */
  readonly requirementSourceText: Record<CredentialRequirementSourceConstants, string | null> = {
    [CredentialRequirementSourceConstants.Job]: null,
    [CredentialRequirementSourceConstants.Client]: 'from the client',
    [CredentialRequirementSourceConstants.Facility]: 'from the facility',
  };
  readonly readinessReasonText: Record<CredentialReadinessReasonConstants, string> = {
    [CredentialReadinessReasonConstants.Missing]: 'Missing',
    [CredentialReadinessReasonConstants.Expired]: 'Expired',
    [CredentialReadinessReasonConstants.Unverified]: 'Not verified yet',
    [CredentialReadinessReasonConstants.ExpiresBeforeEnd]: 'Expires before the job ends',
  };
  readonly candidateLoading = signal(true);
  readonly emailsLoading = signal(true);
  readonly panelsLoading = signal(true);
  readonly slotOffersLoading = signal(true);
  readonly offersLoading = signal(true);
  readonly stages = signal<PipelineStage[]>([]);
  readonly history = signal<TicketStageTransition[]>([]);

  // --- Move to stage (TIER0-CHUNK16-SPEC.md §7/§8 — board move affordance, Part B) ---
  /** Every stage GetAvailableTransitions returns, current stage excluded — never filtered down;
   * a blocked entry stays in the list (isAvailable: false, disabledReasons populated) rather
   * than being hidden, matching the backend's own "never let a reachable stage disappear
   * silently" contract. */
  readonly availableTransitions = signal<AvailableTransition[]>([]);

  /** Stages blocked by a pipeline rule; their reasons render once, under the button row. */
  readonly blockedTransitions = computed(() =>
    this.availableTransitions().filter((t) => !t.isAvailable && t.disabledReasons.length > 0),
  );
  /** The stage id currently being moved to, or null. Disables every "Move to stage" button
   * while a move is in flight, the same single-flight-per-panel pattern schedulingPanel()/
   * cancellingPanelId() already use elsewhere in this component. */
  readonly movingToStageId = signal<string | null>(null);
  /** Set when a "Move to stage" click targets a Rejected/Withdrawn stage — held until the
   * outcome-reason prompt (reused from board.ts's own drag-and-drop path) is confirmed or
   * cancelled. */
  readonly pendingStageMove = signal<PendingStageMove | null>(null);

  /** Chunk 58a: the Submitted-to-client stage a "Move to stage" click is waiting on: the move is held until the dialog says who the candidate goes to. */
  readonly pendingSubmittalStageId = signal<string | null>(null);

  // --- Send email (TIER0-CHUNK9-SPEC.md §8) ---
  readonly emails = signal<TicketEmail[]>([]);
  /** oldest-first from the API; reversed for display so the most recent send reads first,
   * matching how a log/inbox is usually read. */
  readonly emailsForDisplay = computed(() => [...this.emails()].slice().reverse());
  private readonly candidate = signal<Candidate | null>(null);
  /** undefined while the candidate hasn't loaded yet, null/empty once loaded with no email on
   * file — either state disables sending, but only the latter shows the explanatory message. */
  readonly candidateEmail = computed<string | null | undefined>(() => this.candidate()?.email);
  readonly emailTemplates = signal<EmailTemplate[]>([]);
  private readonly companyName = signal('');
  readonly sendingEmail = signal(false);
  /** '' = ad hoc; otherwise an EmailTemplate id. */
  readonly selectedTemplateId = signal('');
  readonly adHocSubject = signal('');
  readonly adHocBody = signal('');

  // --- Interview panels (TIER0-CHUNK10-SPEC.md §0 Decision 9 — direct-schedule path; the
  // self-scheduling-offer builder is the separate "Interview slot offers" section below) ---
  readonly interviewPanels = signal<InterviewPanel[]>([]);
  private readonly jobRoleActors = signal<JobRoleActor[]>([]);
  /** Interviewer/HiringManager actors on this ticket's job only — the same allow-list the
   * server enforces on ParticipantUserIds, filtered client-side too as a primary-UX narrowing
   * (the server's own check is the real backstop). Empty (rather than an error state) when the
   * GET /jobs/{jobId}/actors fetch fails — a plain EditCandidates-holding scheduler may lack the
   * ManageJobs permission that endpoint requires; see JobRoleActorService's own doc comment. */
  readonly eligibleParticipants = computed<{ id: string; name: string }[]>(() =>
    this.jobRoleActors()
      .filter(
        (a) =>
          a.jobRole === JobRoleConstants.Interviewer || a.jobRole === JobRoleConstants.HiringManager,
      )
      // A user holding two eligible roles on the job (e.g. HiringManager + Interviewer) appears once.
      .filter((a, index, all) => all.findIndex((other) => other.userId === a.userId) === index)
      .map((a) => ({ id: a.userId, name: this.lookup.userName(a.userId) ?? a.userId })),
  );
  readonly panelStatuses = InterviewPanelStatusConstants;
  readonly showPanelForm = signal(false);
  readonly schedulingPanel = signal(false);
  readonly cancellingPanelId = signal<string | null>(null);
  readonly panelStart = signal('');
  readonly panelEnd = signal('');
  readonly panelLocation = signal('');
  readonly panelNotes = signal('');
  readonly panelParticipantIds = signal<string[]>([]);
  /** Set while the panel form is open for a reschedule (PUT) rather than a create (POST) — the
   * id of the InterviewPanel being edited, or null when the form is in create mode. */
  readonly editingPanelId = signal<string | null>(null);

  // --- Interview slot offers (self-scheduling builder, TIER0-CHUNK10-SPEC.md §0 Decision 9) ---
  readonly interviewSlotOffers = signal<InterviewSlotOffer[]>([]);
  readonly offerStatuses = InterviewSlotOfferStatusConstants;
  readonly showOfferForm = signal(false);
  readonly creatingOffer = signal(false);
  readonly cancellingOfferId = signal<string | null>(null);
  readonly offerExpiresAt = signal('');
  readonly offerParticipantIds = signal<string[]>([]);
  readonly offerOptions = signal<{ start: string; end: string }[]>([{ start: '', end: '' }]);

  // --- Offer (staff compensation-offer workflow, TIER0-CHUNK11B-SPEC.md §7 -- ExtendOffer
  // gates the lifecycle up to candidate response; ApproveOffer gates only approve/reject,
  // Decision 5/11's separation of duties). Named/prefixed "jobOffer" throughout (fields,
  // methods, and this-section's SCSS classes) to avoid colliding with the self-scheduling
  // "Interview slot offers" section's own offer*/InterviewSlotOffer-typed members above. ---
  readonly jobOffers = signal<Offer[]>([]);
  readonly jobOfferStatuses = OfferStatusConstants;
  readonly offerLetterTemplateOptions = signal<OfferLetterTemplateOption[]>([]);

  /** The one Draft/PendingApproval/Approved/Extended offer on this ticket, if any -- a ticket
   * has at most one "live" offer at a time (server-enforced), so the first match is the only
   * possible match. */
  readonly liveJobOffer = computed<Offer | null>(() => {
    const liveStatuses: OfferStatusConstants[] = [
      OfferStatusConstants.Draft,
      OfferStatusConstants.PendingApproval,
      OfferStatusConstants.Approved,
      OfferStatusConstants.Extended,
    ];
    return this.jobOffers().find((o) => liveStatuses.includes(o.status)) ?? null;
  });

  /** The offer shown prominently at the top of this section -- the live offer when one
   * exists, otherwise the most recent offer overall (jobOffers() is already newest-first from
   * the server), which -- since a new offer can only be created while none is live -- can only
   * be a terminal one (Rejected/Rescinded/Declined/Accepted) at that point. null only when the
   * ticket has no offers at all yet. */
  readonly primaryJobOffer = computed<Offer | null>(
    () => this.liveJobOffer() ?? this.jobOffers()[0] ?? null,
  );

  /** Every offer on this ticket other than the one shown prominently above, listed as a
   * compact history below it. */
  readonly historicalJobOffers = computed<Offer[]>(() => {
    const primaryId = this.primaryJobOffer()?.id;
    return this.jobOffers().filter((o) => o.id !== primaryId);
  });

  readonly showJobOfferForm = signal(false);
  readonly savingJobOffer = signal(false);
  readonly jobOfferCompensationAmount = signal<number | null>(null);
  readonly jobOfferCompensationCurrency = signal('USD');
  readonly jobOfferStartDate = signal('');
  readonly jobOfferTemplateId = signal('');

  readonly submittingJobOfferId = signal<string | null>(null);
  readonly approvingJobOfferId = signal<string | null>(null);
  readonly extendingJobOfferId = signal<string | null>(null);

  /** Set while the reject-reason inline prompt is open for that offer id, or null. Reject and
   * Rescind (below) both require a free-text reason server-side (RejectOfferModel.
   * rejectionReason / RescindOfferModel.rescindedReason) -- a small inline textarea +
   * confirm/cancel toggle, same UX weight as this component's other inline forms, never a
   * browser confirm()/prompt(). */
  readonly rejectingJobOfferId = signal<string | null>(null);
  readonly rejectReasonInput = signal('');
  readonly rejectingJobOfferInFlight = signal(false);

  readonly rescindingJobOfferId = signal<string | null>(null);
  readonly rescindReasonInput = signal('');
  readonly rescindingJobOfferInFlight = signal(false);

  readonly previewSubject = computed(() => {
    const templateId = this.selectedTemplateId();
    if (templateId) {
      const template = this.emailTemplates().find((t) => t.id === templateId);
      return template ? this.substituteTokens(template.subject) : '';
    }
    return this.substituteTokens(this.adHocSubject());
  });

  readonly previewBody = computed(() => {
    const templateId = this.selectedTemplateId();
    if (templateId) {
      const template = this.emailTemplates().find((t) => t.id === templateId);
      return template ? this.substituteTokens(template.body) : '';
    }
    return this.substituteTokens(this.adHocBody());
  });

  readonly canSendEmail = computed(() => {
    if (this.sendingEmail()) return false;
    if (!this.candidateEmail()) return false;
    if (this.selectedTemplateId()) return true;
    return this.adHocSubject().trim().length > 0 && this.adHocBody().trim().length > 0;
  });

  readonly form = this.fb.nonNullable.group({
    title: [''],
    assignedToUserId: [''],
    customFieldValues: this.fb.group({}),
  });

  constructor() {
    this.customFieldService
      .list()
      .pipe(catchError(() => of<CustomField[]>([])))
      .subscribe((fields) => {
        this.customFields.set(fields);
        this.buildCustomFieldControls();
      });

    this.emailTemplateService
      .list()
      .pipe(catchError(() => of<EmailTemplate[]>([])))
      .subscribe((templates) => this.emailTemplates.set(templates));

    const tenantSlug = this.authService.currentUser()?.tenantSlug;
    if (tenantSlug) {
      this.careersService
        .getCompany(tenantSlug)
        .pipe(catchError(() => of(null)))
        .subscribe((company) => this.companyName.set(company?.name ?? ''));
    }

    // Deep-link scroll (TIER0-CHUNK18-SPEC.md): fires once historyHeading() stops being
    // undefined, i.e. once the "Stage history" section actually renders. A plain if (rather than
    // scrollToHistory as its own reactive read) is deliberate -- scrollToHistory is a one-shot
    // @Input, not a signal, and this component is recreated per ticket open (board.html's @if), so
    // reading its current value the one time this effect runs is exactly what's wanted; it never
    // needs to re-run on a later scrollToHistory change.
    effect(() => {
      const heading = this.historyHeading();
      if (!heading || !this.scrollToHistory) return;
      try {
        heading.nativeElement.scrollIntoView({ block: 'nearest' });
      } catch {
        // Best-effort only -- scrollIntoView isn't guaranteed available in every environment.
      }
    });
  }

  /** The tenant's own label for the ticket's current stage. Falls back rather than showing a
   * raw guid when the stage belongs to another pipeline. */
  stageName(): string {
    return this.stages().find((s) => s.id === this.ticket.currentStageId)?.name ?? 'Unmapped';
  }

  /** Chunk 60a: the stage clock ("Due in 6h", "Late 2d"), from the board's card signals. Null when the stage has no target, is on hold or closed, or the signals did not load. */
  stageClock(): SlaClock | null {
    return slaClock(this.ticket.signals?.dueAt);
  }

  /** Chunk 60a: the reply clock of the newest submittal while the client has not answered. */
  replyClock(): SlaClock | null {
    return slaClock(this.ticket.signals?.latestSubmittal?.dueAt, new Date(), 'reply');
  }

  /** GetAvailableTransitions() for the currently-open ticket, called from ngOnChanges (a new
   * ticket opened) and again after a successful move (the current stage just changed, so the
   * available set changes too) — factored out so both call sites share one implementation. */
  private loadCredentialChecklist(): void {
    this.ticketService
      .getCredentialReadiness(this.ticket.id)
      .pipe(catchError(() => of<TicketCredentialChecklistModel | null>(null)))
      .subscribe((checklist) => this.credentialChecklist.set(checklist && checklist.items.length > 0 ? checklist : null));
  }

  private loadDistanceLine(): void {
    if (!this.auth.hasPermission(Permission.ViewCandidates)) {
      this.distanceLine.set(null);
      this.localChip.set(null);
      return;
    }
    const ticketId = this.ticket.id;
    this.ticketService
      .distance(ticketId)
      .pipe(catchError(() => of<TicketDistanceModel | null>(null)))
      .subscribe((d) => {
        if (this.ticket.id !== ticketId) return;
        this.distanceLine.set(d ? ticketDistanceLine(d) || null : null);
        const text = localChipText(d);
        this.localChip.set(text ? { text, title: localChipTitle(d) } : null);
      });
  }

  private loadAvailableTransitions(): void {
    this.ticketService
      .getAvailableTransitions(this.ticket.id)
      .pipe(catchError(() => of<AvailableTransition[]>([])))
      .subscribe((transitions) => {
        this.availableTransitions.set(transitions);
        this.transitionsLoading.set(false);
      });
  }

  /** "Move to stage" click on an available row. A Rejected/Withdrawn target needs an outcome
   * reason first (same rule board.ts's onTicketDropped already applies to a drag), so the move
   * is held in pendingStageMove until the prompt confirms; every other target moves immediately. */
  moveToStage(transition: AvailableTransition): void {
    if (!this.canMoveStage() || !transition.isAvailable || this.movingToStageId() !== null) return;

    const kind = this.stages().find((s) => s.id === transition.stageId)?.kind;
    if (kind === StageKindConstants.Rejected || kind === StageKindConstants.Withdrawn) {
      this.pendingStageMove.set({ targetStageId: transition.stageId, stageKind: kind });
      return;
    }

    if (this.stages().find((s) => s.id === transition.stageId)?.milestone === StageMilestone.ClientSubmitted) {
      this.pendingSubmittalStageId.set(transition.stageId);
      return;
    }

    this.performStageMove(transition.stageId, undefined);
  }

  /** True while the card sits in a Submitted-to-client stage: the Submittals section then shows (and offers to record one) even with none yet. */
  inSubmittedStage(): boolean {
    return this.stages().find((s) => s.id === this.ticket.currentStageId)?.milestone === StageMilestone.ClientSubmitted;
  }

  /** The submit dialog's (confirmed) handler: performs the deferred move with the details. */
  confirmPendingSubmittal(details: SubmittalDetailsModel): void {
    const stageId = this.pendingSubmittalStageId();
    if (!stageId) return;
    this.pendingSubmittalStageId.set(null);
    this.performStageMove(stageId, undefined, details);
  }

  cancelPendingSubmittal(): void {
    this.pendingSubmittalStageId.set(null);
  }

  /** The outcome-reason prompt's (confirmed) handler for the move-to-stage affordance.
   * outcomeReasonId is undefined for a Withdrawn move with no reason picked. */
  confirmPendingStageMove(outcomeReasonId: string | undefined): void {
    const pending = this.pendingStageMove();
    if (!pending) return;
    this.pendingStageMove.set(null);
    this.performStageMove(pending.targetStageId, outcomeReasonId);
  }

  /** The outcome-reason prompt's (cancelled) handler — nothing was moved yet, so there is
   * nothing to revert. */
  cancelPendingStageMove(): void {
    this.pendingStageMove.set(null);
  }

  private performStageMove(targetStageId: string, outcomeReasonId: string | undefined, submittal?: SubmittalDetailsModel): void {
    this.movingToStageId.set(targetStageId);
    const move$ = submittal
      ? this.ticketService.moveStage(this.ticket.id, targetStageId, undefined, outcomeReasonId, submittal)
      : this.ticketService.moveStage(this.ticket.id, targetStageId, undefined, outcomeReasonId);
    move$.subscribe({
      next: (updated) => {
        this.movingToStageId.set(null);
        this.toastService.success('Ticket moved.');
        this.saved.emit(updated);
        // The current stage just changed — refetch so the list reflects the new available set.
        this.loadAvailableTransitions();
      },
      error: (err) => {
        this.movingToStageId.set(null);
        this.toastService.error(extractServerErrorMessage(err, "Couldn't move ticket. Please try again."));
      },
    });
  }

  /** Id of the ticket the panel is currently showing, to tell "a different ticket was opened"
   * from "the same ticket was refreshed after a save / stage move". */
  private shownTicketId: string | null = null;

  ngOnChanges(): void {
    if (this.shownTicketId === this.ticket.id) {
      // Same ticket, new data (after saving or moving stage): keep the panel exactly as the user
      // left it -- same tab, compose box, dialogs -- and only refresh what the change affects.
      if (this.form.pristine) {
        this.form.patchValue({
          title: this.ticket.title,
          assignedToUserId: this.ticket.assignedToUserId ?? '',
        });
        this.buildCustomFieldControls();
      }
      this.ticketService
        .history(this.ticket.id)
        .pipe(catchError(() => of<TicketStageTransition[]>([])))
        .subscribe((rows) => this.history.set(rows));
      this.loadCredentialChecklist();
      return;
    }
    this.shownTicketId = this.ticket.id;

    // A newly-opened ticket starts on the first tab; the history deep link opens Stage instead.
    this.activeTab.set(this.scrollToHistory ? 'stage' : 'details');
    this.messagesOpened.set(false);
    this.form.patchValue({
      title: this.ticket.title,
      assignedToUserId: this.ticket.assignedToUserId ?? '',
    });
    this.buildCustomFieldControls();

    // Resolve this ticket's own job's pipeline — never the default pipeline, and never
    // whatever tab happens to be selected on the board underneath this panel, since a ticket
    // always belongs to exactly one job/pipeline (see TicketLookupService.jobPipelineId).
    const pipelineId = this.lookup.jobPipelineId(this.ticket.jobId);
    this.pipelineService
      .list()
      .pipe(catchError(() => of<Pipeline[]>([])))
      .subscribe((pipelines) => {
        const pipeline = pipelines.find((p) => p.id === pipelineId);
        this.stages.set([...(pipeline?.stages ?? [])].sort((a, b) => a.ordinal - b.ordinal));
      });

    this.historyLoading.set(true);
    this.ticketService
      .history(this.ticket.id)
      .pipe(catchError(() => of<TicketStageTransition[]>([])))
      .subscribe((rows) => {
        this.history.set(rows);
        this.historyLoading.set(false);
      });

    // Reset the move-to-stage state for the newly-opened ticket before re-fetching.
    this.movingToStageId.set(null);
    this.pendingStageMove.set(null);
    this.pendingSubmittalStageId.set(null);
    this.transitionsLoading.set(true);
    this.loadAvailableTransitions();
    this.credentialChecklist.set(null);
    this.loadCredentialChecklist();
    this.distanceLine.set(null);
    this.localChip.set(null);
    this.loadDistanceLine();

    // Reset the compose box and candidate/email log state for the newly-opened ticket.
    this.candidate.set(null);
    this.emails.set([]);
    this.selectedTemplateId.set('');
    this.adHocSubject.set('');
    this.adHocBody.set('');

    // Reset interview-panel section state for the newly-opened ticket.
    this.interviewPanels.set([]);
    this.jobRoleActors.set([]);
    this.showPanelForm.set(false);
    this.resetPanelForm();

    // Reset interview-slot-offer section state for the newly-opened ticket.
    this.interviewSlotOffers.set([]);
    this.showOfferForm.set(false);
    this.resetOfferForm();

    // Reset Offer section state for the newly-opened ticket.
    this.jobOffers.set([]);
    this.offerLetterTemplateOptions.set([]);
    this.showJobOfferForm.set(false);
    this.resetJobOfferForm();
    this.rejectingJobOfferId.set(null);
    this.rejectReasonInput.set('');
    this.rescindingJobOfferId.set(null);
    this.rescindReasonInput.set('');

    this.candidateLoading.set(true);
    this.emailsLoading.set(true);
    this.panelsLoading.set(true);
    this.slotOffersLoading.set(true);
    this.offersLoading.set(true);

    this.candidateService
      .get(this.ticket.candidateId)
      .pipe(catchError(() => of(null)))
      .subscribe((candidate) => {
        this.candidate.set(candidate);
        this.candidateLoading.set(false);
      });

    this.ticketService
      .getEmails(this.ticket.id)
      .pipe(catchError(() => of<TicketEmail[]>([])))
      .subscribe((emails) => {
        this.emails.set(emails);
        this.emailsLoading.set(false);
      });

    this.ticketService
      .getInterviewPanels(this.ticket.id)
      .pipe(catchError(() => of<InterviewPanel[]>([])))
      .subscribe((panels) => {
        this.interviewPanels.set(panels);
        this.panelsLoading.set(false);
      });

    this.ticketService
      .getInterviewSlotOffers(this.ticket.id)
      .pipe(catchError(() => of<InterviewSlotOffer[]>([])))
      .subscribe((offers) => {
        this.interviewSlotOffers.set(offers);
        this.slotOffersLoading.set(false);
      });

    this.ticketService
      .getOffers(this.ticket.id)
      .pipe(catchError(() => of<Offer[]>([])))
      .subscribe((offers) => {
        this.jobOffers.set(offers);
        this.offersLoading.set(false);
        // Pre-fill the editable form the moment a Draft live offer loads, so "Draft: editable
        // form, pre-filled" (this section's own contract) is true on first render, not only
        // after some later interaction.
        const live = this.liveJobOffer();
        if (live && live.status === OfferStatusConstants.Draft) {
          this.populateJobOfferForm(live);
        }
      });

    // GET /offer-letter-templates is ExtendOffer-gated server-side -- only fetch the picker
    // options when the caller actually holds that permission, matching how eligibleParticipants
    // above degrades to empty for a caller who can't reach a permission-gated lookup.
    if (this.auth.hasPermission(Permission.ExtendOffer)) {
      this.ticketService
        .getOfferLetterTemplateOptions()
        .pipe(catchError(() => of<OfferLetterTemplateOption[]>([])))
        .subscribe((options) => this.offerLetterTemplateOptions.set(options));
    }

    // Best-effort: GET /jobs/{jobId}/actors is ManageJobs-gated (see JobRoleActorService's own
    // doc comment) — a plain EditCandidates-holding scheduler may not reach it, in which case
    // the participant picker degrades to empty rather than blocking the rest of the panel.
    this.jobRoleActorService
      .list(this.ticket.jobId)
      .pipe(catchError(() => of<JobRoleActor[]>([])))
      .subscribe((actors) => this.jobRoleActors.set(actors));

    this.applyScheduleRequest();
  }

  /** Chunk 61: opens the Interviews section with the requested scheduling form open and the day filled in. A viewer who may not schedule (no EditCandidates) just lands on the Interviews section. */
  private applyScheduleRequest(): void {
    const request = this.scheduleRequest;
    if (!request) return;

    this.activeTab.set('interviews');
    if (!this.canEditCandidates()) return;

    const start = dateTimeValue(request.date, DEFAULT_START_TIME);
    const end = dateTimeValue(request.date, DEFAULT_END_TIME);
    if (request.mode === 'panel') {
      this.startSchedulePanel();
      this.panelStart.set(start);
      this.panelEnd.set(end);
    } else {
      this.startCreateOffer();
      this.offerOptions.set([{ start, end }]);
    }
  }

  assigneeOptions(): LookupOption[] {
    return this.lookup.userOptions();
  }

  private buildCustomFieldControls(): void {
    const group = this.fb.group({});
    for (const field of this.customFields()) {
      const existing = this.ticket?.customFieldValues?.[field.id];
      group.addControl(field.id, this.fb.control(existing ?? ''));
    }
    this.form.setControl('customFieldValues', group);
    // Without EditCandidates the Details tab is read-only: every control (including the custom
    // field controls just rebuilt) is disabled, and the Save button is not rendered.
    if (!this.canEditCandidates()) {
      this.form.disable({ emitEvent: false });
    }
  }

  inputTypeFor(field: CustomField): string {
    switch (field.type) {
      case 'Date':
        return 'date';
      case 'DateTime':
        return 'datetime-local';
      case 'Numeric':
        return 'number';
      default:
        return 'text';
    }
  }

  save(): void {
    if (this.saving() || !this.canEditCandidates()) return;
    this.saving.set(true);
    const raw = this.form.getRawValue();
    // The API takes a map keyed by custom field id; an empty value clears the field without
    // removing the key, so required fields stay visible on the ticket.
    const customFieldValues: Record<string, string | null> = {};
    for (const [customFieldId, value] of Object.entries(raw.customFieldValues)) {
      customFieldValues[customFieldId] =
        value === '' || value === null || value === undefined ? null : String(value);
    }

    this.ticketService
      .update(this.ticket.id, {
        title: raw.title,
        assignedToUserId: raw.assignedToUserId || null,
        customFieldValues,
      })
      .subscribe({
        next: (updated) => {
          this.saving.set(false);
          this.form.markAsPristine();
          this.toastService.success('Ticket saved.');
          this.saved.emit(updated);
        },
        error: () => {
          this.saving.set(false);
          this.toastService.error("Couldn't save ticket. Please try again.");
        },
      });
  }

  close(): void {
    this.closed.emit();
  }

  /** The overlay is the "click off" target: it closes only when the click landed on the overlay
   * itself. Clicks inside the panel (or in anything projected/rendered within it) bubble up here
   * with a different target and must never close the slide-out. */
  onOverlayClick(event: Event): void {
    if (event.target === event.currentTarget) {
      this.close();
    }
  }

  /** Replaces every {{token}} this template/ad-hoc text contains with its live value — a
   * client-side mirror of the server's own rendering, since there is no preview endpoint
   * (TIER0-CHUNK9-SPEC.md §8's own explicit guidance: plain string substitution is safe to
   * duplicate client-side). An unrecognized token (which save-time validation would already
   * have rejected for a saved template, or which send-time validation rejects for an ad-hoc
   * body) is left as-is rather than silently dropped, so the preview still shows it. */
  private substituteTokens(text: string): string {
    const candidate = this.candidate();
    const values: Record<string, string> = {
      'candidate.first_name': candidate?.firstName ?? '',
      'candidate.last_name': candidate?.lastName ?? '',
      'job.title': this.ticket.roleTitle,
      'company.name': this.companyName(),
    };
    return text.replace(TOKEN_PATTERN, (match, token: string) =>
      Object.prototype.hasOwnProperty.call(values, token) ? values[token] : match,
    );
  }

  onTemplateChange(event: Event): void {
    this.selectedTemplateId.set((event.target as HTMLSelectElement).value);
  }

  onAdHocSubjectInput(event: Event): void {
    this.adHocSubject.set((event.target as HTMLInputElement).value);
  }

  onAdHocBodyInput(event: Event): void {
    this.adHocBody.set((event.target as HTMLTextAreaElement).value);
  }

  sendEmail(): void {
    if (!this.canEditCandidates() || !this.canSendEmail()) return;

    const templateId = this.selectedTemplateId();
    const payload: SendTicketEmailPayload = templateId
      ? { emailTemplateId: templateId }
      : { subject: this.adHocSubject(), body: this.adHocBody() };

    this.sendingEmail.set(true);
    this.ticketService.sendEmail(this.ticket.id, payload).subscribe({
      next: (sent) => {
        this.sendingEmail.set(false);
        this.emails.update((emails) => [...emails, sent]);
        this.selectedTemplateId.set('');
        this.adHocSubject.set('');
        this.adHocBody.set('');
        this.toastService.success('Email sent.');
      },
      error: (err) => {
        this.sendingEmail.set(false);
        this.toastService.error(extractServerErrorMessage(err, "Couldn't send email. Please try again."));
      },
    });
  }

  // --- Interview panels ---

  /** Display name for a participant id — resolved from the job-scoped eligible-participant
   * list first (covers the common case), falling back to TicketLookupService's tenant-wide user
   * map (covers a participant on an existing panel who is no longer an eligible actor on this
   * job, e.g. removed since scheduling). */
  participantName(userId: string): string {
    return (
      this.eligibleParticipants().find((p) => p.id === userId)?.name ??
      this.lookup.userName(userId) ??
      userId
    );
  }

  participantNamesFor(panel: InterviewPanel): string {
    return panel.participantUserIds.map((id) => this.participantName(id)).join(', ');
  }

  isParticipantSelected(userId: string): boolean {
    return this.panelParticipantIds().includes(userId);
  }

  toggleParticipant(userId: string): void {
    this.panelParticipantIds.update((ids) =>
      ids.includes(userId) ? ids.filter((id) => id !== userId) : [...ids, userId],
    );
  }

  startSchedulePanel(): void {
    if (!this.canEditCandidates()) return;
    this.resetPanelForm();
    this.showPanelForm.set(true);
  }

  /** Opens the panel form pre-filled from an existing panel, in reschedule (PUT) mode —
   * counterpart to startSchedulePanel()'s create (POST) mode. */
  startEditPanel(panel: InterviewPanel): void {
    if (!this.canEditCandidates()) return;
    this.editingPanelId.set(panel.id);
    this.panelStart.set(this.toLocalDateTimeInputValue(new Date(panel.scheduledStart)));
    this.panelEnd.set(this.toLocalDateTimeInputValue(new Date(panel.scheduledEnd)));
    this.panelLocation.set(panel.location ?? '');
    this.panelNotes.set(panel.notes ?? '');
    this.panelParticipantIds.set([...panel.participantUserIds]);
    this.showPanelForm.set(true);
  }

  cancelSchedulePanelForm(): void {
    this.showPanelForm.set(false);
    this.editingPanelId.set(null);
  }

  private resetPanelForm(): void {
    this.panelStart.set('');
    this.panelEnd.set('');
    this.panelLocation.set('');
    this.panelNotes.set('');
    this.panelParticipantIds.set([]);
    this.editingPanelId.set(null);
  }

  /** Formats a Date as the local (not UTC) `YYYY-MM-DDTHH:mm` a `datetime-local` input expects
   * — `toISOString()` would silently shift the displayed time to UTC, which is wrong here since
   * `scheduledStart`/`scheduledEnd` are ISO UTC strings that need to round-trip through a
   * local-time input control. */
  private toLocalDateTimeInputValue(date: Date): string {
    const pad = (n: number) => String(n).padStart(2, '0');
    const year = date.getFullYear();
    const month = pad(date.getMonth() + 1);
    const day = pad(date.getDate());
    const hours = pad(date.getHours());
    const minutes = pad(date.getMinutes());
    return `${year}-${month}-${day}T${hours}:${minutes}`;
  }

  onPanelStartInput(event: Event): void {
    this.panelStart.set((event.target as HTMLInputElement).value);
  }

  onPanelEndInput(event: Event): void {
    this.panelEnd.set((event.target as HTMLInputElement).value);
  }

  onPanelLocationInput(event: Event): void {
    this.panelLocation.set((event.target as HTMLInputElement).value);
  }

  onPanelNotesInput(event: Event): void {
    this.panelNotes.set((event.target as HTMLTextAreaElement).value);
  }

  submitSchedulePanel(): void {
    if (this.schedulingPanel()) return;
    const start = this.panelStart();
    const end = this.panelEnd();
    const participantUserIds = this.panelParticipantIds();

    if (!start || !end) {
      this.toastService.error('Start and end time are required.');
      return;
    }
    const startIso = new Date(start).toISOString();
    const endIso = new Date(end).toISOString();
    if (new Date(endIso) <= new Date(startIso)) {
      this.toastService.error('End time must be after start time.');
      return;
    }
    if (participantUserIds.length === 0) {
      this.toastService.error('At least one participant is required.');
      return;
    }

    const payload: SaveInterviewPanelPayload = {
      scheduledStart: startIso,
      scheduledEnd: endIso,
      location: this.panelLocation() || undefined,
      notes: this.panelNotes() || undefined,
      participantUserIds,
    };

    const editingId = this.editingPanelId();
    this.schedulingPanel.set(true);

    if (editingId) {
      this.ticketService.updateInterviewPanel(this.ticket.id, editingId, payload).subscribe({
        next: (updated) => {
          this.schedulingPanel.set(false);
          this.interviewPanels.update((panels) =>
            panels.map((p) => (p.id === updated.id ? updated : p)),
          );
          this.toastService.success('Interview panel updated.');
          this.showPanelForm.set(false);
          this.editingPanelId.set(null);
        },
        error: (err) => {
          this.schedulingPanel.set(false);
          this.toastService.error(
            extractServerErrorMessage(err, "Couldn't update interview panel. Please try again."),
          );
        },
      });
      return;
    }

    this.ticketService.scheduleInterviewPanel(this.ticket.id, payload).subscribe({
      next: (created) => {
        this.schedulingPanel.set(false);
        this.interviewPanels.update((panels) => [...panels, created]);
        this.toastService.success('Interview panel scheduled.');
        this.showPanelForm.set(false);
      },
      error: (err) => {
        this.schedulingPanel.set(false);
        this.toastService.error(
          extractServerErrorMessage(err, "Couldn't schedule interview panel. Please try again."),
        );
      },
    });
  }

  cancelPanel(panel: InterviewPanel): void {
    if (!this.canEditCandidates()) return;
    this.cancellingPanelId.set(panel.id);
    this.ticketService.cancelInterviewPanel(this.ticket.id, panel.id).subscribe({
      next: (updated) => {
        this.cancellingPanelId.set(null);
        this.interviewPanels.update((panels) =>
          panels.map((p) => (p.id === updated.id ? updated : p)),
        );
        this.toastService.success('Interview panel cancelled.');
      },
      error: (err) => {
        this.cancellingPanelId.set(null);
        this.toastService.error(
          extractServerErrorMessage(err, "Couldn't cancel interview panel. Please try again."),
        );
      },
    });
  }

  // --- Interview slot offers ---

  isOfferParticipantSelected(userId: string): boolean {
    return this.offerParticipantIds().includes(userId);
  }

  toggleOfferParticipant(userId: string): void {
    this.offerParticipantIds.update((ids) =>
      ids.includes(userId) ? ids.filter((id) => id !== userId) : [...ids, userId],
    );
  }

  startCreateOffer(): void {
    if (!this.canEditCandidates()) return;
    this.resetOfferForm();
    this.showOfferForm.set(true);
  }

  cancelOfferForm(): void {
    this.showOfferForm.set(false);
  }

  private resetOfferForm(): void {
    this.offerExpiresAt.set('');
    this.offerParticipantIds.set([]);
    this.offerOptions.set([{ start: '', end: '' }]);
  }

  onOfferExpiresAtInput(event: Event): void {
    this.offerExpiresAt.set((event.target as HTMLInputElement).value);
  }

  addOfferOption(): void {
    if (this.offerOptions().length >= 10) return;
    this.offerOptions.update((opts) => [...opts, { start: '', end: '' }]);
  }

  removeOfferOption(index: number): void {
    if (this.offerOptions().length <= 1) return;
    this.offerOptions.update((opts) => opts.filter((_, i) => i !== index));
  }

  onOfferOptionStartInput(index: number, event: Event): void {
    const value = (event.target as HTMLInputElement).value;
    this.offerOptions.update((opts) =>
      opts.map((o, i) => (i === index ? { ...o, start: value } : o)),
    );
  }

  onOfferOptionEndInput(index: number, event: Event): void {
    const value = (event.target as HTMLInputElement).value;
    this.offerOptions.update((opts) =>
      opts.map((o, i) => (i === index ? { ...o, end: value } : o)),
    );
  }

  submitCreateOffer(): void {
    if (this.creatingOffer()) return;
    const expiresAtRaw = this.offerExpiresAt();
    if (!expiresAtRaw) {
      this.toastService.error('An expiry time is required.');
      return;
    }
    const expiresAt = new Date(expiresAtRaw);
    if (expiresAt <= new Date()) {
      this.toastService.error('Expiry time must be in the future.');
      return;
    }

    const participantUserIds = this.offerParticipantIds();
    if (participantUserIds.length === 0) {
      this.toastService.error('At least one participant is required.');
      return;
    }

    const options = this.offerOptions();
    if (options.length === 0 || options.length > 10) {
      this.toastService.error('Provide between 1 and 10 candidate time options.');
      return;
    }
    for (const option of options) {
      if (!option.start || !option.end) {
        this.toastService.error('Every time option needs both a start and an end.');
        return;
      }
      if (new Date(option.end) <= new Date(option.start)) {
        this.toastService.error("Each time option's end must be after its start.");
        return;
      }
    }

    const payload: SaveInterviewSlotOfferPayload = {
      expiresAt: expiresAt.toISOString(),
      participantUserIds,
      options: options.map((o) => ({
        start: new Date(o.start).toISOString(),
        end: new Date(o.end).toISOString(),
      })),
    };

    this.creatingOffer.set(true);
    this.ticketService.createInterviewSlotOffer(this.ticket.id, payload).subscribe({
      next: (created) => {
        this.creatingOffer.set(false);
        this.interviewSlotOffers.update((offers) => [created, ...offers]);
        this.toastService.success('Interview slot offer created.');
        this.showOfferForm.set(false);
      },
      error: (err) => {
        this.creatingOffer.set(false);
        this.toastService.error(
          extractServerErrorMessage(err, "Couldn't create interview slot offer. Please try again."),
        );
      },
    });
  }

  cancelOffer(offer: InterviewSlotOffer): void {
    if (!this.canEditCandidates()) return;
    this.cancellingOfferId.set(offer.id);
    this.ticketService.cancelInterviewSlotOffer(this.ticket.id, offer.id).subscribe({
      next: (updated) => {
        this.cancellingOfferId.set(null);
        this.interviewSlotOffers.update((offers) =>
          offers.map((o) => (o.id === updated.id ? updated : o)),
        );
        this.toastService.success('Interview slot offer cancelled.');
      },
      error: (err) => {
        this.cancellingOfferId.set(null);
        this.toastService.error(
          extractServerErrorMessage(err, "Couldn't cancel interview slot offer. Please try again."),
        );
      },
    });
  }

  /** Builds the candidate-facing scheduling link for an Open offer, or null when the offer isn't
   * Open, or when the caller's own tenantSlug isn't available (shouldn't normally happen once
   * logged in, but this degrades to "no link" rather than emitting a broken URL). */
  schedulingLinkFor(offer: InterviewSlotOffer): string | null {
    if (offer.status !== this.offerStatuses.Open) return null;
    const tenantSlug = this.authService.currentUser()?.tenantSlug;
    if (!tenantSlug) return null;
    return `${window.location.origin}/scheduling/${tenantSlug}/${offer.token}`;
  }

  copyLink(link: string): void {
    if (!navigator.clipboard) {
      this.toastService.error('Could not copy link — copy it manually.');
      return;
    }
    navigator.clipboard
      .writeText(link)
      .then(() => this.toastService.success('Link copied.'))
      .catch(() => this.toastService.error('Could not copy link — copy it manually.'));
  }

  // --- Offer ---

  private populateJobOfferForm(offer: Offer): void {
    this.jobOfferCompensationAmount.set(offer.compensationAmount);
    this.jobOfferCompensationCurrency.set(offer.compensationCurrency ?? 'USD');
    this.jobOfferStartDate.set(offer.startDate ? offer.startDate.substring(0, 10) : '');
    this.jobOfferTemplateId.set(offer.offerLetterTemplateId ?? '');
  }

  private resetJobOfferForm(): void {
    this.jobOfferCompensationAmount.set(null);
    this.jobOfferCompensationCurrency.set('USD');
    this.jobOfferStartDate.set('');
    this.jobOfferTemplateId.set('');
  }

  startCreateJobOffer(): void {
    this.resetJobOfferForm();
    this.showJobOfferForm.set(true);
  }

  cancelJobOfferForm(): void {
    this.showJobOfferForm.set(false);
    this.resetJobOfferForm();
  }

  onJobOfferCompensationAmountInput(event: Event): void {
    const value = (event.target as HTMLInputElement).value;
    this.jobOfferCompensationAmount.set(value === '' ? null : Number(value));
  }

  onJobOfferCompensationCurrencyInput(event: Event): void {
    this.jobOfferCompensationCurrency.set((event.target as HTMLInputElement).value);
  }

  onJobOfferStartDateInput(event: Event): void {
    this.jobOfferStartDate.set((event.target as HTMLInputElement).value);
  }

  onJobOfferTemplateChange(event: Event): void {
    this.jobOfferTemplateId.set((event.target as HTMLSelectElement).value);
  }

  /** Validates and builds the SaveOfferPayload shared by both create (submitCreateJobOffer)
   * and edit (saveJobOfferChanges) -- returns null (after a toast) when the form is invalid,
   * mirroring submitCreateOffer()'s own validate-then-toast-and-bail pattern above. */
  private buildSaveOfferPayload(): SaveOfferPayload | null {
    const compensationAmount = this.jobOfferCompensationAmount();
    if (compensationAmount === null || compensationAmount <= 0) {
      this.toastService.error('A compensation amount greater than zero is required.');
      return null;
    }
    const compensationCurrency = this.jobOfferCompensationCurrency().trim();
    if (!compensationCurrency) {
      this.toastService.error('A compensation currency is required.');
      return null;
    }
    const startDateRaw = this.jobOfferStartDate();
    if (!startDateRaw) {
      this.toastService.error('A start date is required.');
      return null;
    }
    const templateId = this.jobOfferTemplateId();
    return {
      compensationAmount,
      compensationCurrency,
      startDate: new Date(startDateRaw).toISOString(),
      offerLetterTemplateId: templateId ? templateId : null,
    };
  }

  submitCreateJobOffer(): void {
    if (this.savingJobOffer()) return;
    const payload = this.buildSaveOfferPayload();
    if (!payload) return;
    this.savingJobOffer.set(true);
    this.ticketService.createOffer(this.ticket.id, payload).subscribe({
      next: (created) => {
        this.savingJobOffer.set(false);
        this.jobOffers.update((offers) => [created, ...offers]);
        this.showJobOfferForm.set(false);
        this.toastService.success('Offer created.');
      },
      error: (err) => {
        this.savingJobOffer.set(false);
        this.toastService.error(extractServerErrorMessage(err, "Couldn't create offer. Please try again."));
      },
    });
  }

  saveJobOfferChanges(): void {
    if (this.savingJobOffer()) return;
    const live = this.liveJobOffer();
    if (!live) return;
    const payload = this.buildSaveOfferPayload();
    if (!payload) return;
    this.savingJobOffer.set(true);
    this.ticketService.updateOffer(this.ticket.id, live.id, payload).subscribe({
      next: (updated) => {
        this.savingJobOffer.set(false);
        this.jobOffers.update((offers) => offers.map((o) => (o.id === updated.id ? updated : o)));
        this.toastService.success('Offer saved.');
      },
      error: (err) => {
        this.savingJobOffer.set(false);
        this.toastService.error(extractServerErrorMessage(err, "Couldn't save offer. Please try again."));
      },
    });
  }

  submitJobOfferForApproval(offer: Offer): void {
    this.submittingJobOfferId.set(offer.id);
    this.ticketService.submitOfferForApproval(this.ticket.id, offer.id).subscribe({
      next: (updated) => {
        this.submittingJobOfferId.set(null);
        this.jobOffers.update((offers) => offers.map((o) => (o.id === updated.id ? updated : o)));
        this.toastService.success('Offer submitted for approval.');
      },
      error: (err) => {
        this.submittingJobOfferId.set(null);
        this.toastService.error(
          extractServerErrorMessage(err, "Couldn't submit offer for approval. Please try again."),
        );
      },
    });
  }

  approveJobOffer(offer: Offer): void {
    this.approvingJobOfferId.set(offer.id);
    this.ticketService.approveOffer(this.ticket.id, offer.id).subscribe({
      next: (updated) => {
        this.approvingJobOfferId.set(null);
        this.jobOffers.update((offers) => offers.map((o) => (o.id === updated.id ? updated : o)));
        this.toastService.success('Offer approved.');
      },
      error: (err) => {
        this.approvingJobOfferId.set(null);
        // Includes the separation-of-duties 400 ("you submitted a scorecard on this ticket")
        // -- surfaced verbatim from the server rather than predicted/pre-checked client-side,
        // per this section's own brief.
        this.toastService.error(extractServerErrorMessage(err, "Couldn't approve offer. Please try again."));
      },
    });
  }

  startRejectJobOffer(offer: Offer): void {
    this.rejectingJobOfferId.set(offer.id);
    this.rejectReasonInput.set('');
  }

  cancelRejectJobOffer(): void {
    this.rejectingJobOfferId.set(null);
    this.rejectReasonInput.set('');
  }

  onRejectReasonInput(event: Event): void {
    this.rejectReasonInput.set((event.target as HTMLTextAreaElement).value);
  }

  confirmRejectJobOffer(offer: Offer): void {
    const rejectionReason = this.rejectReasonInput().trim();
    if (!rejectionReason) {
      this.toastService.error('A rejection reason is required.');
      return;
    }
    this.rejectingJobOfferInFlight.set(true);
    this.ticketService.rejectOffer(this.ticket.id, offer.id, rejectionReason).subscribe({
      next: (updated) => {
        this.rejectingJobOfferInFlight.set(false);
        this.rejectingJobOfferId.set(null);
        this.rejectReasonInput.set('');
        this.jobOffers.update((offers) => offers.map((o) => (o.id === updated.id ? updated : o)));
        this.toastService.success('Offer rejected.');
      },
      error: (err) => {
        this.rejectingJobOfferInFlight.set(false);
        this.toastService.error(extractServerErrorMessage(err, "Couldn't reject offer. Please try again."));
      },
    });
  }

  extendJobOffer(offer: Offer): void {
    this.extendingJobOfferId.set(offer.id);
    this.ticketService.extendOffer(this.ticket.id, offer.id).subscribe({
      next: (updated) => {
        this.extendingJobOfferId.set(null);
        this.jobOffers.update((offers) => offers.map((o) => (o.id === updated.id ? updated : o)));
        this.toastService.success('Offer extended.');
      },
      error: (err) => {
        this.extendingJobOfferId.set(null);
        // Includes the "no offerLetterTemplateId set" 400 -- surfaced verbatim; canExtendJobOffer()
        // below already disables the button for that specific case, but the offer could still
        // reach here from a stale render or a concurrent edit elsewhere.
        this.toastService.error(extractServerErrorMessage(err, "Couldn't extend offer. Please try again."));
      },
    });
  }

  startRescindJobOffer(offer: Offer): void {
    this.rescindingJobOfferId.set(offer.id);
    this.rescindReasonInput.set('');
  }

  cancelRescindJobOffer(): void {
    this.rescindingJobOfferId.set(null);
    this.rescindReasonInput.set('');
  }

  onRescindReasonInput(event: Event): void {
    this.rescindReasonInput.set((event.target as HTMLTextAreaElement).value);
  }

  confirmRescindJobOffer(offer: Offer): void {
    const rescindedReason = this.rescindReasonInput().trim();
    if (!rescindedReason) {
      this.toastService.error('A rescind reason is required.');
      return;
    }
    this.rescindingJobOfferInFlight.set(true);
    this.ticketService.rescindOffer(this.ticket.id, offer.id, rescindedReason).subscribe({
      next: (updated) => {
        this.rescindingJobOfferInFlight.set(false);
        this.rescindingJobOfferId.set(null);
        this.rescindReasonInput.set('');
        this.jobOffers.update((offers) => offers.map((o) => (o.id === updated.id ? updated : o)));
        this.toastService.success('Offer rescinded.');
      },
      error: (err) => {
        this.rescindingJobOfferInFlight.set(false);
        this.toastService.error(extractServerErrorMessage(err, "Couldn't rescind offer. Please try again."));
      },
    });
  }

  /** True only once an Approved offer both has a template set AND isn't already mid-extend --
   * the template-writable window is Draft-only (Update rejects once submitted), so an offer
   * that reaches Approved with no offerLetterTemplateId is permanently stuck needing a new
   * offer created instead; the template note in the HTML states that plainly rather than
   * this trying to work around it. */
  canExtendJobOffer(offer: Offer): boolean {
    return !!offer.offerLetterTemplateId && this.extendingJobOfferId() === null;
  }

  /** Builds the candidate-facing offer-acceptance link for an Extended offer's token, mirroring
   * schedulingLinkFor() above -- note the route is /offers/, not /scheduling/ (app.routes.ts's
   * 'offers/:tenantSlug/:token' -> OfferAcceptanceComponent). Degrades to null the same way (no
   * token yet, or tenantSlug unavailable) rather than emitting a broken URL. copyLink() above is
   * generic enough to reuse as-is. */
  offerLinkFor(offer: Offer): string | null {
    if (!offer.token) return null;
    const tenantSlug = this.authService.currentUser()?.tenantSlug;
    if (!tenantSlug) return null;
    return `${window.location.origin}/offers/${tenantSlug}/${offer.token}`;
  }

  /** "Hidden" for a caller without Permission.ViewCompensation (server masks both fields to
   * null for them) -- never "$null"/"$0", which would misread as a real, entered value. */
  compensationDisplay(offer: Offer): string {
    if (offer.compensationAmount === null || offer.compensationCurrency === null) {
      return 'Hidden';
    }
    return `${offer.compensationCurrency} ${offer.compensationAmount.toLocaleString()}`;
  }
}
