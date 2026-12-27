namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// An outside system (a job board, a partner) that talks to the tenant through the IntegrationApi
/// host (Chunk 46, INTEGRATION-API-SPEC.md section 4). Every API token bound to it acts as this client:
/// it namespaces the external ids the client sends, gives rotating tokens one stable identity, and
/// names the source of what it creates. <see cref="IsActive"/> is the kill switch: while false,
/// every request from the client's tokens is answered 403 <c>integration_client_inactive</c>.
///
/// The tokens themselves live in the ADMIN database (<c>ApiToken.IntegrationClientId</c>, no foreign
/// key across the databases), so "the client's tokens" and "last seen" are read from there.
/// <see cref="Slug"/> is immutable after creation (a deliberate decision: boards can key off it) and
/// unique (fluent index in IntegrationClientConfiguration). Write only through
/// IIntegrationClientService, which also evicts the client from the IntegrationApi's client cache.
/// </summary>
public class IntegrationClient : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int Name = 150;
        public const int Slug = 50;
        public const int SourceLabel = 100;
        public const int Description = 500;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    /// <summary>Display name, e.g. "Northwind Therapy Partners".</summary>
    [Required]
    [MaxLength(MaxLengthValues.Name)]
    public string Name { get; set; } = string.Empty;

    /// <summary>Lower-case letters, digits and single hyphens (<c>northwind-therapy</c>). Unique per
    /// tenant; never changes after creation.</summary>
    [Required]
    [MaxLength(MaxLengthValues.Slug)]
    public string Slug { get; set; } = string.Empty;

    /// <summary>Written to <c>Candidate.Source</c> for candidates the client creates and to
    /// <c>Ticket.Source</c> (later chunks).</summary>
    [Required]
    [MaxLength(MaxLengthValues.SourceLabel)]
    public string SourceLabel { get; set; } = string.Empty;

    /// <summary>The kill switch: false means every request of the client's tokens gets 403.</summary>
    [Required]
    public bool IsActive { get; set; } = true;

    /// <summary>Pipeline for jobs the client pushes; null means the tenant's default pipeline.</summary>
    public Guid? DefaultPipelineId { get; set; }

    public virtual Pipeline? DefaultPipeline { get; set; }

    /// <summary>Recruiter assigned to pushed jobs (through JobService.SetRecruiter). Deliberately not a
    /// foreign key, like Job.RecruiterUserId; the service validates it on write.</summary>
    public Guid? DefaultRecruiterUserId { get; set; }

    [MaxLength(MaxLengthValues.Description)]
    public string? Description { get; set; }

    /// <summary>Opt-in (Chunk 46c, owner decision 2026-09-29; default off): when true the client may read
    /// <c>/postings</c> and its questions, which is every publicly visible job (IsPosted, IsOpen, not
    /// confidential), including jobs of other clients and HireHub's own. When false those endpoints answer 403
    /// <c>postings_not_enabled</c>. Applies to reading only; it is not needed to push the client's own jobs.</summary>
    [Required]
    public bool CanReadPostings { get; set; }

    /// <summary>Opt-in (M20; default off): when true the client may push and manage its staff users through <c>/users</c>
    /// (a UserAccount per external user, linked by an ExternalReference of type User). When false every <c>/users</c> route
    /// answers 403 <c>users_not_enabled</c>. Users are the most sensitive thing a client can write, so staff switch it on.</summary>
    [Required]
    public bool CanManageUsers { get; set; }

    /// <summary>M20, default true: a user the client creates (no password yet) is emailed a set-password link. Turn it off when
    /// the company's staff sign in some other way or will be invited by hand.</summary>
    [Required]
    public bool SendUserInvites { get; set; } = true;

    /// <summary>M20, default false: when the email of a pushed user already belongs to a HireHub user nobody linked to a client, the push
    /// is refused (409 <c>email_belongs_to_non_integration_user</c>). When true the person is LINKED instead of duplicated (roles
    /// are only added, never removed; a user holding an administrative permission is never linked).</summary>
    [Required]
    public bool LinkExistingUsers { get; set; }

    /// <summary>M20: the HireHub role a pushed user gets when the push names no external role. Deliberately not a foreign key,
    /// like <see cref="DefaultRecruiterUserId"/>; the service validates it on write. Null means the built-in non-editable "Manager"
    /// role (view and move candidates, no administration) when the tenant still has it, else no role at all.</summary>
    public Guid? DefaultUserRoleId { get; set; }

    /// <summary>M20: which HireHub role each of the client's own role keys means (<c>{ "recruiter": roleId }</c>), compared
    /// case-insensitively. A key that is not listed is refused with 422 <c>role_not_mapped</c>, and a role holding an
    /// administrative permission can never be listed (IntegrationUserRoleRules.PrivilegedPermissions).</summary>
    [Required]
    public List<IntegrationClientUserRole> UserRoleMapping { get; set; } = [];
}

/// <summary>One entry of <see cref="IntegrationClient.UserRoleMapping"/>: a plain POCO declared here (CONVENTIONS.md A11), persisted as jsonb.</summary>
[ModelIgnore]
public class IntegrationClientUserRole
{
    public const int MaxExternalRoleLength = 100;

    /// <summary>The client's role key as it sends it (<c>recruiter</c>, <c>hiring_manager</c>).</summary>
    public string ExternalRole { get; set; } = string.Empty;

    /// <summary>The HireHub role it grants.</summary>
    public Guid RoleId { get; set; }
}
