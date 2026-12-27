using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Models;
using Nullref.HireHub.Services.Core.Features.RecruiterTarget.Models;
using Nullref.HireHub.Services.Core.Features.RecruiterTarget.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.RecruiterTarget;

/// <summary>Chunk 62b: the Targets admin data: add, list with status, edit, delete, the duplicate and unknown-user refusals, the ViewRates rule for spread rows, and the audit rows.</summary>
public class RecruiterTargetServiceTests : TestBase
{
    private static readonly DateTime Now = new(2026, 9, 30, 12, 0, 0, DateTimeKind.Utc);

    private sealed class ClockedService(IServiceConfiguration configuration, IJobAuthorizationService auth, IAuditService audit) : RecruiterTargetService(configuration, auth, audit)
    {
        protected override DateTime NowUtc() => Now;
    }

    private RecruiterTargetService Build()
        => GetService<ClockedService>(GetJobAuthorizationService(), GetService<AuditService>());

    private Guid SeedUser(string first)
    {
        using var context = OpenTenantContext();
        var user = new TenantEntity.UserAccount { FirstName = first, LastName = "Recruiter", Email = $"{first}.{Guid.NewGuid():N}@acme.test".ToLowerInvariant(), IsActive = true };
        context.UserAccount.Add(user);
        context.SaveChanges();
        return user.UserId;
    }

    private static SaveRecruiterTargetModel Save(Guid? user, RecruiterTargetMetricConstants metric, decimal perWeek, DateOnly from)
        => new() { UserId = user, Metric = metric, PerWeek = perWeek, EffectiveFrom = from };

    private static DateOnly D(int month, int day) => new(2026, month, day);

    private int AuditCount(Guid id, AuditActionConstants action)
    {
        using var context = OpenTenantContext();
        return context.AuditEntry.Count(x => x.SubjectType == AuditSubjectTypeConstants.RecruiterTarget && x.SubjectId == id && x.Action == action);
    }

    [Fact]
    public async Task Create_StoresATeamDefaultAndAPersonalTarget_AndAuditsEach()
    {
        SignInAsAdmin();
        var ann = SeedUser("Ann");

        var team = await Build().Create(Save(null, RecruiterTargetMetricConstants.Submittals, 10, D(9, 1)));
        var personal = await Build().Create(Save(ann, RecruiterTargetMetricConstants.Submittals, 14.256m, D(9, 15)));

        Assert.Null(team.UserId);
        Assert.Null(team.UserName);
        Assert.Equal(10m, team.PerWeek);
        Assert.Equal(ann, personal.UserId);
        Assert.Equal("Ann Recruiter", personal.UserName);
        Assert.Equal(14.26m, personal.PerWeek);
        Assert.Equal(1, AuditCount(team.Id, AuditActionConstants.Create));
        Assert.Equal(1, AuditCount(personal.Id, AuditActionConstants.Create));
    }

    [Fact]
    public async Task List_PutsTheTeamDefaultFirst_ThenPeopleByName_AndMarksTheStatusOfEachRow()
    {
        SignInAsAdmin();
        var ann = SeedUser("Ann");
        var ben = SeedUser("Ben");
        await Build().Create(Save(ben, RecruiterTargetMetricConstants.Submittals, 6, D(8, 1)));
        await Build().Create(Save(ann, RecruiterTargetMetricConstants.Interviews, 4, D(8, 1)));
        var old = await Build().Create(Save(null, RecruiterTargetMetricConstants.Submittals, 8, D(1, 1)));
        var current = await Build().Create(Save(null, RecruiterTargetMetricConstants.Submittals, 10, D(8, 1)));
        var future = await Build().Create(Save(null, RecruiterTargetMetricConstants.Submittals, 12, D(11, 1)));

        var items = (await Build().List()).Items;

        Assert.Equal(["", "", "", "Ann Recruiter", "Ben Recruiter"], items.Select(x => x.UserName ?? ""));
        Assert.Equal([future.Id, current.Id, old.Id], items.Take(3).Select(x => x.Id));      // newest first within a metric
        Assert.Equal(RecruiterTargetStatusConstants.Upcoming, items.Single(x => x.Id == future.Id).Status);
        Assert.Equal(RecruiterTargetStatusConstants.InForce, items.Single(x => x.Id == current.Id).Status);
        Assert.Equal(RecruiterTargetStatusConstants.Replaced, items.Single(x => x.Id == old.Id).Status);
        Assert.All(items.Where(x => x.UserId != null), x => Assert.Equal(RecruiterTargetStatusConstants.InForce, x.Status));
    }

    [Fact]
    public async Task Create_RefusesTheSamePersonMetricAndDateTwice_ButAllowsAnotherDateOrPerson()
    {
        SignInAsAdmin();
        var ann = SeedUser("Ann");
        await Build().Create(Save(null, RecruiterTargetMetricConstants.Offers, 2, D(9, 1)));

        await Assert.ThrowsAsync<ConflictException>(() => Build().Create(Save(null, RecruiterTargetMetricConstants.Offers, 3, D(9, 1))));

        await Build().Create(Save(null, RecruiterTargetMetricConstants.Offers, 3, D(9, 2)));
        await Build().Create(Save(ann, RecruiterTargetMetricConstants.Offers, 3, D(9, 1)));
        await Build().Create(Save(null, RecruiterTargetMetricConstants.Starts, 1, D(9, 1)));
    }

