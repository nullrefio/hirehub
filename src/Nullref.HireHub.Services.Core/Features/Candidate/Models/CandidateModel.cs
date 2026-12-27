using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;
using Nullref.HireHub.Services.Core.Features.CandidateAvailability.Utilities;
using Nullref.HireHub.Services.Core.Features.Job.Utilities;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Candidate.Models;

public class CandidateModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }
    [Required]
    public string FirstName { get; set; } = string.Empty;
    [Required]
    public string LastName { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? Source { get; set; }
    public string? ResumeUrl { get; set; }

    /// <summary>Original uploaded filename, for display (TIER0-CHUNK7-SPEC.md §0 Decision 7) —
    /// ResumeUrl alone can't show a human "resume.pdf" once it's an opaque storage key. Read
    /// only through CandidateController.GetResume.</summary>
    public string? ResumeFileName { get; set; }

    /// <summary>Free-text, tenant-defined labels (TIER0-CHUNK8-SPEC.md §0 Decision 9) — only ever
    /// mutated via AddTag/RemoveTag, never via Update (Decision 10).</summary>
    public List<string> Tags { get; set; } = [];

    /// <summary>Chunk 68a: home city (personal data; ZIP, city and state only, never a street address). Written only through <c>PUT candidates/{id}/home-location</c>.</summary>
    public string? HomeCity { get; set; }

    /// <summary>Chunk 68a: home state, two-letter code.</summary>
    public string? HomeState { get; set; }

    /// <summary>Chunk 68a: home ZIP, "12345" or "12345-6789".</summary>
    public string? HomePostalCode { get; set; }

    /// <summary>Chunk 68a: true when the home ZIP is recognised (it has a point). False with a ZIP set = "ZIP not recognised": the candidate is left out of distances and maps. Coordinates are never on a wire model.</summary>
    [Required]
    public bool HasHomePoint { get; set; }

    /// <summary>Chunk 68c: straight-line miles from the near-filter origin (candidate list only, only while a near filter is on); null otherwise.</summary>
    public int? DistanceMiles { get; set; }
}

/// <summary>One append-only note on a Candidate (TIER0-CHUNK8-SPEC.md §0 Decision 11).</summary>
public class CandidateNoteModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }
    [Required]
    public Guid CandidateId { get; set; }
    [Required]
    public Guid AuthorUserId { get; set; }
    [Required]
    public string Body { get; set; } = string.Empty;
    [Required]
    public DateTime CreatedTimestamp { get; set; }

    /// <summary>A plain note, or a logged call / text / email (MOBILE-APP-PLAN.md section 7.1). Notes that predate the field are <see cref="CandidateNoteKindConstants.Note"/>.</summary>
    [Required]
    public CandidateNoteKindConstants Kind { get; set; }

    /// <summary>How a logged contact went; null on a plain note.</summary>
    public CandidateContactOutcomeConstants? Outcome { get; set; }

    /// <summary>How long a logged call lasted, in seconds, when known.</summary>
    public int? DurationSeconds { get; set; }
}

public class AddCandidateNoteModel : AbstractValidatableModel, IModel
{
    [Required]
    public string Body { get; set; } = string.Empty;

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (string.IsNullOrWhiteSpace(Body))
            yield return new ValidationResult("Body is required.", [nameof(Body)]);
    }
}

public class AddCandidateTagModel : AbstractValidatableModel, IModel
{
    public const int MaxLength = 50;

    [Required]
    public string Tag { get; set; } = string.Empty;

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        var trimmed = Tag?.Trim() ?? string.Empty;

        if (trimmed.Length == 0)
            yield return new ValidationResult("Tag is required.", [nameof(Tag)]);
        else if (trimmed.Length > MaxLength)
            yield return new ValidationResult($"Tag must be {MaxLength} characters or fewer.", [nameof(Tag)]);
    }
}

