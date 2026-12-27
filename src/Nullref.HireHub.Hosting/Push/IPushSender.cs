namespace Nullref.HireHub.Hosting.Push;

/// <summary>What one push to one device looks like. <see cref="Data"/> carries only <c>type</c>, <c>route</c> and <c>tenantSlug</c> (never personal data);
/// <see cref="Badge"/> is the unread count shown on the app icon (APNs).</summary>
public sealed record PushMessage(string Token, string Title, string Body, IReadOnlyDictionary<string, string> Data, int? Badge);

public enum PushSendOutcome
{
    /// <summary>Handed to the provider.</summary>
    Sent = 0,

    /// <summary>The provider says the token is unregistered or invalid: the device registration must be deactivated.</summary>
    InvalidToken = 1,

    /// <summary>A temporary provider or network problem: try again later.</summary>
    TransientFailure = 2,

    /// <summary>The provider refused the message for a reason a retry will not fix.</summary>
    PermanentFailure = 3,
}

/// <summary>The push provider behind one method, so the dispatcher can be tested with a fake. Implementations never throw (except for cancellation) and
/// never log the token or the message text.</summary>
public interface IPushSender
{
    Task<PushSendOutcome> Send(PushMessage message, CancellationToken cancellationToken);
}
