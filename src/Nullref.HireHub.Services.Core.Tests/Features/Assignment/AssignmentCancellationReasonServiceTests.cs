using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Models;
using Nullref.HireHub.Services.Core.Features.Assignment.Models;
using Nullref.HireHub.Services.Core.Features.Assignment.Services;
using Nullref.HireHub.Services.Core.Features.Assignment.Utilities;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;

namespace Nullref.HireHub.Services.Core.Tests.Features.Assignment;

/// <summary>Chunk 67a: the catalog of reasons for calling a placement off. A new tenant has the seven defaults from the seed, an older one gets them the first time they are listed (only when it has none), a duplicate name is a 409, and a reason is retired, never deleted.</summary>
public class AssignmentCancellationReasonServiceTests : BoardSignalsTestBase
{
    private AssignmentCancellationReasonService Reasons() => GetService<AssignmentCancellationReasonService>(GetService<AuditService>());

    private void RemoveAll()
    {
        using var context = OpenTenantContext();
        context.AssignmentCancellationReason.RemoveRange(context.AssignmentCancellationReason);
        context.SaveChanges();
    }

    [Fact]
    public void TheCatalog_HasTheSevenDefaults_WithTheirUsualParty()
    {
        var defaults = CancellationReasonCatalog.Defaults.ToDictionary(x => x.Name, x => x.CancelledBy);

        Assert.Equal(7, defaults.Count);
        Assert.Equal(AssignmentCancelledByConstants.Clinician, defaults["Found another job"]);
        Assert.Equal(AssignmentCancelledByConstants.Clinician, defaults["Personal or family"]);
        Assert.Equal(AssignmentCancelledByConstants.Agency, defaults["Failed compliance"]);
        Assert.Equal(AssignmentCancelledByConstants.Facility, defaults["Facility cancelled the need"]);
        Assert.Equal(AssignmentCancelledByConstants.Facility, defaults["Census low"]);
        Assert.Equal(AssignmentCancelledByConstants.Clinician, defaults["Did not show"]);
        Assert.Equal(AssignmentCancelledByConstants.Facility, defaults["Terminated for cause"]);
    }

    [Fact]
    public void Missing_ReturnsOnlyTheDefaultsWhoseNameIsNotThereYet_InListOrder()
    {
        var missing = CancellationReasonCatalog.Missing(new HashSet<string> { "census low", "did not show" });

        Assert.Equal(5, missing.Count);
        Assert.DoesNotContain(missing, x => x.Name is "Census low" or "Did not show");
        Assert.Equal([1, 2, 3, 4, 7], missing.Select(x => x.SortOrder));
    }

    [Fact]
    public async Task ANewTenantHasTheSevenFromTheSeed_AndEnsureDefaultsAddsNothing()
    {
        using (var context = OpenTenantContext())
            Assert.Equal(7, context.AssignmentCancellationReason.Count());

        Assert.Equal(0, await Reasons().EnsureDefaults());
    }

    [Fact]
    public async Task AnOlderTenantWithNoReasons_GetsTheSevenTheFirstTimeTheyAreListed_OnceOnly()
    {
        RemoveAll();

        var first = await Reasons().List(false);
        var second = await Reasons().List(false);

        Assert.Equal(7, first.Items.Count);
        Assert.Equal(first.Items.Select(x => x.Id), second.Items.Select(x => x.Id));
        Assert.Equal("Found another job", first.Items[0].Name);
        Assert.Equal(AssignmentCancelledByConstants.Clinician, first.Items[0].DefaultCancelledBy);
    }

    [Fact]
    public async Task ATenantThatChangedItsReasons_IsNeverRefilledWithTheDefaults()
    {
        RemoveAll();
        using (var context = OpenTenantContext())
        {
            context.AssignmentCancellationReason.Add(new TenantEntity.AssignmentCancellationReason { Name = "Only ours", SortOrder = 1 });
            context.SaveChanges();
        }

        var reasons = (await Reasons().List(true)).Items;

        Assert.Equal(["Only ours"], reasons.Select(x => x.Name));
        Assert.Equal(0, await Reasons().EnsureDefaults());
    }

