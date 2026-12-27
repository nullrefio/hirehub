using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;
using Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;

namespace Nullref.HireHub.Services.Core.Tests.Features.Analytics.Services;

/// <summary>Chunk 65a: where speed to submit starts counting (D7): an approved opening's OpenedAt, else the job's Created event, else its CreatedTimestamp; and which submittal ends it.</summary>
public class SpeedToSubmitQueriesTests : BoardSignalsTestBase
{
    private static readonly DateTime Day0 = new(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);
    private static DateTime At(double day) => Day0.AddDays(day);
    private static readonly DateOnly From = DateOnly.FromDateTime(Day0);

    private void Opening(Guid jobId, double day)
    {
        using var context = OpenTenantContext();
        context.Opening.Add(new TenantEntity.Opening { JobId = jobId, OpeningCode = $"OPN-{Guid.NewGuid():N}"[..20], ApprovalStatus = OpeningApprovalStatusConstants.Approved, OpenedAt = At(day) });
        context.SaveChanges();
    }

    private void Created(Guid jobId, double day)
    {
        using var context = OpenTenantContext();
        context.JobEvent.Add(new TenantEntity.JobEvent { JobId = jobId, EventType = JobEventTypeConstants.Created, OccurredAt = At(day) });
        context.SaveChanges();
    }

    private void Submittal(Guid ticketId, double day)
    {
        using var context = OpenTenantContext();
        context.Submittal.Add(new TenantEntity.Submittal { TicketId = ticketId, SubmittedAt = At(day), SubmittedByUserId = Guid.NewGuid() });
        context.SaveChanges();
    }

    private async Task<SpeedToSubmitData> Load(DateOnly from, DateOnly to)
    {
        using var context = OpenTenantContext();
        return await SpeedToSubmitQueries.Load(context, context.Opening.Where(x => x.OpenedAt != null), context.Job, from, to);
    }

    [Fact]
    public async Task AnOpenedOpeningIsTheAnchor_OnePerOpening_AndTheJobsCreationIsNotAddedToIt()
    {
        var world = SeedWorld();
        Created(world.JobId, -3);
        Opening(world.JobId, 2);
        Opening(world.JobId, 6);
        var ticket = SeedTicket(world);
        Submittal(ticket, 1);   // before both anchors: ignored by the first, and by the second
        Submittal(ticket, 4);

        var samples = (await Load(From, From.AddDays(27))).Samples();

        Assert.Equal([2d, 6d], samples.Select(x => (x.AnchorAt - Day0).TotalDays).Order());
        var first = samples.Single(x => x.AnchorAt == At(2));
        Assert.Equal(At(4), first.FirstSubmittedAt);
        Assert.Equal(2d, first.Days);
        Assert.Equal(ticket, first.FirstTicketId);
        Assert.Null(samples.Single(x => x.AnchorAt == At(6)).FirstSubmittedAt); // awaiting
    }

    [Fact]
    public async Task AJobWithNoOpenedOpening_UsesItsCreatedEvent_ElseItsCreationTimestamp()
    {
        var world = SeedWorld();                     // a job with no opening and no event: CreatedTimestamp (now)
        var withEvent = SeedJob(world);
        Created(withEvent, 5);
        var notOpened = SeedJob(world);
        using (var context = OpenTenantContext())
        {
            context.Opening.Add(new TenantEntity.Opening { JobId = notOpened, OpeningCode = $"OPN-{Guid.NewGuid():N}"[..20], ApprovalStatus = OpeningApprovalStatusConstants.Pending });
            context.SaveChanges();
        }

        Created(notOpened, 7);
        var ticket = SeedTicket(world, jobId: withEvent);
        Submittal(ticket, 8);

        var inMarch = (await Load(From, From.AddDays(27))).Samples();
        Assert.Equal([5d, 7d], inMarch.Select(x => (x.AnchorAt - Day0).TotalDays).Order());
        Assert.Equal(3d, inMarch.Single(x => x.JobId == withEvent).Days);

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var now = (await Load(today.AddDays(-1), today.AddDays(1))).Samples();
        Assert.Contains(now, x => x.JobId == world.JobId);   // no event: its CreatedTimestamp
        Assert.DoesNotContain(now, x => x.JobId == withEvent);
    }

    [Fact]
    public async Task AnAnchorOutsideTheRange_IsLeftOut()
    {
        var world = SeedWorld();
        Opening(world.JobId, -2);
        Opening(world.JobId, 40);

        var samples = (await Load(From, From.AddDays(27))).Samples();

        Assert.Empty(samples);
    }
}