/// <summary>One event in a Candidate's assembled timeline (TIER0-CHUNK8-SPEC.md §0 Decision 7) —
/// merges Candidate.CreatedTimestamp, CandidateSourceHistory, and non-WasSkipped
/// TicketStageTransition rows across every visible Ticket. Deliberately excludes AuditEntry
/// (Decision 6) — see CandidateService.GetTimeline's doc comment.</summary>
public class CandidateTimelineEventModel : AbstractValidatableModel, IModel
{
    [Required]
    public DateTime OccurredAt { get; set; }
    [Required]
    public CandidateTimelineEventTypeConstants EventType { get; set; }
    [Required]
    public string Description { get; set; } = string.Empty;
    public Guid? JobId { get; set; }
    public string? JobTitle { get; set; }
    public Guid? TicketId { get; set; }
}

public class CreateCandidateModel : AbstractValidatableModel, IModel
{
    [Required]
    public string FirstName { get; set; } = string.Empty;
    [Required]
    public string LastName { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? Source { get; set; }
    public string? ResumeUrl { get; set; }
}

public class UpdateCandidateModel : AbstractValidatableModel, IModel
{
    [Required]
    public string FirstName { get; set; } = string.Empty;
    [Required]
    public string LastName { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? Source { get; set; }
    public string? ResumeUrl { get; set; }
}

/// <summary>One row of a Candidate's effective-dated source history (TIER0-CHUNK4-SPEC.md
/// §3.5). ValidTo == null means "the current row."</summary>
public class CandidateSourceHistoryModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }
    [Required]
    public Guid CandidateId { get; set; }
    public string? Source { get; set; }
    [Required]
    public DateTime ValidFrom { get; set; }
    public DateTime? ValidTo { get; set; }
}

public class SetCandidateSourceModel : AbstractValidatableModel, IModel
{
    public string? Source { get; set; }
}

public class RemoveCandidateTagModel : AbstractValidatableModel, IModel
{
    [Required]
    public string Tag { get; set; } = string.Empty;
}

/// <summary>Wraps the raw upload payload for CandidateService.UploadResume — the file bytes,
/// its extension (used to pick a content type and to check IResumeParsingService.CanParse), and
/// the original filename (stored as Candidate.ResumeFileName for display).</summary>
public class UploadCandidateResumeModel : AbstractValidatableModel, IModel
{
    [Required]
    public byte[] FileBytes { get; set; } = [];
    [Required]
    public string FileExtension { get; set; } = string.Empty;
    [Required]
    public string FileName { get; set; } = string.Empty;
}

/// <summary>List filter/paging for GET /api/v1/candidates. Search matches FirstName/LastName/Email
/// (case-insensitive contains) via the framework's ApplySearch()/[IncludeFullTextSearch]
/// convention (Candidate.FirstName/LastName/Email all carry [IncludeFullTextSearch]) — the
/// inherited PagingCriteriaModel.Search property carries the search term. Implements
/// IValidatableObject directly, following AuditEntrySearchModel's pattern — PagingCriteriaModel
/// doesn't derive from AbstractValidatableModel, so there's no base Validate to override.</summary>
public class CandidateListQueryModel : PagingCriteriaModel, IValidatableObject
{
    public const int MinWithinMiles = 1;
    public const int MaxWithinMiles = 500;

    /// <summary>TIER0-CHUNK14-SPEC.md §0 Decision 1: true restricts the list to the talent pool —
    /// a Candidate with zero Tickets, OR whose every Ticket's CurrentStage.Milestone is
    /// StageMilestoneConstants.Sourced. Not a new entity or storage concept, just a filter on the
    /// existing List query.</summary>
    [Required]
    public bool InTalentPoolOnly { get; set; }

    /// <summary>Chunk 53c: keep only candidates holding a Verified, unexpired licence for a US state: one two-letter code ("TX") or a comma-separated list ("TX,OR", any of them). A compact
    /// (NLC) licence counts for every member state; an expired licence counts for nothing. Null or blank means no filter. An unknown code is a validation error, never a silent empty list.</summary>
    public string? LicensedIn { get; set; }

