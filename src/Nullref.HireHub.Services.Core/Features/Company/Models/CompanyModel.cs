using System.Text.RegularExpressions;
using Nullref.HireHub.Services.Core.Features.BoardSignals.Utilities;

namespace Nullref.HireHub.Services.Core.Features.Company.Models;

public class CompanyModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }
    [Required]
    public string Name { get; set; } = string.Empty;
    public string? Website { get; set; }
    public string? Address { get; set; }

    /// <summary>Gates JobService.RecordEvent's Opened event (TIER0-CHUNK4-SPEC.md).</summary>
    [Required]
    public bool RequireOpeningsForJobs { get; set; }

    /// <summary>Gates TicketService.MoveStage's Hired-kind transition (TIER0-CHUNK4-SPEC.md).</summary>
    [Required]
    public bool RequireOpeningsForHires { get; set; }

    /// <summary>Gates JobService.RecordEvent's Posted event on a Job whose CompensationMin/Max/
    /// Currency/Period aren't all set (TIER0-CHUNK23-SPEC.md).</summary>
    [Required]
    public bool RequireCompensationRangeForPosting { get; set; }

    /// <summary>Gates GET /api/v1/tickets/ghosted (TIER0-CHUNK13-SPEC.md).</summary>
    [Required]
    public bool GuaranteedOutcomeNotificationEnabled { get; set; }

    /// <summary>Gates whether the public status portal shows OutcomeReason.Name
    /// (TIER0-CHUNK13-SPEC.md).</summary>
    [Required]
    public bool ShowOutcomeReasonToCandidates { get; set; }

    /// <summary>Gates the nightly stalled-candidate SLA digest (TIER0-CHUNK18-SPEC.md).</summary>
    [Required]
    public bool SlaAlertingEnabled { get; set; }

    /// <summary>Tenant-wide kill switch for the automation engine (TIER0-CHUNK17-SPEC.md).</summary>
    [Required]
    public bool AutomationsEnabled { get; set; }

    /// <summary>Tenant-wide kill switch for RetentionPurgeService's scheduled hard-delete of
    /// tombstoned Tickets past their retention window (TIER0-CHUNK21-SPEC.md).</summary>
    [Required]
    public bool RetentionPurgeEnabled { get; set; }

    /// <summary>Tenant-wide opt-in for calling IIdentityVerificationService on a newly-created
    /// public applicant (TIER0-CHUNK22-SPEC.md). NoopIdentityVerificationService is the only
    /// implementation as of this chunk — turning this on has no real effect beyond setting
    /// Candidate.IdentityVerificationStatus to NotSupported.</summary>
    [Required]
    public bool IdentityVerificationEnabled { get; set; }

    /// <summary>Gates the overdue-interview-feedback reminder emails (Chunk 50a). On by default.</summary>
    [Required]
    public bool FeedbackRemindersEnabled { get; set; } = true;

    /// <summary>Hours after an interview ends before the first reminder goes out; the final one goes at three times this
    /// (Chunk 50a). 1 to 168.</summary>
    [Required]
    public int FeedbackReminderAfterHours { get; set; } = 24;

    /// <summary>Days after which the board hides a card in a Hired, Rejected or Withdrawn stage (Chunk 52c). 1 to 365; null means never
    /// hide. A card in an OnHold stage is never hidden.</summary>
    public int? BoardHideClosedAfterDays { get; set; } = 14;

    /// <summary>What the colour bar on a board card means by default (Chunk 52d). Each viewer can override it for themselves.</summary>
    [Required]
    public BoardCardColorModeConstants BoardCardColorMode { get; set; } = BoardCardColorModeConstants.StageTime;

    /// <summary>The pills a board card shows and their order (Chunk 52d), at most 3; null means the default priority.</summary>
    public List<BoardCardPillConstants>? BoardCardPills { get; set; }

    /// <summary>Chunk 53a: refuse a move into an Offer-milestone stage while the job's required credentials are not all ready (the workflow's transition-rule check
    /// answers 422). Off by default: the board then only warns and the recruiter can confirm.</summary>
    [Required]
    public bool BlockSubmitWhenCredentialsMissing { get; set; }

    /// <summary>Chunk 58b: hours a submittal may wait for the client's answer before it is marked "No reply". 1 to 720; default 48.</summary>
    [Required]
    public int SubmittalFeedbackHours { get; set; } = 48;

    /// <summary>Chunk 58c: days a candidate sent to a client stays "owned" by that submittal; sending them to the same client again inside the window shows a warning. 1 to 365; default 90.</summary>
    [Required]
    public int SubmittalOwnershipDays { get; set; } = 90;

    /// <summary>Chunk 58c: refuse (instead of warn about) a submittal of a candidate already sent to the same client inside <see cref="SubmittalOwnershipDays"/>. Off by default.</summary>
    [Required]
    public bool BlockDuplicateSubmittals { get; set; }

    /// <summary>Chunk 63e: the TV wallboard may name candidates. Off by default.</summary>
    [Required]
    public bool WallboardShowsNames { get; set; }

    /// <summary>Chunk 70: label the personnel-file completeness figures with the Joint Commission measure IDs (HCSS-6 per diem, HCSS-7 travel). Off by default.</summary>
    [Required]
    public bool ShowHcssMeasureIds { get; set; }

    /// <summary>Chunk 68a/68c: a ticket or offer whose candidate lives within this many miles (ZIP centre to ZIP centre) of the job's facility is flagged Local, pointing the recruiter at the agency's own stipend policy. Null = off. New companies 50; existing ones null until an admin sets it.</summary>
    public int? LocalRadiusMiles { get; set; }

    /// <summary>Career-site branding (TIER0-CHUNK6-SPEC.md §0 Decision 6) — all four optional.</summary>
    public string? LogoUrl { get; set; }
    public string? PrimaryColorHex { get; set; }
    public string? Headline { get; set; }
    public string? CareerSiteDescription { get; set; }
}

