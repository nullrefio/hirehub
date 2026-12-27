using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Email.Services;
using Nullref.HireHub.Services.Core.Features.MobileSession.Utilities;
using Nullref.HireHub.Services.Core.Features.StaffAction.Services;
using Nullref.HireHub.Services.Core.Features.StaffPassword.Models;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.StaffPassword.Services;

/// <summary>How a set-password email is worded: the first one a person gets, or a reset they asked for.</summary>
public enum StaffPasswordMailKind
{
    Invite = 0,
    Reset = 1,
}

public interface IStaffPasswordService
{
    /// <summary>Emails an active staff user a single-use link to choose their password (the invitation of a user an integration created, a
    /// resent invitation, and "forgot my password"). Returns false, and sends nothing, when the user is unknown or inactive, the deployment
    /// has no <c>PublicSiteBaseUrl</c>, the tenant has no slug or the sender fails. Never throws for those: an invitation must not undo the
    /// write that triggered it.</summary>
    Task<bool> SendLink(Guid userId, StaffPasswordMailKind kind);

    /// <summary>The anonymous "forgot my password" call. Silent: the same answer for a known, unknown, inactive or throttled address.</summary>
    [CommandMethod]
    Task RequestReset(RequestStaffPasswordResetModel model);

    [QueryMethod]
    Task<StaffPasswordLinkModel> Resolve(ResolveStaffPasswordModel model);

    [CommandMethod]
    Task<StaffPasswordResultModel> SetPassword(SetStaffPasswordModel model);
}