    /// <summary>The upper-case state codes in <see cref="LicensedIn"/> (empty when there is no filter).</summary>
    public IReadOnlyList<string> LicensedInStates()
        => string.IsNullOrWhiteSpace(LicensedIn)
            ? []
            : LicensedIn.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(x => x.ToUpperInvariant()).Distinct().ToList();

    /// <summary>Chunk 66a: keep only people on the bench: candidates whose owner (the email) has fresh availability and a free day inside the next N days (1 to 180), see <c>BenchRules</c>. Every candidate record of a matching person is listed.
    /// Null means no filter.</summary>
    public int? AvailableWithinDays { get; set; }

    /// <summary>Chunk 66a: keep only people whose availability names this specialty (matched like the job match: either text contains the other, any case; up to 80 characters); "~none~" = no specialty named. Alone it is not a bench
    /// filter; with <see cref="AvailableWithinDays"/> it narrows the bench to one row of the supply-vs-demand grid. Blank means no filter.</summary>
    public string? Specialty { get; set; }

    /// <summary>Chunk 66a: with <see cref="AvailableWithinDays"/> only: a state code ("TX") keeps the bench people the grid counts in that state (a valid licence for it and, when they named preferred states, a preference for it); "unknown" keeps those
    /// with no valid licence state. Blank means no filter. Without AvailableWithinDays it is a validation error.</summary>
    public string? BenchState { get; set; }

    /// <summary>Chunk 68c: keep only candidates whose home ZIP centre is within <see cref="WithinMiles"/> of this facility's ZIP centre (the stored point, else a lookup of its ZIP). Needs <see cref="WithinMiles"/>; not with <see cref="NearZip"/>.
    /// 404 <c>facility_not_found</c> for an unknown facility, 422 <c>facility_zip_unknown</c> when the facility has no recognised ZIP. Candidates with no home point never match. The rows come back nearest first with <see cref="CandidateModel.DistanceMiles"/>.</summary>
    public Guid? NearFacilityId { get; set; }

    /// <summary>Chunk 68c: the same filter measured from a ZIP (5 digits or ZIP+4). 422 <c>zip_not_recognised</c> when the ZIP is well formed but is not a ZIP centre we know. Needs <see cref="WithinMiles"/>; not with <see cref="NearFacilityId"/>.</summary>
    public string? NearZip { get; set; }

    /// <summary>Chunk 68c: whole straight-line miles (1 to 500), inclusive, with <see cref="NearFacilityId"/> or <see cref="NearZip"/>.</summary>
    public int? WithinMiles { get; set; }

    /// <summary>True when a near filter is set (<see cref="NearFacilityId"/> or <see cref="NearZip"/>).</summary>
    public bool HasNearFilter() => NearFacilityId != null || !string.IsNullOrWhiteSpace(NearZip);

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (NearFacilityId != null && !string.IsNullOrWhiteSpace(NearZip))
            yield return new ValidationResult("Use either NearFacilityId or NearZip, not both.", [nameof(NearZip)]);

        if (HasNearFilter() && WithinMiles == null)
            yield return new ValidationResult("WithinMiles is required with NearFacilityId or NearZip.", [nameof(WithinMiles)]);

        if (WithinMiles != null && !HasNearFilter())
            yield return new ValidationResult("WithinMiles needs NearFacilityId or NearZip.", [nameof(WithinMiles)]);

        if (WithinMiles is { } miles && (miles < MinWithinMiles || miles > MaxWithinMiles))
            yield return new ValidationResult($"WithinMiles must be between {MinWithinMiles} and {MaxWithinMiles}.", [nameof(WithinMiles)]);

        if (!string.IsNullOrWhiteSpace(NearZip) && !Nullref.HireHub.Geo.UsZip.IsWellFormed(NearZip))
            yield return new ValidationResult(Geography.Utilities.HomeLocationRules.ZipMessage, [nameof(NearZip)]);

