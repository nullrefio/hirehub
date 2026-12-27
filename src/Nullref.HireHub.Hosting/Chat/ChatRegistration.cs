using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Nullref.HireHub.Services.Core.Features.Chat.Services;

namespace Nullref.HireHub.Hosting.Chat;

/// <summary>
/// What Services.Core's chat feature needs from the web host (Chunk 50b): the webhook sender, the secret protector and their
/// plumbing. Services.Core registers its own chat services by scanning, and those constructors need these two interfaces, so BOTH
/// API hosts call <see cref="AddHireHubChat"/> (the Integration API never posts anything, its container just has to be able to build).
/// The queue worker that actually posts is RestApi-only (ChatNotificationBackgroundService).
/// </summary>
public static class ChatRegistration
{
    public const string KeysPathSetting = "DataProtection:KeysPath";

    public static IServiceCollection AddHireHubChat(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddChatWebhookHttpClient();
        services.AddSingleton<IChatWebhookSender, ChatWebhookSender>();
        services.AddScoped<ISecretProtector, DataProtectionSecretProtector>();

        // Webhook addresses are stored encrypted with ASP.NET Data Protection (one purpose per tenant). Every instance of the
        // host that writes or reads them must share one key ring: set DataProtection:KeysPath to a persistent directory in
        // production, otherwise stored addresses become unreadable after a redeploy and each channel has to be saved again.
        var dataProtection = services.AddDataProtection().SetApplicationName("Nullref.HireHub");
        if (configuration[KeysPathSetting] is { Length: > 0 } keysPath)
            dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keysPath));

        return services;
    }

    /// <summary>Registers the <c>chat-webhooks</c> named client: 10 second timeout, no redirects (a redirect could send the message to
    /// a host that was never allowlisted), pooled connections recycled every two minutes, and no HttpClient logging (the address
    /// is a secret).</summary>
    public static IServiceCollection AddChatWebhookHttpClient(this IServiceCollection services)
    {
        services.AddHttpClient(ChatWebhookSender.ClientName, client => client.Timeout = TimeSpan.FromSeconds(ChatWebhookSender.TimeoutSeconds))
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            })
            .RemoveAllLoggers();
        return services;
    }
}
