using Nullref.HireHub.Services.Core.Features.Job.Models;
using Nullref.HireHub.Services.Core.Features.Job.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Job.Services;

/// <summary>
/// Covers the effective-dated Job.RecruiterUserId dimension (TIER0-CHUNK4-SPEC.md §3.5/§5) —
/// same cache-plus-log shape as CandidateSourceHistoryTests, on JobRecruiterHistory instead.
/// </summary>
public class JobRecruiterHistoryTests : TestBase
{
    private Guid SeedJob()
    {
        using var context = OpenTenantContext();
        var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
        var job = new TenantEntity.Job { Title = "Staff Engineer", PipelineId = pipelineId };
        context.Job.Add(job);
        context.SaveChanges();
        return job.Id;
    }

    [Fact]
    public async Task SetRecruiter_FirstEverSet_OpensOneHistoryRow()
    {
        var jobId = SeedJob();
        var service = GetService<JobService>(GetJobAuthorizationService());
        var recruiterId = Guid.NewGuid();

        var job = await service.SetRecruiter(jobId, new SetJobRecruiterModel { RecruiterUserId = recruiterId });

        Assert.Equal(recruiterId, job.RecruiterUserId);
        var only = Assert.Single((await service.GetRecruiterHistory(jobId)).Items);
        Assert.Equal(recruiterId, only.RecruiterUserId);
        Assert.Null(only.ValidTo);
    }

    [Fact]
    public async Task SetRecruiter_ChangedValue_ClosesThePriorRowAndOpensANewOne()
    {
        var jobId = SeedJob();
        var service = GetService<JobService>(GetJobAuthorizationService());
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        await service.SetRecruiter(jobId, new SetJobRecruiterModel { RecruiterUserId = first });

        var job = await service.SetRecruiter(jobId, new SetJobRecruiterModel { RecruiterUserId = second });

        Assert.Equal(second, job.RecruiterUserId);
        var history = (await service.GetRecruiterHistory(jobId)).Items;
        Assert.Equal(2, history.Count);
        var current = history.Single(x => x.ValidTo == null);
        var previous = history.Single(x => x.ValidTo != null);
        Assert.Equal(second, current.RecruiterUserId);
        Assert.Equal(first, previous.RecruiterUserId);
        Assert.Equal(previous.ValidTo, current.ValidFrom);
    }

    [Fact]
    public async Task SetRecruiter_SameValue_WritesNoNewHistoryRow()
    {
        var jobId = SeedJob();
        var service = GetService<JobService>(GetJobAuthorizationService());
        var recruiterId = Guid.NewGuid();
        await service.SetRecruiter(jobId, new SetJobRecruiterModel { RecruiterUserId = recruiterId });

        await service.SetRecruiter(jobId, new SetJobRecruiterModel { RecruiterUserId = recruiterId });

        Assert.Single((await service.GetRecruiterHistory(jobId)).Items);
    }
}
