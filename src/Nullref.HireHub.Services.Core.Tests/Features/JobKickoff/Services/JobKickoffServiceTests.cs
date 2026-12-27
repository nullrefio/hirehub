using Nullref.HireHub.Services.Core.Features.JobKickoff.Models;
using Nullref.HireHub.Services.Core.Features.JobKickoff.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.JobKickoff.Services;

/// <summary>TIER0-CHUNK19-SPEC.md §0 Decisions 1/4/6/7 — one JobKickoff per Job, first-sign-wins
/// per role slot, Update leaves existing signatures untouched, and the ManageJobs (Create/Update)
/// vs. job-scoped-ViewCandidates-plus-real-JobRoleActor-check (Get/SignAs*) authorization
/// split.</summary>
public class JobKickoffServiceTests : TestBase
{
    private static readonly (JobRoleConstants Role, string Name)[] SignOffRoles =
    [
        (JobRoleConstants.HiringManager, nameof(JobKickoffService.SignAsHiringManager)),
        (JobRoleConstants.Recruiter, nameof(JobKickoffService.SignAsRecruiter)),
        (JobRoleConstants.Coordinator, nameof(JobKickoffService.SignAsCoordinator)),
    ];

    private Guid SeedJob()
    {
        using var context = OpenTenantContext();
        var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
        var job = new TenantEntity.Job { Title = "Staff Engineer", PipelineId = pipelineId };
        context.Job.Add(job);
        context.SaveChanges();
        return job.Id;
    }

    private void GrantRole(Guid jobId, JobRoleConstants role, Guid userId)
    {
        using var context = OpenTenantContext();
        context.JobRoleActor.Add(new TenantEntity.JobRoleActor { JobId = jobId, JobRole = role, UserId = userId });
        context.SaveChanges();
    }

    private JobKickoffService BuildService() => GetService<JobKickoffService>();

    private static Task<JobKickoffModel> InvokeSignAs(JobKickoffService service, JobRoleConstants role, Guid jobId) => role switch
    {
        JobRoleConstants.HiringManager => service.SignAsHiringManager(jobId),
        JobRoleConstants.Recruiter => service.SignAsRecruiter(jobId),
        JobRoleConstants.Coordinator => service.SignAsCoordinator(jobId),
        _ => throw new ArgumentOutOfRangeException(nameof(role)),
    };

    private static (DateTime? At, Guid? By) SelectSignature(JobKickoffModel model, JobRoleConstants role) => role switch
    {
        JobRoleConstants.HiringManager => (model.HiringManagerApprovedAt, model.HiringManagerApprovedByUserId),
        JobRoleConstants.Recruiter => (model.RecruiterApprovedAt, model.RecruiterApprovedByUserId),
        JobRoleConstants.Coordinator => (model.CoordinatorApprovedAt, model.CoordinatorApprovedByUserId),
        _ => throw new ArgumentOutOfRangeException(nameof(role)),
    };

    [Fact]
    public async Task Create_SucceedsForAJobWithNoKickoffYet()
    {
        var jobId = SeedJob();
        var service = BuildService();

        var kickoff = await service.Create(jobId, new SaveJobKickoffModel { Objectives = "Objectives", Qualifications = "Qualifications" });

        Assert.Equal(jobId, kickoff.JobId);
        Assert.Equal("Objectives", kickoff.Objectives);
        Assert.Equal("Qualifications", kickoff.Qualifications);
        Assert.False(kickoff.IsFullySignedOff);
    }

