using System;
using System.Net.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Nullref.HireHub.IntegrationApi.ApiClient
{
    public static class ServiceCollectionExtensions
    {
        /// <summary>
        /// Registers <see cref="IHireHubIntegrationClient"/> / <see cref="HireHubIntegrationClient"/> (transient, on a named
        /// <see cref="IHttpClientFactory"/> client, so connections are pooled and handlers rotate). Returns the <see cref="IHttpClientBuilder"/> so
        /// you can add your own handlers or a retry policy.
        /// </summary>
        /// <example>
        /// services.AddHireHubIntegrationClient(o => { o.BaseUrl = new Uri(cfg["HireHub:Url"]); o.ApiToken = cfg["HireHub:Token"]; });
        /// </example>
        public static IHttpClientBuilder AddHireHubIntegrationClient(this IServiceCollection services, Action<HireHubIntegrationClientOptions> configure)
        {
            if (services == null)
                throw new ArgumentNullException(nameof(services));
            if (configure == null)
                throw new ArgumentNullException(nameof(configure));

            services.Configure(configure);
            services.AddTransient(provider =>
            {
                var options = provider.GetRequiredService<IOptions<HireHubIntegrationClientOptions>>().Value;
                var httpClient = provider.GetRequiredService<IHttpClientFactory>().CreateClient(HireHubIntegrationClientOptions.HttpClientName);
                return new HireHubIntegrationClient(options.BaseUrl, options.ApiToken, httpClient, disposeHttpClient: false);
            });
            services.AddTransient<IHireHubIntegrationClient>(provider => provider.GetRequiredService<HireHubIntegrationClient>());

            return services.AddHttpClient(HireHubIntegrationClientOptions.HttpClientName, (provider, client) =>
            {
                var timeout = provider.GetRequiredService<IOptions<HireHubIntegrationClientOptions>>().Value.Timeout;
                if (timeout.HasValue)
                    client.Timeout = timeout.Value;
            });
        }
    }
}
