using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Models;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Ticket.Services;

/// <summary>
/// Chunk 59a: <c>TicketService.PatchFields</c>, the pipeline grid's in-place edit. Only the allow-listed fields (assignee, blocked reason, custom field values) can change, only the ones that are sent,
/// the stage never moves, a ticket the caller cannot see is NotFound, and every change is audited. Permission (EditCandidates) is a controller concern covered in RestApi.Tests.
/// </summary>
public class TicketServicePatchFieldsTests : TestBase
{
    private async Task<(Guid TicketId, Guid StageId, Guid CustomFieldId)> SeedTicket(bool confidentialJob = false)
    {
        Guid candidateId, jobId, fieldId;
        using (var context = OpenTenantContext())
        {
            var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
            var candidate = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace" };
            var job = new TenantEntity.Job { Title = "Staff Engineer", PipelineId = pipelineId, IsConfidential = confidentialJob };
            var field = new TenantEntity.CustomField { Name = "Shift", Type = CustomFieldTypeConstants.Text };
            context.Candidate.Add(candidate);
            context.Job.Add(job);
            context.CustomField.Add(field);
            context.SaveChanges();
            candidateId = candidate.Id;
            jobId = job.Id;
            fieldId = field.Id;
        }

        var ticket = await GetTicketService().Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });
        return (ticket.Id, ticket.CurrentStageId, fieldId);
    }

    private Guid SeedUser(bool active = true)
    {
        using var context = OpenTenantContext();
        var user = new TenantEntity.UserAccount { FirstName = "Ann", LastName = "User", Email = $"ann.{Guid.NewGuid():N}@acme.test", IsActive = active };
        context.UserAccount.Add(user);
        context.SaveChanges();
        return user.UserId;
    }

    private int UpdateAudits(Guid ticketId)
    {
        using var context = OpenTenantContext();
        return context.AuditEntry.Count(x => x.SubjectId == ticketId && x.SubjectType == AuditSubjectTypeConstants.Ticket && x.Action == AuditActionConstants.Update);
    }

    [Fact]
    public void TheBodyHasExactlyTheAllowListedFields_NoStageNoTitleNoCandidate()
    {
        var names = typeof(PatchTicketFieldsModel).GetProperties().Select(x => x.Name).Order().ToList();

        Assert.Equal(["AssignedToUserId", "BlockedReason", "ClearAssignee", "CustomFieldValues"], names);
    }

    [Fact]
    public async Task Assignee_IsSet_ThenCleared_AndNothingElseChanges()
    {
        SignInAsAdmin();
        var (id, stageId, _) = await SeedTicket();
        var ann = SeedUser();

        var assigned = await GetTicketService().PatchFields(id, new PatchTicketFieldsModel { AssignedToUserId = ann });
        Assert.Equal(ann, assigned.AssignedToUserId);
        Assert.Equal(stageId, assigned.CurrentStageId);
        Assert.Equal("t", assigned.Title);

        var cleared = await GetTicketService().PatchFields(id, new PatchTicketFieldsModel { ClearAssignee = true });
        Assert.Null(cleared.AssignedToUserId);
    }

    [Fact]
    public async Task Assignee_UnknownOrInactive_IsAnUnprocessable_AssigneeNotFound()
    {
        SignInAsAdmin();
        var (id, _, _) = await SeedTicket();

        var unknown = await Assert.ThrowsAsync<CodedUnprocessableException>(() => GetTicketService().PatchFields(id, new PatchTicketFieldsModel { AssignedToUserId = Guid.NewGuid() }));
        var inactive = await Assert.ThrowsAsync<CodedUnprocessableException>(() => GetTicketService().PatchFields(id, new PatchTicketFieldsModel { AssignedToUserId = SeedUser(active: false) }));

        Assert.Equal("assignee_not_found", unknown.Code);
        Assert.Equal("assignee_not_found", inactive.Code);
        Assert.Null((await GetTicketService().Get(id)).AssignedToUserId);
    }

    [Fact]
    public async Task BlockedReason_IsSetTrimmedWithWhoAndWhen_ThenClearedByABlankString()
    {
        var actor = SignInAsAdmin();
        var (id, _, _) = await SeedTicket();

        var blocked = await GetTicketService().PatchFields(id, new PatchTicketFieldsModel { BlockedReason = "  Waiting on the licence check  " });
        Assert.Equal("Waiting on the licence check", blocked.BlockedReason);
        Assert.Equal(actor, blocked.BlockedByUserId);
        Assert.NotNull(blocked.BlockedAt);

        var cleared = await GetTicketService().PatchFields(id, new PatchTicketFieldsModel { BlockedReason = "   " });
        Assert.Null(cleared.BlockedReason);
        Assert.Null(cleared.BlockedAt);
        Assert.Null(cleared.BlockedByUserId);
    }

    [Theory]
    [InlineData("ab")]
    public async Task BlockedReason_UnderThreeCharacters_IsRefused(string reason)
    {
        SignInAsAdmin();
        var (id, _, _) = await SeedTicket();

        await Assert.ThrowsAnyAsync<Exception>(() => GetTicketService().PatchFields(id, new PatchTicketFieldsModel { BlockedReason = reason }));

        Assert.Null((await GetTicketService().Get(id)).BlockedReason);
    }

    [Fact]
    public async Task CustomFields_ArePartial_AnEmptyValueClears_AndAnUnknownFieldIsRefused()
    {
        SignInAsAdmin();
        var (id, _, fieldId) = await SeedTicket();

        var set = await GetTicketService().PatchFields(id, new PatchTicketFieldsModel { CustomFieldValues = new Dictionary<Guid, string?> { [fieldId] = "Nights" } });
        Assert.Equal("Nights", set.CustomFieldValues[fieldId]);

        var untouched = await GetTicketService().PatchFields(id, new PatchTicketFieldsModel { BlockedReason = "Stuck on credentials" });
        Assert.Equal("Nights", untouched.CustomFieldValues[fieldId]);

        var cleared = await GetTicketService().PatchFields(id, new PatchTicketFieldsModel { CustomFieldValues = new Dictionary<Guid, string?> { [fieldId] = "" } });
        Assert.Null(cleared.CustomFieldValues[fieldId]);

        var unknown = await Assert.ThrowsAsync<CodedUnprocessableException>(() =>
            GetTicketService().PatchFields(id, new PatchTicketFieldsModel { CustomFieldValues = new Dictionary<Guid, string?> { [Guid.NewGuid()] = "x" } }));
        Assert.Equal("custom_field_not_found", unknown.Code);
    }

    [Fact]
    public async Task AConfidentialFieldIsIgnored_ForACallerWithoutViewConfidentialFields()
    {
        var (id, _, _) = await SeedTicket();
        Guid secret;
        using (var context = OpenTenantContext())
        {
            var field = new TenantEntity.CustomField { Name = "Salary ask", Type = CustomFieldTypeConstants.Text, IsConfidential = true };
            context.CustomField.Add(field);
            context.SaveChanges();
            secret = field.Id;
        }

        SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard, PermissionConstants.EditCandidates);
        var result = await GetTicketService().PatchFields(id, new PatchTicketFieldsModel { CustomFieldValues = new Dictionary<Guid, string?> { [secret] = "150k" } });

        Assert.False(result.CustomFieldValues.ContainsKey(secret));
    }

    [Fact]
    public async Task AnEmptyBody_IsRefused()
    {
        SignInAsAdmin();
        var (id, _, _) = await SeedTicket();

        await Assert.ThrowsAnyAsync<Exception>(() => GetTicketService().PatchFields(id, new PatchTicketFieldsModel()));
        await Assert.ThrowsAnyAsync<Exception>(() => GetTicketService().PatchFields(id, new PatchTicketFieldsModel { CustomFieldValues = [] }));
        await Assert.ThrowsAnyAsync<Exception>(() => GetTicketService().PatchFields(id, new PatchTicketFieldsModel { AssignedToUserId = Guid.Empty }));
        Assert.Equal(0, UpdateAudits(id));
    }

    [Fact]
    public async Task ATicketOfAConfidentialJobTheCallerCannotSee_IsNotFound()
    {
        SignInAsAdmin();
        var (id, _, _) = await SeedTicket(confidentialJob: true);

        SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard, PermissionConstants.EditCandidates);
        await Assert.ThrowsAsync<EntityNotFoundException>(() => GetTicketService().PatchFields(id, new PatchTicketFieldsModel { BlockedReason = "Looking" }));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => GetTicketService().PatchFields(Guid.NewGuid(), new PatchTicketFieldsModel { BlockedReason = "Looking" }));
    }

    [Fact]
    public async Task EveryChange_WritesOneTicketUpdateAuditEntry()
    {
        SignInAsAdmin();
        var (id, _, _) = await SeedTicket();

        await GetTicketService().PatchFields(id, new PatchTicketFieldsModel { AssignedToUserId = SeedUser() });
        await GetTicketService().PatchFields(id, new PatchTicketFieldsModel { BlockedReason = "Stuck on credentials" });

        Assert.Equal(2, UpdateAudits(id));
    }

    [Fact]
    public async Task APatchNeverMovesTheStage_OrWritesHistory()
    {
        SignInAsAdmin();
        var (id, stageId, _) = await SeedTicket();
        var before = (await GetTicketService().GetHistory(id)).Items.Count;

        var result = await GetTicketService().PatchFields(id, new PatchTicketFieldsModel { AssignedToUserId = SeedUser(), BlockedReason = "Stuck on credentials" });

        Assert.Equal(stageId, result.CurrentStageId);
        Assert.Equal(before, (await GetTicketService().GetHistory(id)).Items.Count);
    }
}