        var unknown = LicensedInStates().Where(x => !JobLocationState.Codes.Contains(x)).ToList();
        if (unknown.Count > 0)
            yield return new ValidationResult($"'{string.Join(", ", unknown)}' {(unknown.Count == 1 ? "is not a US state code" : "are not US state codes")} (use two letters, e.g. TX, or DC).", [nameof(LicensedIn)]);

        if (AvailableWithinDays is { } days && (days < BenchRules.MinHorizonDays || days > BenchRules.MaxHorizonDays))
            yield return new ValidationResult($"AvailableWithinDays must be between {BenchRules.MinHorizonDays} and {BenchRules.MaxHorizonDays}.", [nameof(AvailableWithinDays)]);

        if (Specialty != null && Specialty.Trim().Length > TenantEntity.CandidateAvailability.MaxLengthValues.Specialty)
            yield return new ValidationResult($"Specialty can be at most {TenantEntity.CandidateAvailability.MaxLengthValues.Specialty} characters.", [nameof(Specialty)]);

        if (!string.IsNullOrWhiteSpace(BenchState))
        {
            if (AvailableWithinDays == null)
            {
                yield return new ValidationResult("BenchState needs AvailableWithinDays.", [nameof(BenchState)]);
            }
            else
            {
                var state = BenchState.Trim();
                if (!state.Equals(DemandRules.UnknownStateKey, StringComparison.OrdinalIgnoreCase) && !JobLocationState.Codes.Contains(state.ToUpperInvariant()))
                    yield return new ValidationResult($"'{state}' is not a US state code (use two letters, e.g. TX, DC, or \"unknown\").", [nameof(BenchState)]);
            }
        }
    }
}

/// <summary>Bulk-tag a batch of Candidates in one call (TIER0-CHUNK14-SPEC.md §0 Decisions 3/5) —
/// lives on ICandidateService/CandidateController, not ITicketService, per §5's own correction:
/// tagging is a Candidate concept (Candidate.Tags/CandidateService.AddTag), not a Ticket one.</summary>
public class BulkTagModel : AbstractValidatableModel, IModel
{
    public List<Guid> CandidateIds { get; set; } = [];
    [Required]
    public string Tag { get; set; } = string.Empty;

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (CandidateIds.Count == 0)
            yield return new ValidationResult("At least one CandidateId is required.", [nameof(CandidateIds)]);

        if (string.IsNullOrWhiteSpace(Tag))
            yield return new ValidationResult("Tag is required.", [nameof(Tag)]);
    }
}

/// <summary>One row's outcome from CandidateService.ImportCsv (TIER0-CHUNK14-SPEC.md §0 Decisions
/// 2/5) — the same per-item partial-success shape BulkActionResultModel gives the bulk-action
/// endpoints, kept as its own type here because a CSV row has a RowNumber, not a pre-existing
/// entity id, to key a failure on.</summary>
public class CsvImportRowResultModel : AbstractValidatableModel, IModel
{
    /// <summary>1-based, counting the header row as row 1 — row 2 is the first data row.</summary>
    [Required]
    public int RowNumber { get; set; }
    [Required]
    public bool Succeeded { get; set; }
    public Guid? CandidateId { get; set; }
    public string? Error { get; set; }
}

/// <summary>POST /candidates/refer's request body (TIER0-CHUNK14-SPEC.md §0 Decisions 7-9) —
/// deliberately carries no Source field: a referral's Source is always "Referral", unconditionally
/// (CandidateService.Refer), never caller-supplied. Note is passed straight to
/// CandidateService.AddNote when non-blank (implementer's documented choice per §4's own sketch
/// comment) rather than persisted as a new column anywhere.</summary>
public class ReferCandidateModel : AbstractValidatableModel, IModel
{
    [Required]
    public string FirstName { get; set; } = string.Empty;
    [Required]
    public string LastName { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? Note { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (string.IsNullOrWhiteSpace(FirstName))
            yield return new ValidationResult("FirstName is required.", [nameof(FirstName)]);

        if (string.IsNullOrWhiteSpace(LastName))
            yield return new ValidationResult("LastName is required.", [nameof(LastName)]);
    }
}
