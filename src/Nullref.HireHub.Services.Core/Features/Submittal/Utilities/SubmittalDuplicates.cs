using Nullref.HireHub.Services.Core.Features.Submittal.Models;
using Nullref.HireHub.Services.Core.Features.Ticket.Utilities;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.Services.Core.Features.Submittal.Utilities;

/// <summary>
/// "Has anyone here already sent this candidate to this client?" (Chunk 58c). One query shape for the submit dialog, the ticket drawer, <c>SubmittalService.Create</c> and the workflow engine's company policy
/// (<c>TransitionRuleEvaluationService</c>), so the warning and the refusal can never disagree. Matches a submittal when its ticket's candidate is the same record OR has the same email address (the same person entered
/// twice), the job is at the same client (any facility), it was sent inside the window and it is not withdrawn (<see cref="SubmittalDuplicateRules"/>).
/// </summary>
public static class SubmittalDuplicates
{
    /// <summary>The most matches returned; the warning names the newest.</summary>
    public const int MaxMatches = 5;

    /// <summary>The company's two settings; the defaults (90 days, warn only) when the tenant has no Company row.</summary>
    public static async Task<(int OwnershipDays, bool Block)> LoadSettings(TenantDataContextType context)
    {
        var rows = await context.Company.AsNoTracking().Select(x => new { x.SubmittalOwnershipDays, x.BlockDuplicateSubmittals }).Take(1).ToListAsync();
        return rows.Count == 0 ? (SubmittalDuplicateRules.DefaultOwnershipDays, false) : (rows[0].SubmittalOwnershipDays, rows[0].BlockDuplicateSubmittals);
    }

    /// <summary>The earlier submittals of the ticket's candidate to the ticket's client, newest first. Empty when the job has no facility (no client to protect) or nothing matches. A job the viewer cannot see (confidential) has its title
    /// left out; pass <c>null</c> as <paramref name="visibility"/> when there is no viewer (the workflow engine): every confidential job's title is then left out.</summary>
    public static async Task<SubmittalDuplicateCheckModel> Find(TenantDataContextType context, Guid ticketId, DateTime nowUtc, int ownershipDays, TicketVisibility? visibility)
    {
        var result = new SubmittalDuplicateCheckModel { TicketId = ticketId, OwnershipDays = ownershipDays };

        var ticket = await context.Ticket.AsNoTracking()
            .Where(x => x.Id == ticketId)
            .Select(x => new
            {
                x.CandidateId,
                x.Candidate!.Email,
                ClientId = x.Job!.ClientFacility != null ? x.Job.ClientFacility.ClientId : (Guid?)null,
                ClientName = x.Job.ClientFacility != null ? x.Job.ClientFacility.Client!.Name : null,
            })
            .FirstOrDefaultAsync();
        if (ticket?.ClientId is not { } clientId)
            return result;

        result.ClientId = clientId;
        result.ClientName = ticket.ClientName;

        var candidateId = ticket.CandidateId;
        var email = SubmittalDuplicateRules.NormalizeEmail(ticket.Email);
        var cutoff = SubmittalDuplicateRules.Cutoff(nowUtc, ownershipDays);

        var rows = await context.Submittal.AsNoTracking()
            .Where(s => s.SubmittedAt >= cutoff
                && s.Status != SubmittalStatusConstants.Withdrawn
                && s.Ticket!.Job!.ClientFacility != null
                && s.Ticket.Job.ClientFacility.ClientId == clientId
                && (s.Ticket.CandidateId == candidateId
                    || (email != null && s.Ticket.Candidate!.Email != null && s.Ticket.Candidate.Email.Trim().ToLower() == email)))
            .OrderByDescending(s => s.SubmittedAt).ThenByDescending(s => s.Id)
            .Take(MaxMatches)
            .Select(s => new MatchRow
            {
                SubmittalId = s.Id,
                TicketId = s.TicketId,
                SubmittedAt = s.SubmittedAt,
                SubmittedByUserId = s.SubmittedByUserId,
                Status = s.Status,
                SameRecord = s.Ticket!.CandidateId == candidateId,
                JobTitle = s.Ticket.Job!.Title,
                JobIsConfidential = s.Ticket.Job.IsConfidential,
                FacilityName = s.Ticket.Job.ClientFacility!.Name,
            })
            .ToListAsync();
        if (rows.Count == 0)
            return result;

        var seenConfidential = new HashSet<Guid>();
        var confidentialTicketIds = rows.Where(x => x.JobIsConfidential).Select(x => x.TicketId).Distinct().ToList();
        if (confidentialTicketIds.Count > 0 && visibility != null)
        {
            seenConfidential = (await visibility.Apply(context.Ticket.AsNoTracking())
                    .Where(t => confidentialTicketIds.Contains(t.Id))
                    .Select(t => t.Id)
                    .ToListAsync())
                .ToHashSet();
        }

        var userIds = rows.Select(x => x.SubmittedByUserId).Distinct().ToList();
        var users = (await context.UserAccount.AsNoTracking()
                .Where(x => userIds.Contains(x.UserId))
                .Select(x => new { x.UserId, x.FirstName, x.LastName })
                .ToListAsync())
            .ToDictionary(x => x.UserId, x => $"{x.FirstName} {x.LastName}".Trim());

        result.Items = rows.Select(x =>
        {
            var hidden = x.JobIsConfidential && !seenConfidential.Contains(x.TicketId);
            var by = users.GetValueOrDefault(x.SubmittedByUserId);
            return new SubmittalDuplicateModel
            {
                SubmittalId = x.SubmittalId,
                SubmittedAt = x.SubmittedAt,
                SubmittedByUserId = x.SubmittedByUserId,
                SubmittedByName = by,
                ClientName = ticket.ClientName,
                FacilityName = x.FacilityName,
                JobTitle = hidden ? null : x.JobTitle,
                Status = x.Status,
                IsThisTicket = x.TicketId == ticketId,
                MatchedByEmail = !x.SameRecord,
                Message = SubmittalDuplicateRules.Message(ticket.ClientName, by, x.SubmittedAt, x.JobTitle, hidden, !x.SameRecord, nowUtc),
            };
        }).ToList();
        return result;
    }

    private sealed class MatchRow
    {
        public Guid SubmittalId { get; init; }
        public Guid TicketId { get; init; }
        public DateTime SubmittedAt { get; init; }
        public Guid SubmittedByUserId { get; init; }
        public SubmittalStatusConstants Status { get; init; }
        public bool SameRecord { get; init; }
        public string JobTitle { get; init; } = string.Empty;
        public bool JobIsConfidential { get; init; }
        public string FacilityName { get; init; } = string.Empty;
    }
}
