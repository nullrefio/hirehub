using Nullref.HireHub.Services.Core.Features.Candidate.Models;

namespace Nullref.HireHub.Services.Core.Features.Application.Models;

/// <summary>Best-effort fields IResumeParsingService.Parse extracted from a resume file
/// (TIER0-CHUNK8-SPEC.md §0 Decisions 1/2). Only FirstName/LastName/Email/Phone are surfaced —
/// ResumeStandardItem's WorkHistory/Education/Skills/etc. are deliberately not stored or
/// requested (Decision 2), no real caller reads them yet. Co-located with the resume-handling
/// slice, not the Candidate feature — parsing is a resume concern, not a candidate concern.</summary>
public class ParsedResumeFieldsModel : AbstractValidatableModel, IModel
{
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }

    /// <summary>Chunk 68a: the home city the resume's address names (US addresses only; the street is never read). Offered in the profile's confirm prompt; nothing is saved from the parse.</summary>
    public string? HomeCity { get; set; }

    /// <summary>Chunk 68a: a US state code the resume's address names, null when it was not one.</summary>
    public string? HomeState { get; set; }

    /// <summary>Chunk 68a: the resume address's ZIP (5 digits or ZIP+4), null when malformed.</summary>
    public string? HomePostalCode { get; set; }
}

/// <summary>Returned by CandidateService.UploadResume — the updated Candidate plus whatever the
/// parser managed to extract. ParsedFields may be entirely null and that's success, not partial
/// failure (Decision 3) — a resume upload never fails just because parsing did.</summary>
public class CandidateResumeUploadResultModel : AbstractValidatableModel, IModel
{
    public CandidateModel Candidate { get; set; } = null!;
    public ParsedResumeFieldsModel? ParsedFields { get; set; }
}
