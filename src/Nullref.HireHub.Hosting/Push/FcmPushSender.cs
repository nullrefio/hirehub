using FirebaseAdmin;
using FirebaseAdmin.Messaging;
using Google.Apis.Auth.OAuth2;
using Microsoft.Extensions.Options;

namespace Nullref.HireHub.Hosting.Push;

/// <summary>
/// Firebase Cloud Messaging HTTP v1 through the FirebaseAdmin SDK (MOBILE-APP-PLAN.md section 7.3); FCM relays to APNs for iOS. Registered by
/// <see cref="PushRegistration.AddHireHubPush"/> only when <c>Firebase:ServiceAccountJson</c> is set. The Firebase app is created once, lazily, under a
/// private name so it never clashes with another default app. Provider errors are mapped to <see cref="PushSendOutcome"/>; neither the token nor the
/// text is ever logged.
/// </summary>
public sealed class FcmPushSender(IOptions<PushOptions> options, ILogger<FcmPushSender> logger) : IPushSender
{
    private const string AppName = "hirehub-push";

    private readonly Lazy<FirebaseMessaging> _messaging = new(() =>
    {
        var app = FirebaseApp.GetInstance(AppName) ?? FirebaseApp.Create(new AppOptions
        {
            Credential = CredentialFactory.FromJson<ServiceAccountCredential>(options.Value.ServiceAccountJson).ToGoogleCredential(),
        }, AppName);
        return FirebaseMessaging.GetMessaging(app);
    });

    public async Task<PushSendOutcome> Send(PushMessage message, CancellationToken cancellationToken)
    {
        try
        {
            var fcm = new Message
            {
                Token = message.Token,
                Notification = new Notification { Title = message.Title, Body = message.Body },
                Data = message.Data.ToDictionary(x => x.Key, x => x.Value),
                Android = new AndroidConfig { Priority = Priority.High },
                Apns = new ApnsConfig { Aps = new Aps { Badge = message.Badge, Sound = "default" } },
            };
            await _messaging.Value.SendAsync(fcm, cancellationToken);
            return PushSendOutcome.Sent;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (FirebaseMessagingException ex)
        {
            var outcome = Map(ex);
            logger.LogWarning("FCM refused a push: {ErrorCode} / {MessagingErrorCode} -> {Outcome}.", ex.ErrorCode, ex.MessagingErrorCode, outcome);
            return outcome;
        }
        catch (Exception ex)
        {
            // Network trouble, a bad service-account file and the like: a retry may help, and the dispatcher caps the attempts.
            logger.LogWarning(ex, "A push could not be sent to FCM.");
            return PushSendOutcome.TransientFailure;
        }
    }

    /// <summary>UNREGISTERED and an invalid token (INVALID_ARGUMENT, SENDER_ID_MISMATCH) deactivate the device; unavailable, internal and quota errors are retried.</summary>
    internal static PushSendOutcome Map(FirebaseMessagingException ex)
    {
        switch (ex.MessagingErrorCode)
        {
            case MessagingErrorCode.Unregistered:
            case MessagingErrorCode.InvalidArgument:
            case MessagingErrorCode.SenderIdMismatch:
                return PushSendOutcome.InvalidToken;
            case MessagingErrorCode.Unavailable:
            case MessagingErrorCode.Internal:
            case MessagingErrorCode.QuotaExceeded:
                return PushSendOutcome.TransientFailure;
        }

        return ex.ErrorCode is FirebaseAdmin.ErrorCode.Unavailable or FirebaseAdmin.ErrorCode.Internal or FirebaseAdmin.ErrorCode.ResourceExhausted
            ? PushSendOutcome.TransientFailure
            : PushSendOutcome.PermanentFailure;
    }
}
