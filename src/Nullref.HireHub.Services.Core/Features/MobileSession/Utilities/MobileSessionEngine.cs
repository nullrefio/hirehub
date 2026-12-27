using Nullref.HireHub.Services.Core.Features.Auth.Services;
using Nullref.HireHub.Services.Core.Features.MobileAuth.Models;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.MobileSession.Utilities;

/// <summary>The one place MobileSession rows are created, rotated and revoked, shared by the services that own the sign-in
/// (MobileAuthService opens the tenant context itself) and the ones that manage sessions (ambient tenant). Every method saves.</summary>
internal static class MobileSessionEngine
{
    /// <summary>Revoked and expired rows are kept this long (the reuse-detection window for rotated tokens), then purged by the next sign-in.</summary>
    private static readonly TimeSpan RetainDeadRows = TimeSpan.FromDays(30);

    // ---------- parties ----------

    public static async Task<Guid?> FindStaffPartyId(TenantDataContextType context, Guid userId)
        => await context.Party.AsNoTracking().Where(x => x.StaffUserId == userId).Select(x => (Guid?)x.Id).FirstOrDefaultAsync();

    /// <summary>Lazy create, like the messaging party: two first sign-ins can race, the unique partial index makes the loser's insert fail and it reads the winner's row.</summary>
    public static async Task<Guid> GetOrCreateStaffPartyId(TenantDataContextType context, Guid userId)
    {
        var existing = await FindStaffPartyId(context, userId);
        if (existing != null)
            return existing.Value;

        var party = new TenantEntity.Party { StaffUserId = userId };
        context.Party.Add(party);
        try
        {
            await context.SaveChangesAsync();
            return party.Id;
        }
        catch (DbUpdateException)
        {
            context.Entry(party).State = EntityState.Detached;
            return await FindStaffPartyId(context, userId) ?? throw new InvalidOperationException("The staff party could not be created.");
        }
    }

    public static async Task<Guid?> FindCandidatePartyId(TenantDataContextType context, string normalizedEmail)
        => await context.Party.AsNoTracking().Where(x => x.CandidateEmail == normalizedEmail).Select(x => (Guid?)x.Id).FirstOrDefaultAsync();

    /// <summary>The candidate counterpart of <see cref="GetOrCreateStaffPartyId"/>: the party is keyed by the trimmed lower-case email (the tenant is the schema),
    /// the same row the messaging party resolver uses, so a candidate has one party however it was first created.</summary>
    public static async Task<Guid> GetOrCreateCandidatePartyId(TenantDataContextType context, string normalizedEmail)
    {
        var existing = await FindCandidatePartyId(context, normalizedEmail);
        if (existing != null)
            return existing.Value;

        var party = new TenantEntity.Party { CandidateEmail = normalizedEmail };
        context.Party.Add(party);
        try
        {
            await context.SaveChangesAsync();
            return party.Id;
        }
        catch (DbUpdateException)
        {
            context.Entry(party).State = EntityState.Detached;
            return await FindCandidatePartyId(context, normalizedEmail) ?? throw new InvalidOperationException("The candidate party could not be created.");
        }
    }

    /// <summary>The party of the request's caller on the ambient tenant: the candidate when the candidate context middleware filled it (a candidate token on a
    /// candidate or shared route), otherwise the federated staff user. Null when the caller has no party yet.</summary>
    public static Task<Guid?> FindCallerPartyId(TenantDataContextType context, IUserContextService userContext, ICandidateContextService candidateContext)
        => candidateContext.HasCandidate
            ? FindCandidatePartyId(context, candidateContext.Email!.Trim().ToLowerInvariant())
            : FindStaffPartyId(context, userContext.UserId);

    public static Task<Guid> GetOrCreateCallerPartyId(TenantDataContextType context, IUserContextService userContext, ICandidateContextService candidateContext)
        => candidateContext.HasCandidate
            ? GetOrCreateCandidatePartyId(context, candidateContext.Email!.Trim().ToLowerInvariant())
            : GetOrCreateStaffPartyId(context, userContext.UserId);

    // ---------- issue / rotate ----------

