using System;

namespace Nullref.HireHub.IntegrationApi.ApiClient
{
    /// <summary>Settings for <see cref="ServiceCollectionExtensions.AddHireHubIntegrationClient"/>.</summary>
    public class HireHubIntegrationClientOptions
    {
        /// <summary>Name of the <see cref="System.Net.Http.IHttpClientFactory"/> client the extension registers (add your own handlers or policies to it).</summary>
        public const string HttpClientName = "HireHubIntegrationApi";

        /// <summary>
        /// The host only, for example <c>https://integration.hirehub.cc</c>: the API's paths already carry <c>/api/v1</c>. A trailing slash is fine.
        /// There is no default; the URL is always supplied by the caller (one per environment).
        /// </summary>
        public Uri BaseUrl { get; set; }

        /// <summary>The API token created for your integration client in HireHub (Admin > Integrations), <c>hh_...</c>. Keep it in configuration or a secret store.</summary>
        public string ApiToken { get; set; }

        /// <summary>Overall timeout of one call. Null keeps the HttpClient default (100 seconds).</summary>
        public TimeSpan? Timeout { get; set; }
    }
}
