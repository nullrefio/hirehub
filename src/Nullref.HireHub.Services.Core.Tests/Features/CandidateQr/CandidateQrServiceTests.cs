using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Auth.Services;
using Nullref.HireHub.Services.Core.Features.CandidateQr.Services;
using Nullref.HireHub.Services.Core.Features.CandidateQr.Utilities;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Models;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Services;
using Nullref.HireHub.Services.Core.Tests.Features.RecruiterMobile;

namespace Nullref.HireHub.Services.Core.Tests.Features.CandidateQr;

/// <summary>"My QR" and the recruiter's badge scan (M18): the candidate's code is opaque, stable while it is fresh, replaced when nearly expired, belongs to the session's candidate only; the recruiter resolves it to the
/// candidate of the agency with the card's visibility, and an unknown, expired or malformed code is a 404.</summary>
public class CandidateQrServiceTests : RecruiterMobileTestBase
{
    private const string Nia = "nia@example.com";
    private const string Bo = "bo@example.com";

    private CandidateContextService Session(string email, Guid? tenantId = null) => new() { Email = email, TenantId = tenantId ?? TenantId, Slug = "acme" };

    private CandidateQrService BuildQr(string email = Nia) => GetService<CandidateQrService>(Session(email));

    private RecruiterBadgeScanService BuildScan() => GetService<RecruiterBadgeScanService>(GetJobAuthorizationService(), BuildUserAccounts());

    private static ScanBadgeModel Scan(string code) => new() { Code = code };

    private List<TenantEntity.CandidateQrCode> Codes()
    {
        using var context = OpenTenantContext();
        return context.CandidateQrCode.AsNoTracking().OrderBy(x => x.CreatedTimestamp).ThenBy(x => x.Id).ToList();
    }

    private void SetExpiry(string code, DateTime expiresAt)
    {
        using var context = OpenTenantContext();
        context.CandidateQrCode.Single(x => x.Code == code).ExpiresAt = expiresAt;
        context.SaveChanges();
        serviceConfiguration.TenantContext.ChangeTracker.Clear();
    }

    // ---------- the candidate's code ----------

    [Fact]
    public async Task Create_ReturnsAnOpaqueCodeValidFor24Hours_ForTheSessionsCandidate()
    {
        var model = await BuildQr().Create();

        Assert.Matches("^[A-Z2-7]{12}$", model.Code);
        Assert.InRange(model.ExpiresAt, DateTime.UtcNow.AddHours(23.9), DateTime.UtcNow.AddHours(24.1));
        var row = Assert.Single(Codes());
        Assert.Equal(model.Code, row.Code);
        using var context = OpenTenantContext();
        Assert.Equal(Nia, context.Party.Single(x => x.Id == row.PartyId).CandidateEmail);
        Assert.DoesNotContain("NIA", model.Code);
    }

    [Fact]
    public async Task Create_Again_HandsBackTheSameCode_WhileItIsFresh()
    {
        var first = await BuildQr().Create();
        var second = await BuildQr().Create();

        Assert.Equal(first.Code, second.Code);
        Assert.Equal(first.ExpiresAt, second.ExpiresAt);
        Assert.Single(Codes());
    }

    [Fact]
    public async Task Create_WithLessThanAnHourLeft_MakesAFreshCode_AndRemovesExpiredOnes()
    {
        var old = await BuildQr().Create();
        SetExpiry(old.Code, DateTime.UtcNow.AddMinutes(30));
        var fresh = await BuildQr().Create();
        Assert.NotEqual(old.Code, fresh.Code);

        // The nearly expired code still works until it expires; once expired it is cleaned up by the next fresh one.
        SetExpiry(old.Code, DateTime.UtcNow.AddMinutes(-5));
        SetExpiry(fresh.Code, DateTime.UtcNow.AddMinutes(20));
        var third = await BuildQr().Create();

        var codes = Codes().Select(x => x.Code).ToList();
        Assert.DoesNotContain(old.Code, codes);
        Assert.Contains(fresh.Code, codes);
        Assert.Contains(third.Code, codes);
    }

