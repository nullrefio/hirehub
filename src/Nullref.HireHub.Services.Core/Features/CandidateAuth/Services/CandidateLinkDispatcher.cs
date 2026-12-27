using System.Threading.Channels;

namespace Nullref.HireHub.Services.Core.Features.CandidateAuth.Services;

/// <summary>One accepted "email me a sign-in link" request, queued for background handling. The
/// tenant is already resolved (from the route slug) and the email already normalized. <see cref="Channel"/> says
/// whether the email also carries a 6-digit code (the mobile app).</summary>
public sealed record CandidateLinkRequest(Guid TenantId, string EmailNormalized, string? RequestIp, CandidateLoginChannelConstants Channel = CandidateLoginChannelConstants.Web);

public interface ICandidateLinkDispatcher
{
    /// <summary>Queues a request without blocking. False when the queue is full and the request
    /// was dropped (the caller must still answer the client exactly as if it had been queued).</summary>
    bool TryEnqueue(CandidateLinkRequest request);

    /// <summary>The consuming side, read by the single background worker.</summary>
    ChannelReader<CandidateLinkRequest> Reader { get; }
}

/// <summary>
/// The in-process hand-off that makes request-link's response time independent of whether the
/// email matched a Candidate (CANDIDATE-HUB-PLAN.md §2.2 / decision D1): the request path only
/// validates and enqueues here; the lookup, token write and email send happen later in the
/// background worker (Hosting CandidateLinkBackgroundService, registered by the RestApi and the MobileApi), one fresh DI scope per item.
/// A bounded channel that drops new items when full, so an anonymous caller can never grow memory
/// without limit (the per-IP rate limit is the first line of defence, this is the backstop).
/// Singleton, so it must not hold any scoped dependency. Requests are lost on a process restart,
/// which is acceptable: the candidate simply asks again.
/// </summary>
[SingletonLifetime]
public class CandidateLinkDispatcher : ICandidateLinkDispatcher
{
    public const int Capacity = 1000;

    private readonly Channel<CandidateLinkRequest> _channel = Channel.CreateBounded<CandidateLinkRequest>(
        new BoundedChannelOptions(Capacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
        });

    public bool TryEnqueue(CandidateLinkRequest request) => _channel.Writer.TryWrite(request);

    public ChannelReader<CandidateLinkRequest> Reader => _channel.Reader;
}
