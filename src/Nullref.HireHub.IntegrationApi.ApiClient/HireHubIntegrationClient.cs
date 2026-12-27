using System;
using System.Net.Http;
using System.Net.Http.Headers;

namespace Nullref.HireHub.IntegrationApi.ApiClient
{
    /// <summary>
    /// One object for the whole Integration API: <c>new HireHubIntegrationClient(new Uri("https://integration.hirehub.cc"), token)</c>, then
    /// <c>client.Jobs.UpsertBatchAsync(...)</c> (or <c>client.Jobs.UpsertManyAsync(...)</c> for any number of jobs). It owns the seven generated clients (one per API tag), points them at the base URL and sends
    /// <c>Authorization: Bearer</c> on every call. Errors are <see cref="ApiException"/> / <c>ApiException&lt;IntegrationProblem&gt;</c>.
    /// </summary>
    public class HireHubIntegrationClient : IHireHubIntegrationClient, IDisposable
    {
        private readonly HttpClient _httpClient;
        private readonly bool _disposeHttpClient;
        private readonly ClientBase[] _clients;

        /// <param name="baseUrl">The host only, e.g. https://integration.hirehub.cc (the paths carry /api/v1). A trailing slash is tolerated.</param>
        /// <param name="apiToken">The API token (hh_...).</param>
        /// <param name="httpClient">Optional. Your own HttpClient (its BaseAddress is not used and its default headers are left alone); when omitted one is created and disposed with this object.</param>
        public HireHubIntegrationClient(Uri baseUrl, string apiToken, HttpClient httpClient = null)
            : this(baseUrl, apiToken, httpClient, disposeHttpClient: httpClient == null)
        {
        }

        /// <param name="baseUrl">The host only, e.g. https://integration.hirehub.cc.</param>
        /// <param name="apiToken">The API token (hh_...).</param>
        /// <param name="httpClient">The HttpClient to use; null creates one.</param>
        /// <param name="disposeHttpClient">Whether disposing this object also disposes <paramref name="httpClient"/> (false for factory-created clients).</param>
        public HireHubIntegrationClient(Uri baseUrl, string apiToken, HttpClient httpClient, bool disposeHttpClient)
        {
            if (baseUrl == null)
                throw new ArgumentNullException(nameof(baseUrl));
            if (!baseUrl.IsAbsoluteUri)
                throw new ArgumentException("The base URL must be absolute, e.g. https://integration.hirehub.cc", nameof(baseUrl));
            if (string.IsNullOrWhiteSpace(apiToken))
                throw new ArgumentException("An API token is required.", nameof(apiToken));

            _httpClient = httpClient ?? new HttpClient();
            _disposeHttpClient = disposeHttpClient || httpClient == null;
            var url = baseUrl.ToString().TrimEnd('/');
            var authorization = new AuthenticationHeaderValue("Bearer", apiToken.Trim());

            var ping = new PingClient(url, _httpClient);
            var company = new CompanyClient(url, _httpClient);
            var users = new UserClient(url, _httpClient);
            var jobs = new JobClient(url, _httpClient);
            var postings = new PostingClient(url, _httpClient);
            var candidates = new CandidateClient(url, _httpClient);
            var applications = new ApplicationClient(url, _httpClient);
            _clients = new ClientBase[] { ping, company, users, jobs, postings, candidates, applications };
            foreach (var client in _clients)
                client.TemplateAuthorization = authorization;

            Ping = ping;
            Company = company;
            Users = users;
            Jobs = jobs;
            Postings = postings;
            Candidates = candidates;
            Applications = applications;
        }

        /// <inheritdoc />
        public IPingClient Ping { get; }

        /// <inheritdoc />
        public ICompanyClient Company { get; }

        /// <inheritdoc />
        public IUserClient Users { get; }

        /// <inheritdoc />
        public IJobClient Jobs { get; }

        /// <inheritdoc />
        public IPostingClient Postings { get; }

        /// <inheritdoc />
        public ICandidateClient Candidates { get; }

        /// <inheritdoc />
        public IApplicationClient Applications { get; }

        /// <summary>Adds a header to every later request of every client (for example a fixed <c>X-Correlation-Id</c> for a batch job).</summary>
        public void AddRequestHeader(string name, string value)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("A header name is required.", nameof(name));
            foreach (var client in _clients)
                client.TemplateRequestHeaders.Add(Tuple.Create(name, value));
        }

        /// <summary>Disposes the HttpClient when this object created it.</summary>
        public void Dispose()
        {
            if (_disposeHttpClient)
                _httpClient.Dispose();
            GC.SuppressFinalize(this);
        }
    }
}
