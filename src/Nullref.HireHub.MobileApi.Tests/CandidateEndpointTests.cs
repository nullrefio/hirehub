using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Nullref.HireHub.DataStorage.Domain.Types;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.MobileApi.Tests;

/// <summary>
/// The candidate app's routes (M10): home, applications, slot offers, offers, messages, profile and data deletion. Each route is checked for the 401s (no token, staff
/// token), the ownership 404 (somebody else's application, offer or conversation) and the happy path. Ada is the signed-in candidate; Bea is another candidate of the same
/// agency; Cleo has the same email as Ada in another tenant's token.
/// </summary>
public class CandidateEndpointTests : MobileAuthEndpointTestBase
{
    private const string AdaEmail = "ada@example.com";
    private const string BeaEmail = "bea@example.com";

    private Guid _adaTicket;
    private Guid _beaTicket;
    private Guid _adaJob;
    private Guid _slotOfferId;
    private List<Guid> _slotOptionIds = [];
    private string _slotToken = string.Empty;
    private Guid _beaSlotOfferId;
    private List<Guid> _beaOptionIds = [];
    private Guid _offerId;
    private Guid _beaOfferId;
    private Guid _declineReasonId;
    private Guid _internalStageId;

    public CandidateEndpointTests()
    {
        using var scope = Factory.Services.CreateScope();
        var tenant = scope.ServiceProvider.GetRequiredService<TenantDataContextType>();

        tenant.Company.Add(new TenantEntity.Company { Name = "Acme Staffing", LogoUrl = "https://cdn.example.com/logo.png", PrimaryColorHex = "#112233" });
        var pipeline = new TenantEntity.Pipeline { Name = "Hiring" };
        tenant.Pipeline.Add(pipeline);
        var applied = new TenantEntity.PipelineStage { PipelineId = pipeline.Id, Name = "Applied", CandidateFacingName = "Application received", Ordinal = 0, Kind = StageKindConstants.Active, Milestone = StageMilestoneConstants.Applied };
        var internalStage = new TenantEntity.PipelineStage { PipelineId = pipeline.Id, Name = "Secret internal screen", Ordinal = 1, Kind = StageKindConstants.Active, Milestone = StageMilestoneConstants.Applied };
        tenant.PipelineStage.AddRange(applied, internalStage);
        var job = new TenantEntity.Job { Title = "Staff Nurse", PipelineId = pipeline.Id, RecruiterUserId = UserId, Location = "Dallas, TX", Facility = "St Mary" };
        tenant.Job.Add(job);
        var ada = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace", Email = AdaEmail, Phone = "2145550100" };
        var bea = new TenantEntity.Candidate { FirstName = "Bea", LastName = "Beta", Email = BeaEmail };
        tenant.Candidate.AddRange(ada, bea);
        var adaTicket = new TenantEntity.Ticket { PortalToken = Guid.NewGuid().ToString("N"), Title = "Ada", CandidateId = ada.Id, JobId = job.Id, CurrentStageId = applied.Id, CurrentStageEnteredAt = DateTime.UtcNow.AddDays(-2) };
        var beaTicket = new TenantEntity.Ticket { PortalToken = Guid.NewGuid().ToString("N"), Title = "Bea", CandidateId = bea.Id, JobId = job.Id, CurrentStageId = applied.Id, CurrentStageEnteredAt = DateTime.UtcNow.AddDays(-2) };
        tenant.Ticket.AddRange(adaTicket, beaTicket);
        tenant.TicketStageTransition.AddRange(
            new TenantEntity.TicketStageTransition { TicketId = adaTicket.Id, ToStageId = applied.Id, OccurredAt = DateTime.UtcNow.AddDays(-3) },
            new TenantEntity.TicketStageTransition { TicketId = adaTicket.Id, FromStageId = applied.Id, ToStageId = internalStage.Id, OccurredAt = DateTime.UtcNow.AddDays(-2), Note = "NOTE-ONLY-STAFF-SEE" });

        tenant.JobRoleActor.Add(new TenantEntity.JobRoleActor { JobId = job.Id, UserId = UserId, JobRole = JobRoleConstants.Interviewer });
        var slot = NewSlotOffer(adaTicket.Id);
        var beaSlot = NewSlotOffer(beaTicket.Id);
        tenant.InterviewSlotOffer.AddRange(slot, beaSlot);

        var reason = new TenantEntity.OfferDeclineReason { Name = "Salary" };
        tenant.OfferDeclineReason.Add(reason);
        var offer = NewOffer(adaTicket.Id, "ada-offer-token");
        var beaOffer = NewOffer(beaTicket.Id, "bea-offer-token");
        tenant.Offer.AddRange(offer, beaOffer);
        tenant.SaveChanges();

        _adaTicket = adaTicket.Id;
        _beaTicket = beaTicket.Id;
        _adaJob = job.Id;
        _slotOfferId = slot.Id;
        _slotToken = slot.Token;
        _slotOptionIds = slot.Options.OrderBy(x => x.Start).Select(x => x.Id).ToList();
        _beaSlotOfferId = beaSlot.Id;
        _beaOptionIds = beaSlot.Options.OrderBy(x => x.Start).Select(x => x.Id).ToList();
        _offerId = offer.Id;
        _beaOfferId = beaOffer.Id;
        _declineReasonId = reason.Id;
        _internalStageId = internalStage.Id;
    }