public class UpdateCompanyModel : AbstractValidatableModel, IModel
{
    public const int MinFeedbackReminderAfterHours = 1;
    public const int MaxFeedbackReminderAfterHours = 168;
    public const int MinBoardHideClosedAfterDays = 1;
    public const int MaxBoardHideClosedAfterDays = 365;
    public const int MinSubmittalFeedbackHours = 1;
    public const int MaxSubmittalFeedbackHours = 720;
    public const int MinSubmittalOwnershipDays = 1;
    public const int MaxSubmittalOwnershipDays = 365;
    public const int MinLocalRadiusMiles = 1;
    public const int MaxLocalRadiusMiles = 500;
    public const int DefaultLocalRadiusMiles = 50;

    private static readonly Regex HexColor = new("^#[0-9a-fA-F]{6}$", RegexOptions.Compiled);

    [Required]
    public string Name { get; set; } = string.Empty;
    public string? Website { get; set; }
    public string? Address { get; set; }
    [Required]
    public bool RequireOpeningsForJobs { get; set; }
    [Required]
    public bool RequireOpeningsForHires { get; set; }
    [Required]
    public bool RequireCompensationRangeForPosting { get; set; }
    [Required]
    public bool GuaranteedOutcomeNotificationEnabled { get; set; }
    [Required]
    public bool ShowOutcomeReasonToCandidates { get; set; }
    [Required]
    public bool SlaAlertingEnabled { get; set; }
    [Required]
    public bool AutomationsEnabled { get; set; }
    [Required]
    public bool RetentionPurgeEnabled { get; set; }
    [Required]
    public bool IdentityVerificationEnabled { get; set; }

    /// <summary>Defaults to on / 24 hours when a caller omits them (Chunk 50a), so a client that predates the reminders keeps the
    /// default instead of silently switching them off.</summary>
    [Required]
    public bool FeedbackRemindersEnabled { get; set; } = true;
    [Required]
    [Range(MinFeedbackReminderAfterHours, MaxFeedbackReminderAfterHours)]
    public int FeedbackReminderAfterHours { get; set; } = 24;

