using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.CandidateCredential;

/// <summary>The candidate side of the wallet: what may be uploaded (type rules, 15 MB, allow-list, magic bytes), who may see it (the session's party only), what a change does to the review status, and that the
/// file only comes back through the owner.</summary>
public class CandidateCredentialServiceTests : CredentialTestBase
{
    private static async Task<CodedUnprocessableException> Refused(Func<Task> action) => await Assert.ThrowsAsync<CodedUnprocessableException>(action);

    // ---------- types ----------

    [Fact]
    public async Task ListTypes_ReturnsTheActiveMedicalDefaultsInPickerOrder_WithTheirRules()
    {
        var types = (await BuildWallet().ListTypes()).Items;

        Assert.Equal(CredentialTypeCatalog.Defaults.Select(x => x.Name), types.Select(x => x.Name));
        var licence = types.Single(x => x.Name == StateLicence);
        Assert.True(licence.RequiresExpiry && licence.RequiresNumber && licence.RequiresIssuingState);
        Assert.Equal([60, 30, 14, 7, 0], licence.ReminderDays);
        var bls = types.Single(x => x.Name == Bls);
        Assert.True(bls.RequiresExpiry);
        Assert.False(bls.RequiresNumber);
        Assert.False(types.Single(x => x.Name == Mmr).RequiresExpiry);
    }

    // ---------- create ----------

    [Fact]
    public async Task Create_StoresTheFileUnderAServerIdAndStartsSubmitted_AndNeverExposesTheStorageId()
    {
        var created = await BuildWallet().Create(NewCredential(TypeId(StateLicence), "  RN-99  ", " TX ", Today.AddDays(200), Pdf(), fileName: @"C:\scans\..\my licence.pdf", issued: Today.AddDays(-100)));

        Assert.Equal(CandidateCredentialStatusConstants.Submitted, created.Status);
        Assert.Equal("RN-99", created.Number);
        Assert.Equal("TX", created.IssuingState);
        Assert.Equal("my licence.pdf", created.FileName);
        Assert.Equal("application/pdf", created.ContentType);
        Assert.Equal(CredentialExpiryStateConstants.Valid, created.ExpiryState);
        Assert.Equal(200, created.DaysUntilExpiry);
        Assert.Equal(CredentialUploadSourceConstants.Mobile, created.UploadedVia);
        var stored = Assert.Single(Docs.Store.Values);
        Assert.Equal(created.SizeBytes, stored.Bytes.Length);
        Assert.Equal(Row(created.Id).DocumentId, stored.Document.DocumentId);
        Assert.DoesNotContain(stored.Document.DocumentId.ToString(), System.Text.Json.JsonSerializer.Serialize(created));
    }

    [Fact]
    public async Task Create_StoresTheContentTypeTheBytesProve_NotTheClaimedOne()
    {
        var created = await BuildWallet().Create(NewCredential(TypeId(Bls), null, null, Today.AddDays(90), Jpeg(), contentType: "image/jpg", fileName: "card.jpg"));

        Assert.Equal("image/jpeg", created.ContentType);
        Assert.Equal("image/jpeg", Docs.Store.Values.Single().Document.ContentType);
    }

    [Theory]
    [InlineData("heic", "image/heic")]
    [InlineData("mif1", "image/heif")]
    public async Task Create_AcceptsHeicAndHeifPhotosFromThePhone(string brand, string expected)
    {
        var created = await BuildWallet().Create(NewCredential(TypeId(Bls), null, null, Today.AddDays(90), Heic(brand), contentType: "image/heic", fileName: "IMG_1.HEIC"));

        Assert.Equal(expected, created.ContentType);
    }

    [Fact]
    public async Task Create_AcceptsPng()
    {
        var created = await BuildWallet().Create(NewCredential(TypeId(Bls), null, null, Today.AddDays(90), Png(), contentType: "image/png", fileName: "card.png"));

        Assert.Equal("image/png", created.ContentType);
    }