    /// <summary>A device signs in: any live chain of the same device is closed (<see cref="TenantEntity.MobileSessionRevokedReasons.SignedInAgain"/>),
    /// long-dead rows of the party are purged, and a fresh row with a new token is written.</summary>
    public static async Task<IssuedSession> Issue(
        TenantDataContextType context, Guid partyId, MobileSessionKindConstants kind, string tenantSlug,
        MobileDeviceInfoModel device, TimeSpan refreshLifetime, DateTime now)
    {
        var deviceId = device.DeviceId.Trim();

        var stale = await context.MobileSession
            .Where(x => x.PartyId == partyId
                && ((x.RevokedAt != null && x.RevokedAt < now - RetainDeadRows) || x.ExpiresAt < now - RetainDeadRows))
            .ToListAsync();
        context.MobileSession.RemoveRange(stale);

        foreach (var live in await context.MobileSession.Where(x => x.PartyId == partyId && x.DeviceId == deviceId && x.RevokedAt == null).ToListAsync())
        {
            live.RevokedAt = now;
            live.RevokedReason = TenantEntity.MobileSessionRevokedReasons.SignedInAgain;
        }

        var token = MobileRefreshToken.Create(tenantSlug);
        var session = new TenantEntity.MobileSession
        {
            PartyId = partyId,
            Kind = kind,
            RefreshTokenHash = MobileRefreshToken.Hash(token),
            DeviceId = deviceId,
            Platform = device.Platform,
            AppVersion = device.AppVersion.Trim(),
            DeviceName = string.IsNullOrWhiteSpace(device.DeviceName) ? null : device.DeviceName.Trim(),
            CreatedAt = now,
            LastUsedAt = now,
            ExpiresAt = now + refreshLifetime,
        };
        context.MobileSession.Add(session);
        await context.SaveChangesAsync();

        return new IssuedSession(session, token);
    }

    /// <summary>Replaces <paramref name="current"/> (a live row) with the next link of the chain: the old row is revoked as rotated and points at the new one.
    /// Expiry slides: the new row lives <paramref name="refreshLifetime"/> from now. Both rows are written in one SaveChanges.</summary>
    public static async Task<IssuedSession> Rotate(TenantDataContextType context, TenantEntity.MobileSession current, string tenantSlug, TimeSpan refreshLifetime, DateTime now)
    {
        var token = MobileRefreshToken.Create(tenantSlug);
        var next = new TenantEntity.MobileSession
        {
            PartyId = current.PartyId,
            Kind = current.Kind,
            RefreshTokenHash = MobileRefreshToken.Hash(token),
            DeviceId = current.DeviceId,
            Platform = current.Platform,
            AppVersion = current.AppVersion,
            DeviceName = current.DeviceName,
            CreatedAt = now,
            LastUsedAt = now,
            ExpiresAt = now + refreshLifetime,
        };
        context.MobileSession.Add(next);

        current.RevokedAt = now;
        current.RevokedReason = TenantEntity.MobileSessionRevokedReasons.Rotated;
        current.ReplacedBySessionId = next.Id;
        current.LastUsedAt = now;

        await context.SaveChangesAsync();
        return new IssuedSession(next, token);
    }

    // ---------- revoke ----------

    /// <summary>Revokes every live row of one device's chain and switches the device's push registration off (its token must not keep
    /// delivering notifications to a signed-out phone). Rows already revoked keep their own reason.</summary>
    public static async Task RevokeDevice(TenantDataContextType context, Guid partyId, string deviceId, string reason, DateTime now)
    {
        foreach (var live in await context.MobileSession.Where(x => x.PartyId == partyId && x.DeviceId == deviceId && x.RevokedAt == null).ToListAsync())
        {
            live.RevokedAt = now;
            live.RevokedReason = reason;
        }

        foreach (var registration in await context.DeviceRegistration.Where(x => x.PartyId == partyId && x.DeviceId == deviceId).ToListAsync())
        {
            registration.IsActive = false;
            registration.PushToken = null;
        }

        await context.SaveChangesAsync();
    }

    /// <summary>Revokes every live session of one staff user on every device and switches their push registrations off (M20: an integration
    /// deactivated the account, or the person chose a new password). Returns how many sessions were revoked. Saves only when something changed.</summary>
    public static async Task<int> RevokeAllForStaff(TenantDataContextType context, Guid userId, string reason, DateTime now)
    {
        var partyId = await FindStaffPartyId(context, userId);
        if (partyId == null)
            return 0;

        var live = await context.MobileSession.Where(x => x.PartyId == partyId && x.RevokedAt == null).ToListAsync();
        foreach (var session in live)
        {
            session.RevokedAt = now;
            session.RevokedReason = reason;
        }

        var registrations = await context.DeviceRegistration.Where(x => x.PartyId == partyId && x.IsActive).ToListAsync();
        foreach (var registration in registrations)
        {
            registration.IsActive = false;
            registration.PushToken = null;
        }

        if (live.Count > 0 || registrations.Count > 0)
            await context.SaveChangesAsync();
        return live.Count;
    }
}

/// <summary>A freshly written session row together with the plain refresh token, which exists only here and in the response.</summary>
internal sealed record IssuedSession(TenantEntity.MobileSession Session, string RefreshToken);
