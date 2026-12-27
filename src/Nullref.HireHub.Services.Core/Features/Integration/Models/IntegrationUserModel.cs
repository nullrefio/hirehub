using System.ComponentModel.DataAnnotations;
using Nullref.Common.ModelBases.Exceptions;

namespace Nullref.HireHub.Services.Core.Features.Integration.Models;

/// <summary>
/// One staff user a client pushes (INTEGRATION-API-SPEC.md 6.7, M20), the fields of an item of <c>POST /users:batch</c> (<see cref="BatchIntegrationUserItemModel"/>;
/// there is no single-user write route). A FULL replace of the
/// profile fields the client owns (name, phone, title, external roles), with two exceptions: <see cref="IsActive"/> left out means
/// "unchanged" (true for a new user), so a replay of an old payload can never switch a deactivated user back on, and
/// <see cref="SourceUpdatedAt"/> is kept when omitted. The email is the sign-in name and the HireHub federation key: it is set when
/// the user is created and cannot be changed by the integration afterwards (409 <c>email_cannot_change</c>).
/// </summary>
public class UpsertIntegrationUserModel : AbstractValidatableModel, IModel
{
    public const int NameMaxLength = DataStorage.TenantDataContext.Entity.UserAccount.MaxLengthValues.FirstName;
    public const int EmailMaxLength = DataStorage.TenantDataContext.Entity.UserAccount.MaxLengthValues.Email;
    public const int PhoneMaxLength = 40;
    public const int TitleMaxLength = 150;
    public const int MaxExternalRoles = 10;

    [Required]
    [System.ComponentModel.Description("Required, up to 300 characters. The person's sign-in name; trimmed and lower-cased. Cannot be changed after the user exists.")]
    public string Email { get; set; } = string.Empty;
    [Required]
    [System.ComponentModel.Description("Required, up to 100 characters.")]
    public string FirstName { get; set; } = string.Empty;
    [Required]
    [System.ComponentModel.Description("Required, up to 100 characters.")]
    public string LastName { get; set; } = string.Empty;
    [System.ComponentModel.Description("Up to 40 characters. Kept as your client's own record of the user.")]
    public string? Phone { get; set; }
    [System.ComponentModel.Description("Up to 150 characters, for example \"Senior Recruiter\". Kept as your client's own record of the user.")]
    public string? Title { get; set; }
    /// <summary>The client's own role keys. Each must be mapped by staff to a HireHub role (422 <c>role_not_mapped</c> otherwise); none means the client's default role.</summary>
    [System.ComponentModel.Description("Your own role keys for the user (at most 10, each up to 100 characters). Each key must be mapped to a HireHub role on your integration client (422 role_not_mapped otherwise); leave the list out or empty to give the client's default role. Roles that carry administrative permissions can never be granted through the API.")]
    public List<string>? ExternalRoles { get; set; }
    /// <summary>Null means unchanged (true for a new user).</summary>
    [System.ComponentModel.Description("Whether the person may use HireHub. Leave it out to keep the current state (a new user is active). false deactivates the account and ends every session; true reactivates an account that an integration deactivated (an account a HireHub administrator disabled stays disabled: 409 user_disabled_in_hirehub).")]
    public bool? IsActive { get; set; }
    [System.ComponentModel.Description("When the user last changed in YOUR system (UTC); an older write is ignored (item status Ignored, applied: false).")]
    public DateTime? SourceUpdatedAt { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if ((FirstName?.Trim().Length ?? 0) > NameMaxLength)
            yield return Length(nameof(FirstName), NameMaxLength);
        if ((LastName?.Trim().Length ?? 0) > NameMaxLength)
            yield return Length(nameof(LastName), NameMaxLength);

        var email = Email?.Trim();
        if (!string.IsNullOrEmpty(email))
        {
            if (email.Length > EmailMaxLength)
                yield return Length(nameof(Email), EmailMaxLength);
            else if (!new EmailAddressAttribute().IsValid(email))
                yield return new ValidationResult("email must be a valid email address.", [nameof(Email)]);
        }

        if ((Phone?.Trim().Length ?? 0) > PhoneMaxLength)
            yield return Length(nameof(Phone), PhoneMaxLength);
        if ((Title?.Trim().Length ?? 0) > TitleMaxLength)
            yield return Length(nameof(Title), TitleMaxLength);

        if (ExternalRoles != null)
        {
            if (ExternalRoles.Count > MaxExternalRoles)
                yield return new ValidationResult($"externalRoles may hold at most {MaxExternalRoles} roles.", [nameof(ExternalRoles)]);

            foreach (var role in ExternalRoles)
            {
                var key = role?.Trim() ?? string.Empty;
                if (key.Length == 0 || key.Length > DataStorage.TenantDataContext.Entity.IntegrationClientUserRole.MaxExternalRoleLength)
                {
                    yield return new ValidationResult($"each external role must be 1 to {DataStorage.TenantDataContext.Entity.IntegrationClientUserRole.MaxExternalRoleLength} characters.", [nameof(ExternalRoles)]);
                    break;
                }
            }
        }
    }

