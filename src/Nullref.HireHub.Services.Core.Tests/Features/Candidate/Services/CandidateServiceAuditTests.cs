using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Candidate.Models;
using Nullref.HireHub.Services.Core.Features.Candidate.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Candidate.Services;

/// <summary>
/// Covers the audit coverage CandidateService itself is responsible for (TIER0-CHUNK3-SPEC.md
/// §6: Create/Update write an AuditEntry; reads do not — List/Get are audited one layer up, by
/// RestApi's [HasAudited] action filter, which has no test project/harness in this repo to cover
/// directly — see AGENTS.md for that gap). Uses the real CandidateService + AuditService pair
/// (not a mock) so this also proves the two services actually wire together correctly.
/// </summary>
public class CandidateServiceAuditTests : TestBase
{
    private CandidateService BuildService() => GetService<CandidateService>(GetService<AuditService>(), new FakeResumeStorageService(), new FakeResumeParsingService(null), GetJobAuthorizationService(), GetAutomationTriggerService());

    [Fact]
    public async Task Create_WritesExactlyOneAuditEntryWithActionCreate()
    {
        var service = BuildService();

        var candidate = await service.Create(new CreateCandidateModel { FirstName = "Ada", LastName = "Lovelace" });

        using var context = OpenTenantContext();
        var entry = Assert.Single(context.AuditEntry);
        Assert.Equal(AuditActionConstants.Create, entry.Action);
        Assert.Equal(AuditSubjectTypeConstants.Candidate, entry.SubjectType);
        Assert.Equal(candidate.Id, entry.SubjectId);
        Assert.Equal(DataClassConstants.Recruiting, entry.DataClass);
        Assert.Equal(PurposeCodeConstants.RoutineRecruiting, entry.PurposeCode);
    }

    [Fact]
    public async Task Update_WritesExactlyOneAuditEntryWithActionUpdate()
    {
        var service = BuildService();
        var candidate = await service.Create(new CreateCandidateModel { FirstName = "Ada", LastName = "Lovelace" });

        await service.Update(candidate.Id, new UpdateCandidateModel { FirstName = "Ada", LastName = "King" });

        using var context = OpenTenantContext();
        // One for Create, one for this Update.
        Assert.Equal(2, context.AuditEntry.Count());
        var updateEntry = context.AuditEntry.Single(x => x.Action == AuditActionConstants.Update);
        Assert.Equal(candidate.Id, updateEntry.SubjectId);
        Assert.Equal(AuditSubjectTypeConstants.Candidate, updateEntry.SubjectType);
    }

    [Fact]
    public async Task List_WritesNoAuditEntryAtTheServiceLayer()
    {
        var service = BuildService();
        await service.Create(new CreateCandidateModel { FirstName = "Ada", LastName = "Lovelace" });

        using (var context = OpenTenantContext())
        {
            // Clear the Create entry so this test asserts List alone.
            context.AuditEntry.RemoveRange(context.AuditEntry);
            context.SaveChanges();
        }

        await service.List(new CandidateListQueryModel());

        using var afterContext = OpenTenantContext();
        Assert.Empty(afterContext.AuditEntry);
    }

    [Fact]
    public async Task Get_WritesNoAuditEntryAtTheServiceLayer()
    {
        var service = BuildService();
        var candidate = await service.Create(new CreateCandidateModel { FirstName = "Ada", LastName = "Lovelace" });

        using (var context = OpenTenantContext())
        {
            context.AuditEntry.RemoveRange(context.AuditEntry);
            context.SaveChanges();
        }

        await service.Get(candidate.Id);

        using var afterContext = OpenTenantContext();
        Assert.Empty(afterContext.AuditEntry);
    }
}