    [Fact]
    public async Task EachCandidateGetsTheirOwnCode()
    {
        var nia = await BuildQr(Nia).Create();
        var bo = await BuildQr(" BO@Example.com ").Create();

        Assert.NotEqual(nia.Code, bo.Code);
        Assert.Equal(2, Codes().Select(x => x.PartyId).Distinct().Count());
    }

    [Fact]
    public async Task Create_WithoutAUsableSession_OrForAnotherTenant_IsForbidden_AndWritesNothing()
    {
        await Assert.ThrowsAsync<ForbiddenException>(() => GetService<CandidateQrService>(new CandidateContextService()).Create());
        await Assert.ThrowsAsync<ForbiddenException>(() => GetService<CandidateQrService>(Session(Nia, Guid.NewGuid())).Create());

        Assert.Empty(Codes());
    }

    // ---------- the recruiter's scan ----------

    [Fact]
    public async Task Resolve_FindsTheCandidateWithThatEmail_CaseInsensitively()
    {
        SignInAsUserWithPermissions(PermissionConstants.ViewCandidates);
        var id = SeedCandidateWith("Nia", "Nurse", "Nia@Example.com");
        var qr = await BuildQr().Create();

        var result = await BuildScan().Resolve(Scan(qr.Code));

        Assert.Equal(id, result.CandidateId);
        Assert.Equal("Nia Nurse", result.FullName);
        Assert.Equal(Nia, result.Email);
    }

    [Fact]
    public async Task Resolve_AcceptsAPastedCode_WithHyphensAndLowerCase()
    {
        SignInAsUserWithPermissions(PermissionConstants.ViewCandidates);
        var id = SeedCandidateWith("Nia", "Nurse", Nia);
        var qr = await BuildQr().Create();
        var pasted = $" {qr.Code[..4]}-{qr.Code[4..8]}-{qr.Code[8..]} ".ToLowerInvariant();

        Assert.Equal(id, (await BuildScan().Resolve(Scan(pasted))).CandidateId);
    }

    [Fact]
    public async Task Resolve_ForAPersonWhoIsNotACandidateYet_ReturnsOnlyTheEmail()
    {
        SignInAsUserWithPermissions(PermissionConstants.ViewCandidates);
        var qr = await BuildQr(Bo).Create();

        var result = await BuildScan().Resolve(Scan(qr.Code));

        Assert.Null(result.CandidateId);
        Assert.Null(result.FullName);
        Assert.Equal(Bo, result.Email);
    }

    [Fact]
    public async Task Resolve_AnUnknownCode_AnExpiredCode_AndMalformedCodes_AreAll404()
    {
        SignInAsUserWithPermissions(PermissionConstants.ViewCandidates);
        SeedCandidateWith("Nia", "Nurse", Nia);
        var qr = await BuildQr().Create();
        SetExpiry(qr.Code, DateTime.UtcNow.AddSeconds(-1));

        foreach (var code in new[] { qr.Code, "ABCDEFGHJKLM", "short", "0000-0000-0000", new string('A', 40) })
            await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildScan().Resolve(Scan(code)));
        await Assert.ThrowsAnyAsync<Exception>(() => BuildScan().Resolve(Scan(string.Empty)));
        await Assert.ThrowsAnyAsync<Exception>(() => BuildScan().Resolve(Scan(new string('A', 65))));
    }

    [Fact]
    public async Task Resolve_DoesNotRevealACandidateOutsideTheCallersJobs()
    {
        var world = SeedWorld();
        var me = SignInAsUserWithPermissions();
        Grant(me, SeedJob(world, title: "Granted"), JobRoleConstants.Interviewer);
        SeedCandidateWith("Nia", "Nurse", Nia);
        var qr = await BuildQr().Create();

        var result = await BuildScan().Resolve(Scan(qr.Code));

        Assert.Null(result.CandidateId);
        Assert.Null(result.FullName);
        Assert.Equal(Nia, result.Email);
    }

    [Fact]
    public async Task Resolve_UsesTheCodeOfTheAgencysOwnSchemaOnly()
    {
        // A second agency is a separate schema: its codes are not in this one, so they are unknown here (the endpoint tests do this across two hosts).
        SignInAsUserWithPermissions(PermissionConstants.ViewCandidates);
        var anotherAgencyCode = CandidateQrCodes.Generate();

        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildScan().Resolve(Scan(anotherAgencyCode)));
    }
}
