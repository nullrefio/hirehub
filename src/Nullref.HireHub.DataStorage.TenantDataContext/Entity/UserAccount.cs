using System.ComponentModel.DataAnnotations.Schema;
using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// A login-able HireHub user within this tenant. PK is "UserId", not "Id" — matches
/// UserMapping.UserId in the Admin DB 1:1 (CONVENTIONS.md §10). RoleList is a JSON column of
/// Role.Id references, NOT a join table (CONVENTIONS.md §9).
/// </summary>
public class UserAccount : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int FirstName = 100;
        public const int LastName = 100;
        public const int Email = 300;
    }

    public UserAccount() { }

    public UserAccount(Guid userId) : this() => UserId = userId.ThrowIfEmpty();

    [PrimaryKeyExtended(clustered: false)]
    public Guid UserId { get; internal set; } = Guid.NewGuid();

    [Required]
    [MaxLength(MaxLengthValues.Email)]
    [Indexed(isUnique: true)]
    public string Email { get; set; } = string.Empty;

    [Required]
    [MaxLength(MaxLengthValues.FirstName)]
    public string FirstName { get; set; } = string.Empty;

    [Required]
    [MaxLength(MaxLengthValues.LastName)]
    public string LastName { get; set; } = string.Empty;

    [Required]
    public bool IsActive { get; set; } = true;

    /// <summary>JSON list of Role.Id — the union of each referenced Role.Permissions is this
    /// user's effective permission set (CONVENTIONS.md §9).</summary>
    [Required]
    public List<Guid> RoleList { get; set; } = [];

    /// <summary>BCrypt/PBKDF2 password hash for local login (see Auth feature/TokenService).</summary>
    [MaxLength(500)]
    public string? PasswordHash { get; set; }

    public DateTime? LastLoginAtUtc { get; set; }

    /// <summary>Chunk 55a: where this user lands after signing in. The user's own choice (PUT /users/me); Desk (the My Desk page) unless they keep the board. Stored as a number, default 0.</summary>
    [Required]
    public StaffLandingPageConstants LandingPage { get; set; } = StaffLandingPageConstants.Desk;

    [NotMapped]
    public string FullName => $"{FirstName} {LastName}".Trim();
}