    [Fact]
    public async Task Create_RefusesAnUnknownUser_ANegativeOrHugeAmount_AndAWildDate()
    {
        SignInAsAdmin();

        var unknown = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Build().Create(Save(Guid.NewGuid(), RecruiterTargetMetricConstants.Submittals, 5, D(9, 1))));
        Assert.Equal("user_not_found", unknown.Code);
        await Assert.ThrowsAnyAsync<Exception>(() => Build().Create(Save(null, RecruiterTargetMetricConstants.Submittals, -1, D(9, 1))));
        await Assert.ThrowsAnyAsync<Exception>(() => Build().Create(Save(null, RecruiterTargetMetricConstants.Submittals, 10_001, D(9, 1))));
        await Assert.ThrowsAnyAsync<Exception>(() => Build().Create(Save(null, RecruiterTargetMetricConstants.Submittals, 5, new DateOnly(1999, 12, 31))));
        await Assert.ThrowsAnyAsync<Exception>(() => Build().Create(Save(null, (RecruiterTargetMetricConstants)99, 5, D(9, 1))));
        Assert.Empty((await Build().List()).Items);
    }

    [Fact]
    public async Task Create_AcceptsZero_AsNoTargetFromThatDate()
    {
        SignInAsAdmin();

        var zero = await Build().Create(Save(null, RecruiterTargetMetricConstants.Submittals, 0, D(9, 1)));

        Assert.Equal(0m, zero.PerWeek);
    }

    [Fact]
    public async Task Update_ChangesTheAmountAndDate_NotThePersonOrMetric_AndAuditsIt()
    {
        SignInAsAdmin();
        var ann = SeedUser("Ann");
        var row = await Build().Create(Save(ann, RecruiterTargetMetricConstants.Interviews, 4, D(9, 1)));

        var changed = await Build().Update(row.Id, new UpdateRecruiterTargetModel { PerWeek = 6, EffectiveFrom = D(9, 8) });

        Assert.Equal(6m, changed.PerWeek);
        Assert.Equal(D(9, 8), changed.EffectiveFrom);
        Assert.Equal(ann, changed.UserId);
        Assert.Equal(RecruiterTargetMetricConstants.Interviews, changed.Metric);
        Assert.Equal(1, AuditCount(row.Id, AuditActionConstants.Update));
    }

    [Fact]
    public async Task Update_RefusesADateAnotherRowOfTheSamePersonAndMetricHas_ButNotItsOwnDate()
    {
        SignInAsAdmin();
        var a = await Build().Create(Save(null, RecruiterTargetMetricConstants.Submittals, 8, D(8, 1)));
        var b = await Build().Create(Save(null, RecruiterTargetMetricConstants.Submittals, 10, D(9, 1)));

        await Assert.ThrowsAsync<ConflictException>(() => Build().Update(b.Id, new UpdateRecruiterTargetModel { PerWeek = 10, EffectiveFrom = D(8, 1) }));
        await Build().Update(a.Id, new UpdateRecruiterTargetModel { PerWeek = 9, EffectiveFrom = D(8, 1) });
    }

    [Fact]
    public async Task Update_ChecksTheAmountAgainstTheRowsMetric_AndAnUnknownRowIsNotFound()
    {
        SignInAsAdmin();
        var row = await Build().Create(Save(null, RecruiterTargetMetricConstants.Offers, 2, D(9, 1)));

        await Assert.ThrowsAsync<RequestValidationException>(() => Build().Update(row.Id, new UpdateRecruiterTargetModel { PerWeek = 20_000, EffectiveFrom = D(9, 1) }));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => Build().Update(Guid.NewGuid(), new UpdateRecruiterTargetModel { PerWeek = 1, EffectiveFrom = D(9, 1) }));
    }

    [Fact]
    public async Task Delete_RemovesTheRow_AuditsIt_AndAnUnknownRowIsNotFound()
    {
        SignInAsAdmin();
        var row = await Build().Create(Save(null, RecruiterTargetMetricConstants.Starts, 1, D(9, 1)));

        await Build().Delete(row.Id);

        Assert.Empty((await Build().List()).Items);
        Assert.Equal(1, AuditCount(row.Id, AuditActionConstants.Delete));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => Build().Delete(row.Id));
    }

    [Fact]
    public async Task ASpreadTarget_NeedsViewRates_ToAddChangeDeleteOrSee()
    {
        // The administrator (every permission) adds a spread row and a count row.
        SignInAsAdmin();
        var spread = await Build().Create(Save(null, RecruiterTargetMetricConstants.Spread, 3000, D(9, 1)));
        var count = await Build().Create(Save(null, RecruiterTargetMetricConstants.Submittals, 10, D(9, 1)));
        Assert.Equal(2, (await Build().List()).Items.Count);

        // A manager of users without ViewRates sees only the count row and may not touch the spread one.
        SignInAsUserWithPermissions(PermissionConstants.ManageUsers);
        var visible = (await Build().List()).Items;
        Assert.Equal([count.Id], visible.Select(x => x.Id));

        var add = await Assert.ThrowsAsync<CodedForbiddenException>(() => Build().Create(Save(null, RecruiterTargetMetricConstants.Spread, 1, D(9, 2))));
        Assert.Equal("view_rates_required", add.Code);
        await Assert.ThrowsAsync<EntityNotFoundException>(() => Build().Update(spread.Id, new UpdateRecruiterTargetModel { PerWeek = 1, EffectiveFrom = D(9, 1) }));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => Build().Delete(spread.Id));

        // ... and may change the count row.
        await Build().Update(count.Id, new UpdateRecruiterTargetModel { PerWeek = 11, EffectiveFrom = D(9, 1) });

        // A caller with ViewRates and ManageUsers may do all of it.
        SignInAsUserWithPermissions(PermissionConstants.ManageUsers, PermissionConstants.ViewRates);
        Assert.Equal(2, (await Build().List()).Items.Count);
        await Build().Update(spread.Id, new UpdateRecruiterTargetModel { PerWeek = 3500, EffectiveFrom = D(9, 1) });
    }
}