    [Fact]
    public async Task Create_RefusesADuplicateNameWhateverTheCase_AndUpdateKeepsItsOwnName()
    {
        SignInAsAdmin();
        var created = await Reasons().Create(new SaveAssignmentCancellationReasonModel { Name = "  Moved away ", DefaultCancelledBy = AssignmentCancelledByConstants.Clinician, SortOrder = 50 });

        var duplicate = await Assert.ThrowsAsync<ConflictException>(() => Reasons().Create(new SaveAssignmentCancellationReasonModel { Name = "MOVED AWAY", SortOrder = 51 }));
        var againstADefault = await Assert.ThrowsAsync<ConflictException>(() => Reasons().Update(created.Id, new SaveAssignmentCancellationReasonModel { Name = "census low", SortOrder = 50 }));
        var renamed = await Reasons().Update(created.Id, new SaveAssignmentCancellationReasonModel { Name = "Moved away", DefaultCancelledBy = AssignmentCancelledByConstants.Clinician, SortOrder = 52 });

        Assert.Equal("reason_name_taken", duplicate.Code);
        Assert.Equal("reason_name_taken", againstADefault.Code);
        Assert.Equal("Moved away", created.Name);
        Assert.Equal(52, renamed.SortOrder);
    }

    [Fact]
    public async Task Retiring_HidesAReasonFromTheActiveList_ButKeepsItInTheFullList()
    {
        SignInAsAdmin();
        var created = await Reasons().Create(new SaveAssignmentCancellationReasonModel { Name = "Housing fell through", SortOrder = 60 });

        await Reasons().Update(created.Id, new SaveAssignmentCancellationReasonModel { Name = "Housing fell through", IsActive = false, SortOrder = 60 });

        Assert.DoesNotContain((await Reasons().List(false)).Items, x => x.Id == created.Id);
        Assert.Contains((await Reasons().List(true)).Items, x => x.Id == created.Id && !x.IsActive);
    }

    [Fact]
    public async Task TheList_IsInSortOrderThenName()
    {
        SignInAsAdmin();
        await Reasons().Create(new SaveAssignmentCancellationReasonModel { Name = "Zed", SortOrder = 0 });
        await Reasons().Create(new SaveAssignmentCancellationReasonModel { Name = "Abe", SortOrder = 0 });

        var names = (await Reasons().List(false)).Items.Select(x => x.Name).ToList();

        Assert.Equal(["Abe", "Zed"], names.Take(2));
        Assert.Equal("Found another job", names[2]);
    }

    [Theory]
    [InlineData("", 0)]
    [InlineData("   ", 0)]
    [InlineData("Fine", -1)]
    [InlineData("Fine", 1000)]
    public async Task Create_WithAnEmptyNameOrASortOrderOutOfRange_IsAValidationError(string name, int sortOrder)
    {
        SignInAsAdmin();

        await Assert.ThrowsAsync<RequestValidationException>(() => Reasons().Create(new SaveAssignmentCancellationReasonModel { Name = name, SortOrder = sortOrder }));
    }

    [Fact]
    public async Task CreateAndUpdate_AreAudited_UnderTheirOwnSubject()
    {
        SignInAsAdmin();
        var created = await Reasons().Create(new SaveAssignmentCancellationReasonModel { Name = "Visa problem", SortOrder = 70 });
        await Reasons().Update(created.Id, new SaveAssignmentCancellationReasonModel { Name = "Visa problem", IsActive = false, SortOrder = 70 });

        using var context = OpenTenantContext();
        var actions = context.AuditEntry.Where(x => x.SubjectType == AuditSubjectTypeConstants.AssignmentCancellationReason && x.SubjectId == created.Id).Select(x => x.Action).ToList();
        Assert.Contains(AuditActionConstants.Create, actions);
        Assert.Contains(AuditActionConstants.Update, actions);
    }

    [Fact]
    public async Task Update_OfAnUnknownId_IsNotFound()
    {
        SignInAsAdmin();

        await Assert.ThrowsAsync<EntityNotFoundException>(() => Reasons().Update(Guid.NewGuid(), new SaveAssignmentCancellationReasonModel { Name = "Nope", SortOrder = 1 }));
    }
}
