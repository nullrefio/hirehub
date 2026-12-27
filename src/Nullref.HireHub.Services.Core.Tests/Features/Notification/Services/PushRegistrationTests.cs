using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Nullref.HireHub.Hosting.Push;

namespace Nullref.HireHub.Services.Core.Tests.Features.Notification.Services;

/// <summary>AddHireHubPush: FCM only when a service-account JSON is configured, otherwise the logging fake.</summary>
public class PushRegistrationTests
{
    private static IPushSender Resolve(string? json)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Firebase:ServiceAccountJson"] = json }).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHireHubPush(configuration);
        return services.BuildServiceProvider().GetRequiredService<IPushSender>();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void WithoutAServiceAccount_TheLoggingSenderIsUsed(string? json) => Assert.IsType<LoggingPushSender>(Resolve(json));

    [Fact]
    public void WithAServiceAccount_TheFcmSenderIsUsed() => Assert.IsType<FcmPushSender>(Resolve("{\"type\":\"service_account\"}"));

    [Fact]
    public async Task TheLoggingSender_RecordsWhatItWasGiven_AndCanAnswerWithAFailure()
    {
        var sender = new LoggingPushSender(NullLogger<LoggingPushSender>.Instance);
        var message = new PushMessage("token", "Title", "Body", new Dictionary<string, string> { ["type"] = "x" }, 3);

        Assert.Equal(PushSendOutcome.Sent, await sender.Send(message, CancellationToken.None));
        sender.Outcome = PushSendOutcome.InvalidToken;
        Assert.Equal(PushSendOutcome.InvalidToken, await sender.Send(message, CancellationToken.None));
        Assert.Equal(2, sender.Sent.Count);
    }
}
