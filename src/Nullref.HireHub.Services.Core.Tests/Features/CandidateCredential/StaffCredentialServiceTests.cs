using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.CandidateCredential;

/// <summary>The staff side: the wallet is reached through the candidate, the credential must be that person's, viewing the file and verifying or rejecting are audited, and a review tells the candidate.</summary>
public class StaffCredentialServiceTests : CredentialTestBase
{
    public StaffCredentialServiceTests() => SignInAs(UserId);

    private int AuditCount(Guid credentialId, AuditActionConstants action)
    {
        using var context = OpenTenantContext();
        return context.AuditEntry.Count(x => x.SubjectType == AuditSubjectTypeConstants.CandidateCredential && x.SubjectId == credentialId && x.Action == action);
    }

    [Fact]
    public async Task List_ShowsTheCandidatesWallet_ForEveryApplicationOfThatEmail_AndNothingElse()
    {
        var first = SeedTicket();
        var second = SeedTicket();
        var other = SeedTicket(Other);
        var mine = await Upload(Bls, Today.AddDays(90));
        SignInCandidate(Other);
        var theirs = await Upload(StateLicence, Today.AddDays(90));
        SignInCandidate(CandidateEmail);

        var viaFirst = (await BuildStaff().List(first.CandidateId)).Items;
        var viaSecond = (await BuildStaff().List(second.CandidateId)).Items;
        var viaOther = (await BuildStaff().List(other.CandidateId)).Items;

        Assert.Equal([mine.Id], viaFirst.Select(x => x.Id));
        Assert.Equal([mine.Id], viaSecond.Select(x => x.Id));
        Assert.Equal([theirs.Id], viaOther.Select(x => x.Id));
    }

    [Fact]
    public async Task List_ForACandidateWithNoWalletOrNoEmail_IsEmpty_AndForAnUnknownCandidateIsNotFound()
    {
        var noWallet = SeedTicket();
        var noEmail = SeedTicket(candidateEmail: null);

        Assert.Empty((await BuildStaff().List(noWallet.CandidateId)).Items);
        Assert.Empty((await BuildStaff().List(noEmail.CandidateId)).Items);
        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildStaff().List(Guid.NewGuid()));
    }

    [Fact]
    public async Task Get_AndGetFile_NeedTheRightCandidate_AndAreAudited()
    {
        var mine = SeedTicket();
        var other = SeedTicket(Other);
        var credential = await Upload(Bls, Today.AddDays(90));

        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildStaff().Get(other.CandidateId, credential.Id));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildStaff().GetFile(other.CandidateId, credential.Id));
        Assert.Equal(0, AuditCount(credential.Id, AuditActionConstants.View));

        var viewed = await BuildStaff().Get(mine.CandidateId, credential.Id);
        var file = await BuildStaff().GetFile(mine.CandidateId, credential.Id);

        Assert.Equal(credential.Id, viewed.Id);
        Assert.Equal(Docs.Store.Values.Single().Bytes, file.Bytes);
        Assert.Equal(2, AuditCount(credential.Id, AuditActionConstants.View));
    }

    [Fact]
    public async Task Verify_RecordsTheReviewer_Audits_AndTellsTheCandidate()
    {
        var seeded = SeedTicket();
        var credential = await Upload(Bls, Today.AddDays(90));

        var verified = await BuildStaff().Verify(seeded.CandidateId, credential.Id);

        Assert.Equal(CandidateCredentialStatusConstants.Verified, verified.Status);
        Assert.Equal(UserId, verified.ReviewedByUserId);
        Assert.Equal("Jane Doe", verified.ReviewedByName);
        Assert.NotNull(verified.ReviewedAt);
        Assert.Equal(1, AuditCount(credential.Id, AuditActionConstants.Update));
        var note = Assert.Single(RowsOf(PartyOf(CandidateEmail)), x => x.Type == NotificationTypeConstants.DocumentReviewed);
        Assert.Equal("Document verified", note.Title);
        Assert.Equal($"/candidate/credentials/{credential.Id}", note.DataJson["route"]);
        Assert.Equal("Verified", note.DataJson["status"]);
    }

    [Fact]
    public async Task Verify_OfAnAlreadyVerifiedCredential_ChangesAndSendsNothing()
    {
        var seeded = SeedTicket();
        var credential = await Upload(Bls, Today.AddDays(90));
        await BuildStaff().Verify(seeded.CandidateId, credential.Id);

        await BuildStaff().Verify(seeded.CandidateId, credential.Id);

        Assert.Equal(1, AuditCount(credential.Id, AuditActionConstants.Update));
        Assert.Single(Rows(), x => x.Type == NotificationTypeConstants.DocumentReviewed);
    }

    [Fact]
    public async Task Reject_NeedsAReason_StoresIt_ShowsItToTheCandidate_AndNotifiesWithIt()
    {
        var seeded = SeedTicket();
        var credential = await Upload(Bls, Today.AddDays(90), null, null);

        await Assert.ThrowsAsync<RequestValidationException>(() => BuildStaff().Reject(seeded.CandidateId, credential.Id, new RejectCredentialModel { Reason = "   " }));

        var rejected = await BuildStaff().Reject(seeded.CandidateId, credential.Id, new RejectCredentialModel { Reason = "  The photo is unreadable.  " });

        Assert.Equal(CandidateCredentialStatusConstants.Rejected, rejected.Status);
        Assert.Equal("The photo is unreadable.", rejected.RejectionReason);
        Assert.Equal(1, AuditCount(credential.Id, AuditActionConstants.Update));
        Assert.Equal("The photo is unreadable.", (await BuildWallet().Get(credential.Id)).RejectionReason);
        var note = Assert.Single(Rows(), x => x.Type == NotificationTypeConstants.DocumentReviewed);
        Assert.Equal("Document needs your attention", note.Title);
        Assert.Equal("Your BLS was not accepted: The photo is unreadable. Please upload it again.", note.Body);
        Assert.Equal(PartyOf(CandidateEmail), note.PartyId);
        AssertGeneric(note);
    }

    [Fact]
    public async Task VerifyAndReject_OfSomeoneElsesCredential_AreNotFound_AndChangeNothing()
    {
        var other = SeedTicket(Other);
        SeedTicket();
        var credential = await Upload(Bls, Today.AddDays(90));

        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildStaff().Verify(other.CandidateId, credential.Id));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildStaff().Reject(other.CandidateId, credential.Id, new RejectCredentialModel { Reason = "no" }));

        Assert.Equal(CandidateCredentialStatusConstants.Submitted, Row(credential.Id).Status);
        Assert.Empty(Rows());
    }

    [Fact]
    public async Task AReplacedFile_AfterARejection_ComesBackToReviewAsSubmitted()
    {
        var seeded = SeedTicket();
        var credential = await Upload(Bls, Today.AddDays(90), null, null);
        await BuildStaff().Reject(seeded.CandidateId, credential.Id, new RejectCredentialModel { Reason = "blurry" });

        await BuildWallet().Update(credential.Id, new UpdateCandidateCredentialModel
        {
            Details = new CredentialDetailsModel { ExpiresOn = Today.AddDays(90) },
            File = new CredentialFileUploadModel { FileName = "new.pdf", ContentType = "application/pdf", Content = Pdf(400) },
        });

        var staffView = (await BuildStaff().List(seeded.CandidateId)).Items.Single();
        Assert.Equal(CandidateCredentialStatusConstants.Submitted, staffView.Status);
        Assert.Null(staffView.RejectionReason);
    }
}
