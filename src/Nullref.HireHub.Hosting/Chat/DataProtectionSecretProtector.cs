using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Nullref.HireHub.Infrastructure;
using Nullref.HireHub.Services.Core.Features.Chat.Services;

namespace Nullref.HireHub.Hosting.Chat;

/// <summary>
/// <see cref="ISecretProtector"/> on ASP.NET Data Protection (Chunk 50b), used for chat webhook addresses. The protector purpose
/// includes the tenant id, so one tenant's ciphertext cannot be decrypted in another tenant's scope even if rows were copied
/// across. The key ring is what makes stored addresses readable: if the keys are lost (for example a container without a persistent
/// <c>DataProtection:KeysPath</c>), <see cref="Unprotect"/> returns null and the channel reports "could not be read" until an
/// administrator enters the address again.
/// </summary>
public class DataProtectionSecretProtector(IDataProtectionProvider provider, IUserContextService userContextService) : ISecretProtector
{
    public const string Purpose = "Nullref.HireHub.ChatWebhookUrl.v1";

    private IDataProtector Protector => provider.CreateProtector(Purpose, userContextService.TenantId.ToString("N"));

    public string Protect(string plainText) => Protector.Protect(plainText);

    public string? Unprotect(string protectedText)
    {
        try
        {
            return Protector.Unprotect(protectedText);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}
