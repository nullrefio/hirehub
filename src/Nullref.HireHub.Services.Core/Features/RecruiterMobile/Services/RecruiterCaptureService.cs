using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Application.Models;
using Nullref.HireHub.Services.Core.Features.Application.Services;
using Nullref.HireHub.Services.Core.Features.Application.Utilities;
using Nullref.HireHub.Services.Core.Features.Candidate.Models;
using Nullref.HireHub.Services.Core.Features.Candidate.Services;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Models;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;
using Nullref.HireHub.Services.Core.Features.Ticket.Services;

namespace Nullref.HireHub.Services.Core.Features.RecruiterMobile.Services;

public interface IRecruiterCaptureService
{
    /// <summary>Event CV capture, step 1: stores the scanned CV (PDF, DOC or DOCX, at most 10 MB, checked by its first bytes) as a resume, reads it with the same parsing engine the career site uses, and returns the draft
    /// (name, email, phone, specialty, years) plus the existing candidate with the same email, when there is one. Nothing is created yet. <c>EditCandidates</c> is enforced at the controller, like the web's candidate
    /// creation. A file that is not a supported CV is a coded 422 <c>file_not_supported</c> or <c>file_too_large</c>.</summary>
    [CommandMethod]
    Task<CaptureDraftModel> Parse(CaptureFileModel file);

    /// <summary>Event CV capture, step 2: creates the candidate from the reviewed details (source "Event", the stored CV as the resume, the specialty as a tag, the note as the first note) and, with a job, an application
    /// for it with source "Event" through the staff ticket service (so chat and mobile notifications and automations run as they do on the web). Duplicate detection is the career site's: the same email, case
    /// insensitive. A match is a 409 <c>duplicate_candidate</c> with <c>existingCandidateId</c> and <c>existingCandidateName</c>; repeating the call with <c>ExistingCandidateId</c> set uses that candidate. A job that
    /// is closed is a coded 422 <c>job_closed</c>, an unknown one a 404.</summary>
    [CommandMethod]
    Task<CaptureResultModel> Confirm(CaptureConfirmModel model);
}

