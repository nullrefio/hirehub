using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Application.Services;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.CandidateAvailability.Services;
using Nullref.HireHub.Services.Core.Features.Referral.Utilities;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Models;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Utilities;
using Nullref.HireHub.Services.Core.Features.UserAccount.Services;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.RecruiterMobile.Services;

/// <summary>A resume ready to be streamed: the bytes, the MIME type and the file name to offer.</summary>
public class RecruiterResumeFileModel
{
    public byte[] Content { get; set; } = [];

    public string ContentType { get; set; } = "application/octet-stream";

    public string FileName { get; set; } = "resume";
}

public interface IRecruiterCandidateService
{
    /// <summary>Candidates by name, email, phone (digits, any punctuation) or tag (exact), 25 per page. Without a query the newest candidates. Only the
    /// candidates the caller may open are searched (see <see cref="RecruiterVisibility"/>).</summary>
    [QueryMethod]
    Task<RecruiterCandidatePageModel> Search(string? q, int page);

    /// <summary>The candidate card. Writes a View audit entry. A candidate the caller may not open is a 404.</summary>
    [QueryMethod]
    Task<RecruiterCandidateCardModel> Get(Guid candidateId);

    /// <summary>The merged timeline (stage moves, notes, logged calls/texts/emails, emails sent from HireHub, messages), newest first, 25 per page.</summary>
    [QueryMethod]
    Task<RecruiterTimelineModel> GetTimeline(Guid candidateId, int page);

    /// <summary>Adds a free-text note (<c>EditCandidates</c> is enforced at the controller).</summary>
    [CommandMethod]
    Task<RecruiterNoteModel> AddNote(Guid candidateId, MobileAddNoteModel model);

    /// <summary>Logs a call, text or email with its outcome (the same <c>CandidateNote</c> table, so the web shows it too).</summary>
    [CommandMethod]
    Task<RecruiterNoteModel> LogContact(Guid candidateId, MobileContactLogModel model);

    /// <summary>The candidate's resume file. Writes a View audit entry. A candidate without a resume, or one the caller may not open, is a 404.</summary>
    [QueryMethod]
    Task<RecruiterResumeFileModel> GetResume(Guid candidateId);
}

