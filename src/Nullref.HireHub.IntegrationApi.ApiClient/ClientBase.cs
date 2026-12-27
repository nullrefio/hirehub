using System;
using System.Collections.Generic;
using System.Linq;

namespace Nullref.HireHub.IntegrationApi.ApiClient
{
    /// <summary>
    /// Base class of every generated client (model.g.cs names it through <c>ClientConfig.ClientBaseClassName</c>). It carries what every call needs:
    /// the <c>Authorization</c> header and any default request headers (for example a fixed <c>X-Correlation-Id</c>), applied by each client's
    /// <c>PrepareRequest</c> hook below. A new API tag generates a new client that has NO hook until a partial is added here: the
    /// ApiClient tests fail until it is (every generated client must apply <see cref="ApplyTemplate"/>).
    /// </summary>
    public abstract class ClientBase : IDisposable
    {
        private bool disposedValue;

        /// <summary>Sent as the <c>Authorization</c> header of every request when set (<c>Bearer hh_...</c>).</summary>
        public System.Net.Http.Headers.AuthenticationHeaderValue TemplateAuthorization { get; set; } = null;

        /// <summary>Extra headers added to every request.</summary>
        public List<Tuple<string, string>> TemplateRequestHeaders { get; } = new List<Tuple<string, string>>();

        /// <summary>Called by each generated client's PrepareRequest hook.</summary>
        protected void ApplyTemplate(System.Net.Http.HttpClient client, System.Net.Http.HttpRequestMessage request)
        {
            // Remove any null-keyed headers that can cause issues
            var tempList = client.DefaultRequestHeaders.Where(x => x.Key != null).ToList();
            if (tempList.Count != client.DefaultRequestHeaders.Count())
            {
                client.DefaultRequestHeaders.Clear();
                foreach (var item in tempList)
                    client.DefaultRequestHeaders.Add(item.Key, item.Value);
            }

            if (TemplateAuthorization != null)
                request.Headers.Authorization = TemplateAuthorization;
            TemplateRequestHeaders.ForEach(x => request.Headers.Add(x.Item1, x.Item2));
        }

        protected virtual void Dispose(bool disposing)
        {
            if (!disposedValue)
            {
                disposedValue = true;
            }
        }

        void IDisposable.Dispose()
        {
            Dispose(disposing: true);
            GC.SuppressFinalize(this);
        }
    }

    // One partial per generated client: NSwag calls PrepareRequest (both overloads exist; the string one runs last, once the URL is complete).
    public partial class PingClient
    {
        partial void PrepareRequest(System.Net.Http.HttpClient client, System.Net.Http.HttpRequestMessage request, string url) => ApplyTemplate(client, request);
    }

    public partial class CompanyClient
    {
        partial void PrepareRequest(System.Net.Http.HttpClient client, System.Net.Http.HttpRequestMessage request, string url) => ApplyTemplate(client, request);
    }

    public partial class JobClient
    {
        partial void PrepareRequest(System.Net.Http.HttpClient client, System.Net.Http.HttpRequestMessage request, string url) => ApplyTemplate(client, request);
    }

    public partial class PostingClient
    {
        partial void PrepareRequest(System.Net.Http.HttpClient client, System.Net.Http.HttpRequestMessage request, string url) => ApplyTemplate(client, request);
    }

    public partial class CandidateClient
    {
        partial void PrepareRequest(System.Net.Http.HttpClient client, System.Net.Http.HttpRequestMessage request, string url) => ApplyTemplate(client, request);
    }

    public partial class ApplicationClient
    {
        partial void PrepareRequest(System.Net.Http.HttpClient client, System.Net.Http.HttpRequestMessage request, string url) => ApplyTemplate(client, request);
    }

    public partial class UserClient
    {
        partial void PrepareRequest(System.Net.Http.HttpClient client, System.Net.Http.HttpRequestMessage request, string url) => ApplyTemplate(client, request);
    }
}