/// <summary>The recruiter side of event CV capture (MOBILE-APP-PLAN.md section 11, phase 2c). It composes the existing services (<see cref="IResumeStorageService"/>, <see cref="IResumeCaptureParser"/>,
/// <see cref="ICandidateService"/>, <see cref="ITicketService"/>) and adds only the draft/confirm choreography and the duplicate rule.</summary>
[ScopedLifetime]
public class RecruiterCaptureService(
    IServiceConfiguration serviceConfiguration,
    IResumeStorageService resumeStorageService,
    IResumeCaptureParser resumeCaptureParser,
    ICandidateService candidateService,
    ITicketService ticketService)
    : ServiceBase(serviceConfiguration), IRecruiterCaptureService
{
    /// <summary>The <c>Candidate.Source</c> and <c>Ticket.Source</c> of everything created by capture.</summary>
    public const string EventSource = "Event";

    public async Task<CaptureDraftModel> Parse(CaptureFileModel file)
    {
        if (file.Content.Length == 0)
            throw new CodedUnprocessableException("file_not_supported", "The scan is empty.");
        if (file.Content.Length > ResumeUploadConstraints.MaxBytes)
            throw new CodedUnprocessableException("file_too_large", $"The scan is larger than {ResumeUploadConstraints.MaxBytes / (1024 * 1024)} MB.");

        var kind = CaptureFileRules.Detect(file.Content);
        if (kind == null)
            throw new CodedUnprocessableException("file_not_supported", "Send the CV as a PDF, DOC or DOCX file.");

        var key = await resumeStorageService.Store(file.Content, kind.Value.ContentType);
        var fields = await resumeCaptureParser.Parse(file.Content, kind.Value.Extension);

        var email = Clean(fields?.Email);
        var draft = new CaptureDraftModel
        {
            CaptureKey = key,
            FileName = CaptureFileRules.SafeFileName(file.FileName, kind.Value.Extension),
            Parsed = fields != null && (Clean(fields.FirstName) != null || Clean(fields.LastName) != null || email != null || Clean(fields.Phone) != null),
            FirstName = Clean(fields?.FirstName),
            LastName = Clean(fields?.LastName),
            Email = email,
            Phone = Clean(fields?.Phone),
            Specialty = Clean(fields?.Specialty),
            YearsExperience = fields?.YearsExperience,
        };

        if (email != null)
        {
            var existing = await FindByEmail(email);
            if (existing.Count > 0)
                draft.Duplicate = new CaptureDuplicateModel { CandidateId = existing[0].Id, FullName = $"{existing[0].FirstName} {existing[0].LastName}".Trim() };
        }

        return draft;
    }

    public async Task<CaptureResultModel> Confirm(CaptureConfirmModel model)
    {
        model.Validate();

        var firstName = Clean(model.FirstName) ?? throw new CodedUnprocessableException("name_required", "Enter the candidate's first and last name.");
        var lastName = Clean(model.LastName) ?? throw new CodedUnprocessableException("name_required", "Enter the candidate's first and last name.");
        var email = Clean(model.Email);
        if (email != null && !IsPlausibleEmail(email))
            throw new CodedUnprocessableException("email_invalid", "Check the email address.");

        string? resumeKey = Clean(model.CaptureKey);
        if (resumeKey != null && await resumeStorageService.Read(resumeKey) == null)
            throw new CodedUnprocessableException("capture_expired", "The scanned CV is no longer available. Scan it again.");

        TenantDataContext.Entity.Job? job = null;
        if (model.JobId != null)
        {
            job = await TenantContext.Job.AsNoTracking().FirstOrDefaultAsync(x => x.Id == model.JobId.Value)
                ?? throw new EntityNotFoundException(nameof(Confirm));
            if (!job.IsOpen)
                throw new CodedUnprocessableException("job_closed", "That job is closed. Pick an open job, or save the candidate without one.");
        }

        // The career site's duplicate rule: the same email, case insensitive. Candidate.Email is not unique, so several rows can match.
        var existing = email == null ? [] : await FindByEmail(email);
        Guid candidateId;
        string fullName;
        var created = false;
        if (existing.Count > 0)
        {
            if (model.ExistingCandidateId == null || existing.All(x => x.Id != model.ExistingCandidateId.Value))
            {
                var first = existing[0];
                throw new ConflictException("duplicate_candidate", "A candidate with this email is already in HireHub.", new Dictionary<string, object?>
                {
                    ["existingCandidateId"] = first.Id,
                    ["existingCandidateName"] = $"{first.FirstName} {first.LastName}".Trim(),
                });
            }

            var chosen = existing.First(x => x.Id == model.ExistingCandidateId.Value);
            candidateId = chosen.Id;
            fullName = $"{chosen.FirstName} {chosen.LastName}".Trim();

            // The existing candidate keeps what they have; the scanned CV only fills a missing resume.
            if (resumeKey != null && string.IsNullOrEmpty(chosen.ResumeUrl))
                await AttachResume(candidateId, resumeKey, model.FileName);
        }
        else
        {
            var candidate = await candidateService.Create(new CreateCandidateModel
            {
                FirstName = firstName,
                LastName = lastName,
                Email = email,
                Phone = Clean(model.Phone),
                Source = EventSource,
                ResumeUrl = resumeKey,
            });
            candidateId = candidate.Id;
            fullName = $"{firstName} {lastName}";
            created = true;

            if (resumeKey != null)
                await AttachResume(candidateId, resumeKey, model.FileName);
        }

        var specialty = Clean(model.Specialty);
        if (specialty != null)
        {
            try
            {
                await candidateService.AddTag(candidateId, new AddCandidateTagModel { Tag = specialty });
            }
            catch (InvalidOperationException)
            {
                // An existing candidate already at the tag limit: the specialty is a nicety, never a reason to fail the capture after the candidate exists.
            }
        }

        var note = Clean(model.Note);
        if (note != null)
            await candidateService.AddNote(candidateId, new AddCandidateNoteModel { Body = note });

        Guid? applicationId = null;
        var alreadyApplied = false;
        if (job != null)
        {
            var live = await TenantContext.Ticket.AsNoTracking()
                .Where(x => x.CandidateId == candidateId && x.JobId == job.Id)
                .Where(x => x.CurrentStage!.Kind == StageKindConstants.Active || x.CurrentStage.Kind == StageKindConstants.OnHold)
                .Select(x => (Guid?)x.Id)
                .FirstOrDefaultAsync();
            if (live != null)
            {
                applicationId = live;
                alreadyApplied = true;
            }
            else
            {
                var ticket = await ticketService.Create(new CreateTicketModel { Title = fullName, CandidateId = candidateId, JobId = job.Id });
                applicationId = ticket.Id;

                var entity = await TenantContext.Ticket.FirstOrDefaultAsync(x => x.Id == ticket.Id);
                if (entity != null)
                {
                    entity.Source = EventSource;
                    await TenantContext.SaveChangesAsync();
                }
            }
        }

        return new CaptureResultModel { CandidateId = candidateId, FullName = fullName, CandidateCreated = created, ApplicationId = applicationId, AlreadyApplied = alreadyApplied };
    }

    private async Task AttachResume(Guid candidateId, string resumeKey, string? fileName)
    {
        var entity = await TenantContext.Candidate.FirstOrDefaultAsync(x => x.Id == candidateId);
        if (entity == null)
            return;

        entity.ResumeUrl = resumeKey;
        entity.ResumeFileName = Clean(fileName) ?? "resume.pdf";
        await TenantContext.SaveChangesAsync();
    }

    private Task<List<TenantDataContext.Entity.Candidate>> FindByEmail(string email)
    {
        var normalized = email.Trim().ToLowerInvariant();
        return TenantContext.Candidate.AsNoTracking()
            .Where(x => x.Email != null && x.Email.ToLower() == normalized)
            .OrderBy(x => x.CreatedTimestamp)
            .ToListAsync();
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static bool IsPlausibleEmail(string email)
    {
        var at = email.IndexOf('@');
        return at > 0 && at == email.LastIndexOf('@') && at < email.Length - 3 && email.IndexOf('.', at) > at + 1 && !email.Contains(' ');
    }
}

/// <summary>What a captured CV may be: the same three types the web's resume upload takes (PDF, DOC, DOCX), recognised by the file's first bytes, never by the name or the declared type.</summary>
public static class CaptureFileRules
{
    public readonly record struct Kind(string ContentType, string Extension);

    public static Kind? Detect(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length >= 5 && bytes[0] == 0x25 && bytes[1] == 0x50 && bytes[2] == 0x44 && bytes[3] == 0x46 && bytes[4] == 0x2D)
            return new Kind("application/pdf", "pdf");

        // Word 97-2003 (an OLE2 compound file).
        if (bytes.Length >= 8 && bytes[0] == 0xD0 && bytes[1] == 0xCF && bytes[2] == 0x11 && bytes[3] == 0xE0 && bytes[4] == 0xA1 && bytes[5] == 0xB1 && bytes[6] == 0x1A && bytes[7] == 0xE1)
            return new Kind("application/msword", "doc");

        // A zip container: DOCX. The word/ folder is looked for in the first bytes of the central structure; a zip that is not a Word file is parsed to nothing by the engine and stored as a docx at worst.
        if (bytes.Length >= 4 && bytes[0] == 0x50 && bytes[1] == 0x4B && (bytes[2] == 0x03 || bytes[2] == 0x05) && (bytes[3] == 0x04 || bytes[3] == 0x06))
            return new Kind("application/vnd.openxmlformats-officedocument.wordprocessingml.document", "docx");

        return null;
    }

    /// <summary>A display name for the stored resume: the client's name without any path, limited in length, with the proven extension.</summary>
    public static string SafeFileName(string? clientName, string extension)
    {
        var name = Path.GetFileName((clientName ?? string.Empty).Replace('\\', '/'));
        name = new string(name.Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (name.Length == 0)
            name = "cv";
        if (name.Length > 120)
            name = name[..120];
        return name.EndsWith("." + extension, StringComparison.OrdinalIgnoreCase) ? name : $"{Path.GetFileNameWithoutExtension(name)}.{extension}";
    }
}