    /// <summary>1 to 365, or null for "never hide" (Chunk 52c). Defaults to 14 when a caller omits it, so a client that predates the setting keeps
    /// the default; an explicit null means never.</summary>
    [Range(MinBoardHideClosedAfterDays, MaxBoardHideClosedAfterDays)]
    public int? BoardHideClosedAfterDays { get; set; } = 14;

    /// <summary>Chunk 52d. Defaults to StageTime when a caller omits it (PUT replaces every field), so a client that predates the setting
    /// resets it; the company page always sends what it loaded.</summary>
    [Required]
    public BoardCardColorModeConstants BoardCardColorMode { get; set; } = BoardCardColorModeConstants.StageTime;

    /// <summary>Chunk 52d: up to 3 distinct pills in the order to show them; null or empty means the default priority (stored as null).</summary>
    public List<BoardCardPillConstants>? BoardCardPills { get; set; }

    /// <summary>Chunk 53a. Defaults to off when a caller omits it (PUT replaces every field); the company page always sends what it loaded.</summary>
    [Required]
    public bool BlockSubmitWhenCredentialsMissing { get; set; }

    /// <summary>Chunk 58b: hours before an unanswered submittal is marked "No reply", 1 to 720. Defaults to 48 when a caller omits it (PUT replaces every field), so a client that predates the setting keeps the default.</summary>
    [Range(MinSubmittalFeedbackHours, MaxSubmittalFeedbackHours)]
    public int SubmittalFeedbackHours { get; set; } = 48;

    /// <summary>Chunk 58c: days a client "belongs" to the first agency user who sent a candidate there, 1 to 365. Defaults to 90 when a caller omits it (PUT replaces every field), so a client that predates the setting keeps the default.</summary>
    [Range(MinSubmittalOwnershipDays, MaxSubmittalOwnershipDays)]
    public int SubmittalOwnershipDays { get; set; } = 90;

    /// <summary>Chunk 58c. Defaults to off when a caller omits it (PUT replaces every field); the company page always sends what it loaded.</summary>
    public bool BlockDuplicateSubmittals { get; set; }

    /// <summary>Chunk 63e. Defaults to off when a caller omits it (PUT replaces every field); the company page always sends what it loaded.</summary>
    public bool WallboardShowsNames { get; set; }

    /// <summary>Chunk 70. Defaults to off when a caller omits it (PUT replaces every field); the company page always sends what it loaded.</summary>
    public bool ShowHcssMeasureIds { get; set; }

    /// <summary>Chunk 68a: the "Local" radius in miles, 1 to 500; null turns the flag off. Defaults to 50 when a caller omits it (PUT replaces every field); an explicit null means off, and the company page always sends what it loaded.</summary>
    [Range(MinLocalRadiusMiles, MaxLocalRadiusMiles)]
    public int? LocalRadiusMiles { get; set; } = DefaultLocalRadiusMiles;

    public string? LogoUrl { get; set; }
    public string? PrimaryColorHex { get; set; }
    public string? Headline { get; set; }
    public string? CareerSiteDescription { get; set; }

    /// <summary>The one new validation rule TIER0-CHUNK6-SPEC.md §4 adds to this model —
    /// PrimaryColorHex, when supplied, must be "#" + 6 hex digits (applied client-side as a CSS
    /// custom property, so a malformed value would silently fail to theme the career site rather
    /// than erroring visibly).</summary>
    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (PrimaryColorHex != null && !HexColor.IsMatch(PrimaryColorHex))
            yield return new ValidationResult("PrimaryColorHex must be '#' followed by 6 hex digits.", [nameof(PrimaryColorHex)]);

        if (!Enum.IsDefined(BoardCardColorMode))
            yield return new ValidationResult("BoardCardColorMode is not valid.", [nameof(BoardCardColorMode)]);

        var pillsError = BoardCardPillRules.Validate(BoardCardPills);
        if (pillsError != null)
            yield return new ValidationResult(pillsError, [nameof(BoardCardPills)]);
    }
}
