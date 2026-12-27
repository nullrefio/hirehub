using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Wallboard.Models;

namespace Nullref.HireHub.Services.Core.Features.Wallboard.Services;

public interface IWallboardKioskService
{
    /// <summary>Whether the company has a kiosk link, and when it was made. Never the token or its hash. Needs Manage Company Settings (at the controller).</summary>
    [QueryMethod]
    Task<WallboardKioskStatusModel> GetStatus();

    /// <summary>Makes the kiosk token, or replaces it if one exists (the old link stops working at once). The plaintext token is in the answer and nowhere else, once. 404 when the company has no settings row yet. Audited (Create the first time, Update when it replaces one).</summary>
    [CommandMethod]
    Task<WallboardKioskTokenModel> Create();

    /// <summary>Revokes the kiosk link: the stored hash is cleared and the old link answers 404. Nothing to revoke is a no-op. Audited when there was a link.</summary>
    [CommandMethod]
    Task Delete();

    /// <summary>The wallboard for a TV that presents the company's kiosk token, no sign-in: the same <see cref="WallboardModel"/> as the staff wallboard, from the same service (<see cref="IWallboardService.GetForKioskAt"/>). A missing, wrong, empty or revoked token is
    /// a 404 (the same answer for all four, so nothing says whether a link ever existed). Read only, and not audited per request (a screen polls every minute); making, regenerating and revoking the link are.</summary>
    [QueryMethod]
    Task<WallboardModel> GetPublic(string? token, string? timeZone = null);
}

/// <summary>
/// The wallboard kiosk link (Chunk 63e follow-up): one revocable credential per company that lets a TV show the wallboard without a login. Only the SHA-256 of the token is stored (<see cref="WallboardKioskTokenHasher"/>), compared in constant time; the plaintext is
/// returned once by <see cref="Create"/>. The public read builds the board through <see cref="IWallboardService.GetForKioskAt"/>, never its own query, so the numbers cannot differ from the staff wallboard's.
/// </summary>
[ScopedLifetime]
public class WallboardKioskService(IServiceConfiguration serviceConfiguration, IWallboardService wallboardService, IAuditService auditService)
    : ServiceBase(serviceConfiguration), IWallboardKioskService
{
    public async Task<WallboardKioskStatusModel> GetStatus()
    {
        var row = await TenantContext.Company.AsNoTracking()
            .Select(x => new { x.WallboardKioskTokenHash, x.WallboardKioskTokenCreatedAt })
            .FirstOrDefaultAsync();

        var active = !string.IsNullOrEmpty(row?.WallboardKioskTokenHash);
        return new WallboardKioskStatusModel { IsActive = active, CreatedAt = active ? row!.WallboardKioskTokenCreatedAt : null };
    }

    public async Task<WallboardKioskTokenModel> Create()
    {
        var company = await TenantContext.Company.FirstOrDefaultAsync() ?? throw new EntityNotFoundException(nameof(Create));

        var replaced = !string.IsNullOrEmpty(company.WallboardKioskTokenHash);
        var token = OpaqueTokenGenerator.Generate();
        var now = DateTime.UtcNow;

        company.WallboardKioskTokenHash = WallboardKioskTokenHasher.Hash(token);
        company.WallboardKioskTokenCreatedAt = now;
        await TenantContext.SaveChangesAsync();

        await Audit(company.Id, replaced ? AuditActionConstants.Update : AuditActionConstants.Create);
        return new WallboardKioskTokenModel { Token = token, CreatedAt = now };
    }

    public async Task Delete()
    {
        var company = await TenantContext.Company.FirstOrDefaultAsync();
        if (company == null || string.IsNullOrEmpty(company.WallboardKioskTokenHash))
            return;

        company.WallboardKioskTokenHash = null;
        company.WallboardKioskTokenCreatedAt = null;
        await TenantContext.SaveChangesAsync();

        await Audit(company.Id, AuditActionConstants.Delete);
    }

    public async Task<WallboardModel> GetPublic(string? token, string? timeZone = null)
    {
        var stored = await TenantContext.Company.AsNoTracking().Select(x => x.WallboardKioskTokenHash).FirstOrDefaultAsync();
        if (!WallboardKioskTokenHasher.Matches(token, stored))
            throw new EntityNotFoundException(nameof(GetPublic));

        return await wallboardService.GetForKioskAt(DateTime.UtcNow, timeZone);
    }

    private Task Audit(Guid companyId, AuditActionConstants action)
        => auditService.Log(AuditSubjectTypeConstants.WallboardKioskToken, companyId, action, DataClassConstants.Administrative, PurposeCodeConstants.RoutineRecruiting);
}