    [Theory]
    [InlineData("file_type_not_allowed", "text/html", "<html></html>")]
    [InlineData("file_type_not_allowed", "application/x-msdownload", "MZ")]
    [InlineData("file_type_not_allowed", "image/gif", "GIF89a")]
    [InlineData("file_content_mismatch", "application/pdf", "MZ\u0090\u0000 not a pdf at all")]
    [InlineData("file_content_mismatch", "image/png", "%PDF-1.4 a pdf pretending to be a png")]
    [InlineData("file_content_mismatch", "image/jpeg", "<script>alert(1)</script>")]
    public async Task Create_RefusesAFileThatIsNotWhatItClaimsToBe_WithACode(string code, string contentType, string text)
    {
        var bytes = System.Text.Encoding.Latin1.GetBytes(text.PadRight(64));

        var error = await Refused(() => BuildWallet().Create(NewCredential(TypeId(Bls), null, null, Today.AddDays(90), bytes, contentType)));

        Assert.Equal(code, error.Code);
        Assert.Empty(Docs.Store);
        using var context = OpenTenantContext();
        Assert.Empty(context.CandidateCredential);
    }

    [Fact]
    public async Task Create_RefusesAnEmptyFile_AndOneOverFifteenMegabytes_AndAcceptsExactlyFifteen()
    {
        var empty = await Refused(() => BuildWallet().Create(NewCredential(TypeId(Bls), null, null, Today.AddDays(90), [])));
        Assert.Equal("file_empty", empty.Code);

        var tooBig = await Refused(() => BuildWallet().Create(NewCredential(TypeId(Bls), null, null, Today.AddDays(90), Pdf((int)CredentialFileRules.MaxBytes + 1))));
        Assert.Equal("file_too_large", tooBig.Code);

        var exactly = await BuildWallet().Create(NewCredential(TypeId(Bls), null, null, Today.AddDays(90), Pdf((int)CredentialFileRules.MaxBytes)));
        Assert.Equal(CredentialFileRules.MaxBytes, exactly.SizeBytes);
    }

    [Fact]
    public async Task Create_EnforcesTheTypesRequiredFields_WithCodes()
    {
        var licence = TypeId(StateLicence);

        Assert.Equal("number_required", (await Refused(() => BuildWallet().Create(NewCredential(licence, " ", "TX", Today.AddDays(90))))).Code);
        Assert.Equal("issuing_state_required", (await Refused(() => BuildWallet().Create(NewCredential(licence, "RN-1", null, Today.AddDays(90))))).Code);
        Assert.Equal("expiry_required", (await Refused(() => BuildWallet().Create(NewCredential(licence, "RN-1", "TX", null)))).Code);
        Assert.Equal("expiry_required", (await Refused(() => BuildWallet().Create(NewCredential(TypeId(Bls), null, null, null)))).Code);

        // A type with no requirements takes just a file.
        var mmr = await BuildWallet().Create(NewCredential(TypeId(Mmr), null, null, null));
        Assert.Equal(CredentialExpiryStateConstants.NoExpiry, mmr.ExpiryState);
        Assert.Null(mmr.DaysUntilExpiry);
    }

    [Fact]
    public async Task Create_ChecksTheDatesAgainstEachOther()
    {
        var bls = TypeId(Bls);

        Assert.Equal("expiry_before_issue", (await Refused(() => BuildWallet().Create(NewCredential(bls, null, null, Today.AddDays(-10), issued: Today.AddDays(-5))))).Code);
        Assert.Equal("issue_date_in_future", (await Refused(() => BuildWallet().Create(NewCredential(bls, null, null, Today.AddDays(400), issued: Today.AddDays(30))))).Code);
        Assert.Equal("expiry_out_of_range", (await Refused(() => BuildWallet().Create(NewCredential(bls, null, null, new DateOnly(2300, 1, 1))))).Code);
    }

    [Fact]
    public async Task Create_RefusesAnUnknownOrInactiveType_AndAnotherTypeIdSmuggledIn()
    {
        Assert.Equal("credential_type_invalid", (await Refused(() => BuildWallet().Create(NewCredential(Guid.NewGuid(), null, null, Today.AddDays(90))))).Code);

        var bls = TypeId(Bls);
        using (var context = OpenTenantContext())
        {
            context.CredentialType.Single(x => x.Id == bls).IsActive = false;
            context.SaveChanges();
        }

        Assert.Equal("credential_type_invalid", (await Refused(() => BuildWallet().Create(NewCredential(bls, null, null, Today.AddDays(90))))).Code);
        Assert.DoesNotContain(Bls, (await BuildWallet().ListTypes()).Items.Select(x => x.Name));
    }

    [Fact]
    public async Task Create_WithoutACandidateSession_IsForbidden()
    {
        Session = new Nullref.HireHub.Services.Core.Features.Auth.Services.CandidateContextService();

        await Assert.ThrowsAsync<ForbiddenException>(() => BuildWallet().Create(NewCredential(TypeId(Bls), null, null, Today.AddDays(90))));
    }