/// <summary>
/// The candidate half of the recruiter app (MOBILE-APP-PLAN.md sections 5.2, 7.1 and 8). Every read goes through <see cref="RecruiterVisibility"/>, so a
/// confidential job's applications never leak into a card, a search row or the timeline. A card is one fixed set of queries (candidate, applications,
/// notes and their count, authors, reasons) and a page of the timeline is one capped query per source, merged in memory: nothing is queried per row.
/// </summary>
[ScopedLifetime]
public class RecruiterCandidateService(
    IServiceConfiguration serviceConfiguration,
    IJobAuthorizationService jobAuthorizationService,
    IUserAccountService userAccountService,
    IAuditService auditService,
    IResumeStorageService resumeStorageService)
    : ServiceBase(serviceConfiguration), IRecruiterCandidateService
{
    public const int PageSize = 25;

    /// <summary>How many notes the card carries (the timeline has the rest).</summary>
    public const int CardNoteCount = 20;

    /// <summary>The deepest timeline page served: each page re-reads the newest N entries of every source, so the depth is bounded.</summary>
    public const int MaxTimelinePage = 40;

    private const int MessagePreviewLength = 200;

    public async Task<RecruiterCandidatePageModel> Search(string? q, int page)
    {
        page = Math.Max(1, page);
        var visibility = await ResolveVisibility();

        var candidates = visibility.Candidates(TenantContext.Candidate.AsNoTracking(), TenantContext.Ticket.AsNoTracking());
        var term = q?.Trim();
        if (!string.IsNullOrEmpty(term))
        {
            var lower = term.ToLowerInvariant();
            var title = char.ToUpperInvariant(lower[0]) + lower[1..];
            var digits = new string(term.Where(char.IsDigit).ToArray());
            var searchDigits = digits.Length >= 3;

            candidates = candidates.Where(x =>
                x.FirstName.ToLower().Contains(lower)
                || x.LastName.ToLower().Contains(lower)
                || (x.FirstName + " " + x.LastName).ToLower().Contains(lower)
                || (x.Email != null && x.Email.ToLower().Contains(lower))
                || (x.Phone != null && x.Phone.Contains(term))
                || (searchDigits && x.Phone != null && x.Phone.Replace(" ", "").Replace("-", "").Replace("(", "").Replace(")", "").Replace("+", "").Replace(".", "").Contains(digits))
                || x.Tags.Contains(term) || x.Tags.Contains(lower) || x.Tags.Contains(title));
            candidates = candidates.OrderBy(x => x.LastName).ThenBy(x => x.FirstName).ThenBy(x => x.Id);
        }
        else
        {
            candidates = candidates.OrderByDescending(x => x.CreatedTimestamp).ThenBy(x => x.Id);
        }

        var rows = await candidates
            .Skip((page - 1) * PageSize)
            .Take(PageSize + 1)
            .Select(x => new { x.Id, x.FirstName, x.LastName, x.Email, x.Phone, x.Source, x.Tags })
            .ToListAsync();
        var pageRows = rows.Take(PageSize).ToList();

        var ids = pageRows.Select(x => x.Id).ToList();
        var applications = ids.Count == 0
            ? []
            : (await visibility.Tickets(TenantContext.Ticket.AsNoTracking())
                    .Where(t => ids.Contains(t.CandidateId))
                    .OrderByDescending(t => t.CreatedTimestamp)
                    .Select(t => new
                    {
                        t.CandidateId,
                        Summary = new RecruiterApplicationSummaryModel
                        {
                            TicketId = t.Id,
                            JobId = t.JobId,
                            JobTitle = t.Job!.Title,
                            StageName = t.CurrentStage!.Name,
                            StageKind = t.CurrentStage.Kind,
                        },
                    })
                    .ToListAsync())
                .GroupBy(x => x.CandidateId)
                .ToDictionary(g => g.Key, g => g.Take(3).Select(x => x.Summary).ToList());

        // Like the web's candidate list, a search is audited as a list view (page 1 only: paging through the same result is one access).
        if (page == 1)
            await auditService.Log(AuditSubjectTypeConstants.Candidate, Guid.Empty, AuditActionConstants.ListView, DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);

        return new RecruiterCandidatePageModel
        {
            Items = pageRows.Select(x => new RecruiterCandidateListItemModel
            {
                Id = x.Id,
                FullName = $"{x.FirstName} {x.LastName}",
                Email = x.Email,
                Phone = x.Phone,
                Source = x.Source,
                Tags = x.Tags,
                Applications = applications.GetValueOrDefault(x.Id) ?? [],
            }).ToList(),
            Page = page,
            PageSize = PageSize,
            HasMore = rows.Count > PageSize,
        };
    }

    public async Task<RecruiterCandidateCardModel> Get(Guid candidateId)
    {
        var nowUtc = DateTime.UtcNow;
        var visibility = await ResolveVisibility();
        var candidate = await LoadVisibleCandidate(visibility, candidateId, nameof(Get));

        var applications = RecruiterTicketCards.Finish(
            await RecruiterTicketCards.Project(visibility.Tickets(TenantContext.Ticket.AsNoTracking())
                    .Where(t => t.CandidateId == candidateId)
                    .OrderByDescending(t => t.CreatedTimestamp))
                .ToListAsync(),
            nowUtc);

        string? specialty = null;
        if (applications.Count > 0)
        {
            var latestJobId = applications[0].JobId;
            specialty = await TenantContext.Job.AsNoTracking().Where(j => j.Id == latestJobId).Select(j => j.Specialty).FirstOrDefaultAsync();
        }

        var notes = TenantContext.CandidateNote.AsNoTracking().Where(n => n.CandidateId == candidateId);
        var noteRows = await notes.OrderByDescending(n => n.CreatedTimestamp).ThenByDescending(n => n.Id).Take(CardNoteCount).ToListAsync();
        var notesTotal = noteRows.Count < CardNoteCount ? noteRows.Count : await notes.CountAsync();
        var lastContact = await notes
            .Where(n => n.Kind == CandidateNoteKindConstants.Call || n.Kind == CandidateNoteKindConstants.Text || n.Kind == CandidateNoteKindConstants.Email)
            .MaxAsync(n => (DateTime?)n.CreatedTimestamp);
        var authors = await LoadUserNames(noteRows.Select(n => n.AuthorUserId));

        var reasons = await TenantContext.OutcomeReason.AsNoTracking()
            .Where(r => r.StageKind == StageKindConstants.Rejected)
            .OrderBy(r => r.Name)
            .Select(r => new RecruiterRejectReasonModel { Id = r.Id, Name = r.Name })
            .ToListAsync();

        var openJobIds = applications.Where(x => x.StageKind is StageKindConstants.Active or StageKindConstants.OnHold).Select(x => x.JobId).Distinct().ToList();
        var checklists = await CredentialChecklists.Build(TenantContext, candidate.Email, openJobIds, DateOnly.FromDateTime(nowUtc));
        var availability = await StaffCandidateAvailabilityService.ForEmail(TenantContext, candidate.Email, nowUtc);
        var referrals = await ReferralCardRows.Build(TenantContext, applications.Select(x => x.TicketId).ToList(), applications.ToDictionary(x => x.TicketId, x => x.JobTitle));

        await auditService.Log(AuditSubjectTypeConstants.Candidate, candidateId, AuditActionConstants.View, DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);

        return new RecruiterCandidateCardModel
        {
            Id = candidate.Id,
            FirstName = candidate.FirstName,
            LastName = candidate.LastName,
            FullName = $"{candidate.FirstName} {candidate.LastName}",
            Email = candidate.Email,
            Phone = candidate.Phone,
            Source = candidate.Source,
            Tags = candidate.Tags,
            Specialty = specialty,
            CreatedAt = candidate.CreatedTimestamp,
            Applications = applications,
            Resume = new RecruiterResumeInfoModel
            {
                HasResume = !string.IsNullOrEmpty(candidate.ResumeUrl),
                FileName = string.IsNullOrEmpty(candidate.ResumeUrl) ? null : candidate.ResumeFileName,
                ContentType = string.IsNullOrEmpty(candidate.ResumeUrl) ? null : ContentTypeFor(candidate.ResumeFileName),
            },
            Notes = noteRows.Select(n => ToNoteModel(n, authors)).ToList(),
            NotesTotal = notesTotal,
            LastContactAt = lastContact,
            RejectReasons = reasons,
            Availability = availability,
            Checklists = applications
                .Where(x => checklists.ContainsKey(x.JobId) && x.StageKind is StageKindConstants.Active or StageKindConstants.OnHold)
                .Select(x => new RecruiterApplicationChecklistModel { TicketId = x.TicketId, JobId = x.JobId, JobTitle = x.JobTitle, Checklist = checklists[x.JobId] })
                .ToList(),
            Referrals = referrals,
        };
    }

    public async Task<RecruiterTimelineModel> GetTimeline(Guid candidateId, int page)
    {
        page = Math.Max(1, page);
        var visibility = await ResolveVisibility();
        var candidate = await LoadVisibleCandidate(visibility, candidateId, nameof(GetTimeline));
        if (page > MaxTimelinePage)
            return new RecruiterTimelineModel { Items = [], Page = page, PageSize = PageSize, HasMore = false };

        // Every source returns its newest `window` entries: enough to fill this page and to know whether another follows.
        var window = (page * PageSize) + 1;
        var tickets = await visibility.Tickets(TenantContext.Ticket.AsNoTracking())
            .Where(t => t.CandidateId == candidateId)
            .Select(t => new { t.Id, t.JobId, JobTitle = t.Job!.Title })
            .ToListAsync();
        var ticketIds = tickets.Select(t => t.Id).ToList();
        var jobTitles = tickets.ToDictionary(t => t.Id, t => (t.JobId, t.JobTitle));

        var events = new List<RecruiterTimelineItemModel>();
        var truncated = false;

        var transitions = ticketIds.Count == 0
            ? []
            : await TenantContext.TicketStageTransition.AsNoTracking()
                .Where(x => ticketIds.Contains(x.TicketId) && !x.WasSkipped)
                .OrderByDescending(x => x.OccurredAt)
                .Take(window)
                .Select(x => new { x.TicketId, x.FromStageId, x.OccurredAt, x.ActorUserId, x.Note, x.IsAutomated, ToStageName = x.ToStage!.Name })
                .ToListAsync();
        truncated |= transitions.Count >= window;
        events.AddRange(transitions.Select(x =>
        {
            var (jobId, jobTitle) = jobTitles[x.TicketId];
            return new RecruiterTimelineItemModel
            {
                Kind = x.FromStageId == null ? RecruiterTimelineKindConstants.Applied : RecruiterTimelineKindConstants.StageChanged,
                OccurredAt = x.OccurredAt,
                Title = x.FromStageId == null ? $"Applied to {jobTitle}" : $"Moved to {x.ToStageName} on {jobTitle}",
                Detail = x.Note,
                JobId = jobId,
                JobTitle = jobTitle,
                TicketId = x.TicketId,
                ActorUserId = x.IsAutomated ? null : x.ActorUserId,
            };
        }));

        var notes = await TenantContext.CandidateNote.AsNoTracking()
            .Where(n => n.CandidateId == candidateId)
            .OrderByDescending(n => n.CreatedTimestamp)
            .Take(window)
            .ToListAsync();
        truncated |= notes.Count >= window;
        events.AddRange(notes.Select(n => new RecruiterTimelineItemModel
        {
            Kind = TimelineKind(n.Kind),
            OccurredAt = n.CreatedTimestamp,
            Title = NoteTitle(n),
            Detail = n.Body == AutoBody(n.Kind, n.Outcome) ? null : n.Body,
            ActorUserId = n.AuthorUserId,
            Outcome = n.Outcome,
            DurationSeconds = n.DurationSeconds,
        }));

        var emails = ticketIds.Count == 0
            ? []
            : await TenantContext.TicketEmail.AsNoTracking()
                .Where(e => ticketIds.Contains(e.TicketId))
                .OrderByDescending(e => e.SentAt)
                .Take(window)
                .Select(e => new { e.TicketId, e.Subject, e.SentAt, e.SentByUserId })
                .ToListAsync();
        truncated |= emails.Count >= window;
        events.AddRange(emails.Select(e => new RecruiterTimelineItemModel
        {
            Kind = RecruiterTimelineKindConstants.EmailSent,
            OccurredAt = e.SentAt,
            Title = "Email sent",
            Detail = e.Subject,
            JobId = jobTitles[e.TicketId].JobId,
            JobTitle = jobTitles[e.TicketId].JobTitle,
            TicketId = e.TicketId,
            ActorUserId = e.SentByUserId,
        }));

        var myParty = await TenantContext.Party.AsNoTracking()
            .Where(p => p.StaffUserId == UserContextService.UserId)
            .Select(p => (Guid?)p.Id)
            .FirstOrDefaultAsync();
        var messages = ticketIds.Count == 0
            ? []
            : await TenantContext.Message.AsNoTracking()
                .Where(m => !m.IsDeleted && m.Conversation!.TicketId != null && ticketIds.Contains(m.Conversation.TicketId.Value))
                .OrderByDescending(m => m.SentTimestamp)
                .Take(window)
                .Select(m => new
                {
                    m.ConversationId,
                    TicketId = m.Conversation!.TicketId!.Value,
                    m.Body,
                    m.SentTimestamp,
                    FromCandidate = m.SenderParty!.CandidateEmail != null,
                    SenderStaffUserId = m.SenderParty.StaffUserId,
                })
                .ToListAsync();
        truncated |= messages.Count >= window;
        var conversationIds = messages.Select(m => m.ConversationId).Distinct().ToList();
        var myConversations = myParty == null || conversationIds.Count == 0
            ? []
            : (await TenantContext.ConversationParticipant.AsNoTracking()
                    .Where(cp => cp.PartyId == myParty && conversationIds.Contains(cp.ConversationId))
                    .Select(cp => cp.ConversationId)
                    .ToListAsync())
                .ToHashSet();
        events.AddRange(messages.Select(m => new RecruiterTimelineItemModel
        {
            Kind = m.FromCandidate ? RecruiterTimelineKindConstants.MessageFromCandidate : RecruiterTimelineKindConstants.MessageToCandidate,
            OccurredAt = m.SentTimestamp,
            Title = m.FromCandidate ? "Message from the candidate" : "Message to the candidate",
            // The text of a conversation is for its participants only; everyone else sees that it happened.
            Detail = myConversations.Contains(m.ConversationId) ? Preview(m.Body) : null,
            JobId = jobTitles[m.TicketId].JobId,
            JobTitle = jobTitles[m.TicketId].JobTitle,
            TicketId = m.TicketId,
            ActorUserId = m.FromCandidate ? null : m.SenderStaffUserId,
        }));

        // The oldest entry of all: only worth adding when no source was cut off, otherwise older entries may exist that it would wrongly precede.
        if (!truncated)
            events.Add(new RecruiterTimelineItemModel { Kind = RecruiterTimelineKindConstants.Created, OccurredAt = candidate.CreatedTimestamp, Title = "Candidate added" });

        var ordered = events.OrderByDescending(x => x.OccurredAt).ThenBy(x => x.Kind).ToList();
        var pageItems = ordered.Skip((page - 1) * PageSize).Take(PageSize).ToList();

        var names = await LoadUserNames(pageItems.Where(x => x.ActorUserId != null).Select(x => x.ActorUserId!.Value));
        foreach (var item in pageItems.Where(x => x.ActorUserId != null))
            item.ActorName = names.GetValueOrDefault(item.ActorUserId!.Value);

        return new RecruiterTimelineModel { Items = pageItems, Page = page, PageSize = PageSize, HasMore = ordered.Count > page * PageSize };
    }

    public async Task<RecruiterNoteModel> AddNote(Guid candidateId, MobileAddNoteModel model)
    {
        model.Validate();
        return await Append(candidateId, nameof(AddNote), model.Kind, null, null, model.Body.Trim());
    }

    public async Task<RecruiterNoteModel> LogContact(Guid candidateId, MobileContactLogModel model)
    {
        model.Validate();
        var body = string.IsNullOrWhiteSpace(model.Note) ? AutoBody(model.Kind, model.Outcome) : model.Note.Trim();
        return await Append(candidateId, nameof(LogContact), model.Kind, model.Outcome, model.DurationSeconds, body);
    }

    public async Task<RecruiterResumeFileModel> GetResume(Guid candidateId)
    {
        var visibility = await ResolveVisibility();
        var candidate = await LoadVisibleCandidate(visibility, candidateId, nameof(GetResume));
        if (string.IsNullOrEmpty(candidate.ResumeUrl))
            throw new EntityNotFoundException(nameof(GetResume));

        var stored = await resumeStorageService.Read(candidate.ResumeUrl);
        if (stored == null)
            throw new EntityNotFoundException(nameof(GetResume));

        await auditService.Log(AuditSubjectTypeConstants.Candidate, candidateId, AuditActionConstants.View, DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);

        return new RecruiterResumeFileModel
        {
            Content = stored.Value.Bytes,
            ContentType = stored.Value.ContentType,
            FileName = string.IsNullOrEmpty(candidate.ResumeFileName) ? "resume" : candidate.ResumeFileName,
        };
    }

    private async Task<RecruiterNoteModel> Append(
        Guid candidateId, string operation, CandidateNoteKindConstants kind, CandidateContactOutcomeConstants? outcome, int? durationSeconds, string body)
    {
        var exists = await TenantContext.Candidate.AsNoTracking().AnyAsync(x => x.Id == candidateId);
        if (!exists)
            throw new EntityNotFoundException(operation);

        var note = new TenantEntity.CandidateNote
        {
            CandidateId = candidateId,
            AuthorUserId = UserContextService.UserId,
            Body = body,
            Kind = kind,
            Outcome = outcome,
            DurationSeconds = durationSeconds,
        };
        TenantContext.CandidateNote.Add(note);
        await TenantContext.SaveChangesAsync();

        var names = await LoadUserNames([note.AuthorUserId]);
        return ToNoteModel(note, names);
    }

    private async Task<RecruiterVisibility> ResolveVisibility()
    {
        var userId = UserContextService.UserId;
        var permissions = await userAccountService.GetEffectivePermissions(userId);
        return await RecruiterVisibility.Resolve(jobAuthorizationService, userId, permissions);
    }

    private async Task<TenantEntity.Candidate> LoadVisibleCandidate(RecruiterVisibility visibility, Guid candidateId, string operation)
    {
        var candidate = await visibility.Candidates(TenantContext.Candidate.AsNoTracking(), TenantContext.Ticket.AsNoTracking())
            .FirstOrDefaultAsync(x => x.Id == candidateId);
        return candidate.ThrowIfNotFound(operation);
    }

    private async Task<Dictionary<Guid, string>> LoadUserNames(IEnumerable<Guid> userIds)
    {
        var ids = userIds.Distinct().ToList();
        if (ids.Count == 0)
            return [];

        return (await TenantContext.UserAccount.AsNoTracking()
                .Where(u => ids.Contains(u.UserId))
                .Select(u => new { u.UserId, u.FirstName, u.LastName })
                .ToListAsync())
            .ToDictionary(u => u.UserId, u => $"{u.FirstName} {u.LastName}".Trim());
    }

    private static RecruiterNoteModel ToNoteModel(TenantEntity.CandidateNote note, Dictionary<Guid, string> authors) => new()
    {
        Id = note.Id,
        Kind = note.Kind,
        Body = note.Body,
        Outcome = note.Outcome,
        DurationSeconds = note.DurationSeconds,
        AuthorUserId = note.AuthorUserId,
        AuthorName = authors.GetValueOrDefault(note.AuthorUserId),
        CreatedAt = note.CreatedTimestamp,
    };

    /// <summary>The text of a logged contact when the recruiter wrote no note ("Call: Connected").</summary>
    internal static string AutoBody(CandidateNoteKindConstants kind, CandidateContactOutcomeConstants? outcome)
        => outcome == null ? kind.ToString() : $"{kind}: {outcome}";

    private static string NoteTitle(TenantEntity.CandidateNote note) => note.Kind switch
    {
        CandidateNoteKindConstants.Note => "Note added",
        CandidateNoteKindConstants.Call => note.Outcome == null ? "Call" : $"Call: {note.Outcome}",
        CandidateNoteKindConstants.Text => note.Outcome == null ? "Text" : $"Text: {note.Outcome}",
        CandidateNoteKindConstants.Email => note.Outcome == null ? "Email logged" : $"Email logged: {note.Outcome}",
        _ => "Voice note",
    };

    private static RecruiterTimelineKindConstants TimelineKind(CandidateNoteKindConstants kind) => kind switch
    {
        CandidateNoteKindConstants.Call => RecruiterTimelineKindConstants.Call,
        CandidateNoteKindConstants.Text => RecruiterTimelineKindConstants.Text,
        CandidateNoteKindConstants.Email => RecruiterTimelineKindConstants.EmailLogged,
        CandidateNoteKindConstants.VoiceNote => RecruiterTimelineKindConstants.VoiceNote,
        _ => RecruiterTimelineKindConstants.Note,
    };

    private static string Preview(string body)
    {
        var text = body.Trim();
        return text.Length <= MessagePreviewLength ? text : text[..MessagePreviewLength] + "...";
    }

    private static string ContentTypeFor(string? fileName) => Path.GetExtension(fileName ?? string.Empty).ToLowerInvariant() switch
    {
        ".pdf" => "application/pdf",
        ".doc" => "application/msword",
        ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        _ => "application/octet-stream",
    };
}
