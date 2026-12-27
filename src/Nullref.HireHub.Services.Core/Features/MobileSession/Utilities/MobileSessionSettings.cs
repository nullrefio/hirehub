using Microsoft.Extensions.Configuration;

namespace Nullref.HireHub.Services.Core.Features.MobileSession.Utilities;

/// <summary>The lifetimes of the mobile tokens, from the "Mobile" configuration section (MOBILE-APP-PLAN.md section 3.4):
/// <c>Mobile:RefreshTokenDays</c> (sliding, default 90) and <c>Mobile:AccessTokenMinutes</c> (default 60). Non-positive or
/// unparsable values fall back to the defaults.</summary>
public static class MobileSessionSettings
{
    public const string RefreshTokenDaysKey = "Mobile:RefreshTokenDays";
    public const string AccessTokenMinutesKey = "Mobile:AccessTokenMinutes";
    public const int DefaultRefreshTokenDays = 90;
    public const int DefaultAccessTokenMinutes = 60;

    public static TimeSpan RefreshTokenLifetime(IConfiguration configuration)
        => TimeSpan.FromDays(Positive(configuration[RefreshTokenDaysKey], DefaultRefreshTokenDays));

    public static TimeSpan AccessTokenLifetime(IConfiguration configuration)
        => TimeSpan.FromMinutes(Positive(configuration[AccessTokenMinutesKey], DefaultAccessTokenMinutes));

    private static int Positive(string? value, int fallback)
        => int.TryParse(value, out var parsed) && parsed > 0 ? parsed : fallback;
}
