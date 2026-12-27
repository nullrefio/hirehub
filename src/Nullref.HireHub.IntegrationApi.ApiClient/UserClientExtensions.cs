using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Nullref.HireHub.IntegrationApi.ApiClient
{
    /// <summary>Hand-written conveniences on top of the generated <see cref="IUserClient"/> (<c>client.Users.UpsertManyAsync(...)</c>).</summary>
    public static class UserClientExtensions
    {
        /// <summary>The most users one <c>POST /users:batch</c> call takes (the API's own limit).</summary>
        public const int MaxBatchSize = 100;

        /// <summary>
        /// Pushes any number of users: splits them into batches of at most <paramref name="batchSize"/> (default and maximum 100), sends the batches one after the other
        /// through <c>UpsertBatchAsync</c> and returns ONE combined result, one entry per user in the order given plus the totals. 1,000 users are about 10 requests.
        /// A user that fails (the item's <c>Status</c> is Failed, with <c>Error.Code</c>) does not stop the rest; a failed request (for example a 429 or a 5xx) throws
        /// <see cref="ApiException"/> and stops, so users of earlier batches are already saved (pushing again is safe: upserts are idempotent).
        /// A user whose externalId already appeared in the same batch is answered <c>duplicate_in_batch</c>; keep ids unique per call to avoid that.
        /// </summary>
        /// <param name="items">The users to push (enumerated once).</param>
        /// <param name="x_Correlation_Id">Optional, passed to every call.</param>
        /// <param name="batchSize">1 to 100.</param>
        public static async Task<IntegrationUserBatchResultModel> UpsertManyAsync(this IUserClient users, IEnumerable<BatchIntegrationUserItemModel> items,
            string x_Correlation_Id = null, int batchSize = MaxBatchSize, CancellationToken cancellationToken = default)
        {
            if (users == null)
                throw new ArgumentNullException(nameof(users));
            if (items == null)
                throw new ArgumentNullException(nameof(items));
            if (batchSize < 1 || batchSize > MaxBatchSize)
                throw new ArgumentOutOfRangeException(nameof(batchSize), $"The batch size must be between 1 and {MaxBatchSize}.");

            var combined = new IntegrationUserBatchResultModel();
            var chunk = new List<BatchIntegrationUserItemModel>(batchSize);
            foreach (var item in items)
            {
                chunk.Add(item);
                if (chunk.Count == batchSize)
                {
                    await SendAsync(users, chunk, combined, x_Correlation_Id, cancellationToken).ConfigureAwait(false);
                    chunk.Clear();
                }
            }
            if (chunk.Count > 0)
                await SendAsync(users, chunk, combined, x_Correlation_Id, cancellationToken).ConfigureAwait(false);
            return combined;
        }

        private static async Task SendAsync(IUserClient users, List<BatchIntegrationUserItemModel> chunk, IntegrationUserBatchResultModel combined, string correlationId, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var body = new BatchUpsertIntegrationUsersModel();
            foreach (var item in chunk)
                body.Items.Add(item);
            var result = await users.UpsertBatchAsync(correlationId, body, cancellationToken).ConfigureAwait(false);
            foreach (var item in result.Items)
                combined.Items.Add(item);
            combined.Succeeded += result.Succeeded;
            combined.Failed += result.Failed;
        }
    }
}
