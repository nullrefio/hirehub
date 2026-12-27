using Microsoft.Extensions.Logging;
using Nullref.Docuparse.Parsing;
using Nullref.HireHub.Services.Core.Features.Application.Models;
using Nullref.HireHub.Services.Core.Features.Application.Utilities;

namespace Nullref.HireHub.Services.Core.Features.Application.Services;

public interface IResumeParsingService
{
    /// <summary>Best-effort resume parsing (TIER0-CHUNK8-SPEC.md §0 Decisions 1-3). Returns null
    /// — never throws — for an unsupported extension, a malformed file, or any other parse
    /// failure; a parsing engine problem is never this method's caller's problem. Never a
    /// precondition of a resume upload succeeding.</summary>
    [QueryMethod]
    Task<ParsedResumeFieldsModel?> Parse(byte[] fileBytes, string fileExtension);
}

/// <summary>
/// Wraps Nullref.Docuparse.Parsing.IResumeDocumentParser (TIER0-CHUNK8-SPEC.md §0 Decision 1) — a
/// fully-built, offline resume-parsing engine already in this repo's local NuGet feed, confirmed
/// at this chunk's pre-flight to restore, run and return a populated ResumeStandardItem.PersonalData
/// with no exception, no hang, and no network call, against both a .txt and a .pdf sample. Takes
/// the interface via constructor injection (registered by services.AddDocuparse(), RestApi's
/// Program.cs) rather than the static ResumeDocumentParser.Default singleton, so a fake
/// IResumeDocumentParser can stand in for tests — this codebase's constructor-injection
/// discipline everywhere else.
///
/// Only FirstName/LastName/Email/Phone are projected (Decision 2) — ResumeStandardItem also
/// returns WorkHistory/Education/Skills/Certifications/References/a dozen other collections,
/// none of it surfaced this chunk; nothing downstream consumes it yet. MiddleName is dropped —
/// CandidateModel has no field for it and inventing one with no UI to show it would be the same
/// speculative scope Decision 2 already rules out.
/// </summary>
[ScopedLifetime]
public class ResumeParsingService(IResumeDocumentParser resumeDocumentParser, ILogger<ResumeParsingService> logger) : IResumeParsingService
{
    public Task<ParsedResumeFieldsModel?> Parse(byte[] fileBytes, string fileExtension)
    {
        if (!resumeDocumentParser.CanParse(fileExtension))
            return Task.FromResult<ParsedResumeFieldsModel?>(null);

        try
        {
            var result = resumeDocumentParser.Parse(fileBytes, fileExtension, new ParseParameter());

            var personalData = result?.PersonalData;
            if (personalData == null)
                return Task.FromResult<ParsedResumeFieldsModel?>(null);

            var parsed = new ParsedResumeFieldsModel
            {
                FirstName = personalData.GivenName,
                LastName = personalData.FamilyName,
                Email = personalData.Email,
                Phone = personalData.Phone?.PhoneNumber,
            };
            var address = personalData.Address;
            if (address != null)
                ResumeAddressMapper.Apply(parsed, address.Country, address.Region, address.Municipality, address.PostalCode);
            return Task.FromResult<ParsedResumeFieldsModel?>(parsed);
        }
        catch (Exception ex)
        {
            // A parsing engine failure is never this method's caller's problem (Decision 3) — the
            // resume is already stored by the time this runs (CandidateService.UploadResume/
            // PublicApplicationController.UploadResume both call Store first), so this can never
            // block or fail an upload.
            logger.LogWarning(ex, "Resume parsing failed for extension {FileExtension}", fileExtension);
            return Task.FromResult<ParsedResumeFieldsModel?>(null);
        }
    }
}
