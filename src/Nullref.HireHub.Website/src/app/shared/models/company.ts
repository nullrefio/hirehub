import { BoardCardColorModeConstants } from '../../api/models/board-card-color-mode-constants';
import { BoardCardPillConstants } from '../../api/models/board-card-pill-constants';

export interface Company {
  id: string;
  name: string;
  website?: string;
  address?: string;
  /** Career-site branding, all optional. The setup wizard is the first place staff can set them; PUT /company replaces every
   * field, so every caller must send back what it loaded. */
  logoUrl?: string | null;
  primaryColorHex?: string | null;
  headline?: string | null;
  careerSiteDescription?: string | null;
  /** "Enable automation rules" — tenant-wide kill switch for the automation engine
   * (TIER0-CHUNK17-SPEC.md). */
  automationsEnabled: boolean;
  /** "Surface ghosted candidates" — gates the Ghosted-candidates worklist (Website/AGENTS.md
   * Chunk 13 design notes). Both API responses for GET /tickets/ghosted return items: [] when
   * nothing is ghosted AND when this is off, so the frontend reads this flag to tell the two
   * apart in the worklist's empty state. */
  guaranteedOutcomeNotificationEnabled: boolean;
  /** "Enable candidate identity verification" — tenant-wide opt-in for calling candidate identity
   * verification on a newly-created public applicant. The only implementation today is a stub, so
   * turning this on has no real effect beyond setting Candidate.IdentityVerificationStatus to
   * NotSupported. */
  identityVerificationEnabled: boolean;
  /** "Require a compensation range before posting a job" — gates JobService.RecordEvent's Posted
   * event on a Job whose CompensationMin/Max/Currency/Period aren't all set. */
  requireCompensationRangeForPosting: boolean;
  /** "Require an approved opening before a candidate can be hired" — gates
   * TicketService.MoveStage's Hired-kind transition. */
  requireOpeningsForHires: boolean;
  /** "Require an approved opening before a job can be created" — gates JobService.RecordEvent's
   * Opened event. */
  requireOpeningsForJobs: boolean;
  /** "Enable scheduled purging of tickets past their retention window" — tenant-wide kill switch
   * for RetentionPurgeService's scheduled hard-delete of tombstoned Tickets past their retention
   * window. */
  retentionPurgeEnabled: boolean;
  /** "Show rejection reason to candidates" — whether a Rejected/Withdrawn ticket's outcome
   * reason note is shown on the anonymous candidate status portal. */
  showOutcomeReasonToCandidates: boolean;
  /** "Send nightly stalled-candidate digest emails" — gates the nightly stalled-candidate SLA
   * digest. */
  slaAlertingEnabled: boolean;
  /** "Remind interviewers about overdue interview feedback" — gates the reminder emails to interviewers who have not submitted a
   * scorecard (Chunk 50a). */
  feedbackRemindersEnabled: boolean;
  /** Hours after an interview ends before the first reminder; the final reminder goes at three times this. 1 to 168. */
  feedbackReminderAfterHours: number;
  /** Chunk 58b: hours a client has to answer a submittal before it counts as "no reply" (1 to 720, default 48). */
  submittalFeedbackHours: number;
  /** Chunk 58c: days a candidate sent to a client stays "owned" by that submittal; sending them to the same client again inside the window warns (1 to 365, default 90). */
  submittalOwnershipDays: number;
  /** Chunk 58c: refuse, instead of warn about, sending a candidate to a client they were already sent to inside the ownership window (off = warn only). */
  blockDuplicateSubmittals: boolean;
  /** Chunk 63e: the TV wallboard names candidates ("Maria S.") on its starts and submittals lists (off = counts, recruiter names and job titles only). */
  wallboardShowsNames: boolean;
  /** Chunk 70: label the personnel-file completeness figures on Analytics, Owner with the Joint Commission measure IDs (HCSS-6 per diem, HCSS-7 travel). Off = plain words only. */
  showHcssMeasureIds: boolean;
  /** Chunk 53a: refuse a move into the offer stage while the job's required credentials are not all ready (off = the board only warns). */
  blockSubmitWhenCredentialsMissing: boolean;
  /** Chunk 52c: the board hides a card that has sat in a Hired, Rejected or Withdrawn stage for
   * longer than this many days (1 to 365). Null means never hide. On Hold is never hidden. */
  boardHideClosedAfterDays?: number | null;
  /** Chunk 52d: what a board card's colour bar means by default. A missing value means StageTime (the server default). */
  boardCardColorMode?: BoardCardColorModeConstants;
  /** Chunk 52d: the pills a card shows and their order (at most 3); null or absent = the default priority. */
  boardCardPills?: BoardCardPillConstants[] | null;
  /** Chunk 68a: candidates living within this many miles of a facility are flagged Local from Chunk 68c (1 to 500). Null = off. */
  localRadiusMiles?: number | null;
}
