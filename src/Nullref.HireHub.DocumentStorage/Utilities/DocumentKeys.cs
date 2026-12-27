namespace Nullref.HireHub.DocumentStorage.Utilities;

/// <summary>S3 key layout: "{tenantId}/{documentId}", both lowercase "D" guids, so one tenant's documents share a prefix.</summary>
internal static class DocumentKeys
{
    private const int GuidLength = 36;

    public static string TenantPrefix(Guid tenantId) => tenantId.ToString("D");

    public static string Build(Guid tenantId, Guid documentId) => $"{TenantPrefix(tenantId)}/{documentId:D}";

    /// <summary>Real S3 returns "{tenant}/{document}". The Nullref fake flattens "/" to "-" in its keys and ignores the
    /// list prefix, so accept either separator and verify the tenant ourselves.</summary>
    public static bool TryParseDocumentId(Guid tenantId, string key, out Guid documentId)
    {
        documentId = Guid.Empty;
        var tenant = TenantPrefix(tenantId);

        if (key.Length != tenant.Length + 1 + GuidLength
            || !key.StartsWith(tenant, StringComparison.OrdinalIgnoreCase)
            || (key[tenant.Length] != '/' && key[tenant.Length] != '-'))
            return false;

        return Guid.TryParseExact(key[(tenant.Length + 1)..], "D", out documentId);
    }
}
