namespace Nullref.HireHub.Services.Core.Features.Application.Utilities;

/// <summary>
/// The resume content-type allow-list and size cap, shared between the public anonymous upload
/// action (PublicApplicationController.UploadResume, TIER0-CHUNK7-SPEC.md §9) and the new
/// staff-facing one (CandidateController.UploadResume, TIER0-CHUNK8-SPEC.md §8) — extracted here
/// per that spec's §2 so both controllers use the exact same values rather than two copies that
/// can drift. TIER0-CHUNK7-SPEC.md §2/§9's own stated defaults (10 MB cap, PDF/DOC/DOCX), this
/// codebase's own new precedent when Chunk 7 set them, not copied convention.
/// </summary>
public static class ResumeUploadConstraints
{
    public static readonly HashSet<string> AllowedContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "application/pdf",
        "application/msword",
        "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
    };

    public const long MaxBytes = 10_485_760;
}