/// <summary>
/// The staff set-password flow (M20). HireHub had no way for a staff user to choose or recover a password: an administrator created the
/// account WITH a password (UserAccountService.Create). Users an integration creates have none, so this adds the missing flow on top of the
/// Chunk 51 single-use link machinery (<see cref="IStaffActionTokenService"/>, purpose <c>SetPassword</c>): the emailed link opens a page that
/// asks for the new password (nothing happens on open, so an email scanner cannot spend it), and the same flow serves "forgot my password".
/// The link works once, expires after 7 days, and only the newest link of a person works. Choosing a password ends the person's other
/// mobile sessions. Mail goes through <see cref="IEmailSender"/> (SES or the outbox file, per the deployment's Email settings), and nothing
/// is sent when <c>PublicSiteBaseUrl</c> is not configured (the same rule as every other emailed link).
/// </summary>
[ScopedLifetime]
public class StaffPasswordService(
    IServiceConfiguration serviceConfiguration,
    AdminDataContextType adminContext,
    IStaffActionTokenService tokenService,
    IEmailSender emailSender,
    IAuditService auditService,
    IConfiguration configuration)
    : ServiceBase(serviceConfiguration), IStaffPasswordService
{
    public static readonly TimeSpan LinkLifetime = TimeSpan.FromDays(7);

    /// <summary>One reset email per person in this window, so the anonymous request cannot be used to flood an inbox.</summary>
    public static readonly TimeSpan ResetThrottle = TimeSpan.FromMinutes(2);

    public async Task<bool> SendLink(Guid userId, StaffPasswordMailKind kind)
    {
        var user = await TenantContext.UserAccount.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == userId && x.IsActive);
        if (user == null || string.IsNullOrWhiteSpace(user.Email))
            return false;

        var baseUrl = configuration["PublicSiteBaseUrl"]?.Trim().TrimEnd('/') ?? string.Empty;
        if (baseUrl.Length == 0)
        {
            _logger.LogWarning("Set-password email not sent for tenant {TenantId}: PublicSiteBaseUrl is not configured.", UserContextService.TenantId);
            return false;
        }

        var slug = await adminContext.Tenant.AsNoTracking()
            .Where(x => x.Id == UserContextService.TenantId)
            .Select(x => x.Slug)
            .FirstOrDefaultAsync();
        if (string.IsNullOrEmpty(slug))
        {
            _logger.LogWarning("Set-password email not sent: tenant {TenantId} has no slug.", UserContextService.TenantId);
            return false;
        }

        var companyName = await TenantContext.Company.AsNoTracking().Select(x => x.Name).FirstOrDefaultAsync();
        var company = string.IsNullOrWhiteSpace(companyName) ? "your company" : companyName;

        var token = await tokenService.Issue(StaffActionPurposeConstants.SetPassword, user.UserId, user.UserId, lifetime: LinkLifetime);
        var link = $"{baseUrl}/set-password/{slug}#token={token}";

        var (subject, intro) = kind == StaffPasswordMailKind.Invite
            ? ($"Set your HireHub password for {company}", $"An account was created for you in HireHub at {company}. Choose a password to sign in:")
            : ("Reset your HireHub password", $"Someone asked to reset the HireHub password of this address at {company}. Choose a new password:");

        var body = string.Join("\n",
        [
            $"Hello {user.FirstName},",
            string.Empty,
            intro,
            string.Empty,
            link,
            string.Empty,
            $"The link works once and expires in {(int)LinkLifetime.TotalDays} days. Please do not forward this email: the link lets whoever has it choose the password.",
            "Nothing changes until you press the button on the page the link opens.",
            string.Empty,
            "If you were not expecting this email, you can ignore it.",
        ]);

        try
        {
            await emailSender.Send(user.Email, subject, body);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Set-password email to user {UserId} failed.", user.UserId);
            return false;
        }
    }

    public async Task RequestReset(RequestStaffPasswordResetModel model)
    {
        model.Validate();

        if (UserContextService.TenantId == Guid.Empty)
            return;

        var email = model.Email.Trim().ToLowerInvariant();
        var user = await TenantContext.UserAccount.AsNoTracking().FirstOrDefaultAsync(x => x.Email == email && x.IsActive);
        if (user == null)
            return;

        var since = DateTime.UtcNow - ResetThrottle;
        var recent = await TenantContext.StaffActionToken.AsNoTracking()
            .AnyAsync(x => x.UserId == user.UserId && x.Purpose == StaffActionPurposeConstants.SetPassword && x.CreatedAt > since);
        if (recent)
            return;

        await SendLink(user.UserId, StaffPasswordMailKind.Reset);
    }

    public async Task<StaffPasswordLinkModel> Resolve(ResolveStaffPasswordModel model)
    {
        model.Validate();

        var evaluation = await Evaluate(model.Token, DateTime.UtcNow);
        return evaluation.State == StaffActionStateConstants.Valid
            ? new StaffPasswordLinkModel { State = StaffActionStateConstants.Valid, FirstName = evaluation.User!.FirstName }
            : new StaffPasswordLinkModel { State = evaluation.State };
    }

    public async Task<StaffPasswordResultModel> SetPassword(SetStaffPasswordModel model)
    {
        model.Validate();

        var passwordError = PasswordPolicy.Validate(model.Password);
        if (passwordError != null)
            throw new RequestValidationException(nameof(SetStaffPasswordModel.Password), passwordError);

        var now = DateTime.UtcNow;
        var evaluation = await Evaluate(model.Token, now);
        if (evaluation.State != StaffActionStateConstants.Valid)
            return new StaffPasswordResultModel { Succeeded = false, State = evaluation.State };

        var row = evaluation.Row!;
        if (!await Claim(row, now, UserContextService.IpAddress))
            return new StaffPasswordResultModel { Succeeded = false, State = StaffActionStateConstants.Used };

        var user = await TenantContext.UserAccount.FirstAsync(x => x.UserId == row.UserId);
        user.PasswordHash = PasswordHasher.Hash(model.Password);
        await TenantContext.SaveChangesAsync();

        // Whoever held an older session (an old password, a lost phone) signs in again.
        await MobileSessionEngine.RevokeAllForStaff(TenantContext, user.UserId, TenantEntity.MobileSessionRevokedReasons.PasswordChanged, now);

        var previous = UserContextService.UserId;
        UserContextService.UserId = user.UserId;
        try
        {
            await auditService.Log(AuditSubjectTypeConstants.UserAccount, user.UserId, AuditActionConstants.Update,
                DataClassConstants.Authentication, PurposeCodeConstants.EmailLinkAction);
        }
        finally
        {
            UserContextService.UserId = previous;
        }

        return new StaffPasswordResultModel { Succeeded = true, State = StaffActionStateConstants.Valid, Email = user.Email };
    }

    private async Task<Evaluation> Evaluate(string rawToken, DateTime now)
    {
        if (UserContextService.TenantId == Guid.Empty || string.IsNullOrWhiteSpace(rawToken))
            return new Evaluation(StaffActionStateConstants.Invalid, null, null);

        var hash = StaffActionTokenHasher.Hash(rawToken.Trim());
        var row = await TenantContext.StaffActionToken.FirstOrDefaultAsync(x => x.TokenHash == hash && x.Purpose == StaffActionPurposeConstants.SetPassword);
        if (row == null)
            return new Evaluation(StaffActionStateConstants.Invalid, null, null);
        if (row.ConsumedAt != null)
            return new Evaluation(StaffActionStateConstants.Used, row, null);
        if (row.ExpiresAt <= now)
            return new Evaluation(StaffActionStateConstants.Expired, row, null);

        var user = await TenantContext.UserAccount.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == row.UserId && x.IsActive);
        return user == null
            ? new Evaluation(StaffActionStateConstants.NoLongerValid, row, null)
            : new Evaluation(StaffActionStateConstants.Valid, row, user);
    }

    private async Task<bool> Claim(TenantEntity.StaffActionToken row, DateTime now, string? ip)
    {
        var truncatedIp = ip is { Length: > TenantEntity.StaffActionToken.MaxLengthValues.ConsumedIp }
            ? ip[..TenantEntity.StaffActionToken.MaxLengthValues.ConsumedIp]
            : ip;

        if (TenantContext.Database.IsRelational())
        {
            var id = row.Id;
            var changed = await TenantContext.StaffActionToken
                .Where(x => x.Id == id && x.ConsumedAt == null)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.ConsumedAt, now)
                    .SetProperty(x => x.ConsumedIp, truncatedIp));
            TenantContext.Entry(row).State = EntityState.Detached;
            return changed == 1;
        }

        if (row.ConsumedAt != null)
            return false;

        row.ConsumedAt = now;
        row.ConsumedIp = truncatedIp;
        await TenantContext.SaveChangesAsync();
        return true;
    }

    private sealed record Evaluation(StaffActionStateConstants State, TenantEntity.StaffActionToken? Row, TenantEntity.UserAccount? User);
}
