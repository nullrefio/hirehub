using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Nullref.HireHub.DataStorage.Domain.Types;
using Nullref.HireHub.Services.Core.Features.Application.Models;
using Nullref.HireHub.Services.Core.Features.Auth.Services;
using Nullref.HireHub.Services.Core.Features.UserAccount.Services;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.MobileApi.Tests;

/// <summary>
/// Event CV capture (M15): the 401s (no token, candidate token), the 403 of a user without EditCandidates, the draft step (multipart, the parsed fields, the duplicate hint, the file checks) and the confirm
/// step (the candidate, the optional application, the 409 duplicate answer with the existing candidate and the retry that uses it).
/// </summary>
public class RecruiterCaptureEndpointTests : MobileAuthEndpointTestBase
{
    private const string RiaEmail = "ria@acme.test";
    private static readonly byte[] PdfBytes = [0x25, 0x50, 0x44, 0x46, 0x2D, 0x31, 0x2E, 0x37, 0x0A, 0x31, 0x20, 0x30, 0x20, 0x6F, 0x62, 0x6A];

    private Guid _jobId;
    private Guid _closedJobId;
    private Guid _existingCandidateId;

    public RecruiterCaptureEndpointTests()
    {
        using var scope = Factory.Services.CreateScope();
        var admin = scope.ServiceProvider.GetRequiredService<AdminDataContextType>();
        var tenant = scope.ServiceProvider.GetRequiredService<TenantDataContextType>();

        var full = new TenantEntity.Role { Name = "Full recruiter", IsEditable = true, Permissions = [PermissionConstants.ViewCandidates, PermissionConstants.EditCandidates] };
        tenant.Role.Add(full);
        TenantUserProvisioning.CreateUser(tenant, admin, Factory.TenantId, RiaEmail, "Ria", "Recruiter", Password, [full.Id]);

        var pipeline = new TenantEntity.Pipeline { Name = "Hiring" };
        tenant.Pipeline.Add(pipeline);
        tenant.PipelineStage.Add(new TenantEntity.PipelineStage { PipelineId = pipeline.Id, Name = "Applied", Ordinal = 0, Kind = StageKindConstants.Active, Milestone = StageMilestoneConstants.Applied });
        var job = new TenantEntity.Job { Title = "ICU RN", PipelineId = pipeline.Id, RecruiterUserId = UserId };
        var closed = new TenantEntity.Job { Title = "Closed", PipelineId = pipeline.Id, IsOpen = false };
        tenant.Job.AddRange(job, closed);
        var existing = new TenantEntity.Candidate { FirstName = "Maya", LastName = "Already", Email = "maya.okafor@example.com" };
        tenant.Candidate.Add(existing);
        tenant.SaveChanges();
        admin.SaveChanges();

        _jobId = job.Id;
        _closedJobId = closed.Id;
        _existingCandidateId = existing.Id;
        Factory.CaptureParser.Result = new ResumeCaptureFieldsModel { FirstName = "Maya", LastName = "Okafor", Email = "maya.new@example.com", Phone = "555-0142", Specialty = "ICU", YearsExperience = 9 };
    }

