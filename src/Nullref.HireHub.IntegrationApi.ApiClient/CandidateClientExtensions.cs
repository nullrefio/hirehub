using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Nullref.HireHub.IntegrationApi.ApiClient
{
    /// <summary>One resume to upload with <see cref="CandidateClientExtensions.UploadResumesManyAsync"/>: the candidate's own external id, the file's content and its name.</summary>
    public sealed class CandidateResumeFile
    {
        /// <param name="externalId">Your id for the candidate.</param>
        /// <param name="content">The file's content (PDF, DOC or DOCX, at most 10 MB). Read once, from its current position; the caller disposes it.</param>
        /// <param name="fileName">The file's name, for example <c>resume.pdf</c> (only its base name is kept).</param>
        /// <param name="contentType">Optional. Taken from the file name's extension (.pdf, .doc, .docx) when left out.</param>
        public CandidateResumeFile(string externalId, Stream content, string fileName, string contentType = null)
        {
            ExternalId = externalId ?? throw new ArgumentNullException(nameof(externalId));
            Content = content ?? throw new ArgumentNullException(nameof(content));
            FileName = fileName ?? throw new ArgumentNullException(nameof(fileName));
            ContentType = contentType ?? ContentTypeOf(fileName);
        }

        /// <summary>The same from the file's bytes.</summary>
        public CandidateResumeFile(string externalId, byte[] content, string fileName, string contentType = null)
            : this(externalId, new MemoryStream(content ?? throw new ArgumentNullException(nameof(content)), writable: false), fileName, contentType)
        {
        }

        /// <summary>Your id for the candidate.</summary>
        public string ExternalId { get; }

        /// <summary>The file's content.</summary>
        public Stream Content { get; }

        /// <summary>The file's name.</summary>
        public string FileName { get; }

        /// <summary>The file's media type.</summary>
        public string ContentType { get; }

        private static string ContentTypeOf(string fileName)
        {
            var extension = Path.GetExtension(fileName)?.ToLowerInvariant();
            switch (extension)
            {
                case ".pdf": return "application/pdf";
                case ".doc": return "application/msword";
                case ".docx": return "application/vnd.openxmlformats-officedocument.wordprocessingml.document";
                default: return "application/octet-stream";
            }
        }
    }

    /// <summary>Hand-written conveniences on top of the generated <see cref="ICandidateClient"/> (<c>client.Candidates.UpsertManyAsync(...)</c>, <c>client.Candidates.UploadResumesManyAsync(...)</c>).</summary>
    public static class CandidateClientExtensions
    {
        /// <summary>The most candidates one <c>POST /candidates:batch</c> call takes (the API's own limit).</summary>
        public const int MaxBatchSize = 250;

        /// <summary>The most resumes one <c>POST /candidates:resumes</c> call takes (the API's own limit).</summary>
        public const int MaxResumeBatchSize = 20;

        /// <summary>
        /// Pushes any number of candidates: splits them into batches of at most <paramref name="batchSize"/> (default and maximum 250), sends the batches one after the other
        /// through <c>UpsertBatchAsync</c> and returns ONE combined result, one entry per candidate in the order given plus the totals. 30,000 candidates are about 120 requests.
        /// A candidate that fails (the item's <c>Status</c> is Failed, with <c>Error.Code</c>) does not stop the rest; a failed request (for example a 429 or a 5xx) throws
        /// <see cref="ApiException"/> and stops, so candidates of earlier batches are already saved (pushing again is safe: upserts are idempotent).
        /// A candidate whose externalId already appeared in the same batch is answered <c>duplicate_in_batch</c>; keep ids unique per call to avoid that.
        /// </summary>
        /// <param name="items">The candidates to push (enumerated once).</param>
        /// <param name="x_Correlation_Id">Optional, passed to every call.</param>
        /// <param name="batchSize">1 to 250.</param>
        public static async Task<IntegrationCandidateBatchResultModel> UpsertManyAsync(this ICandidateClient candidates, IEnumerable<BatchIntegrationCandidateItemModel> items,
            string x_Correlation_Id = null, int batchSize = MaxBatchSize, CancellationToken cancellationToken = default)
        {
            if (candidates == null)
                throw new ArgumentNullException(nameof(candidates));
            if (items == null)
                throw new ArgumentNullException(nameof(items));
            if (batchSize < 1 || batchSize > MaxBatchSize)
                throw new ArgumentOutOfRangeException(nameof(batchSize), $"The batch size must be between 1 and {MaxBatchSize}.");

            var combined = new IntegrationCandidateBatchResultModel();
            var chunk = new List<BatchIntegrationCandidateItemModel>(batchSize);
            foreach (var item in items)
            {
                chunk.Add(item);
                if (chunk.Count == batchSize)
                {
                    await SendAsync(candidates, chunk, combined, x_Correlation_Id, cancellationToken).ConfigureAwait(false);
                    chunk.Clear();
                }
            }
            if (chunk.Count > 0)
                await SendAsync(candidates, chunk, combined, x_Correlation_Id, cancellationToken).ConfigureAwait(false);
            return combined;
        }

        /// <summary>
        /// Uploads or replaces the resumes of any number of candidates: splits them into <c>POST /candidates:resumes</c> requests of at most <paramref name="batchSize"/> files (default and maximum 20),
        /// sends them one after the other and returns ONE combined result, one entry per resume in the order given plus the totals. A resume that fails (the item's <c>Status</c> is Failed,
        /// with <c>Error.Code</c> such as <c>candidate_not_found</c> or <c>payload_too_large</c>) does not stop the rest; a failed request (for example a 429 or a 5xx) throws
        /// <see cref="ApiException"/> and stops, so resumes of earlier requests are already stored (sending again is safe: the latest upload wins). Each file is read once as it is sent.
        /// </summary>
        /// <param name="resumes">The resumes to upload (enumerated once).</param>
        /// <param name="x_Correlation_Id">Optional, passed to every call.</param>
        /// <param name="batchSize">1 to 20.</param>
        public static async Task<IntegrationCandidateBatchResultModel> UploadResumesManyAsync(this ICandidateClient candidates, IEnumerable<CandidateResumeFile> resumes,
            string x_Correlation_Id = null, int batchSize = MaxResumeBatchSize, CancellationToken cancellationToken = default)
        {
            if (candidates == null)
                throw new ArgumentNullException(nameof(candidates));
            if (resumes == null)
                throw new ArgumentNullException(nameof(resumes));
            if (batchSize < 1 || batchSize > MaxResumeBatchSize)
                throw new ArgumentOutOfRangeException(nameof(batchSize), $"The batch size must be between 1 and {MaxResumeBatchSize}.");

            var combined = new IntegrationCandidateBatchResultModel();
            var chunk = new List<CandidateResumeFile>(batchSize);
            foreach (var resume in resumes)
            {
                chunk.Add(resume);
                if (chunk.Count == batchSize)
                {
                    await SendResumesAsync(candidates, chunk, combined, x_Correlation_Id, cancellationToken).ConfigureAwait(false);
                    chunk.Clear();
                }
            }
            if (chunk.Count > 0)
                await SendResumesAsync(candidates, chunk, combined, x_Correlation_Id, cancellationToken).ConfigureAwait(false);
            return combined;
        }

        private static async Task SendAsync(ICandidateClient candidates, List<BatchIntegrationCandidateItemModel> chunk, IntegrationCandidateBatchResultModel combined, string correlationId, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var body = new BatchUpsertIntegrationCandidatesModel();
            foreach (var item in chunk)
                body.Items.Add(item);
            var result = await candidates.UpsertBatchAsync(correlationId, body, cancellationToken).ConfigureAwait(false);
            Add(combined, result);
        }

        private static async Task SendResumesAsync(ICandidateClient candidates, List<CandidateResumeFile> chunk, IntegrationCandidateBatchResultModel combined, string correlationId, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var externalIds = new List<string>(chunk.Count);
            var files = new List<FileParameter>(chunk.Count);
            foreach (var resume in chunk)
            {
                externalIds.Add(resume.ExternalId);
                files.Add(new FileParameter(resume.Content, resume.FileName, resume.ContentType));
            }
            // Named arguments: the generated method takes the repeated form fields of the multipart body (externalIds, files), paired by position.
            var result = await candidates.UploadResumesAsync(x_Correlation_Id: correlationId, externalIds: externalIds, files: files, cancellationToken: cancellationToken).ConfigureAwait(false);
            Add(combined, result);
        }

        private static void Add(IntegrationCandidateBatchResultModel combined, IntegrationCandidateBatchResultModel result)
        {
            foreach (var item in result.Items)
                combined.Items.Add(item);
            combined.Succeeded += result.Succeeded;
            combined.Failed += result.Failed;
        }
    }
}
