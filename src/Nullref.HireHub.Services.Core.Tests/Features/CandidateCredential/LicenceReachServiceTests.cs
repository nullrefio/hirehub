using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Services;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;
using Nullref.HireHub.Services.Core.Tests.Features.Analytics.Services;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.CandidateCredential;

/// <summary>Chunk 66b: <see cref="LicenceReachService"/>, "who could be sent to this job by licence?": four buckets over the candidates whose specialty matches the job's.</summary>
public class LicenceReachServiceTests : SupplyDemandTestBase
{
    private sealed class ClockedLicenceReachService(IServiceConfiguration configuration, IJobAuthorizationService jobAuthorization, DateOnly today) : LicenceReachService(configuration, jobAuthorization)
    {
        protected override DateOnly Today() => today;
    }

    private LicenceReachService Service() => GetService<ClockedLicenceReachService>(GetJobAuthorizationService(), Today);

    private void SignIn() => SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard, PermissionConstants.ViewCandidates);

    private Guid Ticket(Guid jobId, Guid candidateId)
    {
        using var context = OpenTenantContext();
        var job = context.Job.Single(x => x.Id == jobId);
        var stage = context.PipelineStage.FirstOrDefault(x => x.PipelineId == job.PipelineId);
        if (stage == null)
        {
            stage = new TenantEntity.PipelineStage { PipelineId = job.PipelineId, Name = "Applied", Ordinal = 0, Kind = StageKindConstants.Active, Milestone = StageMilestoneConstants.Applied };
            context.PipelineStage.Add(stage);
        }

        var ticket = new TenantEntity.Ticket { PortalToken = Guid.NewGuid().ToString("N"), Title = "t", CandidateId = candidateId, JobId = jobId, CurrentStageId = stage.Id };
        context.Ticket.Add(ticket);
        context.SaveChanges();
        return ticket.Id;
    }

    private static LicenceReachBucketModel Bucket(LicenceReachModel model, LicenceReachBucketConstants bucket) => model.Buckets.Single(x => x.Bucket == bucket);

    /// <summary>Five Med/Surg people for an Oregon Med/Surg job: a state licence, a PT privilege, an NLC (home TX) licence, an expired Oregon licence and no licence.</summary>
    private Guid FiveMedSurg()
    {
        var job = Demand(Pipeline(), "Med/Surg", "Portland, OR", 1);
        string[] medSurg = ["Med/Surg"];
        foreach (var (email, first) in new[] { ("a@reach.test", "Ann"), ("b@reach.test", "Bea"), ("c@reach.test", "Cy"), ("d@reach.test", "Di"), ("e@reach.test", "Ed") })
        {
            Person(email, first, "Nurse");
            Availability(email, 5, 60, medSurg);
        }

        Licence("a@reach.test", StateLicenceName, "OR", 300);
        Licence("b@reach.test", "PT Compact privilege", "OR", 200);
        Licence("c@reach.test", CompactLicenceName, "TX", 400);
        Licence("d@reach.test", StateLicenceName, "OR", -30);
        return job;
    }

    [Fact]
    public async Task TheFourBuckets_SumToTheTotal_InEnumOrder_EachPersonInExactlyOne()
    {
        var job = FiveMedSurg();
        SignIn();

        var model = await Service().GetForJob(job);

        Assert.Equal("OR", model.JobState);
        Assert.Equal("Med/Surg", model.Specialty);
        Assert.Equal(Today, model.AsOf);
        Assert.Equal(5, model.Total);
        Assert.Equal([LicenceReachBucketConstants.LicensedNow, LicenceReachBucketConstants.CompactPrivilege, LicenceReachBucketConstants.ExpiredRenewable, LicenceReachBucketConstants.NeedsNewLicence],
            model.Buckets.Select(x => x.Bucket));
        Assert.Equal([1, 1, 1, 2], model.Buckets.Select(x => x.Count));
        Assert.Equal(model.Total, model.Buckets.Sum(x => x.Count));
        Assert.Equal(model.Total, model.Buckets.SelectMany(x => x.Candidates).Select(x => x.CandidateId).Distinct().Count());
        Assert.Null(model.Message);

        var privilege = Assert.Single(Bucket(model, LicenceReachBucketConstants.CompactPrivilege).Candidates);
        Assert.Equal("Bea Nurse", privilege.Name);
        Assert.Equal("PT", privilege.CompactKey);
        Assert.StartsWith("PT Compact privilege for OR", privilege.Reason);
        Assert.Equal(Today.AddDays(200), privilege.ExpiresOn);

        var expired = Assert.Single(Bucket(model, LicenceReachBucketConstants.ExpiredRenewable).Candidates);
        Assert.Equal("Oregon licence expired 30 days ago", expired.Reason);

        var none = Bucket(model, LicenceReachBucketConstants.NeedsNewLicence).Candidates;
        Assert.Equal(["Cy Nurse", "Ed Nurse"], none.Select(x => x.Name));        // the NLC holder from TX still needs an Oregon licence: Oregon is not a member
        Assert.All(none, x => Assert.StartsWith("No licence for OR on file", x.Reason));
    }

    [Fact]
    public async Task TheProvenance_NamesOnlyTheCompactsBehindSomebodysEntryForThisState()
    {
        var job = FiveMedSurg();
        SignIn();

        var model = await Service().GetForJob(job);

        Assert.Equal(["PT"], model.Compacts.Select(x => x.Key));
        Assert.True(model.Compacts[0].Verified);
    }

    [Fact]
    public async Task AJobWithNoUsState_GetsAMessage_AndNoBuckets()
    {
        var job = Demand(Pipeline(), "Med/Surg", "Remote - US", 1);
        Person("a@reach.test");
        SignIn();

        var model = await Service().GetForJob(job);

        Assert.Null(model.JobState);
        Assert.Empty(model.Buckets);
        Assert.Equal(0, model.Total);
        Assert.Equal("This job's location has no US state, so licence reach can't be worked out.", model.Message);
    }

    [Fact]
    public async Task ThePool_IsThePeopleWhoseSpecialtyMatches_ByAvailabilityOrByAVisibleJobTheyHaveATicketOn()
    {
        var pipeline = Pipeline();
        var job = Demand(pipeline, "ICU", "Austin, TX", 1);
        var other = Demand(pipeline, "ICU Registered Nurse", "Austin, TX", 1);
        var secret = Demand(pipeline, "ICU", "Austin, TX", 1, confidential: true);

        var byAvailability = Person("avail@reach.test", "Al", "Avail");
        Availability("avail@reach.test", 5, 60, ["icu"]);
        var byTicket = Person("ticket@reach.test", "Tia", "Ticket");
        Ticket(other, byTicket);
        var byConfidential = Person("secret@reach.test", "Sam", "Secret");
        Ticket(secret, byConfidential);
        var wrong = Person("wrong@reach.test", "Wes", "Wrong");
        Availability("wrong@reach.test", 5, 60, ["Pediatrics"]);
        Person("nospecialty@reach.test", "Nia", "Nothing");

        SignIn();
        var model = await Service().GetForJob(job);
        Assert.Equal(["Al Avail", "Tia Ticket"], model.Buckets.SelectMany(x => x.Candidates).Select(x => x.Name).OrderBy(x => x));
        Assert.Equal(2, model.Total);

        // The confidential job's ticket counts once the caller may see that job.
        SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard, PermissionConstants.ViewCandidates, PermissionConstants.ViewConfidentialJobs);
        var allowed = await Service().GetForJob(job);
        Assert.Equal(["Al Avail", "Sam Secret", "Tia Ticket"], allowed.Buckets.SelectMany(x => x.Candidates).Select(x => x.Name).OrderBy(x => x));
        Assert.DoesNotContain(allowed.Buckets.SelectMany(x => x.Candidates), x => x.CandidateId == wrong);
        Assert.Contains(allowed.Buckets.SelectMany(x => x.Candidates), x => x.CandidateId == byAvailability);
        Assert.Contains(allowed.Buckets.SelectMany(x => x.Candidates), x => x.CandidateId == byConfidential);
    }

    [Fact]
    public async Task AJobWithNoSpecialty_UsesEveryoneWithAnEmail()
    {
        var job = Demand(Pipeline(), null, "Portland, OR", 1);
        Person("a@reach.test", "Ann", "A");
        Person("b@reach.test", "Bea", "B");
        using (var context = OpenTenantContext())
        {
            context.Candidate.Add(new TenantEntity.Candidate { FirstName = "No", LastName = "Email", Email = null });
            context.SaveChanges();
        }

        SignIn();
        var model = await Service().GetForJob(job);

        Assert.Equal(2, model.Total);
        Assert.Null(model.Specialty);
        Assert.Equal(2, Bucket(model, LicenceReachBucketConstants.NeedsNewLicence).Count);
    }

    [Fact]
    public async Task ThePerson_IsCountedOnce_ThroughTheirFirstCandidateRecord()
    {
        var job = Demand(Pipeline(), null, "Portland, OR", 1);
        var zed = Person("one@reach.test", "Zed", "Zimmer");
        var ann = Person("ONE@reach.test", "Ann", "Abbott");
        Licence("one@reach.test", StateLicenceName, "OR", 100);
        SignIn();

        var model = await Service().GetForJob(job);

        Assert.Equal(1, model.Total);
        var only = Assert.Single(Bucket(model, LicenceReachBucketConstants.LicensedNow).Candidates);
        Assert.Equal(ann, only.CandidateId);
        Assert.NotEqual(zed, only.CandidateId);
    }

    [Fact]
    public async Task EachBucketList_IsCappedAt100_WithTheTruncatedFlag_AndTheCountStaysFull()
    {
        var job = Demand(Pipeline(), null, "Portland, OR", 1);
        for (var i = 0; i < 101; i++)
        {
            var email = $"p{i:000}@reach.test";
            Person(email, "P", $"N{i:000}");
            Licence(email, StateLicenceName, "OR", 100);
        }

        SignIn();
        var model = await Service().GetForJob(job);

        var now = Bucket(model, LicenceReachBucketConstants.LicensedNow);
        Assert.Equal(101, now.Count);
        Assert.Equal(100, now.Candidates.Count);
        Assert.True(now.Truncated);
        Assert.Equal(101, model.Total);
        Assert.False(Bucket(model, LicenceReachBucketConstants.NeedsNewLicence).Truncated);
    }

    [Fact]
    public async Task AlreadyOnJob_IsTrueForThePeopleWithATicketOnThisJob()
    {
        var job = Demand(Pipeline(), null, "Portland, OR", 1);
        var on = Person("on@reach.test", "On", "Job");
        Person("off@reach.test", "Off", "Job");
        Ticket(job, on);
        SignIn();

        var model = await Service().GetForJob(job);

        var people = model.Buckets.SelectMany(x => x.Candidates).ToDictionary(x => x.Name);
        Assert.True(people["On Job"].AlreadyOnJob);
        Assert.False(people["Off Job"].AlreadyOnJob);
    }

    [Fact]
    public async Task AnUnknownJob_IsNotFound()
    {
        SignIn();

        await Assert.ThrowsAsync<EntityNotFoundException>(() => Service().GetForJob(Guid.NewGuid()));
    }

    [Fact]
    public async Task AConfidentialJobTheCallerCannotSee_IsNotFound_AndVisibleWithTheGrant()
    {
        var job = Demand(Pipeline(), null, "Portland, OR", 1, confidential: true);
        SignIn();

        await Assert.ThrowsAsync<EntityNotFoundException>(() => Service().GetForJob(job));

        SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard, PermissionConstants.ViewCandidates, PermissionConstants.ViewConfidentialJobs);
        Assert.Equal(job, (await Service().GetForJob(job)).JobId);
    }
}
