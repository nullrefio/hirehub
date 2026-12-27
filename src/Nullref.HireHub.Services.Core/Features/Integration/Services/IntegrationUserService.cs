using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Integration.Models;
using Nullref.HireHub.Services.Core.Features.Integration.Utilities;
using Nullref.HireHub.Services.Core.Features.IntegrationClient.Services;
using Nullref.HireHub.Services.Core.Features.MobileSession.Utilities;
using Nullref.HireHub.Services.Core.Features.StaffPassword.Services;
using Nullref.HireHub.Services.Core.Features.UserAccount.Services;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;
using ExternalReference = Nullref.HireHub.DataStorage.TenantDataContext.Entity.ExternalReference;
using ExternalReferenceProfile = Nullref.HireHub.DataStorage.TenantDataContext.Entity.ExternalReferenceProfile;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Integration.Services;

public interface IIntegrationUserService
{
    /// <summary>Creates or updates the staff user THIS client owns under <paramref name="externalId"/> (INTEGRATION-API-SPEC.md 6.7). NOT a route and not a
    /// command: the internal building block of <see cref="UpsertBatch"/>, which applies it once per item.
    /// A first write is matched by email (see the spec), else creates a HireHub account with no password and emails the person a link to choose one.
    /// Replaying the same request is safe; a payload older than the stored <c>sourceUpdatedAt</c> is ignored (<c>Applied = false</c>).</summary>
    Task<IntegrationUserModel> Upsert(string externalId, UpsertIntegrationUserModel model);

    /// <summary>Applies up to 100 users in order (<c>POST /users:batch</c>, the only write route for creating and changing users), each exactly as <see cref="Upsert"/>;
    /// one that fails (<c>Failed</c> with its code and HTTP status) does not stop the rest.</summary>
    [CommandMethod]
    Task<IntegrationUserBatchResultModel> UpsertBatch(BatchUpsertIntegrationUsersModel model);

    /// <summary>The user as THIS client sent it, with the account's state. Any other client's id, or an unknown one: 404 <c>user_not_found</c>.</summary>
    [QueryMethod]
    Task<IntegrationUserModel> Get(string externalId);

    /// <summary>This client's users as a change feed, oldest change first.</summary>
    [QueryMethod]
    Task<IntegrationFeedModel<IntegrationUserModel>> List(ListIntegrationUsersModel query);

    /// <summary>Switches the account off and ends every session of the person (web and mobile refresh tokens). Never deletes; assigned work is not reassigned.
    /// NOT a route and not a command: the internal building block of <see cref="DeactivateBatch"/>.</summary>
    Task<IntegrationUserModel> Deactivate(string externalId);

    /// <summary>Switches an account the integration deactivated back on. An account a HireHub administrator disabled stays disabled (409 <c>user_disabled_in_hirehub</c>).
    /// NOT a route and not a command: the internal building block of <see cref="ReactivateBatch"/>.</summary>
    Task<IntegrationUserModel> Reactivate(string externalId);

    /// <summary>Emails the set-password link again to a user who has not chosen a password yet. NOT a route and not a command: the internal building block of
    /// <see cref="SendInviteBatch"/>.</summary>
    Task<IntegrationUserModel> SendInvite(string externalId);

    /// <summary><c>POST /users:deactivate</c>: switches off up to 250 users named by external id, in order, each as <see cref="Deactivate"/> (never deletes; sessions end).
    /// <c>Updated</c> when the account was switched off, <c>Ignored</c> when it already was; a failure (<c>user_not_found</c> 404, <c>user_is_privileged</c> 409, ...)
    /// fails only its item, and the same external id twice fails the later one (<c>duplicate_in_batch</c> 422).</summary>
    [CommandMethod]
    Task<IntegrationUserBatchResultModel> DeactivateBatch(IntegrationUserActionBatchModel model);

    /// <summary><c>POST /users:reactivate</c>: switches back on up to 250 users the integration deactivated, in order, each as <see cref="Reactivate"/>.
    /// <c>Updated</c> when the account was switched on, <c>Ignored</c> when it was already active; an account a HireHub administrator disabled fails its item
    /// (<c>user_disabled_in_hirehub</c> 409).</summary>
    [CommandMethod]
    Task<IntegrationUserBatchResultModel> ReactivateBatch(IntegrationUserActionBatchModel model);

    /// <summary><c>POST /users:invite</c>: emails the set-password link again to up to 250 users, in order, each as <see cref="SendInvite"/>. <c>Updated</c> when a link was
    /// sent, <c>Ignored</c> when none was needed (the person already set a password); <c>user_inactive</c> / <c>invites_disabled</c> (409) fail their item.</summary>
    [CommandMethod]
    Task<IntegrationUserBatchResultModel> SendInviteBatch(IntegrationUserActionBatchModel model);
}

