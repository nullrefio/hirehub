using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Nullref.HireHub.DataStorage.Domain.Types;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.MobileApi.Tests;

/// <summary>
/// The credential wallet routes (M13): 401s for no token and for a staff token, the multipart create/update, the authenticated file download with its
/// no-store headers, the ownership 404 (somebody else's document) and the 422 paths of the upload validation.
/// </summary>
public class CandidateCredentialEndpointTests : MobileAuthEndpointTestBase
{
    private const string AdaEmail = "ada@example.com";
    private const string BeaEmail = "bea@example.com";

    private static readonly byte[] PdfBytes = [0x25, 0x50, 0x44, 0x46, 0x2D, 0x31, 0x2E, 0x37, 0x0A, 0x31, 0x20, 0x30, 0x20, 0x6F, 0x62, 0x6A];

    private string Ada => CandidateToken(AdaEmail);

    private string Bea => CandidateToken(BeaEmail);

    public static IEnumerable<object[]> AllRoutes()
    {
        var id = "3fa85f64-5717-4562-b3fc-2c963f66afa6";
        yield return ["GET", "api/v1/candidate/credential-types"];
        yield return ["GET", "api/v1/candidate/credentials"];
        yield return ["POST", "api/v1/candidate/credentials"];
        yield return ["GET", $"api/v1/candidate/credentials/{id}"];
        yield return ["PUT", $"api/v1/candidate/credentials/{id}"];
        yield return ["DELETE", $"api/v1/candidate/credentials/{id}"];
        yield return ["GET", $"api/v1/candidate/credentials/{id}/file"];
    }

    [Theory]
    [MemberData(nameof(AllRoutes))]
    public async Task EveryRoute_WithoutAToken_Is401(string method, string url)
        => Assert.Equal(HttpStatusCode.Unauthorized, (await Send(new HttpMethod(method), url, null)).StatusCode);

