namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// A messaging identity: exactly one of a recruiter site user or a candidate (an exclusive arc,
/// enforced in MessagePartyResolver rather than by a check constraint). Conversations,
/// participants and messages point at a Party, never at UserAccount/Candidate directly, so one
/// thread model serves both sides. Created lazily the first time an account takes part in a
/// conversation.
///
/// A recruiter is identified by <see cref="StaffUserId"/> (UserAccount.UserId). A candidate has no
/// account row and Candidate.Email is not unique (CANDIDATE-HUB-PLAN.md §2.3), so the candidate
/// identity is the lower-cased, trimmed <see cref="CandidateEmail"/> (the tenant is implicit in the
/// schema), which is exactly what a candidate hub session carries. Neither column is a foreign
/// key: there is nothing unique to point at on the candidate side, and a Party must outlive the
/// UserAccount it was created for so the other participants still see the thread.
/// </summary>
public class Party : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int CandidateEmail = 300;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    /// <summary>UserAccount.UserId of the recruiter this party is; null for a candidate party.
    /// Unique where set (fluent partial index in PartyConfiguration).</summary>
    public Guid? StaffUserId { get; set; }

    /// <summary>Trimmed, lower-case email of the candidate this party is; null for a staff party.
    /// Unique where set (fluent partial index in PartyConfiguration).</summary>
    [MaxLength(MaxLengthValues.CandidateEmail)]
    public string? CandidateEmail { get; set; }

    public virtual List<ConversationParticipant> ConversationParticipantList { get; set; } = [];

    public virtual List<Message> SentMessageList { get; set; } = [];
}
