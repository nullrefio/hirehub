using Nullref.HireHub.Services.Core.Features.Application.Utilities;
using Nullref.HireHub.Services.Core.Features.Integration.Models;

namespace Nullref.HireHub.IntegrationApi.Limits;

/// <summary>
/// The operational limits of the IntegrationApi (INTEGRATION-API-SPEC.md section 7, Chunk 46f), read from the
/// <c>IntegrationLimits</c> configuration section. The defaults ARE the spec's numbers, so production needs no
/// configuration; the section exists so tests can use small numbers and an operator can raise one deployment
/// (the spec's "future backfill mode" for a single client is not built).
/// </summary>
public class IntegrationLimitsOptions
{
    public const string SectionName = "IntegrationLimits";

    /// <summary>Sustained requests per minute per integration client ("integration" policy, a token bucket).</summary>
    public int RequestsPerMinute { get; set; } = 600;

    /// <summary>Bucket size of the "integration" policy: how many requests a client may make at once after being idle.</summary>
    public int Burst { get; set; } = 100;

    /// <summary>Resume uploads per minute per integration client ("integration-upload" policy, a fixed window).</summary>
    public int UploadsPerMinute { get; set; } = 60;

    /// <summary>Failed authentications (a 401 on a path under /api) one client address may cause per window before it is
    /// answered 429 without any token lookup.</summary>
    public int FailedAuthenticationsPerMinute { get; set; } = 60;

    /// <summary>Largest request body for anything but a multipart upload: 1 MB.</summary>
    public long MaxJsonBodyBytes { get; set; } = 1_048_576;

    /// <summary>Largest request body of a <c>:batch</c> route (up to 250 jobs with their descriptions): 8 MB.</summary>
    public long MaxBatchJsonBodyBytes { get; set; } = 8 * 1_048_576;

    /// <summary>Largest multipart request body of any multipart route that is not the resume batch: one 10 MB file
    /// (<see cref="ResumeUploadConstraints.MaxBytes"/>) plus 1 MB of multipart framing.</summary>
    public long MaxMultipartBodyBytes { get; set; } = ResumeUploadConstraints.MaxBytes + 1_048_576;

    /// <summary>The default of <see cref="MaxBatchResumeBodyBytes"/>: a full <c>POST /candidates:resumes</c> is
    /// <see cref="UploadIntegrationCandidateResumesModel.MaxItems"/> (20) files of at most 10 MB each, plus 2 MB for the multipart framing and the
    /// <c>externalIds</c> fields: 202 MB. The action's own multipart limit (<c>RequestFormLimits</c>) uses this default too, so an operator who
    /// raises <see cref="MaxBatchResumeBodyBytes"/> above it must not expect more than this to be accepted.</summary>
    public const long DefaultMaxBatchResumeBodyBytes = UploadIntegrationCandidateResumesModel.MaxItems * ResumeUploadConstraints.MaxBytes + 2 * 1_048_576;

    /// <summary>Largest request body of <c>POST /candidates:resumes</c> (the multipart batch of up to 20 resumes): 20 x 10 MB plus 2 MB of framing.
    /// A single file over 10 MB inside that fails its own item with 413 <c>payload_too_large</c>; a body over this limit is refused as a whole with 413.</summary>
    public long MaxBatchResumeBodyBytes { get; set; } = DefaultMaxBatchResumeBodyBytes;
}
