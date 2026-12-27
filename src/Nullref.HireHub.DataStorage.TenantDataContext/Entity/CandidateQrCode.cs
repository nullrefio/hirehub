namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// The code behind a candidate's "My QR" (MOBILE-APP-PLAN.md section 11 phase 3, badge scan at events): an opaque, unguessable, short-lived token that stands for the candidate (<see cref="PartyId"/>, their email in this
/// tenant) and nothing else. The QR the app draws is <c>https://hirehub.cc/app/badge/{Code}</c>; no name, email or id is in it. A recruiter of the same agency sends the code to the server, which resolves it to the
/// candidate; a code of another agency, an unknown or an expired one is indistinguishable (404). Write only through ICandidateQrService.
/// </summary>
public class CandidateQrCode : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int Code = 16;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    /// <summary>The candidate the code stands for. Leading column of the "my current code" index.</summary>
    [Required]
    [Indexed(name: "CandidateQrCodePartyIdExpiresAt", columnIndex: 0)]
    public Guid PartyId { get; set; }

    /// <summary>The unguessable token (upper-case base32, 12 characters from a cryptographic generator). Unique in the tenant.</summary>
    [Required]
    [MaxLength(MaxLengthValues.Code)]
    [Indexed(isUnique: true)]
    public string Code { get; set; } = string.Empty;

    /// <summary>After this instant the code resolves to nothing.</summary>
    [Required]
    [Indexed(name: "CandidateQrCodePartyIdExpiresAt", columnIndex: 1)]
    public DateTime ExpiresAt { get; set; }

    public virtual Party? Party { get; set; }
}
