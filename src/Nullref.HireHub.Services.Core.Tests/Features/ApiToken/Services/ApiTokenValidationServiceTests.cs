using Nullref.HireHub.Services.Core.Features.ApiToken.Models;
using Nullref.HireHub.Services.Core.Features.ApiToken.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.ApiToken.Services;

/// <summary>Chunk 45 - resolving a presented token to a tenant, and the cache in front of it.</summary>
public class ApiTokenValidationServiceTests : TestBase
{
    private ApiTokenCache _cache = new();
    private readonly Guid _clientId;

    public ApiTokenValidationServiceTests() => _clientId = SeedIntegrationClient();

    private ApiTokenService BuildAdmin() => GetService<ApiTokenService>(OpenAdminContext(), _cache);

    private ApiTokenValidationService BuildValidation() => GetAdminService<ApiTokenValidationService>(_cache);

    private async Task<CreatedApiTokenModel> CreateToken(DateTime? expiresAt = null, bool neverExpires = false, string name = "feed")
        => await BuildAdmin().Create(new CreateApiTokenModel { IntegrationClientId = _clientId, Name = name, ExpiresAt = expiresAt, NeverExpires = neverExpires });

    /// <summary>Removes the row directly, bypassing ApiTokenService.Delete (so the cache is not evicted).</summary>
    private void DeleteRowBehindTheCache(Guid id)
    {
        using var admin = OpenAdminContext();
        admin.ApiToken.Remove(admin.ApiToken.Single(x => x.Id == id));
        admin.SaveChanges();
    }

    private AdminEntity.ApiToken Row(Guid id)
    {
        using var admin = OpenAdminContext();
        return admin.ApiToken.AsNoTracking().Single(x => x.Id == id);
    }

    [Fact]
    public async Task Validate_ValidToken_ReturnsTheIdentity()
    {
        var created = await CreateToken(name: "NorthwindTherapy");

        var identity = await BuildValidation().Validate(created.Token);

        Assert.NotNull(identity);
        Assert.Equal(created.ApiToken.Id, identity.TokenId);
        Assert.Equal(TenantId, identity.TenantId);
        Assert.Equal("NorthwindTherapy", identity.Name);
        Assert.Equal(created.ApiToken.ExpiresAt, identity.ExpiresAt);
        Assert.Equal(_clientId, identity.IntegrationClientId);
    }

    [Fact]
    public async Task Validate_LegacyTokenWithNoClient_ResolvesWithANullClient_AlsoFromTheCache()
    {
        using (var admin = OpenAdminContext())
        {
            admin.ApiToken.Add(new AdminEntity.ApiToken { TenantId = TenantId, Name = "legacy", TokenHash = ApiTokenHasher.Hash("hh_legacy-token") });
            await admin.SaveChangesAsync();
        }

        var first = await BuildValidation().Validate("hh_legacy-token");
        var second = await BuildValidation().Validate("hh_legacy-token");

        Assert.NotNull(first);
        Assert.Null(first.IntegrationClientId);
        Assert.Same(first, second);
    }

    [Fact]
    public async Task Validate_BoundToken_KeepsItsClient_WhenServedFromTheCache()
    {
        var created = await CreateToken();

        await BuildValidation().Validate(created.Token);
        DeleteRowBehindTheCache(created.ApiToken.Id);
        var cached = await BuildValidation().Validate(created.Token);

        Assert.NotNull(cached);
        Assert.Equal(_clientId, cached.IntegrationClientId);
    }

    [Fact]
    public async Task Validate_NeverExpiringToken_Works()
    {
        var created = await CreateToken(neverExpires: true);

        var identity = await BuildValidation().Validate(created.Token);

        Assert.NotNull(identity);
        Assert.Null(identity.ExpiresAt);
    }

