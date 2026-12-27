using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Nullref.Docuparse.Parsing;
using Nullref.HireHub.Services.Core.Features.Application.Models;
using Nullref.HireHub.Services.Core.Features.Application.Utilities;

namespace Nullref.HireHub.Services.Core.Features.Application.Services;

public interface IResumeCaptureParser
{
    /// <summary>Best-effort parse of a captured CV for the recruiter app's draft. Same engine as <see cref="IResumeParsingService"/> (Docuparse, offline), asked for more fields. Returns null, never throws, for an
    /// unsupported extension, a file the engine cannot read or one it finds nothing in. Not exposed as a command.</summary>
    Task<ResumeCaptureFieldsModel?> Parse(byte[] fileBytes, string fileExtension);
}

/// <summary>
/// <see cref="IResumeCaptureParser"/> over <see cref="IResumeDocumentParser"/>, the engine <see cref="ResumeParsingService"/> already wraps. A scan from the phone is an image-only PDF, which has no text for
/// the engine to read unless its OCR is on: <c>Docuparse:AllowPdfOcr</c> (default false; the engine's OCR leaves the process, so switching it on is a deliberate deployment decision). Without it a scanned
/// CV gives an empty draft and the recruiter types the details in; a CV that is a text PDF or a Word file parses either way.
/// </summary>
[ScopedLifetime]
public class ResumeCaptureParser(IResumeDocumentParser resumeDocumentParser, IConfiguration configuration, ILogger<ResumeCaptureParser> logger) : IResumeCaptureParser
{
    public Task<ResumeCaptureFieldsModel?> Parse(byte[] fileBytes, string fileExtension)
    {
        if (!resumeDocumentParser.CanParse(fileExtension))
            return Task.FromResult<ResumeCaptureFieldsModel?>(null);

        try
        {
            var result = resumeDocumentParser.Parse(fileBytes, fileExtension, new ParseParameter { AllowPdfOcr = configuration.GetValue("Docuparse:AllowPdfOcr", false) });
            var personal = result?.PersonalData;
            if (personal == null)
                return Task.FromResult<ResumeCaptureFieldsModel?>(null);

            var captured = new ResumeCaptureFieldsModel
            {
                FirstName = personal.GivenName,
                LastName = personal.FamilyName,
                Email = personal.Email,
                Phone = personal.Phone?.PhoneNumber,
                Specialty = result!.Specialties?.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x))?.Trim(),
                YearsExperience = result.YearsExperience,
            };
            var address = personal.Address;
            if (address != null)
                ResumeAddressMapper.Apply(captured, address.Country, address.Region, address.Municipality, address.PostalCode);
            return Task.FromResult<ResumeCaptureFieldsModel?>(captured);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Capture parsing failed for extension {FileExtension}", fileExtension);
            return Task.FromResult<ResumeCaptureFieldsModel?>(null);
        }
    }
}