    [Fact]
    public async Task Create_RejectsASecondKickoffForTheSameJob()
    {
        var jobId = SeedJob();
        var service = BuildService();
        await service.Create(jobId, new SaveJobKickoffModel { Objectives = "First", Qualifications = "First" });

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.Create(jobId, new SaveJobKickoffModel { Objectives = "Second", Qualifications = "Second" }));
    }

    [Fact]
    public async Task Create_RejectsEmptyObjectives()
    {
        var jobId = SeedJob();
        var service = BuildService();

        await Assert.ThrowsAsync<Nullref.Common.ModelBases.Exceptions.RequestValidationException>(
            () => service.Create(jobId, new SaveJobKickoffModel { Objectives = "   ", Qualifications = "Qualifications" }));
    }

    [Fact]
    public async Task Create_RejectsEmptyQualifications()
    {
        var jobId = SeedJob();
        var service = BuildService();

        await Assert.ThrowsAsync<Nullref.Common.ModelBases.Exceptions.RequestValidationException>(
            () => service.Create(jobId, new SaveJobKickoffModel { Objectives = "Objectives", Qualifications = "" }));
    }

    [Fact]
    public async Task Update_ChangesObjectivesAndQualifications()
    {
        var jobId = SeedJob();
        var service = BuildService();
        await service.Create(jobId, new SaveJobKickoffModel { Objectives = "Original", Qualifications = "Original" });

        var updated = await service.Update(jobId, new SaveJobKickoffModel { Objectives = "Renamed", Qualifications = "Renamed" });

        Assert.Equal("Renamed", updated.Objectives);
        Assert.Equal("Renamed", updated.Qualifications);
    }

    [Fact]
    public async Task Update_RejectsEmptyObjectives()
    {
        var jobId = SeedJob();
        var service = BuildService();
        await service.Create(jobId, new SaveJobKickoffModel { Objectives = "Original", Qualifications = "Original" });

        await Assert.ThrowsAsync<Nullref.Common.ModelBases.Exceptions.RequestValidationException>(
            () => service.Update(jobId, new SaveJobKickoffModel { Objectives = "", Qualifications = "Original" }));
    }

    [Fact]
    public async Task Update_RejectsEmptyQualifications()
    {
        var jobId = SeedJob();
        var service = BuildService();
        await service.Create(jobId, new SaveJobKickoffModel { Objectives = "Original", Qualifications = "Original" });

        await Assert.ThrowsAsync<Nullref.Common.ModelBases.Exceptions.RequestValidationException>(
            () => service.Update(jobId, new SaveJobKickoffModel { Objectives = "Original", Qualifications = "   " }));
    }

    /// <summary>TIER0-CHUNK19-SPEC.md §0 Decision 6 — Update does not clear any existing
    /// signature. Signs the HiringManager slot, then Updates as an unrelated caller, and confirms
    /// every one of the six ...ApprovedAt/...ApprovedByUserId fields is exactly as it was before
    /// (the two HiringManager fields populated and unchanged, the other four still null).</summary>
    [Fact]
    public async Task Update_AfterASignatureExists_SucceedsAndLeavesAllSignaturesUntouched()
    {
        var jobId = SeedJob();
        var service = BuildService();
        await service.Create(jobId, new SaveJobKickoffModel { Objectives = "Original Objectives", Qualifications = "Original Qualifications" });

        var hmUserId = Guid.NewGuid();
        GrantRole(jobId, JobRoleConstants.HiringManager, hmUserId);
        SignInAs(hmUserId);
        var signed = await service.SignAsHiringManager(jobId);

        // Update itself carries no permission check at the service level (that's the
        // controller's ManageJobs gate) -- who calls it here is incidental to this assertion.
        SignInAs(Guid.NewGuid());
        var updated = await service.Update(jobId, new SaveJobKickoffModel { Objectives = "Revised Objectives", Qualifications = "Revised Qualifications" });

        Assert.Equal("Revised Objectives", updated.Objectives);
        Assert.Equal("Revised Qualifications", updated.Qualifications);
        Assert.Equal(signed.HiringManagerApprovedAt, updated.HiringManagerApprovedAt);
        Assert.Equal(hmUserId, updated.HiringManagerApprovedByUserId);
        Assert.Null(updated.RecruiterApprovedAt);
        Assert.Null(updated.RecruiterApprovedByUserId);
        Assert.Null(updated.CoordinatorApprovedAt);
        Assert.Null(updated.CoordinatorApprovedByUserId);
    }

    [Fact]
    public async Task SignAs_SucceedsForTheCorrectRoleHolder()
    {
        foreach (var (role, name) in SignOffRoles)
        {
            var jobId = SeedJob();
            var service = BuildService();
            await service.Create(jobId, new SaveJobKickoffModel { Objectives = "O", Qualifications = "Q" });

            var userId = Guid.NewGuid();
            GrantRole(jobId, role, userId);
            SignInAs(userId);

            var result = await InvokeSignAs(service, role, jobId);
            var (at, by) = SelectSignature(result, role);

            Assert.True(at.HasValue, $"{name}: ApprovedAt should be set for the correct role holder.");
            Assert.Equal(userId, by);
        }
    }

    /// <summary>Each of the three sign actions rejects a caller who holds none of the three
    /// roles at all on the job.</summary>
    [Fact]
    public async Task SignAs_RejectsACallerWithNoneOfTheThreeRoles()
    {
        foreach (var (role, name) in SignOffRoles)
        {
            var jobId = SeedJob();
            var service = BuildService();
            await service.Create(jobId, new SaveJobKickoffModel { Objectives = "O", Qualifications = "Q" });

            SignInAs(Guid.NewGuid()); // no JobRoleActor row at all on this job

            var ex = await Assert.ThrowsAsync<ArgumentException>(() => InvokeSignAs(service, role, jobId));
            Assert.Contains(name, ex.Message);
        }
    }

    /// <summary>Each of the three sign actions rejects a caller who holds a DIFFERENT one of the
    /// three roles on the job -- e.g. a Recruiter attempting SignAsHiringManager -- not just a
    /// caller with no role at all.</summary>
    [Fact]
    public async Task SignAs_RejectsACallerHoldingADifferentOneOfTheThreeRoles()
    {
        foreach (var (role, _) in SignOffRoles)
        {
            var jobId = SeedJob();
            var service = BuildService();
            await service.Create(jobId, new SaveJobKickoffModel { Objectives = "O", Qualifications = "Q" });

            var otherRole = SignOffRoles.Select(x => x.Role).First(r => r != role);
            var userId = Guid.NewGuid();
            GrantRole(jobId, otherRole, userId);
            SignInAs(userId);

            await Assert.ThrowsAsync<ArgumentException>(() => InvokeSignAs(service, role, jobId));
        }
    }

    [Fact]
    public async Task SignAs_RejectsASecondSignAttemptOnAnAlreadySignedSlot()
    {
        foreach (var (role, _) in SignOffRoles)
        {
            var jobId = SeedJob();
            var service = BuildService();
            await service.Create(jobId, new SaveJobKickoffModel { Objectives = "O", Qualifications = "Q" });

            var userId = Guid.NewGuid();
            GrantRole(jobId, role, userId);
            SignInAs(userId);
            await InvokeSignAs(service, role, jobId);

            await Assert.ThrowsAsync<InvalidOperationException>(() => InvokeSignAs(service, role, jobId));
        }
    }

    /// <summary>All 8 combinations of the three sign-off slots (none / each single role / each
    /// pair / all three) -- IsFullySignedOff is true only for the all-three case.</summary>
    [Theory]
    [InlineData(false, false, false, false)]
    [InlineData(true, false, false, false)]
    [InlineData(false, true, false, false)]
    [InlineData(false, false, true, false)]
    [InlineData(true, true, false, false)]
    [InlineData(true, false, true, false)]
    [InlineData(false, true, true, false)]
    [InlineData(true, true, true, true)]
    public async Task IsFullySignedOff_ComputesCorrectlyAcrossAllEightCombinations(bool hiringManager, bool recruiter, bool coordinator, bool expected)
    {
        var jobId = SeedJob();
        var service = BuildService();
        await service.Create(jobId, new SaveJobKickoffModel { Objectives = "O", Qualifications = "Q" });

        if (hiringManager)
        {
            var userId = Guid.NewGuid();
            GrantRole(jobId, JobRoleConstants.HiringManager, userId);
            SignInAs(userId);
            await service.SignAsHiringManager(jobId);
        }

        if (recruiter)
        {
            var userId = Guid.NewGuid();
            GrantRole(jobId, JobRoleConstants.Recruiter, userId);
            SignInAs(userId);
            await service.SignAsRecruiter(jobId);
        }

        if (coordinator)
        {
            var userId = Guid.NewGuid();
            GrantRole(jobId, JobRoleConstants.Coordinator, userId);
            SignInAs(userId);
            await service.SignAsCoordinator(jobId);
        }

        var result = await service.Get(jobId);
        Assert.Equal(expected, result.IsFullySignedOff);
    }

    /// <summary>TIER0-CHUNK19-SPEC.md §1 -- a Coordinator with only a job-scoped JobRoleActor
    /// grant (no tenant-wide role at all) can Get the kickoff and sign their own slot, but cannot
    /// Create/Update it without ManageJobs. JobKickoffService.Get/Create/Update carry no
    /// permission check themselves (Decision 7 -- that's the controller's job); this asserts
    /// against IJobAuthorizationService, the actual mechanism [HasJobPermission]/[HasPermission]
    /// call at the controller, alongside the real JobKickoffService workflow.</summary>
    [Fact]
    public async Task Coordinator_WithOnlyJobScopedGrant_CanGetAndSignOwnSlot_ButLacksManageJobsForCreateUpdate()
    {
        var jobId = SeedJob();
        var service = BuildService();
        var authService = GetJobAuthorizationService();

        SignInAsAdmin();
        await service.Create(jobId, new SaveJobKickoffModel { Objectives = "Objectives", Qualifications = "Qualifications" });

        var coordinatorId = Guid.NewGuid();
        GrantRole(jobId, JobRoleConstants.Coordinator, coordinatorId);
        SignInAs(coordinatorId);

        // Get: the controller's real gate is job-scoped ViewCandidates -- confirm the Coordinator
        // grant satisfies it, then confirm the service call itself succeeds.
        Assert.True(await authService.HasJobPermission(coordinatorId, jobId, PermissionConstants.ViewCandidates));
        var kickoff = await service.Get(jobId);
        Assert.Equal(jobId, kickoff.JobId);

        // Sign own slot: real, service-level authorization via the JobRoleActor membership check.
        var signed = await service.SignAsCoordinator(jobId);
        Assert.NotNull(signed.CoordinatorApprovedAt);
        Assert.Equal(coordinatorId, signed.CoordinatorApprovedByUserId);

        // Cannot Create/Update without ManageJobs: Coordinator's implied permissions
        // (ViewCandidates/ViewKanbanBoard/AssignTickets) never include ManageJobs, tenant-wide or
        // job-scoped -- the real gate [HasPermission(ManageJobs)] enforces at the controller.
        Assert.False(await authService.HasTenantWidePermission(coordinatorId, PermissionConstants.ManageJobs));
        Assert.False(await authService.HasJobPermission(coordinatorId, jobId, PermissionConstants.ManageJobs));
    }
}
