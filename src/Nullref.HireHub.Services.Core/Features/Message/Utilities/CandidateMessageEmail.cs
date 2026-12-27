using Nullref.HireHub.Services.Core.Features.Message.Utilities;

namespace Nullref.HireHub.Services.Core.Features.Message.Utilities;

/// <summary>The "you have a new message" email to a candidate, shared by the immediate send (MessageService) and the held-back send (HeldMessageEmailService).</summary>
internal static class CandidateMessageEmail
{
    public static string Subject(string company, string about) => $"New message from {company} about {about}";

    public static string Body(string company, string sender, string about, string messageBody, string link) =>
        $"""
        Hello,

        {sender} at {company} sent you a message about {about}:

        {messageBody.Preview()}

        Read and reply here (you will be asked to sign in with your email):

        {link}
        """;
}
