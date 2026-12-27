using Nullref.HireHub.Infrastructure;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Nullref.HireHub.DataStorage.Domain.Types;
using Nullref.HireHub.Services.Core.Features.UserAccount.Services;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.MobileApi.Tests;

/// <summary>
/// The recruiter app's decisions, interviews, scorecards and messaging routes (M9). Each route is checked for the 401s (no token, candidate token), the 403 of
/// a user without the permission (where the route has one) and the happy path. Users: Ria (approver, can edit candidates and submit scorecards, sits on the
/// interview and is in the conversation), Nora (no permission at all) and Hank (no permission; HiringManager of the job).
/// </summary>
public class RecruiterWorkflowEndpointTests : MobileAuthEndpointTestBase
{
    private const string RiaEmail = "ria@acme.test";
    private const string NoraEmail = "nora@acme.test";
    private const string HankEmail = "hank@acme.test";
    private const string CandidateEmailAddress = "ada@example.com";

    private Guid _riaId;
    private Guid _hankId;
    private Guid _jobId;
    private Guid _ticketId;
    private Guid _candidateId;
    private Guid _offerId;
    private Guid _openingId;
    private Guid _panelId;
    private Guid _attributeId;
    private Guid _conversationId;

    public RecruiterWorkflowEndpointTests()
    {
        using var scope = Factory.Services.CreateScope();
        var admin = scope.ServiceProvider.GetRequiredService<AdminDataContextType>();
        var tenant = scope.ServiceProvider.GetRequiredService<TenantDataContextType>();

        var full = new TenantEntity.Role
        {
            Name = "Approver", IsEditable = true,
            Permissions =
            [
                PermissionConstants.ViewCandidates, PermissionConstants.EditCandidates, PermissionConstants.ApproveOffer, PermissionConstants.ApproveOpenings,
                PermissionConstants.SubmitScorecard, PermissionConstants.ViewCompensation,
            ],
        };
        var none = new TenantEntity.Role { Name = "Nobody", IsEditable = true, Permissions = [] };
        tenant.Role.AddRange(full, none);
        _riaId = TenantUserProvisioning.CreateUser(tenant, admin, Factory.TenantId, RiaEmail, "Ria", "Recruiter", Password, [full.Id]).UserId;
        TenantUserProvisioning.CreateUser(tenant, admin, Factory.TenantId, NoraEmail, "Nora", "Nobody", Password, [none.Id]);
        _hankId = TenantUserProvisioning.CreateUser(tenant, admin, Factory.TenantId, HankEmail, "Hank", "Manager", Password, [none.Id]).UserId;

        var pipeline = new TenantEntity.Pipeline { Name = "Hiring" };
        tenant.Pipeline.Add(pipeline);
        var applied = new TenantEntity.PipelineStage { PipelineId = pipeline.Id, Name = "Applied", Ordinal = 0, Kind = StageKindConstants.Active, Milestone = StageMilestoneConstants.Applied };
        tenant.PipelineStage.Add(applied);
        var job = new TenantEntity.Job { Title = "Staff Nurse", PipelineId = pipeline.Id, RecruiterUserId = _riaId, Location = "Dallas, TX" };
        tenant.Job.Add(job);
        var candidate = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace", Email = CandidateEmailAddress };
        tenant.Candidate.Add(candidate);
        var ticket = new TenantEntity.Ticket
        {
            PortalToken = Guid.NewGuid().ToString("N"), Title = "Ada", CandidateId = candidate.Id, JobId = job.Id, CurrentStageId = applied.Id, CurrentStageEnteredAt = DateTime.UtcNow.AddDays(-1),
        };
        tenant.Ticket.Add(ticket);

        var offer = new TenantEntity.Offer
        {
            TicketId = ticket.Id, Status = OfferStatusConstants.PendingApproval, CompensationAmount = 95000m, CompensationCurrency = "USD",
            StartDate = DateTime.UtcNow.AddDays(30), SubmittedForApprovalAt = DateTime.UtcNow.AddHours(-2),
        };
        tenant.Offer.Add(offer);
        var opening = new TenantEntity.Opening { JobId = job.Id, OpeningCode = "OPN-1" };
        tenant.Opening.Add(opening);
        tenant.JobKickoff.Add(new TenantEntity.JobKickoff { JobId = job.Id, Objectives = "Fill the ICU", Qualifications = "RN" });
        tenant.JobRoleActor.Add(new TenantEntity.JobRoleActor { JobId = job.Id, UserId = _hankId, JobRole = JobRoleConstants.HiringManager });

        var scorecard = new TenantEntity.Scorecard { JobId = job.Id, Name = "Nurse" };
        tenant.Scorecard.Add(scorecard);
        var category = new TenantEntity.ScorecardCategory { ScorecardId = scorecard.Id, Name = "Skills", DisplayOrder = 0 };
        tenant.ScorecardCategory.Add(category);
        var attribute = new TenantEntity.ScorecardAttribute { ScorecardCategoryId = category.Id, Name = "Triage", DisplayOrder = 0 };
        tenant.ScorecardAttribute.Add(attribute);
        var panel = new TenantEntity.InterviewPanel
        {
            TicketId = ticket.Id, ScheduledStart = DateTime.UtcNow.AddHours(2), ScheduledEnd = DateTime.UtcNow.AddHours(3), Location = "https://meet.example.com/room",
        };
        tenant.InterviewPanel.Add(panel);
        tenant.InterviewPanelParticipant.Add(new TenantEntity.InterviewPanelParticipant { InterviewPanelId = panel.Id, UserId = _riaId });
        var kit = new TenantEntity.InterviewKit { InterviewPanelId = panel.Id };
        tenant.InterviewKit.Add(kit);
        tenant.InterviewKitFocusAttribute.Add(new TenantEntity.InterviewKitFocusAttribute { InterviewKitId = kit.Id, ScorecardAttributeId = attribute.Id });

        var candidateParty = new TenantEntity.Party { CandidateEmail = CandidateEmailAddress };
        var riaParty = new TenantEntity.Party { StaffUserId = _riaId };
        tenant.Party.AddRange(candidateParty, riaParty);
        var conversation = new TenantEntity.Conversation { TicketId = ticket.Id, Subject = "Your application", LastMessageTimestamp = DateTime.UtcNow };
        tenant.Conversation.Add(conversation);
        tenant.ConversationParticipant.AddRange(
            new TenantEntity.ConversationParticipant { ConversationId = conversation.Id, PartyId = candidateParty.Id },
            new TenantEntity.ConversationParticipant { ConversationId = conversation.Id, PartyId = riaParty.Id });
        tenant.Message.Add(new TenantEntity.Message { ConversationId = conversation.Id, SenderPartyId = candidateParty.Id, Body = "Is Tuesday fine?", SentTimestamp = DateTime.UtcNow.AddMinutes(-5) });
        conversation.LastMessagePreview = "Is Tuesday fine?";
        tenant.SaveChanges();
        admin.SaveChanges();

        _jobId = job.Id;
        _ticketId = ticket.Id;
        _candidateId = candidate.Id;
        _offerId = offer.Id;
        _openingId = opening.Id;
        _panelId = panel.Id;
        _attributeId = attribute.Id;
        _conversationId = conversation.Id;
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

    private T Query<T>(Func<TenantDataContextType, T> read)
    {
        using var scope = Factory.Services.CreateScope();
        return read(scope.ServiceProvider.GetRequiredService<TenantDataContextType>());
    }

    /// <summary>Every route of this chunk with the HTTP method and the body a valid call would carry.</summary>
    public static IEnumerable<object[]> AllRoutes()
    {
        var id = "3fa85f64-5717-4562-b3fc-2c963f66afa6";
        yield return ["GET", "api/v1/recruiter/approvals"];
        yield return ["POST", $"api/v1/recruiter/offers/{id}/approve"];
        yield return ["POST", $"api/v1/recruiter/offers/{id}/reject"];
        yield return ["POST", $"api/v1/recruiter/openings/{id}/approve"];
        yield return ["POST", $"api/v1/recruiter/openings/{id}/reject"];
        yield return ["POST", $"api/v1/recruiter/kickoffs/{id}/sign"];
        yield return ["POST", $"api/v1/recruiter/tickets/{id}/review"];
        yield return ["GET", "api/v1/recruiter/interviews"];
        yield return ["GET", $"api/v1/recruiter/scorecards/{id}"];
        yield return ["PUT", $"api/v1/recruiter/scorecards/{id}"];
        yield return ["POST", $"api/v1/recruiter/scorecards/{id}/submit"];
        yield return ["GET", "api/v1/recruiter/conversations"];
        yield return ["GET", "api/v1/recruiter/conversations/unread-count"];
        yield return ["GET", $"api/v1/recruiter/conversations/{id}"];
        yield return ["POST", "api/v1/recruiter/conversations"];
        yield return ["POST", $"api/v1/recruiter/conversations/{id}/messages"];
        yield return ["POST", $"api/v1/recruiter/conversations/{id}/read"];
    }

    /// <summary>The routes that carry a permission (the list and the interviews need none, like Today).</summary>
    public static IEnumerable<object[]> PermissionGatedRoutes() => AllRoutes().Where(x => (string)x[1] is not ("api/v1/recruiter/approvals" or "api/v1/recruiter/interviews"));

    /// <summary>A body that passes model binding, so a request is judged by its permission and not by a 400 (the framework validates the body before the filters run).</summary>
    private static object? BodyFor(string method, string url)
    {
        if (method is not ("POST" or "PUT"))
            return null;

        return url switch
        {
            _ when url.EndsWith("/reject") => new { note = "No" },
            _ when url.EndsWith("/sign") => new { role = "Recruiter" },
            _ when url.EndsWith("/review") => new { decision = "ThumbsUp" },
            _ when url.EndsWith("/messages") => new { body = "Hi" },
            _ when url.EndsWith("/conversations") => new { ticketId = Guid.NewGuid(), body = "Hi" },
            _ => new { },
        };
    }

    // ---------- authentication and permissions ----------

    [Theory]
    [MemberData(nameof(AllRoutes))]
    public async Task EveryRoute_WithoutAToken_Is401(string method, string url)
        => Assert.Equal(HttpStatusCode.Unauthorized, (await Send(new HttpMethod(method), url, null, BodyFor(method, url))).StatusCode);

    [Theory]
    [MemberData(nameof(AllRoutes))]
    public async Task EveryRoute_WithACandidateToken_Is401(string method, string url)
        => Assert.Equal(HttpStatusCode.Unauthorized, (await Send(new HttpMethod(method), url, CandidateToken(), BodyFor(method, url))).StatusCode);

    [Theory]
    [MemberData(nameof(PermissionGatedRoutes))]
    public async Task EveryPermissionGatedRoute_ForAUserWithNoPermission_Is403(string method, string url)
        => Assert.Equal(HttpStatusCode.Forbidden, (await Send(new HttpMethod(method), url, await TokenFor(NoraEmail), BodyFor(method, url))).StatusCode);

    // ---------- approvals ----------

    [Fact]
    public async Task Approvals_ListsOffersOpeningsAndKickoffs_ForTheRolesTheCallerHolds()
    {
        using var ria = await Json(await Send(HttpMethod.Get, "api/v1/recruiter/approvals", await TokenFor(RiaEmail)));
        var offer = Assert.Single(ria.RootElement.GetProperty("offers").EnumerateArray());
        Assert.Equal(_offerId, offer.GetProperty("offerId").GetGuid());
        Assert.Equal("Ada Lovelace", offer.GetProperty("candidateName").GetString());
        Assert.Equal(95000m, offer.GetProperty("compensationAmount").GetDecimal());
        Assert.Equal("Dallas, TX", offer.GetProperty("jobLocation").GetString());
        Assert.Equal(_openingId, Assert.Single(ria.RootElement.GetProperty("openings").EnumerateArray()).GetProperty("openingId").GetGuid());
        Assert.Equal(0, ria.RootElement.GetProperty("kickoffs").GetArrayLength());
        Assert.Equal(2, ria.RootElement.GetProperty("total").GetInt32());

        using var hank = await Json(await Send(HttpMethod.Get, "api/v1/recruiter/approvals", await TokenFor(HankEmail)));
        var kickoff = Assert.Single(hank.RootElement.GetProperty("kickoffs").EnumerateArray());
        Assert.Equal("HiringManager", Assert.Single(kickoff.GetProperty("rolesToSign").EnumerateArray()).GetString());
        Assert.Equal(0, hank.RootElement.GetProperty("offers").GetArrayLength());
    }

    [Fact]
    public async Task Approvals_ForAUserWithNothingToDecide_IsEmpty_NotA403()
    {
        using var nora = await Json(await Send(HttpMethod.Get, "api/v1/recruiter/approvals", await TokenFor(NoraEmail)));

        Assert.Equal(0, nora.RootElement.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task ApproveOffer_ApprovesIt_AndASecondCallIs409()
    {
        var token = await TokenFor(RiaEmail);

        using var json = await Json(await Send(HttpMethod.Post, $"api/v1/recruiter/offers/{_offerId}/approve", token, new { }));

        Assert.Equal("Approved", json.RootElement.GetProperty("status").GetString());
        Assert.Equal(OfferStatusConstants.Approved, Query(t => t.Offer.Single(x => x.Id == _offerId).Status));
        Assert.Equal(HttpStatusCode.Conflict, (await Send(HttpMethod.Post, $"api/v1/recruiter/offers/{_offerId}/approve", token, new { })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Post, $"api/v1/recruiter/offers/{Guid.NewGuid()}/approve", token, new { })).StatusCode);
    }

    [Fact]
    public async Task ApproveOffer_WithNoBodyAtAll_StillApproves()
    {
        var response = await Send(HttpMethod.Post, $"api/v1/recruiter/offers/{_offerId}/approve", await TokenFor(RiaEmail));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task RejectOffer_NeedsANote_AndStoresIt()
    {
        var token = await TokenFor(RiaEmail);

        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Post, $"api/v1/recruiter/offers/{_offerId}/reject", token, new { note = " " })).StatusCode);
        using var json = await Json(await Send(HttpMethod.Post, $"api/v1/recruiter/offers/{_offerId}/reject", token, new { note = "Over budget" }));

        Assert.Equal("Rejected", json.RootElement.GetProperty("status").GetString());
        Assert.Equal("Over budget", Query(t => t.Offer.Single(x => x.Id == _offerId).RejectionReason));
    }

