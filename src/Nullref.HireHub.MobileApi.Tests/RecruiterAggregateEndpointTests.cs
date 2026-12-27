using Nullref.HireHub.Services.Core.Features.Application.Services;
using System.Net;
using Nullref.HireHub.Infrastructure;
using Nullref.Common.ModelBases;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Nullref.HireHub.DataStorage.Domain.Types;
using Nullref.HireHub.Services.Core.Features.Auth.Services;
using Nullref.HireHub.Services.Core.Features.UserAccount.Services;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.MobileApi.Tests;

/// <summary>
/// The recruiter app's aggregate routes (M7): today, jobs, board, ticket move and reject, candidate search, card, timeline, notes, contact log and resume.
/// Each route is checked for the 401s (no token, candidate token), the 403 of a user without the permission, and the happy path. Three users exist:
/// Jane (the base seed: ViewCandidates + ViewKanbanBoard), Ria (all the recruiter permissions) and Nora (none at all).
/// </summary>
public class RecruiterAggregateEndpointTests : MobileAuthEndpointTestBase
{
    private const string RiaEmail = "ria@acme.test";
    private const string NoraEmail = "nora@acme.test";

    private Guid _riaId;
    private Guid _jobId;
    private Guid _candidateId;
    private Guid _ticketId;
    private Guid _appliedStageId;
    private Guid _screenStageId;
    private Guid _reasonId;

    public RecruiterAggregateEndpointTests()
    {
        using var scope = Factory.Services.CreateScope();
        var admin = scope.ServiceProvider.GetRequiredService<AdminDataContextType>();
        var tenant = scope.ServiceProvider.GetRequiredService<TenantDataContextType>();

        var full = new TenantEntity.Role
        {
            Name = "Full recruiter", IsEditable = true,
            Permissions = [PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard, PermissionConstants.MoveTicketStage, PermissionConstants.EditCandidates],
        };
        var none = new TenantEntity.Role { Name = "Nobody", IsEditable = true, Permissions = [] };
        tenant.Role.AddRange(full, none);
        _riaId = TenantUserProvisioning.CreateUser(tenant, admin, Factory.TenantId, RiaEmail, "Ria", "Recruiter", Password, [full.Id]).UserId;
        TenantUserProvisioning.CreateUser(tenant, admin, Factory.TenantId, NoraEmail, "Nora", "Nobody", Password, [none.Id]);

        var pipeline = new TenantEntity.Pipeline { Name = "Hiring" };
        tenant.Pipeline.Add(pipeline);
        var applied = new TenantEntity.PipelineStage { PipelineId = pipeline.Id, Name = "Applied", Ordinal = 0, Kind = StageKindConstants.Active, Milestone = StageMilestoneConstants.Applied };
        var screen = new TenantEntity.PipelineStage { PipelineId = pipeline.Id, Name = "Screening", Ordinal = 1, Kind = StageKindConstants.Active, Milestone = StageMilestoneConstants.Screen };
        var rejected = new TenantEntity.PipelineStage { PipelineId = pipeline.Id, Name = "Rejected", Ordinal = 2, Kind = StageKindConstants.Rejected };
        tenant.PipelineStage.AddRange(applied, screen, rejected);
        var job = new TenantEntity.Job { Title = "Staff Nurse", PipelineId = pipeline.Id, RecruiterUserId = _riaId };
        tenant.Job.Add(job);
        var candidate = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace", Email = "ada@example.com", Phone = "555-010-7788", Tags = ["icu"] };
        tenant.Candidate.Add(candidate);
        var ticket = new TenantEntity.Ticket
        {
            PortalToken = Guid.NewGuid().ToString("N"), Title = "Ada", CandidateId = candidate.Id, JobId = job.Id, CurrentStageId = applied.Id, CurrentStageEnteredAt = DateTime.UtcNow.AddDays(-1),
        };
        tenant.Ticket.Add(ticket);
        var reason = new TenantEntity.OutcomeReason { Name = "Not qualified", StageKind = StageKindConstants.Rejected };
        tenant.OutcomeReason.Add(reason);
        tenant.SaveChanges();
        admin.SaveChanges();

        _jobId = job.Id;
        _candidateId = candidate.Id;
        _ticketId = ticket.Id;
        _appliedStageId = applied.Id;
        _screenStageId = screen.Id;
        _reasonId = reason.Id;
    }