    [Fact]
    public async Task Create_StopsAtTheWalletLimit_WithoutStoringTheFile()
    {
        var partyId = Guid.Empty;
        await Upload(Bls, Today.AddDays(90));
        partyId = PartyOf(CandidateEmail);
        using (var context = OpenTenantContext())
        {
            var typeId = TypeId(Bls);
            for (var i = 0; i < 99; i++)
                context.CandidateCredential.Add(new TenantEntity.CandidateCredential { PartyId = partyId, CredentialTypeId = typeId, DocumentId = Guid.NewGuid(), FileName = "x.pdf", ContentType = "application/pdf" });
            context.SaveChanges();
        }

        var before = Docs.Store.Count;
        var error = await Refused(() => Upload(Bls, Today.AddDays(90)));

        Assert.Equal("wallet_full", error.Code);
        Assert.Equal(before, Docs.Store.Count);
    }

    // ---------- reading: ownership ----------

    [Fact]
    public async Task List_IsTheCandidatesOwnWalletNewestFirst_AndEmptyForSomeoneWithNone()
    {
        var first = await Upload(Bls, Today.AddDays(90));
        await Task.Delay(5);
        var second = await Upload(StateLicence, Today.AddDays(20));

        var items = (await BuildWallet().List()).Items;
        Assert.Equal([second.Id, first.Id], items.Select(x => x.Id));
        Assert.Equal(CredentialExpiryStateConstants.Expiring, items[0].ExpiryState);

        SignInCandidate(Other);
        Assert.Empty((await BuildWallet().List()).Items);
    }

