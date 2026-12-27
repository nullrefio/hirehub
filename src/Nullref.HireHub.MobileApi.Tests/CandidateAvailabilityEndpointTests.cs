using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Nullref.HireHub.DataStorage.Domain.Types;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.MobileApi.Tests;

/// <summary>
/// Availability and preferences and the credential checklist (M14): 401s for no token and a staff token, GET/PUT/confirm of the session's own row, the coded 422s, ownership (somebody else's
/// row is never visible), the Home prompt ("Is this still right?" after 30 days) and the checklist on the application detail.
/// </summary>
public class CandidateAvailabilityEndpointTests : MobileAuthEndpointTestBase
{
    private const string AdaEmail = "ada@example.com";
    private const string BeaEmail = "bea@example.com";

    private Guid _adaTicket;
    private Guid _jobId;
    private Guid _blsType;
    private Guid _aclsType;

    public CandidateAvailabilityEndpointTests()
    {
        using var scope = Factory.Services.CreateScope();
        var tenant = scope.ServiceProvider.GetRequiredService<TenantDataContextType>();

        var pipeline = new TenantEntity.Pipeline { Name = "Hiring" };
        tenant.Pipeline.Add(pipeline);
        var applied = new TenantEntity.PipelineStage { PipelineId = pipeline.Id, Name = "Applied", CandidateFacingName = "Application received", Ordinal = 0, Kind = StageKindConstants.Active, Milestone = StageMilestoneConstants.Applied };
        tenant.PipelineStage.Add(applied);
        var job = new TenantEntity.Job { Title = "Staff Nurse", PipelineId = pipeline.Id, RecruiterUserId = UserId };
        tenant.Job.Add(job);
        var ada = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace", Email = AdaEmail };
        var bea = new TenantEntity.Candidate { FirstName = "Bea", LastName = "Beta", Email = BeaEmail };
        tenant.Candidate.AddRange(ada, bea);
        var ticket = new TenantEntity.Ticket { PortalToken = Guid.NewGuid().ToString("N"), Title = "Ada", CandidateId = ada.Id, JobId = job.Id, CurrentStageId = applied.Id, CurrentStageEnteredAt = DateTime.UtcNow.AddDays(-2) };
        tenant.Ticket.Add(ticket);
        var bls = new TenantEntity.CredentialType { Name = "BLS", Category = CredentialCategoryConstants.Certification, RequiresExpiry = true, ReminderDays = [30], SortOrder = 1 };
        var acls = new TenantEntity.CredentialType { Name = "ACLS", Category = CredentialCategoryConstants.Certification, RequiresExpiry = true, ReminderDays = [30], SortOrder = 2 };
        tenant.CredentialType.AddRange(bls, acls);
        tenant.JobCredentialRequirement.AddRange(
            new TenantEntity.JobCredentialRequirement { JobId = job.Id, CredentialTypeId = bls.Id, IsRequired = true },
            new TenantEntity.JobCredentialRequirement { JobId = job.Id, CredentialTypeId = acls.Id, IsRequired = true });
        tenant.SaveChanges();

        _adaTicket = ticket.Id;
        _jobId = job.Id;
        _blsType = bls.Id;
        _aclsType = acls.Id;
    }

    private string Ada => CandidateToken(AdaEmail);

    private string Bea => CandidateToken(BeaEmail);

