using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.CandidateCredential;

/// <summary>The checklist on the candidate's application detail: the "N of M done" rule (Submitted or Verified and not expired, required items only), the best credential of a type, whose wallet is read and what is exposed.</summary>
public class CredentialChecklistTests : CredentialTestBase
{
    private static readonly string[] AllThree = [StateLicence, Bls, Mmr];

    private async Task<Seeded> JobAsking(params string[] types)
    {
        var seeded = SeedTicket();
        await Require(seeded.JobId, types.Select(x => (x, true)).ToArray());
        return seeded;
    }

    private async Task Require(Guid jobId, params (string Type, bool Required)[] items)
        => await GetService<JobCredentialRequirementService>().Replace(jobId, new SetJobCredentialRequirementsModel
        {
            Items = items.Select(x => new JobCredentialRequirementInputModel { CredentialTypeId = TypeId(x.Type), IsRequired = x.Required }).ToList(),
        });

    private async Task<CredentialChecklistModel> Checklist(Guid ticketId) => (await BuildApplications().Get(ticketId)).CredentialChecklist;

    private async Task<Guid> Upload(string type, DateOnly? expires, CandidateCredentialStatusConstants? status = null, string? reason = null)
    {
        var created = await BuildWallet().Create(NewCredential(TypeId(type), "N-1", "TX", expires));
        if (status != null)
            SetStatus(created.Id, status.Value, reason);

        return created.Id;
    }

    private void SetStatus(Guid id, CandidateCredentialStatusConstants status, string? reason = null)
    {
        using var context = OpenTenantContext();
        var row = context.CandidateCredential.Single(x => x.Id == id);
        row.Status = status;
        row.RejectionReason = reason;
        context.SaveChanges();
    }

    [Fact]
    public async Task AJobThatAsksForNothing_HasAnEmptyChecklist()
    {
        var seeded = SeedTicket();

        var checklist = await Checklist(seeded.TicketId);

        Assert.Empty(checklist.Items);
        Assert.Equal((0, 0, 0), (checklist.RequiredCount, checklist.DoneCount, checklist.VerifiedCount));
    }

    [Fact]
    public async Task WithAnEmptyWallet_EveryItemIsMissing_AndNothingIsDone()
    {
        var seeded = await JobAsking(AllThree);

        var checklist = await Checklist(seeded.TicketId);

        Assert.Equal(3, checklist.Items.Count);
        Assert.All(checklist.Items, x => Assert.Equal(CredentialChecklistStateConstants.Missing, x.State));
        Assert.All(checklist.Items, x => Assert.False(x.IsDone));
        Assert.All(checklist.Items, x => Assert.Null(x.CredentialId));
        Assert.Equal((3, 0, 0), (checklist.RequiredCount, checklist.DoneCount, checklist.VerifiedCount));
    }

    [Fact]
    public async Task SubmittedAndVerified_AreDone_RejectedAndExpiredAreNot()
    {
        var seeded = await JobAsking(StateLicence, Bls, Mmr, "TB test (PPD or QuantiFERON)");
        await Upload(StateLicence, Today.AddDays(400), CandidateCredentialStatusConstants.Verified);
        await Upload(Bls, Today.AddDays(200));
        var rejected = await Upload(Mmr, null, CandidateCredentialStatusConstants.Rejected, "Photo is blurry");
        await Upload("TB test (PPD or QuantiFERON)", Today.AddDays(-2), CandidateCredentialStatusConstants.Verified);

        var checklist = await Checklist(seeded.TicketId);

        var byName = checklist.Items.ToDictionary(x => x.TypeName);
        Assert.Equal(CredentialChecklistStateConstants.Verified, byName[StateLicence].State);
        Assert.Equal(CredentialChecklistStateConstants.Submitted, byName[Bls].State);
        Assert.Equal(CredentialChecklistStateConstants.Rejected, byName[Mmr].State);
        Assert.Equal("Photo is blurry", byName[Mmr].RejectionReason);
        Assert.Equal(rejected, byName[Mmr].CredentialId);
        Assert.Equal(CredentialChecklistStateConstants.Expired, byName["TB test (PPD or QuantiFERON)"].State);
        Assert.Equal(-2, byName["TB test (PPD or QuantiFERON)"].DaysUntilExpiry);
        Assert.Equal((4, 2, 1), (checklist.RequiredCount, checklist.DoneCount, checklist.VerifiedCount));
    }