    [Fact]
    public async Task Validate_TokenForAnotherTenant_ResolvesThatTenant()
    {
        var otherTenant = Guid.NewGuid();
        using (var admin = OpenAdminContext())
        {
            admin.ApiToken.Add(new AdminEntity.ApiToken { TenantId = otherTenant, Name = "theirs", TokenHash = ApiTokenHasher.Hash("hh_theirs") });
            await admin.SaveChangesAsync();
        }

        var identity = await BuildValidation().Validate("hh_theirs");

        Assert.Equal(otherTenant, identity!.TenantId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("garbage")]
    [InlineData("hh_")]
    [InlineData("hh_not-a-real-token")]
    public async Task Validate_MissingUnknownOrGarbage_ReturnsNull(string? token)
    {
        await CreateToken();

        Assert.Null(await BuildValidation().Validate(token));
    }

    [Fact]
    public async Task Validate_OverlongInput_ReturnsNullWithoutTouchingTheDatabase()
    {
        // A disposed context throws on any query, so reaching the database would fail this test.
        var disposed = OpenAdminContext();
        disposed.Dispose();
        var service = new ApiTokenValidationService(NullLoggerFactory.Instance, disposed, _cache);

        Assert.Null(await service.Validate(new string('x', ApiTokenValidationService.MaxTokenLength + 1)));
        Assert.Null(await service.Validate(null));
        Assert.Null(await service.Validate(""));
    }

    [Fact]
    public async Task Validate_InputOfExactlyTheMaximumLength_IsStillLookedUp()
    {
        using (var admin = OpenAdminContext())
        {
            var token = new string('y', ApiTokenValidationService.MaxTokenLength);
            admin.ApiToken.Add(new AdminEntity.ApiToken { TenantId = TenantId, Name = "long", TokenHash = ApiTokenHasher.Hash(token) });
            await admin.SaveChangesAsync();

            Assert.NotNull(await BuildValidation().Validate(token));
        }
    }

    [Fact]
    public async Task Validate_ExpiredToken_ReturnsNull()
    {
        string token;
        using (var admin = OpenAdminContext())
        {
            token = "hh_expired";
            admin.ApiToken.Add(new AdminEntity.ApiToken { TenantId = TenantId, Name = "old", TokenHash = ApiTokenHasher.Hash(token), ExpiresAt = DateTime.UtcNow.AddSeconds(-1) });
            await admin.SaveChangesAsync();
        }

        Assert.Null(await BuildValidation().Validate(token));
    }

    [Fact]
    public async Task Validate_ThePlaintextTokenOfADeletedRow_ReturnsNull()
    {
        var created = await CreateToken();
        await BuildAdmin().Delete(created.ApiToken.Id);

        Assert.Null(await BuildValidation().Validate(created.Token));
    }

    [Fact]
    public async Task Validate_TheStoredHashItselfIsNotAValidToken()
    {
        var created = await CreateToken();

        Assert.Null(await BuildValidation().Validate(Row(created.ApiToken.Id).TokenHash));
    }

    [Fact]
    public async Task Validate_SecondCall_IsServedFromTheCacheWithoutTheDatabase()
    {
        var created = await CreateToken();
        Assert.NotNull(await BuildValidation().Validate(created.Token));

        DeleteRowBehindTheCache(created.ApiToken.Id);

        // The row is gone, yet the token still validates: proof the second call never queried.
        Assert.NotNull(await BuildValidation().Validate(created.Token));
    }

    [Fact]
    public async Task Delete_ThroughTheService_EvictsTheCachedTokenImmediately()
    {
        var created = await CreateToken();
        Assert.NotNull(await BuildValidation().Validate(created.Token));

        await BuildAdmin().Delete(created.ApiToken.Id);

        Assert.Null(await BuildValidation().Validate(created.Token));
    }

    [Fact]
    public async Task Validate_UnknownTokens_AreNeverCached()
    {
        Assert.Null(await BuildValidation().Validate("hh_created-later"));

        using (var admin = OpenAdminContext())
        {
            admin.ApiToken.Add(new AdminEntity.ApiToken { TenantId = TenantId, Name = "late", TokenHash = ApiTokenHasher.Hash("hh_created-later") });
            await admin.SaveChangesAsync();
        }

        // A cached miss would still answer null here.
        Assert.NotNull(await BuildValidation().Validate("hh_created-later"));
    }

    [Fact]
    public async Task Validate_CachedTokenThatExpiresLater_IsRejectedOnTheNextHitWithoutWaitingForTheTtl()
    {
        // 5-minute TTL (the default): only the per-hit expiry re-check can stop this token.
        var created = await CreateToken(expiresAt: DateTime.UtcNow.AddMilliseconds(700));
        Assert.NotNull(await BuildValidation().Validate(created.Token));

        await Task.Delay(1000);

        Assert.Null(await BuildValidation().Validate(created.Token));
    }

    [Fact]
    public async Task Validate_RecordsLastUsedAtOncePerCacheLifetime()
    {
        var created = await CreateToken();
        Assert.Null(Row(created.ApiToken.Id).LastUsedAt);

        await BuildValidation().Validate(created.Token);
        var first = Row(created.ApiToken.Id).LastUsedAt;
        Assert.NotNull(first);
        Assert.InRange((DateTime.UtcNow - first!.Value).TotalMinutes, -1, 1);

        // Reset it behind the cache's back; a cache hit must not write it again.
        using (var admin = OpenAdminContext())
        {
            admin.ApiToken.Single(x => x.Id == created.ApiToken.Id).LastUsedAt = null;
            await admin.SaveChangesAsync();
        }
        await BuildValidation().Validate(created.Token);

        Assert.Null(Row(created.ApiToken.Id).LastUsedAt);
    }

    [Fact]
    public async Task Validate_AfterTheCacheTtlLapses_QueriesTheDatabaseAgain()
    {
        _cache = new ApiTokenCache(TimeSpan.FromMilliseconds(150));
        var created = await CreateToken();
        Assert.NotNull(await BuildValidation().Validate(created.Token));
        DeleteRowBehindTheCache(created.ApiToken.Id);
        Assert.NotNull(await BuildValidation().Validate(created.Token));

        await Task.Delay(400);

        Assert.Null(await BuildValidation().Validate(created.Token));
    }

    [Fact]
    public async Task Validate_CacheKeyIsTheHash_NeverThePlaintext()
    {
        var created = await CreateToken();
        await BuildValidation().Validate(created.Token);

        Assert.True(_cache.TryGet(ApiTokenHasher.Hash(created.Token), out _));
        Assert.False(_cache.TryGet(created.Token, out _));
    }

    [Fact]
    public async Task Create_ThenValidateWithTheReturnedToken_RoundTrips_AndAJwtLookalikeDoesNot()
    {
        var created = await CreateToken();

        Assert.NotNull(await BuildValidation().Validate(created.Token));
        Assert.Null(await BuildValidation().Validate("eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiJ4In0.c2ln"));
    }
}