    private TenantEntity.InterviewSlotOffer NewSlotOffer(Guid ticketId)
    {
        var offer = new TenantEntity.InterviewSlotOffer
        {
            TicketId = ticketId, Token = Guid.NewGuid().ToString("N"), ExpiresAt = DateTime.UtcNow.AddDays(3), CreatedByUserId = UserId, ParticipantUserIds = [UserId],
        };
        offer.Options.Add(new TenantEntity.InterviewSlotOption { Start = DateTime.UtcNow.AddDays(2), End = DateTime.UtcNow.AddDays(2).AddMinutes(30) });
        offer.Options.Add(new TenantEntity.InterviewSlotOption { Start = DateTime.UtcNow.AddDays(2).AddHours(1), End = DateTime.UtcNow.AddDays(2).AddHours(1).AddMinutes(30) });
        return offer;
    }

    private static TenantEntity.Offer NewOffer(Guid ticketId, string token) => new()
    {
        TicketId = ticketId, Status = OfferStatusConstants.Extended, CompensationAmount = 95000m, CompensationCurrency = "USD", StartDate = DateTime.UtcNow.AddDays(30),
        RenderedSubject = "Your offer", RenderedBody = "Welcome aboard", Token = token, ExtendedAt = DateTime.UtcNow.AddDays(-1), RejectionReason = "STAFF-ONLY-REASON",
    };

    private string Ada => CandidateToken(AdaEmail);

    private T Query<T>(Func<TenantDataContextType, T> read)
    {
        using var scope = Factory.Services.CreateScope();
        return read(scope.ServiceProvider.GetRequiredService<TenantDataContextType>());
    }

    private static async Task<JsonDocument> Json(HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(expected == response.StatusCode, $"Expected {expected} but got {response.StatusCode}: {text}");
        return JsonDocument.Parse(text);
    }

    private Task<HttpResponseMessage> Get(string url, string? token) => Send(HttpMethod.Get, url, token);

    /// <summary>Every route of this chunk with the HTTP method and a body a valid call would carry.</summary>
    public static IEnumerable<object[]> AllRoutes()
    {
        var id = "3fa85f64-5717-4562-b3fc-2c963f66afa6";
        yield return ["GET", "api/v1/candidate/home"];
        yield return ["GET", "api/v1/candidate/applications"];
        yield return ["GET", $"api/v1/candidate/applications/{id}"];
        yield return ["GET", $"api/v1/candidate/interviews/slot-offers/{id}"];
        yield return ["POST", $"api/v1/candidate/interviews/slot-offers/{id}/select"];
        yield return ["GET", $"api/v1/candidate/offers/{id}"];
        yield return ["POST", $"api/v1/candidate/offers/{id}/accept"];
        yield return ["POST", $"api/v1/candidate/offers/{id}/decline"];
        yield return ["GET", "api/v1/candidate/messages/conversations"];
        yield return ["GET", $"api/v1/candidate/messages/conversations/{id}"];
        yield return ["POST", "api/v1/candidate/messages/conversations"];
        yield return ["POST", $"api/v1/candidate/messages/conversations/{id}/messages"];
        yield return ["PUT", $"api/v1/candidate/messages/conversations/{id}/read"];
        yield return ["PUT", $"api/v1/candidate/messages/conversations/{id}/archive"];
        yield return ["DELETE", $"api/v1/candidate/messages/messages/{id}"];
        yield return ["GET", "api/v1/candidate/messages/unread-count"];
        yield return ["GET", "api/v1/candidate/profile"];
        yield return ["PUT", "api/v1/candidate/profile/phone"];
        yield return ["PUT", "api/v1/candidate/profile/home-location"];
        yield return ["POST", "api/v1/candidate/data-deletion-request"];
        yield return ["GET", "api/v1/candidate/sessions"];
    }

