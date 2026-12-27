using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Nullref.HireHub.IntegrationApi.ApiClient
{
    /// <summary>Hand-written conveniences on top of the generated <see cref="IApplicationClient"/> (<c>client.Applications.UpsertManyAsync(...)</c>).</summary>
    public static class ApplicationClientExtensions
    {
        /// <summary>The most applications one <c>POST /applications:batch</c> call takes (the API's own limit).</summary>
        public const int MaxBatchSize = 250;

        /// <summary>
        /// Pushes any number of applications: splits them into batches of at most <paramref name="batchSize"/> (default and maximum 250), sends the batches one after the other
        /// through <c>UpsertBatchAsync</c> and returns ONE combined result, one entry per application in the order given plus the totals. 30,000 applications are about 120 requests.
        /// An application that fails (the item's <c>Status</c> is Failed, with <c>Error.Code</c>) does not stop the rest; a failed request (for example a 429 or a 5xx) throws
        /// <see cref="ApiException"/> and stops, so applications of earlier batches are already saved (pushing again is safe: applications are create-once, a repeat of an earlier submission is answered <c>Ignored</c>).
        /// Candidates given inline are shared by the items of the same batch.
        /// </summary>
        /// <param name="items">The applications to push (enumerated once).</param>
        /// <param name="x_Correlation_Id">Optional, passed to every call.</param>
        /// <param name="batchSize">1 to 250.</param>
        public static async Task<IntegrationApplicationBatchResultModel> UpsertManyAsync(this IApplicationClient applications, IEnumerable<BatchIntegrationApplicationItemModel> items,
            string x_Correlation_Id = null, int batchSize = MaxBatchSize, CancellationToken cancellationToken = default)
        {
            if (applications == null)
                throw new ArgumentNullException(nameof(applications));
            if (items == null)
                throw new ArgumentNullException(nameof(items));
            if (batchSize < 1 || batchSize > MaxBatchSize)
                throw new ArgumentOutOfRangeException(nameof(batchSize), $"The batch size must be between 1 and {MaxBatchSize}.");

            var combined = new IntegrationApplicationBatchResultModel();
            var chunk = new List<BatchIntegrationApplicationItemModel>(batchSize);
            foreach (var item in items)
            {
                chunk.Add(item);
                if (chunk.Count == batchSize)
                {
                    await SendAsync(applications, chunk, combined, x_Correlation_Id, cancellationToken).ConfigureAwait(false);
                    chunk.Clear();
                }
            }
            if (chunk.Count > 0)
                await SendAsync(applications, chunk, combined, x_Correlation_Id, cancellationToken).ConfigureAwait(false);
            return combined;
        }

        private static async Task SendAsync(IApplicationClient applications, List<BatchIntegrationApplicationItemModel> chunk, IntegrationApplicationBatchResultModel combined, string correlationId, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var body = new BatchUpsertIntegrationApplicationsModel();
            foreach (var item in chunk)
                body.Items.Add(item);
            var result = await applications.UpsertBatchAsync(correlationId, body, cancellationToken).ConfigureAwait(false);
            foreach (var item in result.Items)
                combined.Items.Add(item);
            combined.Succeeded += result.Succeeded;
            combined.Failed += result.Failed;
        }
    }
}
