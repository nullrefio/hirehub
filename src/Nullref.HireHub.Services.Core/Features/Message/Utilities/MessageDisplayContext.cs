using Nullref.HireHub.Services.Core.Features.Message.Models;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Message.Utilities;

internal sealed record StaffRow(Guid UserId, string FirstName, string LastName, string Email);

internal sealed record CandidateNameRow(string Email, string FirstName, string LastName);

internal sealed record TicketRow(Guid TicketId, Guid CandidateId, string CandidateFirstName, string CandidateLastName, string JobTitle);

/// <summary>
/// Everything needed to turn conversations into display models without further queries: the
/// participant parties, the recruiters' and candidates' names, and the tickets' job titles. Loaded
/// once per request by <see cref="ConversationEngine"/> for the conversations it is about to map.
/// </summary>
internal sealed class MessageDisplayContext
{
    public const string DeletedAccountDisplayName = "Deleted account";
    public const string FormerCandidateDisplayName = "Former candidate";

    public Dictionary<Guid, TenantEntity.Party> Parties { get; init; } = [];

    public Dictionary<Guid, StaffRow> Staff { get; init; } = [];

    /// <summary>Newest Candidate row's full name per lower-cased email.</summary>
    public Dictionary<string, string> CandidateNamesByEmail { get; init; } = [];

    public Dictionary<Guid, TicketRow> Tickets { get; init; } = [];

    /// <summary>True for the staff service: the candidate participant then carries the Candidate id
    /// of the conversation's ticket, so the recruiter UI can link to the profile.</summary>
    public bool ExposeCandidateId { get; init; }

    public string? JobTitle(Guid? ticketId)
        => ticketId != null && Tickets.TryGetValue(ticketId.Value, out var ticket) ? ticket.JobTitle : null;

    public string DisplayName(Guid partyId, Guid? ticketId)
    {
        if (!Parties.TryGetValue(partyId, out var party))
            return DeletedAccountDisplayName;

        if (party.StaffUserId is { } userId)
        {
            if (!Staff.TryGetValue(userId, out var staff))
                return DeletedAccountDisplayName;

            var name = $"{staff.FirstName} {staff.LastName}".Trim();
            return name.Length > 0 ? name : staff.Email;
        }

        if (party.CandidateEmail is { } email)
        {
            if (CandidateNamesByEmail.TryGetValue(email, out var candidateName))
                return candidateName;

            if (ticketId != null && Tickets.TryGetValue(ticketId.Value, out var ticket))
            {
                var name = $"{ticket.CandidateFirstName} {ticket.CandidateLastName}".Trim();
                if (name.Length > 0)
                    return name;
            }

            return FormerCandidateDisplayName;
        }

        return DeletedAccountDisplayName;
    }

    public MessagePartyTypeConstants PartyType(Guid partyId)
    {
        if (!Parties.TryGetValue(partyId, out var party))
            return MessagePartyTypeConstants.Unknown;

        if (party.StaffUserId != null)
            return MessagePartyTypeConstants.Staff;

        return party.CandidateEmail != null ? MessagePartyTypeConstants.Candidate : MessagePartyTypeConstants.Unknown;
    }

    /// <summary>The address of the party itself: the recruiter's account email or the candidate's
    /// own email. Only ever handed out for the caller's own participant row.</summary>
    public string? OwnEmail(Guid partyId)
    {
        if (!Parties.TryGetValue(partyId, out var party))
            return null;

        if (party.StaffUserId is { } userId)
            return Staff.TryGetValue(userId, out var staff) ? staff.Email : null;

        return party.CandidateEmail;
    }
}