    private static object? BodyFor(string method, string url)
    {
        if (method is not ("POST" or "PUT"))
            return null;

        return url switch
        {
            _ when url.EndsWith("/select") => new { interviewSlotOptionId = Guid.NewGuid() },
            _ when url.EndsWith("/accept") => new { signedByName = "Ada Lovelace" },
            _ when url.EndsWith("/phone") => new { phone = "2145550111" },
            _ when url.EndsWith("/messages") => new { body = "Hi" },
            _ when url.EndsWith("/conversations") => new { ticketId = Guid.NewGuid(), body = "Hi" },
            _ => new { },
        };
    }

    // ---------- authentication ----------

    [Theory]
    [MemberData(nameof(AllRoutes))]
    public async Task EveryRoute_WithoutAToken_Is401(string method, string url)
        => Assert.Equal(HttpStatusCode.Unauthorized, (await Send(new HttpMethod(method), url, null, BodyFor(method, url))).StatusCode);

    [Theory]
    [MemberData(nameof(AllRoutes))]
    public async Task EveryRoute_WithAStaffToken_Is401(string method, string url)
    {
        var staff = (await SignIn()).AccessToken;

        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(new HttpMethod(method), url, staff, BodyFor(method, url))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(new HttpMethod(method), url, WebStaffToken(), BodyFor(method, url))).StatusCode);
    }

    // ---------- home and applications ----------

    [Fact]
    public async Task Home_ShowsTheAgencyNeedsAttentionAndTheLiveApplications_ForTheSignedInCandidateOnly()
    {
        using var json = await Json(await Get("api/v1/candidate/home", Ada));

        var root = json.RootElement;
        Assert.Equal("Ada", root.GetProperty("firstName").GetString());
        Assert.Equal("Acme Staffing", root.GetProperty("companyName").GetString());
        Assert.Equal(Slug, root.GetProperty("tenantSlug").GetString());
        var attention = root.GetProperty("needsAttention").EnumerateArray().ToList();
        Assert.Equal(["ScheduleInterview", "RespondToOffer"], attention.Select(x => x.GetProperty("kind").GetString()).ToArray());
        Assert.Equal(_slotOfferId, attention[0].GetProperty("referenceId").GetGuid());
        Assert.Equal(_offerId, attention[1].GetProperty("referenceId").GetGuid());
        var application = Assert.Single(root.GetProperty("activeApplications").EnumerateArray());
        Assert.Equal(_adaTicket, application.GetProperty("id").GetGuid());
        Assert.Equal("Application received", application.GetProperty("stageLabel").GetString());
        var text = root.GetRawText();
        Assert.DoesNotContain(_slotToken, text);
        Assert.DoesNotContain("ada-offer-token", text);
        Assert.DoesNotContain("Bea", text);
    }

    [Fact]
    public async Task Home_ForACandidateWithNoRecordInTheAgency_Is404()
        => Assert.Equal(HttpStatusCode.NotFound, (await Get("api/v1/candidate/home", CandidateToken("nobody@example.com"))).StatusCode);

    [Fact]
    public async Task Applications_ListsOnlyMine()
    {
        using var json = await Json(await Get("api/v1/candidate/applications", Ada));

        var item = Assert.Single(json.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal(_adaTicket, item.GetProperty("id").GetGuid());
        Assert.Equal("Staff Nurse", item.GetProperty("jobTitle").GetString());
        Assert.Equal("St Mary", item.GetProperty("facility").GetString());
        Assert.Equal(2, item.GetProperty("pendingActions").GetArrayLength());
    }

    [Fact]
    public async Task ApplicationDetail_ShowsTheCandidateFacingTimeline_AndNeverInternalStagesOrNotes()
    {
        var response = await Get($"api/v1/candidate/applications/{_adaTicket}", Ada);
        var text = await response.Content.ReadAsStringAsync();
        using var json = JsonDocument.Parse(text);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var timeline = json.RootElement.GetProperty("timeline").EnumerateArray().ToList();
        Assert.Equal("Application received", Assert.Single(timeline).GetProperty("label").GetString());
        Assert.Equal("Staff Nurse", json.RootElement.GetProperty("job").GetProperty("title").GetString());
        Assert.DoesNotContain("Secret internal screen", text);
        Assert.DoesNotContain("NOTE-ONLY-STAFF-SEE", text);
        Assert.DoesNotContain(UserId.ToString(), text);
        Assert.NotEqual(Guid.Empty, _internalStageId);
    }

    [Fact]
    public async Task ApplicationDetail_SomebodyElsesOrUnknown_Is404()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await Get($"api/v1/candidate/applications/{_beaTicket}", Ada)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Get($"api/v1/candidate/applications/{Guid.NewGuid()}", Ada)).StatusCode);
    }

    // ---------- interview slot offers ----------

    [Fact]
    public async Task SlotOffer_ReadAndSelect_BooksTheInterview_AndASecondPickIs409()
    {
        using var read = await Json(await Get($"api/v1/candidate/interviews/slot-offers/{_slotOfferId}", Ada));
        Assert.Equal("Open", read.RootElement.GetProperty("status").GetString());
        Assert.Equal(2, read.RootElement.GetProperty("options").GetArrayLength());

        using var picked = await Json(await Send(HttpMethod.Post, $"api/v1/candidate/interviews/slot-offers/{_slotOfferId}/select", Ada, new { interviewSlotOptionId = _slotOptionIds[1] }));
        Assert.True(picked.RootElement.TryGetProperty("scheduledStart", out _));
        Assert.Equal(InterviewSlotOfferStatusConstants.Fulfilled, Query(t => t.InterviewSlotOffer.Single(x => x.Id == _slotOfferId).Status));
        Assert.Equal(_adaTicket, Query(t => t.InterviewPanel.Single(x => x.InterviewSlotOfferId == _slotOfferId).TicketId));
        Assert.Contains(Query(t => t.Notification.ToList()), x => x.Type == NotificationTypeConstants.CandidateActionDone && x.DataJson["action"] == "SlotSelected");

        Assert.Equal(HttpStatusCode.Conflict, (await Send(HttpMethod.Post, $"api/v1/candidate/interviews/slot-offers/{_slotOfferId}/select", Ada, new { interviewSlotOptionId = _slotOptionIds[0] })).StatusCode);
    }

    [Fact]
    public async Task SlotOffer_SomebodyElsesOffer_Is404_ForReadAndSelect_AndNothingChanges()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await Get($"api/v1/candidate/interviews/slot-offers/{_beaSlotOfferId}", Ada)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Post, $"api/v1/candidate/interviews/slot-offers/{_beaSlotOfferId}/select", Ada, new { interviewSlotOptionId = _beaOptionIds[0] })).StatusCode);

        Assert.Equal(InterviewSlotOfferStatusConstants.Open, Query(t => t.InterviewSlotOffer.Single(x => x.Id == _beaSlotOfferId).Status));
        Assert.Equal(0, Query(t => t.InterviewPanel.Count()));
    }

    [Fact]
    public async Task SlotOffer_AnOptionOfAnotherOffer_Is422_AndTheOfferStaysOpen()
    {
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Send(HttpMethod.Post, $"api/v1/candidate/interviews/slot-offers/{_slotOfferId}/select", Ada, new { interviewSlotOptionId = _beaOptionIds[0] })).StatusCode);
        Assert.Equal(InterviewSlotOfferStatusConstants.Open, Query(t => t.InterviewSlotOffer.Single(x => x.Id == _slotOfferId).Status));
    }

    // ---------- offers ----------

    [Fact]
    public async Task Offer_ReadShowsTheLetterAndTerms_NeverInternalFieldsOrTheToken()
    {
        var response = await Get($"api/v1/candidate/offers/{_offerId}", Ada);
        var text = await response.Content.ReadAsStringAsync();
        using var json = JsonDocument.Parse(text);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Extended", json.RootElement.GetProperty("status").GetString());
        Assert.Equal("Your offer", json.RootElement.GetProperty("renderedSubject").GetString());
        Assert.Equal(95000m, json.RootElement.GetProperty("compensationAmount").GetDecimal());
        Assert.Equal(_declineReasonId, Assert.Single(json.RootElement.GetProperty("declineReasons").EnumerateArray()).GetProperty("id").GetGuid());
        Assert.DoesNotContain("STAFF-ONLY-REASON", text);
        Assert.DoesNotContain("ada-offer-token", text);
    }

    [Fact]
    public async Task Offer_Accept_SignsWithTheTypedName_NotifiesTheRecruiter_AndASecondAnswerIs409()
    {
        using var json = await Json(await Send(HttpMethod.Post, $"api/v1/candidate/offers/{_offerId}/accept", Ada, new { signedByName = "Ada Lovelace" }));

        Assert.Equal("Accepted", json.RootElement.GetProperty("status").GetString());
        Assert.Equal("Ada Lovelace", json.RootElement.GetProperty("signedByName").GetString());
        Assert.NotEqual(JsonValueKind.Null, json.RootElement.GetProperty("signedAt").ValueKind);
        var stored = Query(t => t.Offer.Single(x => x.Id == _offerId));
        Assert.Equal(OfferStatusConstants.Accepted, stored.Status);
        Assert.Equal("Ada Lovelace", stored.SignedByName);
        Assert.Contains(Query(t => t.Notification.ToList()), x => x.Type == NotificationTypeConstants.CandidateActionDone && x.DataJson["action"] == "OfferAccepted");
        Assert.Equal(HttpStatusCode.Conflict, (await Send(HttpMethod.Post, $"api/v1/candidate/offers/{_offerId}/accept", Ada, new { signedByName = "Ada Lovelace" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(HttpMethod.Post, $"api/v1/candidate/offers/{_offerId}/decline", Ada, new { })).StatusCode);
    }

    [Fact]
    public async Task Offer_AcceptWithoutAName_Is400_AndChangesNothing()
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Post, $"api/v1/candidate/offers/{_offerId}/accept", Ada, new { signedByName = " " })).StatusCode);

        Assert.Equal(OfferStatusConstants.Extended, Query(t => t.Offer.Single(x => x.Id == _offerId).Status));
    }

    [Fact]
    public async Task Offer_Decline_WithAndWithoutAReason()
    {
        using var declined = await Json(await Send(HttpMethod.Post, $"api/v1/candidate/offers/{_offerId}/decline", Ada, new { offerDeclineReasonId = _declineReasonId }));
        Assert.Equal("Declined", declined.RootElement.GetProperty("status").GetString());
        Assert.Equal(_declineReasonId, Query(t => t.Offer.Single(x => x.Id == _offerId).OfferDeclineReasonId));
        Assert.Contains(Query(t => t.Notification.ToList()), x => x.DataJson.GetValueOrDefault("action") == "OfferDeclined");

        var bea = CandidateToken(BeaEmail);
        var noBody = await Send(HttpMethod.Post, $"api/v1/candidate/offers/{_beaOfferId}/decline", bea);
        Assert.Equal(HttpStatusCode.OK, noBody.StatusCode);
        Assert.Equal(OfferStatusConstants.Declined, Query(t => t.Offer.Single(x => x.Id == _beaOfferId).Status));
    }

    [Fact]
    public async Task Offer_Decline_WithAnUnknownReason_Is4xx_AndChangesNothing()
    {
        var response = await Send(HttpMethod.Post, $"api/v1/candidate/offers/{_offerId}/decline", Ada, new { offerDeclineReasonId = Guid.NewGuid() });

        Assert.True((int)response.StatusCode is 400 or 422, response.StatusCode.ToString());
        Assert.Equal(OfferStatusConstants.Extended, Query(t => t.Offer.Single(x => x.Id == _offerId).Status));
    }

    [Fact]
    public async Task Offer_SomebodyElsesOffer_Is404_ForReadAcceptAndDecline_AndNothingChanges()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await Get($"api/v1/candidate/offers/{_beaOfferId}", Ada)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Post, $"api/v1/candidate/offers/{_beaOfferId}/accept", Ada, new { signedByName = "Ada Lovelace" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Post, $"api/v1/candidate/offers/{_beaOfferId}/decline", Ada, new { })).StatusCode);

        Assert.Equal(OfferStatusConstants.Extended, Query(t => t.Offer.Single(x => x.Id == _beaOfferId).Status));
    }

    [Theory]
    [InlineData(OfferStatusConstants.Draft)]
    [InlineData(OfferStatusConstants.PendingApproval)]
    [InlineData(OfferStatusConstants.Rescinded)]
    public async Task Offer_NotExtendedToMe_Is404(OfferStatusConstants status)
    {
        using (var scope = Factory.Services.CreateScope())
        {
            var tenant = scope.ServiceProvider.GetRequiredService<TenantDataContextType>();
            tenant.Offer.Single(x => x.Id == _offerId).Status = status;
            tenant.SaveChanges();
        }

        Assert.Equal(HttpStatusCode.NotFound, (await Get($"api/v1/candidate/offers/{_offerId}", Ada)).StatusCode);
    }

    // ---------- messages ----------

    [Fact]
    public async Task Messages_StartAConversationOnMyApplication_ReadItPostMarkReadArchiveAndDelete()
    {
        using var created = await Json(await Send(HttpMethod.Post, "api/v1/candidate/messages/conversations", Ada, new { ticketId = _adaTicket, body = "Is Tuesday fine?" }), HttpStatusCode.Created);
        var conversationId = created.RootElement.GetProperty("conversationId").GetGuid();

        using var list = await Json(await Get("api/v1/candidate/messages/conversations", Ada));
        Assert.Equal(conversationId, Assert.Single(list.RootElement.GetProperty("items").EnumerateArray()).GetProperty("conversationId").GetGuid());

        using var posted = await Json(await Send(HttpMethod.Post, $"api/v1/candidate/messages/conversations/{conversationId}/messages", Ada, new { body = "Thanks" }), HttpStatusCode.Created);
        var messageId = posted.RootElement.GetProperty("messageId").GetGuid();

        using var one = await Json(await Get($"api/v1/candidate/messages/conversations/{conversationId}", Ada));
        Assert.Equal(2, one.RootElement.GetProperty("messages").GetArrayLength());
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Put, $"api/v1/candidate/messages/conversations/{conversationId}/read", Ada)).StatusCode);
        using var unread = await Json(await Get("api/v1/candidate/messages/unread-count", Ada));
        Assert.Equal(0, unread.RootElement.GetProperty("count").GetInt32());
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Put, $"api/v1/candidate/messages/conversations/{conversationId}/archive?isArchived=true", Ada)).StatusCode);
        using var archivedList = await Json(await Get("api/v1/candidate/messages/conversations", Ada));
        Assert.Empty(archivedList.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal(HttpStatusCode.NoContent, (await Send(HttpMethod.Delete, $"api/v1/candidate/messages/messages/{messageId}", Ada)).StatusCode);

        // The recruiter heard about the candidate's message.
        Assert.Contains(Query(t => t.Notification.ToList()), x => x.Type == NotificationTypeConstants.CandidateMessage);
    }

    [Fact]
    public async Task Messages_AboutSomebodyElsesApplication_Is404_AndSomebodyElsesConversationIsNotVisible()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Post, "api/v1/candidate/messages/conversations", Ada, new { ticketId = _beaTicket, body = "Hi" })).StatusCode);

        using var bea = await Json(await Send(HttpMethod.Post, "api/v1/candidate/messages/conversations", CandidateToken(BeaEmail), new { ticketId = _beaTicket, body = "Bea here" }), HttpStatusCode.Created);
        var beaConversation = bea.RootElement.GetProperty("conversationId").GetGuid();

        Assert.True((int)(await Get($"api/v1/candidate/messages/conversations/{beaConversation}", Ada)).StatusCode is 403 or 404);
        Assert.True((int)(await Send(HttpMethod.Post, $"api/v1/candidate/messages/conversations/{beaConversation}/messages", Ada, new { body = "intrude" })).StatusCode is 403 or 404);
        using var list = await Json(await Get("api/v1/candidate/messages/conversations", Ada));
        Assert.Empty(list.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal(1, Query(t => t.Message.Count()));
    }

    // ---------- profile ----------

    [Fact]
    public async Task Profile_ReadAndChangeThePhone_OnlyMine()
    {
        using var read = await Json(await Get("api/v1/candidate/profile", Ada));
        Assert.Equal("Ada", read.RootElement.GetProperty("firstName").GetString());
        Assert.Equal(AdaEmail, read.RootElement.GetProperty("email").GetString());
        Assert.Equal("2145550100", read.RootElement.GetProperty("phone").GetString());

        using var changed = await Json(await Send(HttpMethod.Put, "api/v1/candidate/profile/phone", Ada, new { phone = "+1 (214) 555-0111" }));
        Assert.Equal("+1 (214) 555-0111", changed.RootElement.GetProperty("phone").GetString());
        Assert.Equal("+1 (214) 555-0111", Query(t => t.Candidate.Single(x => x.Email == AdaEmail).Phone));
        Assert.Null(Query(t => t.Candidate.Single(x => x.Email == BeaEmail).Phone));
    }

    [Fact]
    public async Task Profile_ChangeTheHomeLocation_OnlyMine_NoStreetAddress()
    {
        using var before = await Json(await Get("api/v1/candidate/profile", Ada));
        Assert.Equal(JsonValueKind.Null, before.RootElement.GetProperty("homePostalCode").ValueKind);

        using var changed = await Json(await Send(HttpMethod.Put, "api/v1/candidate/profile/home-location", Ada, new { homeCity = " Gresham ", homeState = "or", homePostalCode = "97030" }));
        Assert.Equal("Gresham", changed.RootElement.GetProperty("homeCity").GetString());
        Assert.Equal("OR", changed.RootElement.GetProperty("homeState").GetString());
        Assert.Equal("97030", changed.RootElement.GetProperty("homePostalCode").GetString());
        Assert.DoesNotContain("atitude", changed.RootElement.GetRawText());

        var ada = Query(t => t.Candidate.Single(x => x.Email == AdaEmail));
        Assert.Equal("97030", ada.HomePostalCode);
        Assert.NotNull(ada.HomeLatitude);
        Assert.Null(Query(t => t.Candidate.Single(x => x.Email == BeaEmail).HomePostalCode));

        using var read = await Json(await Get("api/v1/candidate/profile", Ada));
        Assert.Equal("Gresham", read.RootElement.GetProperty("homeCity").GetString());
    }

    [Theory]
    [InlineData("1234", "OR")]
    [InlineData("97030", "ZZ")]
    public async Task Profile_ABadZipOrState_IsRejected_AndChangesNothing(string zip, string state)
    {
        var response = await Send(HttpMethod.Put, "api/v1/candidate/profile/home-location", Ada, new { homeState = state, homePostalCode = zip });

        Assert.True((int)response.StatusCode is 400 or 422, response.StatusCode.ToString());
        Assert.Null(Query(t => t.Candidate.Single(x => x.Email == AdaEmail).HomePostalCode));
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("123")]
    public async Task Profile_APhoneThatIsNotAPhone_IsRejected_AndChangesNothing(string phone)
    {
        var response = await Send(HttpMethod.Put, "api/v1/candidate/profile/phone", Ada, new { phone });

        Assert.True((int)response.StatusCode is 400 or 422, response.StatusCode.ToString());
        Assert.Equal("2145550100", Query(t => t.Candidate.Single(x => x.Email == AdaEmail).Phone));
    }

    [Fact]
    public async Task DataDeletionRequest_CreatesAPendingRequestForStaff_AndAskingAgainReturnsTheSame()
    {
        using var first = await Json(await Send(HttpMethod.Post, "api/v1/candidate/data-deletion-request", Ada, new { reason = "Moving on" }));
        using var again = await Json(await Send(HttpMethod.Post, "api/v1/candidate/data-deletion-request", Ada));

        Assert.Equal("Pending", first.RootElement.GetProperty("status").GetString());
        Assert.Equal(first.RootElement.GetProperty("id").GetGuid(), again.RootElement.GetProperty("id").GetGuid());
        var row = Query(t => t.CandidateDataDeletionRequest.Single());
        Assert.Equal(AdaEmail, row.EmailNormalized);
        Assert.Equal("Moving on", row.Reason);
    }

    [Fact]
    public async Task DataDeletionRequest_ForACandidateWithNoRecord_Is404_AndCreatesNothing()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Post, "api/v1/candidate/data-deletion-request", CandidateToken("nobody@example.com"))).StatusCode);

        Assert.Equal(0, Query(t => t.CandidateDataDeletionRequest.Count()));
    }

    // ---------- sessions (M3) ----------

    [Fact]
    public async Task Sessions_StillWorkForACandidateToken()
    {
        using var json = await Json(await Get("api/v1/candidate/sessions", Ada));

        Assert.True(json.RootElement.TryGetProperty("items", out _));
    }
}