/// <summary>
/// The staff users an integration client pushes (M20, INTEGRATION-API-SPEC.md 6.7), mirroring how candidates are done (46d): the client's own id
/// lives on an <see cref="ExternalReference"/> of type User (unique per client and external id, <c>LocalId</c> = the UserAccount id), and a client
/// sees a user ONLY through its own reference, so another client's id is indistinguishable from an unknown one (404 <c>user_not_found</c>). The
/// caller is ALWAYS <see cref="IIntegrationClientContextService"/>, never the request body.
///
/// The account itself is the normal staff account: a <see cref="TenantEntity.UserAccount"/> plus its Admin-DB UserMapping through
/// <see cref="TenantUserProvisioning"/>, with no password (the person gets a set-password email, <see cref="IStaffPasswordService"/>). What may be
/// granted is bounded by the client's role mapping and <see cref="IntegrationUserRoleRules"/>; administrators are never touched. The route is off
/// until staff tick "manage users" on the client (403 <c>users_not_enabled</c>). Every create, change and deactivation is audited under the token and the client.
///
/// Writes are batch-only: <see cref="IIntegrationUserService.UpsertBatch"/>, <see cref="IIntegrationUserService.DeactivateBatch"/>, <see cref="IIntegrationUserService.ReactivateBatch"/>
/// and <see cref="IIntegrationUserService.SendInviteBatch"/> are the only commands. The single-user methods (<c>Upsert</c>, <c>Deactivate</c>, <c>Reactivate</c>, <c>SendInvite</c>) are
/// their per-item building blocks and carry no route of their own.
/// </summary>
[ScopedLifetime]
public class IntegrationUserService(
    IServiceConfiguration serviceConfiguration,
    AdminDataContextType adminContext,
    IIntegrationClientContextService clientContext,
    IStaffPasswordService staffPasswordService,
    IAuditService auditService)
    : ServiceBase(serviceConfiguration), IIntegrationUserService
{
    public async Task<IntegrationUserModel> Upsert(string externalId, UpsertIntegrationUserModel model)
    {
        var clientId = RequireClientId();
        IntegrationExternalId.EnsureValid(externalId);
        model.Validate();

        var client = await LoadClient(clientId);
        var incoming = Incoming.From(model);

        var reference = await FindReference(clientId, externalId);
        if (reference == null)
        {
            try
            {
                return await Create(client, externalId, incoming);
            }
            catch (DbUpdateException)
            {
                // Lost a race with a concurrent create of the same (client, externalId): the unique index refused it (and rolled back the user
                // that went with it). Continue as an update of the winner's row (an idempotent replay).
                TenantContext.ChangeTracker.Clear();
                adminContext.ChangeTracker.Clear();
                reference = await FindReference(clientId, externalId);
                if (reference == null)
                    throw;
            }
        }

        return await Update(client, reference, incoming);
    }

    public async Task<IntegrationUserBatchResultModel> UpsertBatch(BatchUpsertIntegrationUsersModel model)
    {
        var clientId = RequireClientId();
        model.ValidateEnvelope();
        await LoadClient(clientId);   // 403 users_not_enabled refuses the whole call, not item by item

        var result = new IntegrationUserBatchResultModel();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var item in model.Items)
        {
            var externalId = item.ExternalId?.Trim() ?? string.Empty;
            try
            {
                if (IntegrationExternalId.IsValid(externalId) && !seen.Add(externalId))
                    throw new CodedUnprocessableException("duplicate_in_batch", $"The external id '{externalId}' appears more than once in this batch; only its first item was applied.");

                var user = await Upsert(externalId, item);
                result.Items.Add(new IntegrationUserBatchItemResultModel
                {
                    ExternalId = externalId,
                    Status = !user.Applied ? IntegrationBatchItemStatusConstants.Ignored : user.Created ? IntegrationBatchItemStatusConstants.Created : IntegrationBatchItemStatusConstants.Updated,
                    User = user,
                });
                result.Succeeded++;
            }
            catch (Exception ex) when (IntegrationBatchErrors.IsItemFailure(ex))
            {
                // The item failed with its own code and status; nothing of it is kept, and the next item starts clean.
                TenantContext.ChangeTracker.Clear();
                adminContext.ChangeTracker.Clear();
                result.Items.Add(new IntegrationUserBatchItemResultModel { ExternalId = externalId, Status = IntegrationBatchItemStatusConstants.Failed, Error = ToError(ex) });
                result.Failed++;
            }
        }

        return result;
    }

    public async Task<IntegrationUserModel> Get(string externalId)
    {
        var clientId = RequireClientId();
        IntegrationExternalId.EnsureValid(externalId);
        await LoadClient(clientId);

        var reference = await FindReference(clientId, externalId, tracking: false) ?? throw NotFound();
        var user = await TenantContext.UserAccount.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == reference.LocalId) ?? throw NotFound();
        return await ToModel(reference, user, new Outcome());
    }

    public async Task<IntegrationFeedModel<IntegrationUserModel>> List(ListIntegrationUsersModel query)
    {
        var clientId = RequireClientId();
        query.Validate();
        await LoadClient(clientId);

        var rows = from r in TenantContext.ExternalReference.AsNoTracking()
                   join u in TenantContext.UserAccount.AsNoTracking() on r.LocalId equals u.UserId
                   where r.IntegrationClientId == clientId && r.EntityType == ExternalEntityTypeConstants.User
                   select new { Reference = r, User = u, Updated = r.ModifiedTimestamp > u.ModifiedTimestamp ? r.ModifiedTimestamp : u.ModifiedTimestamp };

        var since = query.UpdatedSinceUtc;
        if (since.HasValue)
            rows = rows.Where(x => x.Updated >= since.Value);
        if (query.IsActive.HasValue)
            rows = rows.Where(x => x.User.IsActive == query.IsActive.Value);

        var total = await rows.CountAsync();
        var page = await rows
            .OrderBy(x => x.Updated).ThenBy(x => x.Reference.Id)
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize)
            .ToListAsync();

        var roles = await LoadRoleNames();
        var items = page.Select(x => ToModel(x.Reference, x.User, new Outcome(), roles)).ToList();

        return new IntegrationFeedModel<IntegrationUserModel>
        {
            Items = items,
            Page = query.Page,
            PageSize = query.PageSize,
            TotalItems = total,
            HasMore = query.Page * query.PageSize < total,
            NextUpdatedSince = items.Count > 0 ? items.Max(x => x.UpdatedAt) : query.UpdatedSinceUtc,
        };
    }

    public async Task<IntegrationUserModel> Deactivate(string externalId)
    {
        var clientId = RequireClientId();
        IntegrationExternalId.EnsureValid(externalId);
        var client = await LoadClient(clientId);
        return (await DeactivateCore(client, externalId)).User;
    }

    public async Task<IntegrationUserModel> Reactivate(string externalId)
    {
        var clientId = RequireClientId();
        IntegrationExternalId.EnsureValid(externalId);
        var client = await LoadClient(clientId);
        return (await ReactivateCore(client, externalId)).User;
    }

    public async Task<IntegrationUserModel> SendInvite(string externalId)
    {
        var clientId = RequireClientId();
        IntegrationExternalId.EnsureValid(externalId);
        var client = await LoadClient(clientId);
        return (await SendInviteCore(client, externalId)).User;
    }

    public Task<IntegrationUserBatchResultModel> DeactivateBatch(IntegrationUserActionBatchModel model) => RunActionBatch(model, DeactivateCore);

    public Task<IntegrationUserBatchResultModel> ReactivateBatch(IntegrationUserActionBatchModel model) => RunActionBatch(model, ReactivateCore);

    public Task<IntegrationUserBatchResultModel> SendInviteBatch(IntegrationUserActionBatchModel model) => RunActionBatch(model, SendInviteCore);

    // ---------- state actions (one user; the batch routes call these once per item) ----------

    /// <summary>The user after the action, and whether the action changed anything (<c>false</c> maps to the batch status Ignored).</summary>
    private delegate Task<(IntegrationUserModel User, bool Changed)> UserAction(TenantEntity.IntegrationClient client, string externalId);

    private async Task<(IntegrationUserModel User, bool Changed)> DeactivateCore(TenantEntity.IntegrationClient client, string externalId)
    {
        var (reference, user) = await Load(client.Id, externalId);
        var changed = user.IsActive;
        if (changed)
        {
            await EnsureNotPrivileged(user);
            await DeactivateAccount(reference, user);
            await AuditUser(user, AuditActionConstants.Update);
        }

        return (await ToModel(reference, user, new Outcome()), changed);
    }

    private async Task<(IntegrationUserModel User, bool Changed)> ReactivateCore(TenantEntity.IntegrationClient client, string externalId)
    {
        var (reference, user) = await Load(client.Id, externalId);
        var outcome = new Outcome();
        var changed = !user.IsActive;
        if (changed)
        {
            await ReactivateAccount(reference, user);
            await AuditUser(user, AuditActionConstants.Update);
            outcome.InviteSent = await InviteIfNeeded(client, user);
        }

        return (await ToModel(reference, user, outcome), changed);
    }

    private async Task<(IntegrationUserModel User, bool Changed)> SendInviteCore(TenantEntity.IntegrationClient client, string externalId)
    {
        var (reference, user) = await Load(client.Id, externalId);
        if (!user.IsActive)
            throw new ConflictException("user_inactive", "The user is deactivated. Reactivate the user before sending an invitation.");
        if (!client.SendUserInvites)
            throw new ConflictException("invites_disabled", "Invitation emails are switched off for this integration client.");

        var outcome = new Outcome { InviteSent = string.IsNullOrEmpty(user.PasswordHash) && await staffPasswordService.SendLink(user.UserId, StaffPasswordMailKind.Invite) };
        return (await ToModel(reference, user, outcome), outcome.InviteSent);
    }

    /// <summary>Runs <paramref name="action"/> for each item in order. The envelope and the client's "manage users" flag refuse the whole call; everything else
    /// (an invalid or unknown id, a conflict, a repeated id) fails only its item and the call still answers 200. Each item is looked up and saved on its own.</summary>
    private async Task<IntegrationUserBatchResultModel> RunActionBatch(IntegrationUserActionBatchModel model, UserAction action)
    {
        var clientId = RequireClientId();
        model.ValidateEnvelope();
        var client = await LoadClient(clientId);   // 403 users_not_enabled refuses the whole call, not item by item

        var result = new IntegrationUserBatchResultModel();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var item in model.Items)
        {
            var externalId = item.ExternalId?.Trim() ?? string.Empty;
            try
            {
                IntegrationExternalId.EnsureValid(externalId);
                if (!seen.Add(externalId))
                    throw new CodedUnprocessableException("duplicate_in_batch", $"The external id '{externalId}' appears more than once in this batch; only its first item was handled.");

                var (user, changed) = await action(client, externalId);
                result.Items.Add(new IntegrationUserBatchItemResultModel
                {
                    ExternalId = externalId,
                    Status = changed ? IntegrationBatchItemStatusConstants.Updated : IntegrationBatchItemStatusConstants.Ignored,
                    User = user,
                });
                result.Succeeded++;
            }
            catch (Exception ex) when (IntegrationBatchErrors.IsItemFailure(ex))
            {
                // Nothing of the failed item is kept, and the next item starts clean.
                TenantContext.ChangeTracker.Clear();
                adminContext.ChangeTracker.Clear();
                result.Items.Add(new IntegrationUserBatchItemResultModel { ExternalId = externalId, Status = IntegrationBatchItemStatusConstants.Failed, Error = ToError(ex) });
                result.Failed++;
            }
        }

        return result;
    }

    // ---------- create ----------

    private async Task<IntegrationUserModel> Create(TenantEntity.IntegrationClient client, string externalId, Incoming incoming)
    {
        var tenantId = UserContextService.TenantId;
        var roles = await ResolveRoles(client, incoming.ExternalRoles);

        // The email is the sign-in name and the Admin DB's federation key, unique across ALL tenants: look in both places. An email that
        // belongs to ANOTHER tenant is reported exactly like a non-integration user here (nothing about other tenants leaks).
        var mapping = await adminContext.UserMapping.AsNoTracking().FirstOrDefaultAsync(x => x.Email == incoming.Email);
        var existing = await TenantContext.UserAccount.FirstOrDefaultAsync(x => x.Email.ToLower() == incoming.Email);

        if (mapping != null && mapping.TenantId != tenantId)
            throw NonIntegrationConflict();

        if (existing != null || mapping != null)
        {
            if (existing == null)
                throw NonIntegrationConflict();   // a mapping without an account: never silently adopt it

            var linkedElsewhere = await TenantContext.ExternalReference.AsNoTracking()
                .AnyAsync(x => x.EntityType == ExternalEntityTypeConstants.User && x.LocalId == existing.UserId);
            if (linkedElsewhere)
            {
                throw new ConflictException("email_belongs_to_another_integration_user",
                    "This email address already belongs to a user that an integration manages under another external id (or another client). Nothing was changed.");
            }

            if (!client.LinkExistingUsers)
                throw NonIntegrationConflict();

            return await Link(client, externalId, incoming, existing, roles);
        }

        var wantsActive = incoming.IsActive ?? true;
        var user = TenantUserProvisioning.CreateUserWithoutPassword(
            TenantContext, adminContext, tenantId, incoming.Email, incoming.FirstName, incoming.LastName, roles.Select(x => x.Id).ToList());
        user.IsActive = wantsActive;

        var reference = NewReference(client.Id, externalId, user.UserId, incoming, deactivatedByIntegration: !wantsActive);
        TenantContext.ExternalReference.Add(reference);

        // Tenant first, then the Admin DB mapping (the same two-step UserAccountService.Create does; there is no transaction across the two
        // databases). The tenant save carries the unique (client, external id) index, so a lost external-id race fails here, before a mapping exists.
        await TenantContext.SaveChangesAsync();
        try
        {
            await adminContext.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // Another request took the email between the check and the save: take our rows back out and answer like the check would have.
            adminContext.ChangeTracker.Clear();
            TenantContext.ExternalReference.Remove(reference);
            TenantContext.UserAccount.Remove(user);
            await TenantContext.SaveChangesAsync();
            throw NonIntegrationConflict();
        }

        await AuditUser(user, AuditActionConstants.Create);
        await auditService.Log(AuditSubjectTypeConstants.ExternalReference, reference.Id, AuditActionConstants.Create,
            DataClassConstants.Administrative, PurposeCodeConstants.RoutineRecruiting);

        var outcome = new Outcome { Created = true, InviteSent = await InviteIfNeeded(client, user) };
        return await ToModel(reference, user, outcome);
    }

    /// <summary>Adopts an existing HireHub user nobody has linked (staff enabled <c>LinkExistingUsers</c>): roles are only added, name and password are left alone,
    /// and an administrator is never adopted (the board could then deactivate them).</summary>
    private async Task<IntegrationUserModel> Link(TenantEntity.IntegrationClient client, string externalId, Incoming incoming, TenantEntity.UserAccount user, List<TenantEntity.Role> roles)
    {
        await EnsureNotPrivileged(user);

        var changed = false;
        foreach (var role in roles)
        {
            if (!user.RoleList.Contains(role.Id))
            {
                user.RoleList = [.. user.RoleList, role.Id];
                changed = true;
            }
        }

        // An account HireHub holds as inactive stays inactive: the integration did not switch it off, so it cannot switch it on either.
        var reference = NewReference(client.Id, externalId, user.UserId, incoming, deactivatedByIntegration: false);
        TenantContext.ExternalReference.Add(reference);

        if (incoming.IsActive == false && user.IsActive)
        {
            await DeactivateAccount(reference, user);
            changed = true;
        }

        await TenantContext.SaveChangesAsync();

        if (changed)
            await AuditUser(user, AuditActionConstants.Update);
        await auditService.Log(AuditSubjectTypeConstants.ExternalReference, reference.Id, AuditActionConstants.Create,
            DataClassConstants.Administrative, PurposeCodeConstants.RoutineRecruiting);

        var outcome = new Outcome { Created = true, MatchedExisting = true, InviteSent = await InviteIfNeeded(client, user) };
        return await ToModel(reference, user, outcome);
    }

    // ---------- update ----------

    private async Task<IntegrationUserModel> Update(TenantEntity.IntegrationClient client, ExternalReference reference, Incoming incoming)
    {
        // Ordering: a payload older than the last accepted one must not roll newer data back. Equal or newer applies; no sourceUpdatedAt always applies.
        if (incoming.SourceUpdatedAt.HasValue && reference.SourceUpdatedAt.HasValue
            && incoming.SourceUpdatedAt.Value < reference.SourceUpdatedAt.Value)
        {
            var current = await TenantContext.UserAccount.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == reference.LocalId) ?? throw NotFound();
            return await ToModel(reference, current, new Outcome { Applied = false });
        }

        var user = await TenantContext.UserAccount.FirstOrDefaultAsync(x => x.UserId == reference.LocalId);
        if (user == null)
        {
            // The account is gone (no path deletes one today): drop the dangling link and start over as a first write.
            TenantContext.ExternalReference.Remove(reference);
            await TenantContext.SaveChangesAsync();
            return await Create(client, reference.ExternalId, incoming);
        }

        if (!string.Equals(user.Email, incoming.Email, StringComparison.OrdinalIgnoreCase))
        {
            throw new ConflictException("email_cannot_change",
                "The email of an existing user cannot be changed through the integration: it is the sign-in name. Nothing was changed.");
        }

        // What would change on the HireHub account itself (the client's own record on the reference always follows the payload).
        var nameChanged = !string.Equals(user.FirstName, incoming.FirstName, StringComparison.Ordinal) || !string.Equals(user.LastName, incoming.LastName, StringComparison.Ordinal);
        List<Guid>? newRoleList = null;
        if (incoming.ExternalRoles != null)
        {
            var desired = (await ResolveRoles(client, incoming.ExternalRoles)).Select(x => x.Id).ToList();
            var managed = await ManagedRoleIds(client);
            var next = user.RoleList.Where(x => !managed.Contains(x)).Concat(desired).Distinct().ToList();
            if (!next.OrderBy(x => x).SequenceEqual(user.RoleList.OrderBy(x => x)))
                newRoleList = next;
        }

        var profile = reference.ClientProfile ?? new ExternalReferenceProfile();
        var deactivate = incoming.IsActive == false && user.IsActive;
        var reactivate = incoming.IsActive == true && !user.IsActive;
        if (reactivate && !profile.DeactivatedByIntegration)
            throw new ConflictException("user_disabled_in_hirehub", "A HireHub administrator disabled this account, so the integration cannot switch it back on. Nothing was changed.");

        var accountChanges = nameChanged || newRoleList != null || deactivate;
        if (accountChanges)
            await EnsureNotPrivileged(user);

        if (nameChanged)
        {
            user.FirstName = incoming.FirstName;
            user.LastName = incoming.LastName;
        }

        if (newRoleList != null)
            user.RoleList = newRoleList;

        var nextProfile = incoming.ToProfile(profile);
        if (!Same(reference.ClientProfile, nextProfile))
            reference.ClientProfile = nextProfile;
        if (incoming.SourceUpdatedAt.HasValue)
            reference.SourceUpdatedAt = incoming.SourceUpdatedAt;

        if (deactivate)
            await DeactivateAccount(reference, user);
        else if (reactivate)
            await ReactivateAccount(reference, user);

        if (TenantContext.ChangeTracker.HasChanges())
            await TenantContext.SaveChangesAsync();

        // Only a real change to the account is audited: a board replays its whole user list, and the audit log is a serialised hash chain.
        if (accountChanges || reactivate)
            await AuditUser(user, AuditActionConstants.Update);

        var outcome = new Outcome();
        if (reactivate)
            outcome.InviteSent = await InviteIfNeeded(client, user);

        return await ToModel(reference, user, outcome);
    }

    // ---------- account state ----------

    private async Task DeactivateAccount(ExternalReference reference, TenantEntity.UserAccount user)
    {
        user.IsActive = false;
        var profile = reference.ClientProfile ?? new ExternalReferenceProfile();
        reference.ClientProfile = Clone(profile, deactivatedByIntegration: true, isActive: false);
        await TenantContext.SaveChangesAsync();

        // The web JWT stops working with the federation cache (at most a minute); the phone's refresh tokens are revoked here, and the
        // refresh path refuses an inactive account as well.
        await MobileSessionEngine.RevokeAllForStaff(TenantContext, user.UserId, TenantEntity.MobileSessionRevokedReasons.AccountDisabled, DateTime.UtcNow);
    }

    private async Task ReactivateAccount(ExternalReference reference, TenantEntity.UserAccount user)
    {
        var profile = reference.ClientProfile ?? new ExternalReferenceProfile();
        if (!profile.DeactivatedByIntegration)
            throw new ConflictException("user_disabled_in_hirehub", "A HireHub administrator disabled this account, so the integration cannot switch it back on. Nothing was changed.");

        user.IsActive = true;
        reference.ClientProfile = Clone(profile, deactivatedByIntegration: false, isActive: true);
        await TenantContext.SaveChangesAsync();
    }

    /// <summary>The integration may not touch an administrator's account (rename, re-role, deactivate): a board must not be able to lock the company out.</summary>
    private async Task EnsureNotPrivileged(TenantEntity.UserAccount user)
    {
        if (user.RoleList.Count == 0)
            return;

        var roles = await TenantContext.Role.AsNoTracking().Where(x => user.RoleList.Contains(x.Id)).ToListAsync();
        if (roles.Any(IntegrationUserRoleRules.IsPrivileged))
        {
            throw new ConflictException("user_is_privileged",
                "This user holds an administrative role in HireHub, which an integration may not link, change or deactivate. Nothing was changed.");
        }
    }

    // ---------- roles ----------

    /// <summary>The HireHub roles a push grants: the mapped roles of its external role keys, or the client's default role when it names none. Refuses an unmapped
    /// key (422 <c>role_not_mapped</c>) and any role holding an administrative permission (422 <c>role_not_allowed_for_integration</c>), checked now
    /// because a mapped role's permissions can change after the mapping was saved.</summary>
    private async Task<List<TenantEntity.Role>> ResolveRoles(TenantEntity.IntegrationClient client, List<string>? externalRoles)
    {
        List<Guid> roleIds;
        if (externalRoles is { Count: > 0 })
        {
            var map = client.UserRoleMapping.ToDictionary(x => x.ExternalRole.Trim(), x => x.RoleId, StringComparer.OrdinalIgnoreCase);
            var unmapped = externalRoles.Where(x => !map.ContainsKey(x)).ToList();
            if (unmapped.Count > 0)
            {
                throw new CodedUnprocessableException("role_not_mapped",
                    $"The external role(s) {string.Join(", ", unmapped.Select(x => $"'{x}'"))} are not mapped to a HireHub role for this client. A HireHub administrator maps them on the integration client; nothing was written.");
            }

            roleIds = externalRoles.Select(x => map[x]).Distinct().ToList();
        }
        else
        {
            roleIds = [];
            var defaultRole = client.DefaultUserRoleId != null
                ? await TenantContext.Role.AsNoTracking().FirstOrDefaultAsync(x => x.Id == client.DefaultUserRoleId)
                : await TenantContext.Role.AsNoTracking().FirstOrDefaultAsync(x => x.Name == IntegrationUserRoleRules.FallbackRoleName && !x.IsEditable);
            if (client.DefaultUserRoleId != null && defaultRole == null)
                throw new CodedUnprocessableException("role_not_allowed_for_integration", "The client's default user role no longer exists. A HireHub administrator must choose another one.");
            if (defaultRole != null)
                roleIds.Add(defaultRole.Id);
        }

        if (roleIds.Count == 0)
            return [];

        var roles = await TenantContext.Role.AsNoTracking().Where(x => roleIds.Contains(x.Id)).ToListAsync();
        if (roles.Count != roleIds.Count)
            throw new CodedUnprocessableException("role_not_allowed_for_integration", "A role mapped for this client no longer exists. A HireHub administrator must fix the mapping.");

        var privileged = roles.Where(IntegrationUserRoleRules.IsPrivileged).Select(x => x.Name).ToList();
        if (privileged.Count > 0)
        {
            throw new CodedUnprocessableException("role_not_allowed_for_integration",
                $"The role(s) {string.Join(", ", privileged.Select(x => $"'{x}'"))} carry administrative permissions and cannot be granted by an integration. Nothing was written.");
        }

        return roles;
    }

    /// <summary>Every role this client may grant (its mapping plus its default): the only roles an update may add to or take from a user, so roles a HireHub
    /// administrator gave the person by hand are kept.</summary>
    private async Task<HashSet<Guid>> ManagedRoleIds(TenantEntity.IntegrationClient client)
    {
        var ids = client.UserRoleMapping.Select(x => x.RoleId).ToHashSet();
        if (client.DefaultUserRoleId != null)
        {
            ids.Add(client.DefaultUserRoleId.Value);
        }
        else
        {
            var fallback = await TenantContext.Role.AsNoTracking()
                .Where(x => x.Name == IntegrationUserRoleRules.FallbackRoleName && !x.IsEditable)
                .Select(x => (Guid?)x.Id).FirstOrDefaultAsync();
            if (fallback != null)
                ids.Add(fallback.Value);
        }

        return ids;
    }

    // ---------- invitation ----------

    private async Task<bool> InviteIfNeeded(TenantEntity.IntegrationClient client, TenantEntity.UserAccount user)
    {
        if (!client.SendUserInvites || !user.IsActive || !string.IsNullOrEmpty(user.PasswordHash))
            return false;

        return await staffPasswordService.SendLink(user.UserId, StaffPasswordMailKind.Invite);
    }

    // ---------- helpers ----------

    private Guid RequireClientId()
        => clientContext.HasClient
            ? clientContext.ClientId!.Value
            : throw new InvalidOperationException("No integration client is bound to this request.");

    /// <summary>The client row, read fresh (never from the one-minute cache: a role mapping or the opt-in flag must apply at once).</summary>
    private async Task<TenantEntity.IntegrationClient> LoadClient(Guid clientId)
    {
        var client = await TenantContext.IntegrationClient.AsNoTracking().FirstOrDefaultAsync(x => x.Id == clientId)
            ?? throw new CodedForbiddenException("integration_client_inactive", "The integration client no longer exists.");
        if (!client.CanManageUsers)
            throw new CodedForbiddenException("users_not_enabled", "Managing users through the API is not enabled for this integration client. Ask a HireHub administrator to enable it.");
        return client;
    }

    private static CodedNotFoundException NotFound()
        => new("user_not_found", "No user with this external id exists for this client.");

    private static ConflictException NonIntegrationConflict()
        => new("email_belongs_to_non_integration_user",
            "An account with this email address already exists in HireHub and is not managed by this integration. Nothing was changed; ask a HireHub administrator to enable linking existing users for this client, or use another address.");

    private Task<ExternalReference?> FindReference(Guid clientId, string externalId, bool tracking = true)
    {
        var query = tracking ? TenantContext.ExternalReference : TenantContext.ExternalReference.AsNoTracking();
        return query.FirstOrDefaultAsync(x => x.IntegrationClientId == clientId && x.EntityType == ExternalEntityTypeConstants.User && x.ExternalId == externalId);
    }

    private async Task<(ExternalReference Reference, TenantEntity.UserAccount User)> Load(Guid clientId, string externalId)
    {
        var reference = await FindReference(clientId, externalId) ?? throw NotFound();
        var user = await TenantContext.UserAccount.FirstOrDefaultAsync(x => x.UserId == reference.LocalId) ?? throw NotFound();
        return (reference, user);
    }

    private Task AuditUser(TenantEntity.UserAccount user, AuditActionConstants action)
        => auditService.Log(AuditSubjectTypeConstants.UserAccount, user.UserId, action, DataClassConstants.Administrative, PurposeCodeConstants.RoutineRecruiting);

    private ExternalReference NewReference(Guid clientId, string externalId, Guid userId, Incoming incoming, bool deactivatedByIntegration) => new()
    {
        IntegrationClientId = clientId,
        EntityType = ExternalEntityTypeConstants.User,
        ExternalId = externalId,
        LocalId = userId,
        SourceUpdatedAt = incoming.SourceUpdatedAt,
        ClientProfile = incoming.ToProfile(null, deactivatedByIntegration),
    };

    private async Task<Dictionary<Guid, string>> LoadRoleNames()
        => await TenantContext.Role.AsNoTracking().ToDictionaryAsync(x => x.Id, x => x.Name);

    private async Task<IntegrationUserModel> ToModel(ExternalReference reference, TenantEntity.UserAccount user, Outcome outcome)
        => ToModel(reference, user, outcome, await LoadRoleNames());

    private static IntegrationUserModel ToModel(ExternalReference reference, TenantEntity.UserAccount user, Outcome outcome, Dictionary<Guid, string> roleNames)
    {
        var profile = reference.ClientProfile ?? new ExternalReferenceProfile();
        var updated = reference.ModifiedTimestamp > user.ModifiedTimestamp ? reference.ModifiedTimestamp : user.ModifiedTimestamp;
        return new IntegrationUserModel
        {
            UserId = user.UserId,
            ExternalId = reference.ExternalId,
            Email = user.Email,
            FirstName = profile.FirstName,
            LastName = profile.LastName,
            Phone = profile.Phone,
            Title = profile.Title,
            ExternalRoles = profile.ExternalRoles ?? [],
            Roles = user.RoleList
                .Where(roleNames.ContainsKey)
                .Select(x => new IntegrationUserRoleModel { RoleId = x, Name = roleNames[x] })
                .OrderBy(x => x.Name).ToList(),
            IsActive = user.IsActive,
            HasPassword = !string.IsNullOrEmpty(user.PasswordHash),
            InviteSent = outcome.InviteSent,
            MatchedExisting = outcome.MatchedExisting,
            Created = outcome.Created,
            Applied = outcome.Applied,
            UpdatedAt = IntegrationTime.ToStoredPrecision(updated).AsUtc(),
        };
    }

    private static IntegrationBatchErrorModel ToError(Exception ex) => IntegrationBatchErrors.ToError(ex);

    private static ExternalReferenceProfile Clone(ExternalReferenceProfile source, bool deactivatedByIntegration, bool isActive) => new()
    {
        FirstName = source.FirstName,
        LastName = source.LastName,
        Email = source.Email,
        Phone = source.Phone,
        Title = source.Title,
        ExternalRoles = source.ExternalRoles?.ToList(),
        ResumeFileName = null,
        DeactivatedByIntegration = deactivatedByIntegration,
        IsActive = isActive,
    };

    private static bool Same(ExternalReferenceProfile? a, ExternalReferenceProfile b)
        => a != null && a.FirstName == b.FirstName && a.LastName == b.LastName && a.Email == b.Email && a.Phone == b.Phone
           && a.Title == b.Title && a.IsActive == b.IsActive && a.DeactivatedByIntegration == b.DeactivatedByIntegration
           && (a.ExternalRoles ?? []).SequenceEqual(b.ExternalRoles ?? []);

    /// <summary>What a write reports on top of the stored user.</summary>
    private sealed class Outcome
    {
        public bool Created { get; init; }
        public bool MatchedExisting { get; init; }
        public bool Applied { get; init; } = true;
        public bool InviteSent { get; set; }
    }

    /// <summary>The trimmed, validated request.</summary>
    private sealed record Incoming(string Email, string FirstName, string LastName, string? Phone, string? Title, List<string>? ExternalRoles, bool? IsActive, DateTime? SourceUpdatedAt)
    {
        public static Incoming From(UpsertIntegrationUserModel model) => new(
            model.Email.Trim().ToLowerInvariant(),
            model.FirstName.Trim(),
            model.LastName.Trim(),
            model.Phone.TrimToNull(),
            model.Title.TrimToNull(),
            model.ExternalRoles?.Select(x => x.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            model.IsActive,
            model.SourceUpdatedAt.HasValue ? IntegrationTime.ToUtc(model.SourceUpdatedAt.Value) : null);

        /// <summary>The client's own record. <paramref name="previous"/> supplies the state flags; a first write has none.</summary>
        public ExternalReferenceProfile ToProfile(ExternalReferenceProfile? previous, bool? deactivatedByIntegration = null) => new()
        {
            FirstName = FirstName,
            LastName = LastName,
            Email = Email,
            Phone = Phone,
            Title = Title,
            // Roles omitted keeps what the client sent last time.
            ExternalRoles = ExternalRoles ?? previous?.ExternalRoles ?? [],
            IsActive = IsActive ?? previous?.IsActive ?? true,
            DeactivatedByIntegration = deactivatedByIntegration ?? previous?.DeactivatedByIntegration ?? false,
        };
    }
}