    [Fact]
    public async Task Openings_CanBeApprovedOrRejectedWithANote()
    {
        var token = await TokenFor(RiaEmail);

        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Post, $"api/v1/recruiter/openings/{_openingId}/reject", token, new { })).StatusCode);
        using var json = await Json(await Send(HttpMethod.Post, $"api/v1/recruiter/openings/{_openingId}/approve", token, new { }));

        Assert.Equal("Approved", json.RootElement.GetProperty("status").GetString());
        Assert.Equal(OpeningApprovalStatusConstants.Approved, Query(t => t.Opening.Single(x => x.Id == _openingId).ApprovalStatus));
        Assert.Equal(HttpStatusCode.Conflict, (await Send(HttpMethod.Post, $"api/v1/recruiter/openings/{_openingId}/reject", token, new { note = "late" })).StatusCode);
    }

    [Fact]
    public async Task SignKickoff_ByTheHiringManager_Signs_ByAnotherRole_Is403()
    {
        using var json = await Json(await Send(HttpMethod.Post, $"api/v1/recruiter/kickoffs/{_jobId}/sign", await TokenFor(HankEmail), new { role = "HiringManager" }));

        Assert.Equal("Signed", json.RootElement.GetProperty("status").GetString());
        Assert.NotNull(Query(t => t.JobKickoff.Single(x => x.JobId == _jobId).HiringManagerApprovedAt));
        Assert.Equal(HttpStatusCode.Conflict, (await Send(HttpMethod.Post, $"api/v1/recruiter/kickoffs/{_jobId}/sign", await TokenFor(HankEmail), new { role = "HiringManager" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Post, $"api/v1/recruiter/kickoffs/{_jobId}/sign", await TokenFor(HankEmail), new { role = "Recruiter" })).StatusCode);
    }

    // ---------- thumbs up or down ----------

    [Fact]
    public async Task Review_ByTheHiringManager_WritesANote_ByAnotherUser_Is403()
    {
        using var json = await Json(await Send(HttpMethod.Post, $"api/v1/recruiter/tickets/{_ticketId}/review", await TokenFor(HankEmail), new { decision = "ThumbsUp", comment = "Great fit" }));

        Assert.Equal("Hiring manager review: thumbs up. Great fit", json.RootElement.GetProperty("body").GetString());
        Assert.Equal(1, Query(t => t.CandidateNote.Count(x => x.CandidateId == _candidateId && x.AuthorUserId == _hankId)));
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Post, $"api/v1/recruiter/tickets/{_ticketId}/review", await TokenFor(RiaEmail), new { decision = "ThumbsDown" })).StatusCode);
    }

    // ---------- interviews ----------

    [Fact]
    public async Task Interviews_ListMyScheduleWithTheJoinLinkAndScorecardState()
    {
        using var json = await Json(await Send(HttpMethod.Get, "api/v1/recruiter/interviews", await TokenFor(RiaEmail)));

        var item = Assert.Single(json.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal(_panelId, item.GetProperty("interviewPanelId").GetGuid());
        Assert.Equal("Ada Lovelace", item.GetProperty("candidateName").GetString());
        Assert.Equal("https://meet.example.com/room", item.GetProperty("joinUrl").GetString());
        Assert.Equal("NotStarted", item.GetProperty("scorecardState").GetString());
        Assert.Equal(0, json.RootElement.GetProperty("scorecardsDue").GetArrayLength());
    }

    [Fact]
    public async Task Interviews_ForAUserOnNoPanel_AreEmpty_AndAnInvertedWindowIs422()
    {
        using var nora = await Json(await Send(HttpMethod.Get, "api/v1/recruiter/interviews", await TokenFor(NoraEmail)));
        Assert.Equal(0, nora.RootElement.GetProperty("items").GetArrayLength());

        var from = Uri.EscapeDataString(DateTime.UtcNow.AddDays(2).ToString("O"));
        var to = Uri.EscapeDataString(DateTime.UtcNow.AddDays(1).ToString("O"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Send(HttpMethod.Get, $"api/v1/recruiter/interviews?from={from}&to={to}", await TokenFor(RiaEmail))).StatusCode);
    }

    // ---------- scorecards ----------

    [Fact]
    public async Task Scorecard_FormDraftAndSubmit_WorkEndToEnd()
    {
        var token = await TokenFor(RiaEmail);

        using var form = await Json(await Send(HttpMethod.Get, $"api/v1/recruiter/scorecards/{_panelId}", token));
        Assert.Equal("Triage", form.RootElement.GetProperty("categories")[0].GetProperty("attributes")[0].GetProperty("name").GetString());
        Assert.True(form.RootElement.GetProperty("categories")[0].GetProperty("attributes")[0].GetProperty("isFocus").GetBoolean());
        Assert.Equal(JsonValueKind.Null, form.RootElement.GetProperty("submission").ValueKind);

        var draft = new { overallRecommendation = "Yes", generalNotes = "Solid", ratings = new[] { new { scorecardAttributeId = _attributeId, rating = "StrongYes" } }, answers = Array.Empty<object>() };
        using var saved = await Json(await Send(HttpMethod.Put, $"api/v1/recruiter/scorecards/{_panelId}", token, draft));
        Assert.Equal("Draft", saved.RootElement.GetProperty("status").GetString());

        using var submitted = await Json(await Send(HttpMethod.Post, $"api/v1/recruiter/scorecards/{_panelId}/submit", token, new { }));
        Assert.Equal("Submitted", submitted.RootElement.GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await Send(HttpMethod.Put, $"api/v1/recruiter/scorecards/{_panelId}", token, draft)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(HttpMethod.Post, $"api/v1/recruiter/scorecards/{_panelId}/submit", token, new { })).StatusCode);
    }

    [Fact]
    public async Task Scorecard_ForAnInterviewIAmNotOn_Is403_AndAnUnknownOneIs404_AndSubmittingWithoutADraftIs404()
    {
        // Hank may submit scorecards in no case here (no permission), so grant one by making Nora-like checks through Ria on another panel.
        var otherPanel = SeedPanelWithoutRia();
        var token = await TokenFor(RiaEmail);

        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, $"api/v1/recruiter/scorecards/{otherPanel}", token)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Get, $"api/v1/recruiter/scorecards/{Guid.NewGuid()}", token)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Post, $"api/v1/recruiter/scorecards/{_panelId}/submit", token, new { })).StatusCode);
    }

    private Guid SeedPanelWithoutRia()
    {
        using var scope = Factory.Services.CreateScope();
        var tenant = scope.ServiceProvider.GetRequiredService<TenantDataContextType>();
        var panel = new TenantEntity.InterviewPanel { TicketId = _ticketId, ScheduledStart = DateTime.UtcNow.AddDays(1), ScheduledEnd = DateTime.UtcNow.AddDays(1).AddHours(1) };
        tenant.InterviewPanel.Add(panel);
        tenant.InterviewPanelParticipant.Add(new TenantEntity.InterviewPanelParticipant { InterviewPanelId = panel.Id, UserId = _hankId });
        tenant.InterviewKit.Add(new TenantEntity.InterviewKit { InterviewPanelId = panel.Id });
        tenant.SaveChanges();
        return panel.Id;
    }

    // ---------- messages ----------

    [Fact]
    public async Task Conversations_ListWithUnread_ThreadReplyAndMarkRead()
    {
        var token = await TokenFor(RiaEmail);

        using var list = await Json(await Send(HttpMethod.Get, "api/v1/recruiter/conversations", token));
        var row = Assert.Single(list.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal(_conversationId, row.GetProperty("conversationId").GetGuid());
        Assert.Equal(1, row.GetProperty("unreadCount").GetInt32());
        Assert.Equal("Is Tuesday fine?", row.GetProperty("lastMessagePreview").GetString());

        using var unread = await Json(await Send(HttpMethod.Get, "api/v1/recruiter/conversations/unread-count", token));
        Assert.Equal(1, unread.RootElement.GetProperty("count").GetInt32());

        using var thread = await Json(await Send(HttpMethod.Get, $"api/v1/recruiter/conversations/{_conversationId}", token));
        Assert.Equal("Is Tuesday fine?", Assert.Single(thread.RootElement.GetProperty("messages").EnumerateArray()).GetProperty("body").GetString());

        using var reply = await Json(await Send(HttpMethod.Post, $"api/v1/recruiter/conversations/{_conversationId}/messages", token, new { body = "Tuesday works." }), HttpStatusCode.Created);
        Assert.True(reply.RootElement.GetProperty("isMine").GetBoolean());

        using var read = await Json(await Send(HttpMethod.Post, $"api/v1/recruiter/conversations/{_conversationId}/read", token, new { }));
        Assert.Equal(_conversationId, read.RootElement.GetProperty("conversationId").GetGuid());
        using var after = await Json(await Send(HttpMethod.Get, "api/v1/recruiter/conversations/unread-count", token));
        Assert.Equal(0, after.RootElement.GetProperty("count").GetInt32());
    }

    [Fact]
    public async Task Conversations_AnEmptyReplyIs400_AndAnUnknownConversationIs404()
    {
        var token = await TokenFor(RiaEmail);

        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Post, $"api/v1/recruiter/conversations/{_conversationId}/messages", token, new { body = "" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Get, $"api/v1/recruiter/conversations/{Guid.NewGuid()}", token)).StatusCode);
    }

    [Fact]
    public async Task Conversations_StartingOneForATicket_PostsIntoTheExistingThread()
    {
        var token = await TokenFor(RiaEmail);

        using var json = await Json(await Send(HttpMethod.Post, "api/v1/recruiter/conversations", token, new { ticketId = _ticketId, body = "Hello again" }), HttpStatusCode.Created);

        Assert.Equal(_conversationId, json.RootElement.GetProperty("conversationId").GetGuid());
        Assert.Equal(2, json.RootElement.GetProperty("messages").GetArrayLength());
    }
}
