using Nullref.HireHub.Services.Core.Features.Email.Services;

namespace Nullref.HireHub.MobileApi.Tests;

/// <summary>Keeps every email the host sends so a test can read the sign-in link and code out of it.</summary>
public sealed class CapturingEmailSender : IEmailSender
{
    private readonly List<(string ToEmail, string Subject, string Body)> _sent = [];

    public IReadOnlyList<(string ToEmail, string Subject, string Body)> Sent
    {
        get { lock (_sent) return _sent.ToList(); }
    }

    public Task Send(string toEmail, string subject, string body)
    {
        lock (_sent)
            _sent.Add((toEmail, subject, body));
        return Task.CompletedTask;
    }

    /// <summary>Waits for the background worker (the request path only queues the work) until <paramref name="count"/> emails exist.</summary>
    public async Task<IReadOnlyList<(string ToEmail, string Subject, string Body)>> WaitFor(int count, int timeoutMs = 5000)
    {
        for (var waited = 0; waited < timeoutMs && Sent.Count < count; waited += 25)
            await Task.Delay(25);
        return Sent;
    }
}