    [Fact]
    public async Task Get_AndGetFile_AreNotFound_ForSomeoneElsesCredential_AndForAnotherTenantsSession()
    {
        var mine = await Upload(Bls, Today.AddDays(90));

        SignInCandidate(Other);
        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildWallet().Get(mine.Id));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildWallet().GetFile(mine.Id));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildWallet().Delete(mine.Id));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildWallet().Update(mine.Id, new UpdateCandidateCredentialModel { Details = new CredentialDetailsModel { ExpiresOn = Today.AddDays(5) } }));

        SignInCandidate(CandidateEmail, Guid.NewGuid());
        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildWallet().Get(mine.Id));
        Assert.Empty((await BuildWallet().List()).Items);

        SignInCandidate(CandidateEmail);
        Assert.Equal(mine.Id, (await BuildWallet().Get(mine.Id)).Id);
        Assert.Single(Docs.Store);
    }

    [Fact]
    public async Task GetFile_ReturnsTheStoredBytesWithTheNameAndProvenType()
    {
        var bytes = Jpeg(500);
        var created = await BuildWallet().Create(NewCredential(TypeId(Bls), null, null, Today.AddDays(90), bytes, "image/jpeg", "bls card.jpg"));

        var file = await BuildWallet().GetFile(created.Id);

        Assert.Equal(bytes, file.Bytes);
        Assert.Equal("image/jpeg", file.ContentType);
        Assert.Equal("bls card.jpg", file.FileName);
    }

    [Fact]
    public async Task GetFile_WhenTheObjectIsGone_IsNotFound()
    {
        var created = await Upload();
        Docs.Store.Clear();

        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildWallet().GetFile(created.Id));
    }

    [Fact]
    public async Task TheRejectionReason_IsShownToTheCandidateOnlyWhileRejected()
    {
        var created = await Upload();
        using (var context = OpenTenantContext())
        {
            var row = context.CandidateCredential.Single(x => x.Id == created.Id);
            row.Status = CandidateCredentialStatusConstants.Verified;
            row.RejectionReason = "stale text";
            row.ReviewedByUserId = UserId;
            context.SaveChanges();
        }

        var verified = await BuildWallet().Get(created.Id);

        Assert.Null(verified.RejectionReason);
        Assert.Null(verified.ReviewedByUserId);
    }

    // ---------- update ----------

    [Fact]
    public async Task Update_WithNoRealChange_KeepsTheStatus_AndTheFile()
    {
        var created = await Upload(Bls, Today.AddDays(90), null, null);
        MarkVerified(created.Id);

        var result = await BuildWallet().Update(created.Id, new UpdateCandidateCredentialModel { Details = new CredentialDetailsModel { Number = "  ", IssuingState = "", ExpiresOn = Today.AddDays(90) } });

        Assert.Equal(CandidateCredentialStatusConstants.Verified, result.Status);
        Assert.Single(Docs.Store);
    }

    [Fact]
    public async Task Update_OfTheDetails_SendsAVerifiedCredentialBackToSubmitted_AndRestartsItsReminders()
    {
        var created = await Upload(Bls, Today.AddDays(20), null, null);
        MarkVerified(created.Id);
        SetExpiry(created.Id, Today.AddDays(20), lastReminder: 30);

        var result = await BuildWallet().Update(created.Id, new UpdateCandidateCredentialModel { Details = new CredentialDetailsModel { ExpiresOn = Today.AddDays(700) } });

        Assert.Equal(CandidateCredentialStatusConstants.Submitted, result.Status);
        Assert.Equal(Today.AddDays(700), result.ExpiresOn);
        var row = Row(created.Id);
        Assert.Null(row.ReviewedAt);
        Assert.Null(row.ReviewedByUserId);
        Assert.Null(row.LastReminderDays);
    }

    [Fact]
    public async Task Update_WithANewFile_ReplacesIt_DeletesTheOldObject_AndResubmitsARejectedCredential()
    {
        var created = await Upload(Bls, Today.AddDays(90), null, null);
        var oldDocument = Row(created.Id).DocumentId;
        using (var context = OpenTenantContext())
        {
            var row = context.CandidateCredential.Single(x => x.Id == created.Id);
            row.Status = CandidateCredentialStatusConstants.Rejected;
            row.RejectionReason = "unreadable";
            context.SaveChanges();
        }

        var result = await BuildWallet().Update(created.Id, new UpdateCandidateCredentialModel
        {
            Details = new CredentialDetailsModel { ExpiresOn = Today.AddDays(90) },
            File = new CredentialFileUploadModel { FileName = "again.png", ContentType = "image/png", Content = Png(300) },
        });

        Assert.Equal(CandidateCredentialStatusConstants.Submitted, result.Status);
        Assert.Null(result.RejectionReason);
        Assert.Equal("again.png", result.FileName);
        Assert.Equal("image/png", result.ContentType);
        Assert.Equal(300, result.SizeBytes);
        var newDocument = Row(created.Id).DocumentId;
        Assert.NotEqual(oldDocument, newDocument);
        Assert.Equal([newDocument], Docs.Store.Keys);
    }

    [Fact]
    public async Task Update_ChecksTheSameRulesAsCreate_AndLeavesTheCredentialUntouchedWhenRefused()
    {
        var created = await Upload(StateLicence, Today.AddDays(90));

        var error = await Refused(() => BuildWallet().Update(created.Id, new UpdateCandidateCredentialModel { Details = new CredentialDetailsModel { Number = null, IssuingState = "TX", ExpiresOn = Today.AddDays(5) } }));
        Assert.Equal("number_required", error.Code);

        var badFile = await Refused(() => BuildWallet().Update(created.Id, new UpdateCandidateCredentialModel
        {
            Details = new CredentialDetailsModel { Number = "RN-12345", IssuingState = "TX", ExpiresOn = Today.AddDays(90) },
            File = new CredentialFileUploadModel { FileName = "x.pdf", ContentType = "application/pdf", Content = "MZ not a pdf, padded to be long enough"u8.ToArray() },
        }));
        Assert.Equal("file_content_mismatch", badFile.Code);

        Assert.Equal("RN-12345", Row(created.Id).Number);
        Assert.Single(Docs.Store);
    }

    // ---------- delete ----------

    [Fact]
    public async Task Delete_RemovesTheRowAndTheStoredFile_AndOnlyThatOne()
    {
        var keep = await Upload(Bls, Today.AddDays(90));
        var drop = await Upload(StateLicence, Today.AddDays(90));

        await BuildWallet().Delete(drop.Id);

        Assert.Equal([keep.Id], (await BuildWallet().List()).Items.Select(x => x.Id));
        Assert.Equal([Row(keep.Id).DocumentId], Docs.Store.Keys);
    }

    private void MarkVerified(Guid id)
    {
        using var context = OpenTenantContext();
        var row = context.CandidateCredential.Single(x => x.Id == id);
        row.Status = CandidateCredentialStatusConstants.Verified;
        row.ReviewedAt = DateTime.UtcNow;
        row.ReviewedByUserId = UserId;
        context.SaveChanges();
    }
}
