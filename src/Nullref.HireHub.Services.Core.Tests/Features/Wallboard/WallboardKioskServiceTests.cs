using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Company.Models;
using Nullref.HireHub.Services.Core.Features.Wallboard.Models;
using Nullref.HireHub.Services.Core.Features.Wallboard.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Wallboard;

/// <summary>
/// Chunk 63e follow-up: the wallboard kiosk link. Only the hash is stored, the plaintext comes back once, regenerating or revoking makes the old link a 404, a wrong / empty / oversized / revoked token is the same 404, the
/// public read goes through the shared wallboard service, and create / regenerate / revoke are audited while a use of the link is not.
/// </summary>
public class WallboardKioskServiceTests : TestBase
{
    private sealed class StubWallboard : IWallboardService
    {
        public int KioskCalls { get; private set; }

        public string? LastTimeZone { get; private set; }

        public Task<WallboardModel> Get(string? timeZone = null) => throw new NotSupportedException();

        public Task<WallboardModel> GetAt(DateTime nowUtc, string? timeZone = null) => throw new NotSupportedException();

        public Task<WallboardModel> GetForKioskAt(DateTime nowUtc, string? timeZone = null)
        {
            KioskCalls++;
            LastTimeZone = timeZone;
            return Task.FromResult(new WallboardModel { GeneratedAt = nowUtc, SubmittalsToday = 7 });
        }
    }

    private readonly StubWallboard _wallboard = new();

    private WallboardKioskService Service() => GetService<WallboardKioskService>(_wallboard, GetService<AuditService>());

    private void SeedCompany()
    {
        using var context = OpenTenantContext();
        context.Company.Add(new TenantEntity.Company { Name = "Acme" });
        context.SaveChanges();
    }

    private (string? Hash, DateTime? CreatedAt) StoredToken()
    {
        using var context = OpenTenantContext();
        var company = context.Company.Single();
        return (company.WallboardKioskTokenHash, company.WallboardKioskTokenCreatedAt);
    }

    private int AuditCount(AuditActionConstants action)
    {
        using var context = OpenTenantContext();
        return context.AuditEntry.Count(x => x.SubjectType == AuditSubjectTypeConstants.WallboardKioskToken && x.Action == action);
    }

    [Fact]
    public async Task Status_WithNoLink_IsInactive()
    {
        SignInAsAdmin();
        SeedCompany();

        var status = await Service().GetStatus();

        Assert.False(status.IsActive);
        Assert.Null(status.CreatedAt);
    }

    [Fact]
    public async Task Create_ReturnsThePlaintextOnce_AndStoresOnlyItsHash()
    {
        SignInAsAdmin();
        SeedCompany();

        var created = await Service().Create();

        Assert.False(string.IsNullOrWhiteSpace(created.Token));
        Assert.Equal(43, created.Token.Length); // 32 random bytes, URL-safe base64 without padding
        var (hash, createdAt) = StoredToken();
        Assert.Equal(WallboardKioskTokenHasher.Hash(created.Token), hash);
        Assert.Equal(64, hash!.Length);
        Assert.DoesNotContain(created.Token, hash);
        Assert.NotNull(createdAt);

        var status = await Service().GetStatus();
        Assert.True(status.IsActive);
        Assert.Equal(createdAt, status.CreatedAt);
        Assert.Equal(1, AuditCount(AuditActionConstants.Create));
    }

    [Fact]
    public async Task Create_WithoutACompanyRow_Is404()
    {
        SignInAsAdmin();

        await Assert.ThrowsAsync<EntityNotFoundException>(() => Service().Create());
    }