    private async Task<string> TokenFor(string email)
    {
        var response = await PostLogin(email);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await ReadTokens(response)).AccessToken;
    }

    private static async Task<JsonDocument> Json(HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(expected == response.StatusCode, $"Expected {expected} but got {response.StatusCode}: {text}");
        return JsonDocument.Parse(text);
    }

    public static IEnumerable<object[]> AllRoutes()
    {
        var id = "3fa85f64-5717-4562-b3fc-2c963f66afa6";
        yield return ["GET", "api/v1/recruiter/today"];
        yield return ["GET", "api/v1/recruiter/jobs"];
        yield return ["GET", $"api/v1/recruiter/jobs/{id}/board"];
        yield return ["POST", $"api/v1/recruiter/tickets/{id}/move"];
        yield return ["POST", $"api/v1/recruiter/tickets/{id}/reject"];
        yield return ["GET", $"api/v1/recruiter/tickets/{id}/transitions"];
        yield return ["GET", "api/v1/recruiter/candidates"];
        yield return ["GET", $"api/v1/recruiter/candidates/{id}"];
        yield return ["GET", $"api/v1/recruiter/candidates/{id}/timeline"];
        yield return ["GET", $"api/v1/recruiter/candidates/{id}/resume"];
        yield return ["POST", $"api/v1/recruiter/candidates/{id}/notes"];
        yield return ["POST", $"api/v1/recruiter/candidates/{id}/contact-log"];
    }

    // ---------- authentication ----------

    [Theory]
    [MemberData(nameof(AllRoutes))]
    public async Task EveryRoute_WithoutAToken_Is401(string method, string url)
        => Assert.Equal(HttpStatusCode.Unauthorized, (await Send(new HttpMethod(method), url, null, method == "POST" ? new { } : null)).StatusCode);

    [Theory]
    [MemberData(nameof(AllRoutes))]
    public async Task EveryRoute_WithACandidateToken_Is401(string method, string url)
        => Assert.Equal(HttpStatusCode.Unauthorized, (await Send(new HttpMethod(method), url, CandidateToken(), method == "POST" ? new { } : null)).StatusCode);

    // ---------- today ----------

    [Fact]
    public async Task Today_AUserWithNoPermissionsGetsAnEmptyHiringManagerFeed_NotA403()
    {
        using var json = await Json(await Send(HttpMethod.Get, "api/v1/recruiter/today", await TokenFor(NoraEmail)));

        Assert.True(json.RootElement.GetProperty("isHiringManagerMode").GetBoolean());
        Assert.Equal(0, json.RootElement.GetProperty("actionCount").GetInt32());
    }

    [Fact]
    public async Task Today_ForARecruiter_ListsTheNewApplicantOnTheirJob()
    {
        using var json = await Json(await Send(HttpMethod.Get, "api/v1/recruiter/today?timeZone=America/Chicago", await TokenFor(RiaEmail)));

        Assert.False(json.RootElement.GetProperty("isHiringManagerMode").GetBoolean());
        var applicant = Assert.Single(json.RootElement.GetProperty("newApplicants").EnumerateArray());
        Assert.Equal("Ada Lovelace", applicant.GetProperty("candidateName").GetString());
        Assert.Equal(_ticketId, applicant.GetProperty("ticketId").GetGuid());
    }

    // ---------- jobs and board ----------

    [Fact]
    public async Task Jobs_WithoutViewKanbanBoard_Is403()
        => Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, "api/v1/recruiter/jobs", await TokenFor(NoraEmail))).StatusCode);

    [Fact]
    public async Task Jobs_ListsMyOpenJobsWithStageCounts()
    {
        using var json = await Json(await Send(HttpMethod.Get, "api/v1/recruiter/jobs", await TokenFor(RiaEmail)));

        var job = Assert.Single(json.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal("Staff Nurse", job.GetProperty("title").GetString());
        Assert.True(job.GetProperty("isOwner").GetBoolean());
        Assert.Equal(1, job.GetProperty("activeCount").GetInt32());
        Assert.Equal(3, job.GetProperty("stages").GetArrayLength());
    }

    [Fact]
    public async Task Jobs_ForAUserWhoOwnsNoJob_IsAnEmptyList()
    {
        using var json = await Json(await Send(HttpMethod.Get, "api/v1/recruiter/jobs", (await SignIn()).AccessToken));

        Assert.Equal(0, json.RootElement.GetProperty("items").GetArrayLength());
    }

    [Fact]
    public async Task Board_WithoutViewKanbanBoard_Is403()
        => Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, $"api/v1/recruiter/jobs/{_jobId}/board", await TokenFor(NoraEmail))).StatusCode);

    [Fact]
    public async Task Board_ReturnsTheDefaultStagesCards_AndAnUnknownStageIs404()
    {
        var token = await TokenFor(RiaEmail);

        using var json = await Json(await Send(HttpMethod.Get, $"api/v1/recruiter/jobs/{_jobId}/board", token));

        Assert.Equal(_appliedStageId, json.RootElement.GetProperty("selectedStageId").GetGuid());
        Assert.Equal("Ada Lovelace", Assert.Single(json.RootElement.GetProperty("cards").EnumerateArray()).GetProperty("candidateName").GetString());
        Assert.Equal(25, json.RootElement.GetProperty("pageSize").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Get, $"api/v1/recruiter/jobs/{_jobId}/board?stageId={Guid.NewGuid()}", token)).StatusCode);
    }

    // ---------- move, reject, transitions ----------

    [Fact]
    public async Task Move_WithoutMoveTicketStage_Is403_EvenWithViewKanbanBoard()
        => Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Post, $"api/v1/recruiter/tickets/{_ticketId}/move", (await SignIn()).AccessToken, new { stageId = _screenStageId })).StatusCode);

    [Fact]
    public async Task Move_MovesTheTicket_AndReturnsTheRefreshedCard()
    {
        var token = await TokenFor(RiaEmail);

        using var json = await Json(await Send(HttpMethod.Post, $"api/v1/recruiter/tickets/{_ticketId}/move", token, new { stageId = _screenStageId, note = "Strong" }));

        Assert.Equal(_screenStageId, json.RootElement.GetProperty("stageId").GetGuid());
        using var scope = Factory.Services.CreateScope();
        var tenant = scope.ServiceProvider.GetRequiredService<TenantDataContextType>();
        Assert.Equal(_screenStageId, tenant.Ticket.Single(x => x.Id == _ticketId).CurrentStageId);
    }

    [Fact]
    public async Task Move_ToAnotherPipelinesStage_Is422_AndAnUnknownTicketIs404()
    {
        var token = await TokenFor(RiaEmail);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Send(HttpMethod.Post, $"api/v1/recruiter/tickets/{_ticketId}/move", token, new { stageId = Guid.NewGuid() })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Post, $"api/v1/recruiter/tickets/{Guid.NewGuid()}/move", token, new { stageId = _screenStageId })).StatusCode);
    }

    [Fact]
    public async Task Reject_WithoutMoveTicketStage_Is403()
        => Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Post, $"api/v1/recruiter/tickets/{_ticketId}/reject", (await SignIn()).AccessToken, new { outcomeReasonId = _reasonId })).StatusCode);

    [Fact]
    public async Task Reject_MovesToRejectedWithTheReason_AndARejectWithoutOneIsRefused()
    {
        var token = await TokenFor(RiaEmail);

        var refused = await Send(HttpMethod.Post, $"api/v1/recruiter/tickets/{_ticketId}/reject", token, new { });
        Assert.True(refused.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity, refused.StatusCode.ToString());

        using var json = await Json(await Send(HttpMethod.Post, $"api/v1/recruiter/tickets/{_ticketId}/reject", token, new { outcomeReasonId = _reasonId, note = "No licence" }));

        Assert.Equal("Rejected", json.RootElement.GetProperty("stageName").GetString());
        using var scope = Factory.Services.CreateScope();
        var tenant = scope.ServiceProvider.GetRequiredService<TenantDataContextType>();
        Assert.Equal(_reasonId, tenant.TicketStageTransition.Single(x => x.TicketId == _ticketId && x.OutcomeReasonId != null).OutcomeReasonId);
    }

    [Fact]
    public async Task Transitions_WithoutMoveTicketStage_Is403_AndListsTheOtherStagesWithIt()
    {
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, $"api/v1/recruiter/tickets/{_ticketId}/transitions", (await SignIn()).AccessToken)).StatusCode);

        using var json = await Json(await Send(HttpMethod.Get, $"api/v1/recruiter/tickets/{_ticketId}/transitions", await TokenFor(RiaEmail)));

        Assert.True(json.RootElement.GetProperty("items").GetArrayLength() >= 1);
    }

    // ---------- candidates ----------

    [Fact]
    public async Task Candidates_WithoutViewCandidates_AreA403_OnEveryReadRoute()
    {
        var token = await TokenFor(NoraEmail);

        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, "api/v1/recruiter/candidates?q=ada", token)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, $"api/v1/recruiter/candidates/{_candidateId}", token)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, $"api/v1/recruiter/candidates/{_candidateId}/timeline", token)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, $"api/v1/recruiter/candidates/{_candidateId}/resume", token)).StatusCode);
    }

    [Fact]
    public async Task Search_FindsByNameEmailPhoneAndTag()
    {
        var token = (await SignIn()).AccessToken;

        foreach (var q in new[] { "lovelace", "ada@example", "5550107788", "icu" })
        {
            using var json = await Json(await Send(HttpMethod.Get, $"api/v1/recruiter/candidates?q={q}&page=1", token));
            Assert.Equal(_candidateId, Assert.Single(json.RootElement.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
            Assert.False(json.RootElement.GetProperty("hasMore").GetBoolean());
        }
    }

    [Fact]
    public async Task Search_WithoutAQuery_ListsTheNewestCandidates()
    {
        using var json = await Json(await Send(HttpMethod.Get, "api/v1/recruiter/candidates", (await SignIn()).AccessToken));

        Assert.Equal(_candidateId, Assert.Single(json.RootElement.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task Card_ReturnsHeaderApplicationsAndResumeInfo()
    {
        using var json = await Json(await Send(HttpMethod.Get, $"api/v1/recruiter/candidates/{_candidateId}", (await SignIn()).AccessToken));

        Assert.Equal("Ada Lovelace", json.RootElement.GetProperty("fullName").GetString());
        Assert.Equal("Staff Nurse", Assert.Single(json.RootElement.GetProperty("applications").EnumerateArray()).GetProperty("jobTitle").GetString());
        Assert.False(json.RootElement.GetProperty("resume").GetProperty("hasResume").GetBoolean());
    }

    [Fact]
    public async Task Card_CarriesTheCandidatesAvailability_AndTheChecklistOfTheOpenApplications()
    {
        using (var scope = Factory.Services.CreateScope())
        {
            var tenant = scope.ServiceProvider.GetRequiredService<TenantDataContextType>();
            var party = new TenantEntity.Party { CandidateEmail = "ada@example.com" };
            tenant.Party.Add(party);
            var bls = new TenantEntity.CredentialType { Name = "BLS", Category = CredentialCategoryConstants.Certification, ReminderDays = [30], SortOrder = 1 };
            tenant.CredentialType.Add(bls);
            tenant.SaveChanges();
            tenant.JobCredentialRequirement.Add(new TenantEntity.JobCredentialRequirement { JobId = _jobId, CredentialTypeId = bls.Id, IsRequired = true });
            tenant.CandidateCredential.Add(new TenantEntity.CandidateCredential
            {
                PartyId = party.Id, CredentialTypeId = bls.Id, Status = CandidateCredentialStatusConstants.Verified, DocumentId = Guid.NewGuid(), FileName = "bls.pdf", ContentType = "application/pdf", SizeBytes = 5,
            });
            tenant.CandidateAvailability.Add(new TenantEntity.CandidateAvailability
            {
                PartyId = party.Id, PreferredStates = ["TX"], Specialties = ["ICU"], Shift = CandidateShiftPreferenceConstants.Day, ConfirmedAt = DateTime.UtcNow.AddDays(-40),
            });
            tenant.SaveChanges();
        }

        using var json = await Json(await Send(HttpMethod.Get, $"api/v1/recruiter/candidates/{_candidateId}", (await SignIn()).AccessToken));

        var availability = json.RootElement.GetProperty("availability");
        Assert.True(availability.GetProperty("exists").GetBoolean());
        Assert.Equal(["TX"], availability.GetProperty("preferredStates").EnumerateArray().Select(x => x.GetString()));
        Assert.True(availability.GetProperty("isStale").GetBoolean());
        Assert.Equal(40, availability.GetProperty("daysSinceConfirmed").GetInt32());
        var entry = Assert.Single(json.RootElement.GetProperty("checklists").EnumerateArray());
        Assert.Equal(_ticketId, entry.GetProperty("ticketId").GetGuid());
        Assert.Equal(1, entry.GetProperty("checklist").GetProperty("requiredCount").GetInt32());
        Assert.Equal(1, entry.GetProperty("checklist").GetProperty("verifiedCount").GetInt32());
    }

    [Fact]
    public async Task Card_UnknownCandidate_Is404()
        => Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Get, $"api/v1/recruiter/candidates/{Guid.NewGuid()}", (await SignIn()).AccessToken)).StatusCode);

    [Fact]
    public async Task Notes_WithoutEditCandidates_Is403_AndWithItAddsTheNote_ThatTheTimelineThenShows()
    {
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Post, $"api/v1/recruiter/candidates/{_candidateId}/notes", (await SignIn()).AccessToken, new { body = "hi" })).StatusCode);
        var token = await TokenFor(RiaEmail);

        using var note = await Json(await Send(HttpMethod.Post, $"api/v1/recruiter/candidates/{_candidateId}/notes", token, new { body = "Prefers nights" }));
        using var timeline = await Json(await Send(HttpMethod.Get, $"api/v1/recruiter/candidates/{_candidateId}/timeline?page=1", token));

        Assert.Equal("Prefers nights", note.RootElement.GetProperty("body").GetString());
        Assert.Equal("Note", note.RootElement.GetProperty("kind").GetString());
        Assert.Contains(timeline.RootElement.GetProperty("items").EnumerateArray(), x => x.GetProperty("detail").GetString() == "Prefers nights");
    }

    [Fact]
    public async Task Notes_ABlankBody_Is422_OrBadRequest()
    {
        var response = await Send(HttpMethod.Post, $"api/v1/recruiter/candidates/{_candidateId}/notes", await TokenFor(RiaEmail), new { body = "  " });

        Assert.True(response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity, response.StatusCode.ToString());
    }

    [Fact]
    public async Task ContactLog_WithoutEditCandidates_Is403_AndWithItStoresKindOutcomeAndDuration()
    {
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Post, $"api/v1/recruiter/candidates/{_candidateId}/contact-log", (await SignIn()).AccessToken,
            new { kind = "Call", outcome = "Connected" })).StatusCode);
        var token = await TokenFor(RiaEmail);

        using var json = await Json(await Send(HttpMethod.Post, $"api/v1/recruiter/candidates/{_candidateId}/contact-log", token,
            new { kind = "Call", outcome = "Voicemail", durationSeconds = 45, note = "Left a message" }));

        Assert.Equal("Call", json.RootElement.GetProperty("kind").GetString());
        Assert.Equal("Voicemail", json.RootElement.GetProperty("outcome").GetString());
        Assert.Equal(45, json.RootElement.GetProperty("durationSeconds").GetInt32());
        Assert.Equal(_riaId, json.RootElement.GetProperty("authorUserId").GetGuid());
    }

    [Fact]
    public async Task ContactLog_ANoteKind_Is422_OrBadRequest()
    {
        var response = await Send(HttpMethod.Post, $"api/v1/recruiter/candidates/{_candidateId}/contact-log", await TokenFor(RiaEmail), new { kind = "Note", outcome = "Connected" });

        Assert.True(response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity, response.StatusCode.ToString());
    }

    // ---------- resume ----------

    [Fact]
    public async Task Resume_WithoutAFile_Is404()
        => Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Get, $"api/v1/recruiter/candidates/{_candidateId}/resume", (await SignIn()).AccessToken)).StatusCode);

    [Fact]
    public async Task Resume_StreamsTheFile_WithNoStoreAndNoSniffHeaders_AndAuditsTheView()
    {
        byte[] bytes = [37, 80, 68, 70, 45, 49, 46, 52]; // "%PDF-1.4"
        using (var scope = Factory.Services.CreateScope())
        {
            // The documents are stored per tenant: the scope needs the tenant the request will resolve for the same user.
            scope.ServiceProvider.GetRequiredService<IUserContextService>().TenantId = Factory.TenantId;
            var storage = scope.ServiceProvider.GetRequiredService<IResumeStorageService>();
            var key = await storage.Store(bytes, "application/pdf");
            var tenant = scope.ServiceProvider.GetRequiredService<TenantDataContextType>();
            var candidate = tenant.Candidate.Single(x => x.Id == _candidateId);
            candidate.ResumeUrl = key;
            candidate.ResumeFileName = "ada.pdf";
            tenant.SaveChanges();
        }

        var response = await Send(HttpMethod.Get, $"api/v1/recruiter/candidates/{_candidateId}/resume", (await SignIn()).AccessToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(bytes, await response.Content.ReadAsByteArrayAsync());
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString());
        Assert.Contains("nosniff", response.Headers.GetValues("X-Content-Type-Options"));
        Assert.Equal("ada.pdf", response.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
        using var verify = Factory.Services.CreateScope();
        var context = verify.ServiceProvider.GetRequiredService<TenantDataContextType>();
        Assert.Contains(context.AuditEntry.ToList(), x => x.SubjectType == AuditSubjectTypeConstants.Candidate && x.SubjectId == _candidateId && x.Action == AuditActionConstants.View);
    }

    [Fact]
    public async Task Card_ShowsWhoReferredTheApplication_AndHowFarItGot()
    {
        using (var scope = Factory.Services.CreateScope())
        {
            var tenant = scope.ServiceProvider.GetRequiredService<TenantDataContextType>();
            var party = new TenantEntity.Party { CandidateEmail = "nia@example.com" };
            tenant.Party.Add(party);
            tenant.Candidate.Add(new TenantEntity.Candidate { FirstName = "Nia", LastName = "Nurse", Email = "nia@example.com" });
            tenant.Referral.Add(new TenantEntity.Referral
            {
                ReferrerPartyId = party.Id, TicketId = _ticketId, Code = "ABCDEFGHJKLM", Status = ReferralStatusConstants.Applied, CreatedAt = DateTime.UtcNow, StatusChangedAt = DateTime.UtcNow,
            });
            tenant.SaveChanges();
        }

        using var json = await Json(await Send(HttpMethod.Get, $"api/v1/recruiter/candidates/{_candidateId}", (await SignIn()).AccessToken));

        var referral = Assert.Single(json.RootElement.GetProperty("referrals").EnumerateArray());
        Assert.Equal(_ticketId, referral.GetProperty("ticketId").GetGuid());
        Assert.Equal("Nia Nurse", referral.GetProperty("referrerName").GetString());
        Assert.Equal("Staff Nurse", referral.GetProperty("jobTitle").GetString());
        Assert.Equal("Applied", referral.GetProperty("status").GetString());
        Assert.DoesNotContain("ABCDEFGHJKLM", json.RootElement.GetRawText());
    }
}