    private static ValidationResult Length(string member, int max)
        => new($"{member} must be {max} characters or fewer.", [member]);
}

/// <summary>One item of <c>POST /users:batch</c>: the user's own external id and the user's fields (<see cref="UpsertIntegrationUserModel"/>).</summary>
public class BatchIntegrationUserItemModel : UpsertIntegrationUserModel
{
    [Required]
    [System.ComponentModel.Description("Your id for the user: 1 to 100 characters from A-Z, a-z, 0-9, '.', '_', ':' and '-', case-sensitive.")]
    public string ExternalId { get; set; } = string.Empty;
}

/// <summary>The body of <c>POST /users:batch</c>, the only way to create or change users: up to <see cref="MaxItems"/> users, applied in order, each independent of the others.</summary>
public class BatchUpsertIntegrationUsersModel : AbstractValidatableModel, IModel
{
    public const int MaxItems = 100;

    [Required]
    [System.ComponentModel.Description("1 to 100 users. Items are independent: one that fails does not stop or undo the others.")]
    public List<BatchIntegrationUserItemModel> Items { get; set; } = [];

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        // Only the envelope is validated here; every item is validated on its own so that one bad item cannot refuse the whole batch.
        if (Items == null || Items.Count == 0)
            yield return new ValidationResult("items must hold at least one user.", [nameof(Items)]);
        else if (Items.Count > MaxItems)
            yield return new ValidationResult($"items may hold at most {MaxItems} users.", [nameof(Items)]);
        else if (Items.Any(x => x == null))
            yield return new ValidationResult("items must not contain null.", [nameof(Items)]);
    }
}

/// <summary>One user named by the client's own external id in <c>POST /users:deactivate</c>, <c>:reactivate</c> or <c>:invite</c>.</summary>
public class IntegrationUserActionItemModel
{
    [Required]
    [System.ComponentModel.Description("Your id for the user: 1 to 100 characters from A-Z, a-z, 0-9, '.', '_', ':' and '-', case-sensitive.")]
    public string ExternalId { get; set; } = string.Empty;
}

/// <summary>
/// The body of <c>POST /users:deactivate</c>, <c>POST /users:reactivate</c> and <c>POST /users:invite</c> (there are no single-user state routes):
/// up to <see cref="MaxItems"/> users named by external id, handled in order, each independent of the others.
/// </summary>
public class IntegrationUserActionBatchModel : AbstractValidatableModel, IModel
{
    public const int MaxItems = 250;

    [Required]
    [System.ComponentModel.Description("1 to 250 users, each named by your external id. Items are independent: one that fails does not stop or undo the others; the same external id twice in one request fails the later one (duplicate_in_batch).")]
    public List<IntegrationUserActionItemModel> Items { get; set; } = [];

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        // Only the envelope is validated here; every item is checked on its own so that one bad item cannot refuse the whole batch.
        if (Items == null || Items.Count == 0)
            yield return new ValidationResult("items must hold at least one user.", [nameof(Items)]);
        else if (Items.Count > MaxItems)
            yield return new ValidationResult($"items may hold at most {MaxItems} users.", [nameof(Items)]);
        else if (Items.Any(x => x == null))
            yield return new ValidationResult("items must not contain null.", [nameof(Items)]);
    }
}

/// <summary>A role a user holds in HireHub, as the client may see it (the roles its own mapping grants).</summary>
public class IntegrationUserRoleModel : AbstractValidatableModel, IModel
{
    [Required]
    [System.ComponentModel.Description("HireHub's id of the role.")]
    public Guid RoleId { get; set; }
    [Required]
    [System.ComponentModel.Description("The role's name in HireHub.")]
    public string Name { get; set; } = string.Empty;
}