    [Fact]
    public async Task Create_AgainReplacesTheToken_TheOldOneStopsWorking_AndItIsAuditedAsAnUpdate()
    {
        SignInAsAdmin();
        SeedCompany();
        var first = await Service().Create();
        var second = await Service().Create();

        Assert.NotEqual(first.Token, second.Token);
        await Assert.ThrowsAsync<EntityNotFoundException>(() => Service().GetPublic(first.Token));
        Assert.NotNull(await Service().GetPublic(second.Token));
        Assert.Equal(1, AuditCount(AuditActionConstants.Create));
        Assert.Equal(1, AuditCount(AuditActionConstants.Update));
    }

    [Fact]
    public async Task Delete_RevokesTheLink_AndANewDeleteIsANoOp()
    {
        SignInAsAdmin();
        SeedCompany();
        var created = await Service().Create();

        await Service().Delete();
        await Service().Delete();

        await Assert.ThrowsAsync<EntityNotFoundException>(() => Service().GetPublic(created.Token));
        var (hash, createdAt) = StoredToken();
        Assert.Null(hash);
        Assert.Null(createdAt);
        Assert.False((await Service().GetStatus()).IsActive);
        Assert.Equal(1, AuditCount(AuditActionConstants.Delete));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-the-token")]
    public async Task GetPublic_AMissingEmptyOrWrongToken_Is404_AndTheBoardIsNeverBuilt(string? token)
    {
        SignInAsAdmin();
        SeedCompany();
        await Service().Create();

        await Assert.ThrowsAsync<EntityNotFoundException>(() => Service().GetPublic(token));

        Assert.Equal(0, _wallboard.KioskCalls);
    }

    [Fact]
    public async Task GetPublic_AnOversizedToken_Is404()
    {
        SignInAsAdmin();
        SeedCompany();
        await Service().Create();

        await Assert.ThrowsAsync<EntityNotFoundException>(() => Service().GetPublic(new string('a', 5000)));
    }

    [Fact]
    public async Task GetPublic_WhenNoLinkWasEverMade_IsTheSame404_EvenForAnEmptyToken()
    {
        SignInAsAdmin();
        SeedCompany();

        await Assert.ThrowsAsync<EntityNotFoundException>(() => Service().GetPublic(string.Empty));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => Service().GetPublic("anything"));
    }

    [Fact]
    public async Task GetPublic_WithTheRightToken_ReturnsTheSharedWallboard_PassesTheTimeZone_AndIsNotAudited()
    {
        SignInAsAdmin();
        SeedCompany();
        var created = await Service().Create();

        var board = await Service().GetPublic(created.Token, "America/Chicago");

        Assert.Equal(7, board.SubmittalsToday);
        Assert.Equal(1, _wallboard.KioskCalls);
        Assert.Equal("America/Chicago", _wallboard.LastTimeZone);
        using var context = OpenTenantContext();
        Assert.Equal(1, context.AuditEntry.Count(x => x.SubjectType == AuditSubjectTypeConstants.WallboardKioskToken));
    }

    [Fact]
    public void Matches_IsFalseWithoutAStoredHash_AndTrueOnlyForTheTokenThatWasHashed()
    {
        var hash = WallboardKioskTokenHasher.Hash("abc");

        Assert.True(WallboardKioskTokenHasher.Matches("abc", hash));
        Assert.False(WallboardKioskTokenHasher.Matches("abd", hash));
        Assert.False(WallboardKioskTokenHasher.Matches("abc", null));
        Assert.False(WallboardKioskTokenHasher.Matches("abc", string.Empty));
        Assert.False(WallboardKioskTokenHasher.Matches(null, hash));
        Assert.False(WallboardKioskTokenHasher.Matches(string.Empty, WallboardKioskTokenHasher.Hash(string.Empty)));
    }

    [Fact]
    public void TheCompanyModels_NeverCarryTheTokenOrItsHash()
    {
        var names = typeof(CompanyModel).GetProperties().Concat(typeof(UpdateCompanyModel).GetProperties()).Select(x => x.Name);

        Assert.DoesNotContain(names, x => x.Contains("Kiosk", StringComparison.OrdinalIgnoreCase));
    }
}