    [Fact]
    public async Task NiceToHaveItems_AreListedAfterTheRequiredOnes_ButNeverCounted()
    {
        var seeded = SeedTicket();
        await Require(seeded.JobId, (Mmr, false), (StateLicence, true), (Bls, true));
        await Upload(Mmr, null);
        await Upload(Bls, Today.AddDays(90));

        var checklist = await Checklist(seeded.TicketId);

        Assert.Equal([StateLicence, Bls, Mmr], checklist.Items.Select(x => x.TypeName));
        Assert.Equal([true, true, false], checklist.Items.Select(x => x.IsRequired));
        Assert.Equal((2, 1, 0), (checklist.RequiredCount, checklist.DoneCount, checklist.VerifiedCount));
        Assert.True(checklist.Items[2].IsDone);
    }

    [Fact]
    public async Task ADocumentThatIsStillValidButExpiresSoon_IsDone_AndShowsItsDaysLeft()
    {
        var seeded = await JobAsking(Bls);
        await Upload(Bls, Today.AddDays(10), CandidateCredentialStatusConstants.Verified);

        var item = Assert.Single((await Checklist(seeded.TicketId)).Items);

        Assert.True(item.IsDone);
        Assert.Equal(10, item.DaysUntilExpiry);
        Assert.Equal(Today.AddDays(10), item.ExpiresOn);
    }

    [Fact]
    public async Task ADocumentExpiringToday_IsStillDone_TheDayAfterItIsNot()
    {
        var seeded = await JobAsking(Bls);
        await Upload(Bls, Today);

        Assert.True(Assert.Single((await Checklist(seeded.TicketId)).Items).IsDone);
        SetExpiry(OnlyCredential(), Today.AddDays(-1));
        Assert.False(Assert.Single((await Checklist(seeded.TicketId)).Items).IsDone);
    }

    private Guid OnlyCredential()
    {
        using var context = OpenTenantContext();
        return context.CandidateCredential.Single().Id;
    }

    [Fact]
    public async Task TheBestCredentialOfAType_Wins_VerifiedThenSubmittedThenRejectedThenExpired_NewestFirstWithinAState()
    {
        var seeded = await JobAsking(Bls);
        await Upload(Bls, Today.AddDays(-30), CandidateCredentialStatusConstants.Verified); // expired original
        var renewal = await Upload(Bls, Today.AddDays(300)); // renewal under review
        var item = Assert.Single((await Checklist(seeded.TicketId)).Items);
        Assert.Equal((CredentialChecklistStateConstants.Submitted, renewal), (item.State, item.CredentialId));

        SetStatus(renewal, CandidateCredentialStatusConstants.Rejected, "Wrong card");
        item = Assert.Single((await Checklist(seeded.TicketId)).Items);
        Assert.Equal((CredentialChecklistStateConstants.Rejected, "Wrong card"), (item.State, item.RejectionReason));

        SetStatus(renewal, CandidateCredentialStatusConstants.Verified);
        item = Assert.Single((await Checklist(seeded.TicketId)).Items);
        Assert.Equal((CredentialChecklistStateConstants.Verified, renewal), (item.State, item.CredentialId));
    }

    [Fact]
    public async Task TheChecklist_ReadsOnlyTheSignedInCandidatesWallet()
    {
        var mine = await JobAsking(Bls);
        await Upload(Bls, Today.AddDays(90));
        SignInCandidate(Other);
        var theirs = SeedTicket(candidateEmail: Other);
        await Require(theirs.JobId, (Bls, true));

        var checklist = await Checklist(theirs.TicketId);

        Assert.Equal(CredentialChecklistStateConstants.Missing, Assert.Single(checklist.Items).State);
        Assert.Equal(0, checklist.DoneCount);
        SignInCandidate(CandidateEmail);
        Assert.Equal(1, (await Checklist(mine.TicketId)).DoneCount);
    }

    [Fact]
    public async Task TwoApplicationsOfTheSamePerson_ShareOneWallet_ButEachHasItsOwnJobsChecklist()
    {
        var first = await JobAsking(Bls);
        var second = await JobAsking(Bls, Mmr);
        await Upload(Bls, Today.AddDays(90));

        Assert.Equal((1, 1), ((await Checklist(first.TicketId)).RequiredCount, (await Checklist(first.TicketId)).DoneCount));
        Assert.Equal((2, 1), ((await Checklist(second.TicketId)).RequiredCount, (await Checklist(second.TicketId)).DoneCount));
    }

    [Fact]
    public async Task TheChecklist_NeverCarriesTheFileOrItsStorageId()
    {
        var seeded = await JobAsking(Bls);
        await Upload(Bls, Today.AddDays(90));

        var json = System.Text.Json.JsonSerializer.Serialize(await Checklist(seeded.TicketId));

        Assert.DoesNotContain(Docs.Store.Keys.Single().ToString(), json);
        Assert.DoesNotContain("licence.pdf", json);
    }
}