/// <summary>
/// A user as one integration client sees it (INTEGRATION-API-SPEC.md 6.7): the <c>user</c> of a batch item result (<c>POST /users:batch</c>,
/// <c>:deactivate</c>, <c>:reactivate</c>, <c>:invite</c>) and the response of <c>GET</c> and the list. The profile fields are what THIS client last sent (kept on its ExternalReference), the state and roles are the
/// HireHub account's.
/// </summary>
public class IntegrationUserModel : AbstractValidatableModel, IModel
{
    [Required]
    [System.ComponentModel.Description("HireHub's id for the user. Use it nowhere in the API: reference users by your own external id.")]
    public Guid UserId { get; set; }
    [Required]
    [System.ComponentModel.Description("Your id for the user.")]
    public string ExternalId { get; set; } = string.Empty;
    [Required]
    [System.ComponentModel.Description("The sign-in email of the HireHub account.")]
    public string Email { get; set; } = string.Empty;
    [Required]
    [System.ComponentModel.Description("As your client last sent it.")]
    public string FirstName { get; set; } = string.Empty;
    [Required]
    [System.ComponentModel.Description("As your client last sent it.")]
    public string LastName { get; set; } = string.Empty;
    [System.ComponentModel.Description("As your client last sent it; null when you never sent one.")]
    public string? Phone { get; set; }
    [System.ComponentModel.Description("As your client last sent it; null when you never sent one.")]
    public string? Title { get; set; }
    [Required]
    [System.ComponentModel.Description("The role keys your client last sent.")]
    public List<string> ExternalRoles { get; set; } = [];
    [Required]
    [System.ComponentModel.Description("The HireHub roles the account holds now.")]
    public List<IntegrationUserRoleModel> Roles { get; set; } = [];
    [Required]
    [System.ComponentModel.Description("Whether the HireHub account can be used right now. False after a deactivation by your client or by a HireHub administrator.")]
    public bool IsActive { get; set; }
    [Required]
    [System.ComponentModel.Description("Whether the person has set a password yet. A user your client created cannot sign in until they have; they are emailed a link to do it.")]
    public bool HasPassword { get; set; }
    [Required]
    [System.ComponentModel.Description("True when this write emailed a set-password link to the person (only a new user, a reactivated user without a password, or POST /users:invite sends one).")]
    public bool InviteSent { get; set; }
    [Required]
    [System.ComponentModel.Description("On a first write: true when the email matched a HireHub user that was linked instead of created (only when staff enabled linking for your client).")]
    public bool MatchedExisting { get; set; }
    [Required]
    [System.ComponentModel.Description("True when this write was your first for this id (the batch item status is Created).")]
    public bool Created { get; set; }
    [Required]
    [System.ComponentModel.Description("False when the write was ignored because its sourceUpdatedAt was older than the stored one.")]
    public bool Applied { get; set; } = true;
    [Required]
    [System.ComponentModel.Description("UTC. When this user's link or state last changed.")]
    public DateTime UpdatedAt { get; set; }
}

/// <summary>Why one item of a batch failed: a stable <c>code</c> and the HTTP status that failure carries (404, 409, 422, ...); the call itself still answers 200.</summary>
public class IntegrationBatchErrorModel : AbstractValidatableModel, IModel
{
    [Required]
    [System.ComponentModel.Description("The stable error code, for example email_belongs_to_non_integration_user or role_not_mapped.")]
    public string Code { get; set; } = string.Empty;
    [Required]
    [System.ComponentModel.Description("The HTTP status this failure carries (404, 409, 422, ...). The call itself answers 200.")]
    public int Status { get; set; }
    [Required]
    [System.ComponentModel.Description("A readable explanation.")]
    public string Message { get; set; } = string.Empty;
}

/// <summary>The outcome of one batch item.</summary>
public class IntegrationUserBatchItemResultModel : AbstractValidatableModel, IModel
{
    [Required]
    [System.ComponentModel.Description("The external id of the item (as sent; empty when the item had none).")]
    public string ExternalId { get; set; } = string.Empty;
    [Required]
    [System.ComponentModel.Description("What happened to the item.")]
    public IntegrationBatchItemStatusConstants Status { get; set; }
    [System.ComponentModel.Description("The user after the write; left out for a failed item.")]
    public IntegrationUserModel? User { get; set; }
    [System.ComponentModel.Description("Why the item failed; left out otherwise.")]
    public IntegrationBatchErrorModel? Error { get; set; }
}

/// <summary>The answer of <c>POST /users:batch</c> and of <c>POST /users:deactivate</c>, <c>:reactivate</c> and <c>:invite</c>: always 200 once the envelope is valid, one result per item in the order sent.</summary>
public class IntegrationUserBatchResultModel : AbstractValidatableModel, IModel
{
    [Required]
    [System.ComponentModel.Description("One result per item, in the order sent.")]
    public List<IntegrationUserBatchItemResultModel> Items { get; set; } = [];
    [Required]
    [System.ComponentModel.Description("How many items were created, updated or ignored (nothing to change).")]
    public int Succeeded { get; set; }
    [Required]
    [System.ComponentModel.Description("How many items failed.")]
    public int Failed { get; set; }
}

/// <summary>The query of <c>GET /users</c>.</summary>
public class ListIntegrationUsersModel : IntegrationFeedQueryModel, IModel
{
    /// <summary>Only active or only inactive accounts.</summary>
    public bool? IsActive { get; set; }
}
