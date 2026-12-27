using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Nullref.HireHub.IntegrationApi.ApiClient
{
    /// <summary>Hand-written conveniences on top of the generated <see cref="IJobClient"/> (<c>client.Jobs.UpsertManyAsync(...)</c>).</summary>
    public static class JobClientExtensions
    {
        /// <summary>The most jobs one <c>POST /jobs:batch</c> call takes (the API's own limit).</summary>
        public const int MaxBatchSize = 250;

        /// <summary>
        /// Pushes any number of jobs: splits them into batches of at most <paramref name="batchSize"/> (default and maximum 250), sends the batches one after the other
        /// through <c>UpsertBatchAsync</c> and returns ONE combined result, one entry per job in the order given plus the totals. 30,000 jobs are about 120 requests.
        /// A job that fails (the item's <c>Status</c> is Failed, with <c>Error.Code</c>) does not stop the rest; a failed request (for example a 429 or a 5xx) throws
        /// <see cref="ApiException"/> and stops, so jobs of earlier batches are already saved (pushing again is safe: upserts are idempotent).
        /// A job whose externalId already appeared in the same batch is answered <c>duplicate_in_batch</c>; keep ids unique per call to avoid that.
        /// </summary>
        /// <param name="items">The jobs to push (enumerated once).</param>
        /// <param name="x_Correlation_Id">Optional, passed to every call.</param>
        /// <param name="batchSize">1 to 250.</param>
        public static async Task<IntegrationJobBatchResultModel> UpsertManyAsync(this IJobClient jobs, IEnumerable<BatchIntegrationJobItemModel> items,
            string x_Correlation_Id = null, int batchSize = MaxBatchSize, CancellationToken cancellationToken = default)
        {
            if (jobs == null)
                throw new ArgumentNullException(nameof(jobs));
            if (items == null)
                throw new ArgumentNullException(nameof(items));
            if (batchSize < 1 || batchSize > MaxBatchSize)
                throw new ArgumentOutOfRangeException(nameof(batchSize), $"The batch size must be between 1 and {MaxBatchSize}.");

            var combined = new IntegrationJobBatchResultModel();
            var chunk = new List<BatchIntegrationJobItemModel>(batchSize);
            foreach (var item in items)
            {
                chunk.Add(item);
                if (chunk.Count == batchSize)
                {
                    await SendAsync(jobs, chunk, combined, x_Correlation_Id, cancellationToken).ConfigureAwait(false);
                    chunk.Clear();
                }
            }
            if (chunk.Count > 0)
                await SendAsync(jobs, chunk, combined, x_Correlation_Id, cancellationToken).ConfigureAwait(false);
            return combined;
        }

        private static async Task SendAsync(IJobClient jobs, List<BatchIntegrationJobItemModel> chunk, IntegrationJobBatchResultModel combined, string correlationId, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var body = new BatchUpsertIntegrationJobsModel();
            foreach (var item in chunk)
                body.Items.Add(item);
            var result = await jobs.UpsertBatchAsync(correlationId, body, cancellationToken).ConfigureAwait(false);
            foreach (var item in result.Items)
                combined.Items.Add(item);
            combined.Succeeded += result.Succeeded;
            combined.Failed += result.Failed;
        }
    }
}