    [Theory]
    [MemberData(nameof(AllRoutes))]
    public async Task EveryRoute_WithAStaffToken_Is401(string method, string url)
    {
        var staff = (await SignIn()).AccessToken;

        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(new HttpMethod(method), url, staff)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(new HttpMethod(method), url, WebStaffToken())).StatusCode);
    }

    [Fact]
    public async Task Types_AreSeededWithTheMedicalDefaults_AndTellTheFormWhatToAsk()
    {
        using var json = await Json(await Send(HttpMethod.Get, "api/v1/candidate/credential-types", Ada));

        var items = json.RootElement.GetProperty("items").EnumerateArray().ToList();
        var licence = items.Single(x => x.GetProperty("name").GetString()!.StartsWith("State licence"));
        Assert.True(licence.GetProperty("requiresNumber").GetBoolean());
        Assert.True(licence.GetProperty("requiresIssuingState").GetBoolean());
        Assert.True(licence.GetProperty("requiresExpiry").GetBoolean());
        Assert.Contains(items, x => x.GetProperty("name").GetString() == "BLS");
    }

    [Fact]
    public async Task Create_StoresTheFile_StartsSubmitted_AndTheFileComesBackOnlyThroughTheAuthenticatedRoute()
    {
        var type = await TypeId("BLS");
        var expires = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(200)).ToString("yyyy-MM-dd");

        var response = await Upload(HttpMethod.Post, "api/v1/candidate/credentials", Ada, "bls.pdf", "application/pdf", PdfBytes, ("credentialTypeId", type.ToString()), ("expiresOn", expires));

        using var created = await Json(response, HttpStatusCode.Created);
        var id = created.RootElement.GetProperty("id").GetGuid();
        Assert.Equal("Submitted", created.RootElement.GetProperty("status").GetString());
        Assert.Equal("Valid", created.RootElement.GetProperty("expiryState").GetString());
        Assert.Equal("bls.pdf", created.RootElement.GetProperty("fileName").GetString());
        Assert.False(created.RootElement.TryGetProperty("documentId", out _), "the storage id is never exposed");

        var file = await Send(HttpMethod.Get, $"api/v1/candidate/credentials/{id}/file", Ada);
        Assert.Equal(HttpStatusCode.OK, file.StatusCode);
        Assert.Equal("application/pdf", file.Content.Headers.ContentType?.MediaType);
        Assert.Contains("no-store", file.Headers.CacheControl?.ToString());
        Assert.Equal(PdfBytes, await file.Content.ReadAsByteArrayAsync());

        using var list = await Json(await Send(HttpMethod.Get, "api/v1/candidate/credentials", Ada));
        Assert.Equal([id], list.RootElement.GetProperty("items").EnumerateArray().Select(x => x.GetProperty("id").GetGuid()));
    }

    [Fact]
    public async Task AnotherCandidatesDocument_Is404_OnEveryRoute()
    {
        var id = await CreateBls(Ada);

        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Get, $"api/v1/candidate/credentials/{id}", Bea)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Get, $"api/v1/candidate/credentials/{id}/file", Bea)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Delete, $"api/v1/candidate/credentials/{id}", Bea)).StatusCode);
        var put = await Upload(HttpMethod.Put, $"api/v1/candidate/credentials/{id}", Bea, null, null, null, ("number", "X"));
        Assert.Equal(HttpStatusCode.NotFound, put.StatusCode);
        using var theirs = await Json(await Send(HttpMethod.Get, "api/v1/candidate/credentials", Bea));
        Assert.Empty(theirs.RootElement.GetProperty("items").EnumerateArray());
    }

    [Fact]
    public async Task Update_ChangesTheDetails_ReplacesTheFile_AndDelete_RemovesIt()
    {
        var id = await CreateBls(Ada);
        var newer = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(700)).ToString("yyyy-MM-dd");
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];

        using var updated = await Json(await Upload(HttpMethod.Put, $"api/v1/candidate/credentials/{id}", Ada, "card.png", "image/png", png, ("expiresOn", newer)));
        Assert.Equal("card.png", updated.RootElement.GetProperty("fileName").GetString());
        Assert.Equal("image/png", updated.RootElement.GetProperty("contentType").GetString());
        Assert.Equal(newer, updated.RootElement.GetProperty("expiresOn").GetString());

        var file = await Send(HttpMethod.Get, $"api/v1/candidate/credentials/{id}/file", Ada);
        Assert.Equal(png, await file.Content.ReadAsByteArrayAsync());

        Assert.Equal(HttpStatusCode.NoContent, (await Send(HttpMethod.Delete, $"api/v1/candidate/credentials/{id}", Ada)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Get, $"api/v1/candidate/credentials/{id}", Ada)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Get, $"api/v1/candidate/credentials/{id}/file", Ada)).StatusCode);
    }

    [Fact]
    public async Task Create_RefusesWhatTheTypeRequires_ABadFileType_AndBytesThatAreNotTheirType()
    {
        var licence = await TypeId("State licence (RN, LPN, APRN, MD, DO, PA, PT, OT, SLP)");
        var bls = await TypeId("BLS");
        var expires = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(200)).ToString("yyyy-MM-dd");

        await ExpectCode(await Upload(HttpMethod.Post, "api/v1/candidate/credentials", Ada, "l.pdf", "application/pdf", PdfBytes, ("credentialTypeId", licence.ToString()), ("expiresOn", expires)), "number_required");
        await ExpectCode(await Upload(HttpMethod.Post, "api/v1/candidate/credentials", Ada, "b.pdf", "application/pdf", PdfBytes, ("credentialTypeId", bls.ToString())), "expiry_required");
        await ExpectCode(await Upload(HttpMethod.Post, "api/v1/candidate/credentials", Ada, "b.exe", "application/x-msdownload", PdfBytes, ("credentialTypeId", bls.ToString()), ("expiresOn", expires)), "file_type_not_allowed");
        await ExpectCode(await Upload(HttpMethod.Post, "api/v1/candidate/credentials", Ada, "b.pdf", "application/pdf", [1, 2, 3, 4, 5, 6, 7, 8], ("credentialTypeId", bls.ToString()), ("expiresOn", expires)), "file_content_mismatch");
        await ExpectCode(await Upload(HttpMethod.Post, "api/v1/candidate/credentials", Ada, "b.pdf", "application/pdf", PdfBytes, ("credentialTypeId", Guid.NewGuid().ToString()), ("expiresOn", expires)), "credential_type_invalid");
        Assert.Empty(Docs());
    }

    [Fact]
    public async Task Create_RefusesAFileOverFifteenMegabytes()
    {
        var bls = await TypeId("BLS");
        var expires = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(200)).ToString("yyyy-MM-dd");
        var big = new byte[15 * 1024 * 1024 + 16];
        PdfBytes.CopyTo(big, 0);

        var response = await Upload(HttpMethod.Post, "api/v1/candidate/credentials", Ada, "big.pdf", "application/pdf", big, ("credentialTypeId", bls.ToString()), ("expiresOn", expires));

        Assert.Contains(response.StatusCode, new[] { HttpStatusCode.UnprocessableEntity, HttpStatusCode.RequestEntityTooLarge });
    }

    [Fact]
    public async Task ARejectedDocument_ShowsItsReasonToTheCandidate()
    {
        var id = await CreateBls(Ada);
        using (var scope = Factory.Services.CreateScope())
        {
            var tenant = scope.ServiceProvider.GetRequiredService<TenantDataContextType>();
            var row = tenant.CandidateCredential.Single(x => x.Id == id);
            row.Status = CandidateCredentialStatusConstants.Rejected;
            row.RejectionReason = "The photo is blurry";
            tenant.SaveChanges();
        }

        using var json = await Json(await Send(HttpMethod.Get, $"api/v1/candidate/credentials/{id}", Ada));

        Assert.Equal("Rejected", json.RootElement.GetProperty("status").GetString());
        Assert.Equal("The photo is blurry", json.RootElement.GetProperty("rejectionReason").GetString());
    }

    // ---------- helpers ----------

    private async Task<Guid> CreateBls(string token)
    {
        var type = await TypeId("BLS");
        var expires = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(200)).ToString("yyyy-MM-dd");
        using var created = await Json(await Upload(HttpMethod.Post, "api/v1/candidate/credentials", token, "bls.pdf", "application/pdf", PdfBytes, ("credentialTypeId", type.ToString()), ("expiresOn", expires)), HttpStatusCode.Created);
        return created.RootElement.GetProperty("id").GetGuid();
    }

    private async Task<Guid> TypeId(string name)
    {
        using var json = await Json(await Send(HttpMethod.Get, "api/v1/candidate/credential-types", Ada));
        return json.RootElement.GetProperty("items").EnumerateArray().Single(x => x.GetProperty("name").GetString() == name).GetProperty("id").GetGuid();
    }

    private List<Guid> Docs()
    {
        using var scope = Factory.Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<TenantDataContextType>().CandidateCredential.Select(x => x.Id).ToList();
    }

    private Task<HttpResponseMessage> Upload(HttpMethod method, string url, string token, string? fileName, string? contentType, byte[]? bytes, params (string Name, string Value)[] fields)
    {
        var form = new MultipartFormDataContent();
        foreach (var (name, value) in fields)
            form.Add(new StringContent(value), name);
        if (bytes != null)
        {
            var file = new ByteArrayContent(bytes);
            file.Headers.ContentType = new MediaTypeHeaderValue(contentType!);
            form.Add(file, "file", fileName!);
        }

        var request = new HttpRequestMessage(method, url) { Content = form };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return Client.SendAsync(request);
    }

    private static async Task ExpectCode(HttpResponseMessage response, string code)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.UnprocessableEntity, $"Expected 422 ({code}) but got {response.StatusCode}: {text}");
        Assert.Contains(code, text);
    }

    private static async Task<JsonDocument> Json(HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(expected == response.StatusCode, $"Expected {expected} but got {response.StatusCode}: {text}");
        return JsonDocument.Parse(text);
    }
}
