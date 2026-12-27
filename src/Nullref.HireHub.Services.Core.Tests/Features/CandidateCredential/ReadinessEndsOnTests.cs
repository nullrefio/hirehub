using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;
using Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;

namespace Nullref.HireHub.Services.Core.Tests.Features.CandidateCredential;

/// <summary>Chunk 64b: <c>ReadinessTicket.EndsOn</c>. Unset, the check is the job's start plus its duration (what every board, workflow and drawer caller gets); set, it is the assignment's last day, and a credential may expire on it.</summary>
public class ReadinessEndsOnTests : CredentialReadinessTestBase
{
    private async Task<CredentialReadinessReasonConstants?> Reason(DateOnly expires, DateOnly? endsOn, int? durationWeeks)
    {
        var world = SeedWorld();
        var type = SeedType("BLS");
        var (ticket, job, _) = SeedReadyTicket(world);
        Require(job, type);
        Give(AdaEmail, type, CandidateCredentialStatusConstants.Verified, expires);

        var result = await CredentialReadinessEngine.ForTickets(
            OpenTenantContext(),
            [new ReadinessTicket { TicketId = ticket, JobId = job, CandidateEmail = AdaEmail, JobStartDate = null, JobDurationWeeks = durationWeeks, EndsOn = endsOn }],
            Today);

        return result[ticket].Missing.SingleOrDefault()?.Reason;
    }

    [Fact]
    public async Task WithoutEndsOn_TheJobsDurationDecides_AsBefore()
    {
        Assert.Equal(CredentialReadinessReasonConstants.ExpiresBeforeEnd, await Reason(Today.AddDays(20), null, 13));
        Assert.Null(await Reason(Today.AddDays(20), null, null));
    }

    [Fact]
    public async Task EndsOn_ReplacesTheJobsEnd()
    {
        // The job says 13 weeks (91 days), the assignment ends in 10 days: a credential that lasts 20 days is fine.
        Assert.Null(await Reason(Today.AddDays(20), Today.AddDays(10), 13));
        // And the reverse: the job has no duration, the assignment runs past the expiry.
        Assert.Equal(CredentialReadinessReasonConstants.ExpiresBeforeEnd, await Reason(Today.AddDays(20), Today.AddDays(21), null));
    }

    [Fact]
    public async Task ACredentialMayExpireOnTheLastDay_ButNotTheDayBefore()
    {
        Assert.Null(await Reason(Today.AddDays(20), Today.AddDays(20), null));
        Assert.Equal(CredentialReadinessReasonConstants.ExpiresBeforeEnd, await Reason(Today.AddDays(19), Today.AddDays(20), null));
    }
}