    private async Task<string> Ria()
    {
        var response = await PostLogin(RiaEmail);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await ReadTokens(response)).AccessToken;
    }

    private static async Task<JsonDocument> Json(HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(expected == response.StatusCode, $"Expected {expected} but got {response.StatusCode}: {text}");
        return JsonDocument.Parse(text);
    }

    private Task<HttpResponseMessage> Upload(string? token, byte[]? bytes, string fileName = "scan.pdf", string contentType = "application/pdf")
    {
        var form = new MultipartFormDataContent();
        if (bytes != null)
        {
            var file = new ByteArrayContent(bytes);
            file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
            form.Add(file, "file", fileName);
        }

        var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/recruiter/candidates/capture") { Content = form };
        if (token != null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return Client.SendAsync(request);
    }

    private object Confirmed(string? key, Guid? jobId = null, Guid? existing = null) => new
    {
        captureKey = key, fileName = "scan.pdf", firstName = "Maya", lastName = "Okafor", email = "maya.new@example.com", phone = "555-0142", specialty = "ICU", note = "Dallas expo", jobId, existingCandidateId = existing,
    };

    // ---------- authentication and permission ----------

    [Fact]
    public async Task BothRoutes_WithoutAToken_Are401()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Upload(null, PdfBytes)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Post, "api/v1/recruiter/candidates/capture/confirm", null, Confirmed(null))).StatusCode);
    }

    [Fact]
    public async Task BothRoutes_WithACandidateToken_Are401()
    {
        var candidate = CandidateToken("ada@example.com");

        Assert.Equal(HttpStatusCode.Unauthorized, (await Upload(candidate, PdfBytes)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Post, "api/v1/recruiter/candidates/capture/confirm", candidate, Confirmed(null))).StatusCode);
    }

    [Fact]
    public async Task BothRoutes_WithoutEditCandidates_Are403_AndNothingIsStoredOrCreated()
    {
        var jane = (await SignIn()).AccessToken;   // ViewCandidates and ViewKanbanBoard only

        Assert.Equal(HttpStatusCode.Forbidden, (await Upload(jane, PdfBytes)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Post, "api/v1/recruiter/candidates/capture/confirm", jane, Confirmed(null))).StatusCode);
        using var scope = Factory.Services.CreateScope();
        Assert.Equal(1, scope.ServiceProvider.GetRequiredService<TenantDataContextType>().Candidate.Count());
    }

    // ---------- draft ----------

    [Fact]
    public async Task Capture_ReturnsTheDraft_AndCreatesNoCandidate()
    {
        using var json = await Json(await Upload(await Ria(), PdfBytes));

        var root = json.RootElement;
        Assert.True(root.GetProperty("parsed").GetBoolean());
        Assert.Equal("Maya", root.GetProperty("firstName").GetString());
        Assert.Equal("Okafor", root.GetProperty("lastName").GetString());
        Assert.Equal("maya.new@example.com", root.GetProperty("email").GetString());
        Assert.Equal("555-0142", root.GetProperty("phone").GetString());
        Assert.Equal("ICU", root.GetProperty("specialty").GetString());
        Assert.Equal(9, root.GetProperty("yearsExperience").GetInt32());
        Assert.Equal("scan.pdf", root.GetProperty("fileName").GetString());
        Assert.False(string.IsNullOrEmpty(root.GetProperty("captureKey").GetString()));
        Assert.Equal(JsonValueKind.Null, root.GetProperty("duplicate").ValueKind);
        using var scope = Factory.Services.CreateScope();
        Assert.Equal(1, scope.ServiceProvider.GetRequiredService<TenantDataContextType>().Candidate.Count());
    }

    [Fact]
    public async Task Capture_AnEmailThatIsAlreadyKnown_CarriesTheDuplicateHint()
    {
        Factory.CaptureParser.Result = new ResumeCaptureFieldsModel { FirstName = "Maya", LastName = "Okafor", Email = "MAYA.OKAFOR@example.com" };

        using var json = await Json(await Upload(await Ria(), PdfBytes));

        Assert.Equal(_existingCandidateId, json.RootElement.GetProperty("duplicate").GetProperty("candidateId").GetGuid());
        Assert.Equal("Maya Already", json.RootElement.GetProperty("duplicate").GetProperty("fullName").GetString());
    }

    [Fact]
    public async Task Capture_WhenTheEngineFindsNothing_IsAnEmptyDraft_NotAnError()
    {
        Factory.CaptureParser.Result = null;

        using var json = await Json(await Upload(await Ria(), PdfBytes));

        Assert.False(json.RootElement.GetProperty("parsed").GetBoolean());
        Assert.Equal(JsonValueKind.Null, json.RootElement.GetProperty("firstName").ValueKind);
    }

    [Fact]
    public async Task Capture_AFileThatIsNotACv_Is422_FileNotSupported()
    {
        var response = await Upload(await Ria(), "MZ-not-a-pdf"u8.ToArray(), "evil.pdf");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Contains("file_not_supported", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Capture_WithoutAFile_IsRefused()
    {
        var response = await Upload(await Ria(), null);

        Assert.True(response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity, response.StatusCode.ToString());
    }

    // ---------- confirm ----------

    [Fact]
    public async Task Confirm_CreatesTheCandidateAndTheApplication_WithSourceEvent()
    {
        var token = await Ria();
        using var draft = await Json(await Upload(token, PdfBytes));
        var key = draft.RootElement.GetProperty("captureKey").GetString();

        using var json = await Json(await Send(HttpMethod.Post, "api/v1/recruiter/candidates/capture/confirm", token, Confirmed(key, _jobId)));

        Assert.True(json.RootElement.GetProperty("candidateCreated").GetBoolean());
        Assert.False(json.RootElement.GetProperty("alreadyApplied").GetBoolean());
        Assert.Equal("Maya Okafor", json.RootElement.GetProperty("fullName").GetString());
        var candidateId = json.RootElement.GetProperty("candidateId").GetGuid();
        var applicationId = json.RootElement.GetProperty("applicationId").GetGuid();
        using var scope = Factory.Services.CreateScope();
        var tenant = scope.ServiceProvider.GetRequiredService<TenantDataContextType>();
        var candidate = tenant.Candidate.Single(x => x.Id == candidateId);
        Assert.Equal("Event", candidate.Source);
        Assert.Equal(key, candidate.ResumeUrl);
        Assert.Equal(["ICU"], candidate.Tags);
        var ticket = tenant.Ticket.Single(x => x.Id == applicationId);
        Assert.Equal("Event", ticket.Source);
        Assert.Equal(_jobId, ticket.JobId);

        // The recruiter can then open the resume through the existing route.
        var resume = await Send(HttpMethod.Get, $"api/v1/recruiter/candidates/{candidateId}/resume", token);
        Assert.Equal(HttpStatusCode.OK, resume.StatusCode);
        Assert.Equal(PdfBytes, await resume.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task Confirm_WithoutAJob_CreatesOnlyTheCandidate()
    {
        using var json = await Json(await Send(HttpMethod.Post, "api/v1/recruiter/candidates/capture/confirm", await Ria(), Confirmed(null)));

        Assert.Equal(JsonValueKind.Null, json.RootElement.GetProperty("applicationId").ValueKind);
        using var scope = Factory.Services.CreateScope();
        Assert.Equal(0, scope.ServiceProvider.GetRequiredService<TenantDataContextType>().Ticket.Count());
    }

    [Fact]
    public async Task Confirm_AKnownEmail_Is409_WithTheExistingCandidate_AndRepeatingWithItsIdUsesIt()
    {
        var token = await Ria();
        var body = new { firstName = "Maya", lastName = "Okafor", email = "Maya.Okafor@Example.com", jobId = _jobId };

        var conflict = await Send(HttpMethod.Post, "api/v1/recruiter/candidates/capture/confirm", token, body);

        var text = await conflict.Content.ReadAsStringAsync();
        Assert.True(conflict.StatusCode == HttpStatusCode.Conflict, $"{conflict.StatusCode}: {text}");
        using (var problem = JsonDocument.Parse(text))
        {
            Assert.Equal("duplicate_candidate", problem.RootElement.GetProperty("code").GetString());
            Assert.Equal(_existingCandidateId, problem.RootElement.GetProperty("existingCandidateId").GetGuid());
            Assert.Equal("Maya Already", problem.RootElement.GetProperty("existingCandidateName").GetString());
        }

        using var json = await Json(await Send(HttpMethod.Post, "api/v1/recruiter/candidates/capture/confirm", token, new { body.firstName, body.lastName, body.email, body.jobId, existingCandidateId = _existingCandidateId }));
        Assert.False(json.RootElement.GetProperty("candidateCreated").GetBoolean());
        Assert.Equal(_existingCandidateId, json.RootElement.GetProperty("candidateId").GetGuid());
        Assert.NotEqual(JsonValueKind.Null, json.RootElement.GetProperty("applicationId").ValueKind);
        using var scope = Factory.Services.CreateScope();
        Assert.Equal(1, scope.ServiceProvider.GetRequiredService<TenantDataContextType>().Candidate.Count());
    }

    [Fact]
    public async Task Confirm_AClosedJob_Is422_AnUnknownJob_Is404_ABadEmail_Is422_AnExpiredKey_Is422()
    {
        var token = await Ria();
        const string url = "api/v1/recruiter/candidates/capture/confirm";

        var closed = await Send(HttpMethod.Post, url, token, Confirmed(null, _closedJobId));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, closed.StatusCode);
        Assert.Contains("job_closed", await closed.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Post, url, token, Confirmed(null, Guid.NewGuid()))).StatusCode);
        var badEmail = await Send(HttpMethod.Post, url, token, new { firstName = "A", lastName = "B", email = "nope" });
        Assert.Contains("email_invalid", await badEmail.Content.ReadAsStringAsync());
        var expired = await Send(HttpMethod.Post, url, token, Confirmed(Guid.NewGuid().ToString("N")));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, expired.StatusCode);
        Assert.Contains("capture_expired", await expired.Content.ReadAsStringAsync());
        using var scope = Factory.Services.CreateScope();
        Assert.Equal(1, scope.ServiceProvider.GetRequiredService<TenantDataContextType>().Candidate.Count());
    }

    [Fact]
    public async Task Confirm_WithoutNames_IsRefused()
    {
        var response = await Send(HttpMethod.Post, "api/v1/recruiter/candidates/capture/confirm", await Ria(), new { firstName = "", lastName = "" });

        Assert.True(response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity, response.StatusCode.ToString());
    }
}
