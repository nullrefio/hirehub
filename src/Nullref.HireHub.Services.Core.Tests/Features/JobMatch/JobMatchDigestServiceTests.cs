using Nullref.HireHub.Services.Core.Features.CandidateAvailability.Models;
using Nullref.HireHub.Services.Core.Features.JobMatch.Services;
using Nullref.HireHub.Services.Core.Features.Notification.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.JobMatch;

/// <summary>The weekly "new jobs that match you" digest: one generic notification per candidate per week, only for new fitting jobs, off when the candidate switched it off, idempotent.</summary>
public class JobMatchDigestServiceTests : JobMatchTestBase
{
    private List<TenantEntity.Notification> Digests() => Rows().Where(x => x.Type == NotificationTypeConstants.JobMatches).ToList();

    private async Task SaveAvailability(params string[] specialties)
        => await BuildAvailability().Save(new SaveCandidateAvailabilityModel { Windows = [], PreferredStates = [], Specialties = [.. specialties] });

    [Fact]
    public async Task ACandidateWithNewMatchingJobs_GetsOneDigest_WithTheCount_AndGenericCopy_ThatOpensTheMatches()
    {
        await SaveAvailability("ICU");
        SeedJob("Secret ICU job at Mercy", location: "Dallas, TX");
        SeedJob("Another ICU job", location: "Austin, TX");
        SeedJob("ER job", specialty: "ER");

        Assert.Equal(1, await BuildDigest().SendDigests());

        var row = Assert.Single(Digests());
        Assert.Equal(CandidateParty(CandidateEmail), row.PartyId);
        Assert.Equal("2 new assignments match your availability.", row.Body);
        Assert.Equal(NotificationRoutes.CandidateJobMatches, row.DataJson["route"]);
        Assert.DoesNotContain("Mercy", row.Title + row.Body);
        Assert.DoesNotContain("Dallas", row.Title + row.Body);
        AssertGeneric(row);
    }

    [Fact]
    public async Task OneNewJob_UsesTheSingularCopy()
    {
        await SaveAvailability();
        SeedJob();

        await BuildDigest().SendDigests();

        Assert.Equal("1 new assignment matches your availability.", Assert.Single(Digests()).Body);
    }

    [Fact]
    public async Task TheJob_IsIdempotent_ARepeatRunAndAnyRunWithinSixAndAHalfDaysSendsNothingNew()
    {
        await SaveAvailability();
        SeedJob();
        var service = BuildDigest();

        Assert.Equal(1, await service.SendDigests());
        Assert.Equal(0, await service.SendDigests());
        SeedJob("Newer job");
        Assert.Equal(0, await service.SendDigestsOn(DateTime.UtcNow.AddDays(1)));
        Assert.Equal(0, await service.SendDigestsOn(DateTime.UtcNow.AddDays(6)));

        Assert.Single(Digests());
    }

    [Fact]
    public async Task ANextWeek_AnnouncesOnlyTheJobsPostedSinceTheLastDigest()
    {
        await SaveAvailability();
        SeedJob("Old", postedAt: DateTime.UtcNow.AddDays(-2));
        var service = BuildDigest();
        await service.SendDigests();
        SeedJob("New", postedAt: DateTime.UtcNow.AddDays(1));
        SeedJob("New too", postedAt: DateTime.UtcNow.AddDays(2));

        Assert.Equal(1, await service.SendDigestsOn(DateTime.UtcNow.AddDays(7)));

        Assert.Equal(["1 new assignment matches your availability.", "2 new assignments match your availability."], Digests().Select(x => x.Body).OrderBy(x => x));
    }

    [Fact]
    public async Task NoNewJobs_NoDigest_AndJobsPostedMoreThanAWeekAgoAreNotNew()
    {
        await SaveAvailability();
        SeedJob(postedAt: DateTime.UtcNow.AddDays(-9));

        Assert.Equal(0, await BuildDigest().SendDigests());
        Assert.Empty(Digests());
    }

    [Fact]
    public async Task AJobTheCandidateAlreadyAppliedFor_IsNotNews()
    {
        await SaveAvailability();
        var seeded = SeedTicket(CandidateEmail);
        using (var context = OpenTenantContext())
        {
            var job = context.Job.Single(x => x.Id == seeded.JobId);
            job.IsPosted = true;
            job.PostedAt = DateTime.UtcNow;
            context.SaveChanges();
        }

        Assert.Equal(0, await BuildDigest().SendDigests());
    }

    [Fact]
    public async Task ACandidateWhoSwitchedTheNotificationOff_GetsNoDigest_AndAnotherStillDoes()
    {
        await SaveAvailability();
        SignInCandidate(Other);
        await SaveAvailability();
        SignInCandidate(CandidateEmail);
        SeedJob();
        using (var context = OpenTenantContext())
        {
            context.NotificationPreference.Add(new TenantEntity.NotificationPreference { PartyId = CandidateParty(CandidateEmail), Type = NotificationTypeConstants.JobMatches, PushEnabled = false });
            context.SaveChanges();
        }

        Assert.Equal(1, await BuildDigest().SendDigests());

        Assert.Equal(CandidateParty(Other), Assert.Single(Digests()).PartyId);
    }

    [Fact]
    public async Task ACandidateWithoutAnAvailability_GetsNothing()
    {
        SeedJob();
        using (var context = OpenTenantContext())
        {
            context.Party.Add(new TenantEntity.Party { CandidateEmail = CandidateEmail });
            context.SaveChanges();
        }

        Assert.Equal(0, await BuildDigest().SendDigests());
    }

    [Fact]
    public async Task OnlyTheJobsThatFitEachCandidateCount()
    {
        await SaveAvailability("ICU");
        SignInCandidate(Other);
        await SaveAvailability("ER");
        SignInCandidate(CandidateEmail);
        SeedJob("ICU", specialty: "ICU");
        SeedJob("ICU 2", specialty: "ICU");
        SeedJob("ER", specialty: "ER");

        Assert.Equal(2, await BuildDigest().SendDigests());

        Assert.Equal("2 new assignments match your availability.", Digests().Single(x => x.PartyId == CandidateParty(CandidateEmail)).Body);
        Assert.Equal("1 new assignment matches your availability.", Digests().Single(x => x.PartyId == CandidateParty(Other)).Body);
    }
}