    public static IEnumerable<object[]> Routes()
    {
        yield return ["GET", "api/v1/candidate/availability"];
        yield return ["PUT", "api/v1/candidate/availability"];
        yield return ["POST", "api/v1/candidate/availability/confirm"];
    }

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task EveryRoute_WithoutAToken_Is401(string method, string url)
        => Assert.Equal(HttpStatusCode.Unauthorized, (await Send(new HttpMethod(method), url, null, method == "PUT" ? Valid() : null)).StatusCode);

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task EveryRoute_WithAStaffToken_Is401(string method, string url)
    {
        var staff = (await SignIn()).AccessToken;

        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(new HttpMethod(method), url, staff, method == "PUT" ? Valid() : null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(new HttpMethod(method), url, WebStaffToken(), method == "PUT" ? Valid() : null)).StatusCode);
    }

    private static object Valid() => new
    {
        windows = new[] { new { from = "2027-02-01", to = "2027-04-30" } },
        preferredStates = new[] { "tx", "OK" },
        shift = "Night",
        minWeeks = 8,
        maxWeeks = 13,
        minRate = 2100,
        ratePeriod = "Weekly",
        specialties = new[] { "ICU" },
        travelPreference = "Both",
        notes = "No weekends",
    };

    [Fact]
    public async Task Get_BeforeAnythingIsSaved_IsAnEmptyModel_ThatDoesNotExist()
    {
        using var json = await Json(await Send(HttpMethod.Get, "api/v1/candidate/availability", Ada));

        Assert.False(json.RootElement.GetProperty("exists").GetBoolean());
        Assert.Equal(0, json.RootElement.GetProperty("windows").GetArrayLength());
        Assert.False(json.RootElement.GetProperty("isStale").GetBoolean());
        Assert.Equal(JsonValueKind.Null, json.RootElement.GetProperty("confirmedAt").ValueKind);
    }

    [Fact]
    public async Task Put_SavesTheAnswers_AndGetReturnsThemWithLastConfirmed()
    {
        using var saved = await Json(await Send(HttpMethod.Put, "api/v1/candidate/availability", Ada, Valid()));

        Assert.True(saved.RootElement.GetProperty("exists").GetBoolean());
        Assert.Equal(["TX", "OK"], saved.RootElement.GetProperty("preferredStates").EnumerateArray().Select(x => x.GetString()));
        Assert.Equal("Night", saved.RootElement.GetProperty("shift").GetString());
        Assert.Equal("Weekly", saved.RootElement.GetProperty("ratePeriod").GetString());
        Assert.Equal("Both", saved.RootElement.GetProperty("travelPreference").GetString());
        Assert.Equal("2027-02-01", saved.RootElement.GetProperty("windows")[0].GetProperty("from").GetString());
        Assert.Equal(0, saved.RootElement.GetProperty("daysSinceConfirmed").GetInt32());

        using var read = await Json(await Send(HttpMethod.Get, "api/v1/candidate/availability", Ada));
        Assert.Equal(2100m, read.RootElement.GetProperty("minRate").GetDecimal());
        Assert.NotEqual(JsonValueKind.Null, read.RootElement.GetProperty("confirmedAt").ValueKind);
    }

    [Fact]
    public async Task Put_WithBadInput_Is422_WithACode_AndSavesNothing()
    {
        var response = await Send(HttpMethod.Put, "api/v1/candidate/availability", Ada, new { windows = new[] { new { from = "2027-05-01", to = "2027-04-01" } }, preferredStates = Array.Empty<string>(), specialties = Array.Empty<string>() });

        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.UnprocessableEntity, $"{response.StatusCode}: {text}");
        Assert.Contains("window_order", text);
        using var read = await Json(await Send(HttpMethod.Get, "api/v1/candidate/availability", Ada));
        Assert.False(read.RootElement.GetProperty("exists").GetBoolean());
    }

    [Fact]
    public async Task Confirm_BeforeAnythingIsSaved_Is404_AndAfterwardsRestartsTheClock()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Post, "api/v1/candidate/availability/confirm", Ada)).StatusCode);
        await Send(HttpMethod.Put, "api/v1/candidate/availability", Ada, Valid());
        Backdate(AdaEmail, 40);

        using var stale = await Json(await Send(HttpMethod.Get, "api/v1/candidate/availability", Ada));
        Assert.True(stale.RootElement.GetProperty("isStale").GetBoolean());

        using var confirmed = await Json(await Send(HttpMethod.Post, "api/v1/candidate/availability/confirm", Ada));
        Assert.False(confirmed.RootElement.GetProperty("isStale").GetBoolean());
        Assert.Equal(["TX", "OK"], confirmed.RootElement.GetProperty("preferredStates").EnumerateArray().Select(x => x.GetString()));
    }

    [Fact]
    public async Task EachCandidate_SeesOnlyTheirOwnRow()
    {
        await Send(HttpMethod.Put, "api/v1/candidate/availability", Ada, Valid());

        using var theirs = await Json(await Send(HttpMethod.Get, "api/v1/candidate/availability", Bea));
        Assert.False(theirs.RootElement.GetProperty("exists").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Post, "api/v1/candidate/availability/confirm", Bea)).StatusCode);
    }

    [Fact]
    public async Task Home_PromptsOnlyWhenTheAvailabilityExistsAndIsThirtyDaysOld()
    {
        using (var none = await Json(await Send(HttpMethod.Get, "api/v1/candidate/home", Ada)))
        {
            Assert.False(none.RootElement.GetProperty("availability").GetProperty("hasAvailability").GetBoolean());
            Assert.False(none.RootElement.GetProperty("availability").GetProperty("isStale").GetBoolean());
        }

        await Send(HttpMethod.Put, "api/v1/candidate/availability", Ada, Valid());
        using (var fresh = await Json(await Send(HttpMethod.Get, "api/v1/candidate/home", Ada)))
        {
            Assert.True(fresh.RootElement.GetProperty("availability").GetProperty("hasAvailability").GetBoolean());
            Assert.False(fresh.RootElement.GetProperty("availability").GetProperty("isStale").GetBoolean());
        }

        Backdate(AdaEmail, 31);
        using var stale = await Json(await Send(HttpMethod.Get, "api/v1/candidate/home", Ada));
        Assert.True(stale.RootElement.GetProperty("availability").GetProperty("isStale").GetBoolean());
    }

    [Fact]
    public async Task ApplicationDetail_CarriesTheChecklist_BuiltFromTheCandidatesWallet()
    {
        using (var empty = await Json(await Send(HttpMethod.Get, $"api/v1/candidate/applications/{_adaTicket}", Ada)))
        {
            var checklist = empty.RootElement.GetProperty("credentialChecklist");
            Assert.Equal(2, checklist.GetProperty("requiredCount").GetInt32());
            Assert.Equal(0, checklist.GetProperty("doneCount").GetInt32());
            Assert.All(checklist.GetProperty("items").EnumerateArray(), x => Assert.Equal("Missing", x.GetProperty("state").GetString()));
        }

        var credentialId = AddCredential(AdaEmail, _blsType, CandidateCredentialStatusConstants.Verified);

        using var after = await Json(await Send(HttpMethod.Get, $"api/v1/candidate/applications/{_adaTicket}", Ada));
        var after1 = after.RootElement.GetProperty("credentialChecklist");
        Assert.Equal(1, after1.GetProperty("doneCount").GetInt32());
        var bls = after1.GetProperty("items").EnumerateArray().Single(x => x.GetProperty("typeName").GetString() == "BLS");
        Assert.Equal("Verified", bls.GetProperty("state").GetString());
        Assert.True(bls.GetProperty("isDone").GetBoolean());
        Assert.Equal(credentialId, bls.GetProperty("credentialId").GetGuid());
        Assert.Equal(_aclsType, after1.GetProperty("items").EnumerateArray().Single(x => x.GetProperty("state").GetString() == "Missing").GetProperty("credentialTypeId").GetGuid());
        Assert.NotEqual(Guid.Empty, _jobId);
    }

    [Fact]
    public async Task TheChecklist_IgnoresAnotherCandidatesWallet()
    {
        AddCredential(BeaEmail, _blsType, CandidateCredentialStatusConstants.Verified);

        using var json = await Json(await Send(HttpMethod.Get, $"api/v1/candidate/applications/{_adaTicket}", Ada));

        Assert.Equal(0, json.RootElement.GetProperty("credentialChecklist").GetProperty("doneCount").GetInt32());
    }

    // ---------- helpers ----------

    private void Backdate(string email, int days)
    {
        using var scope = Factory.Services.CreateScope();
        var tenant = scope.ServiceProvider.GetRequiredService<TenantDataContextType>();
        var party = tenant.Party.Single(x => x.CandidateEmail == email);
        tenant.CandidateAvailability.Single(x => x.PartyId == party.Id).ConfirmedAt = DateTime.UtcNow.AddDays(-days).AddMinutes(-5);
        tenant.SaveChanges();
    }

    private Guid AddCredential(string email, Guid typeId, CandidateCredentialStatusConstants status)
    {
        using var scope = Factory.Services.CreateScope();
        var tenant = scope.ServiceProvider.GetRequiredService<TenantDataContextType>();
        var party = tenant.Party.SingleOrDefault(x => x.CandidateEmail == email);
        if (party == null)
        {
            party = new TenantEntity.Party { CandidateEmail = email };
            tenant.Party.Add(party);
            tenant.SaveChanges();
        }

        var credential = new TenantEntity.CandidateCredential
        {
            PartyId = party.Id, CredentialTypeId = typeId, Status = status, ExpiresOn = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(200)),
            DocumentId = Guid.NewGuid(), FileName = "bls.pdf", ContentType = "application/pdf", SizeBytes = 12,
        };
        tenant.CandidateCredential.Add(credential);
        tenant.SaveChanges();
        return credential.Id;
    }

    private static async Task<JsonDocument> Json(HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(expected == response.StatusCode, $"Expected {expected} but got {response.StatusCode}: {text}");
        return JsonDocument.Parse(text);
    }
}
