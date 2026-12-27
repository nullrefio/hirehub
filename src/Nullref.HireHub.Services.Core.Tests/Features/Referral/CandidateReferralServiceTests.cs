using Nullref.HireHub.Services.Core.Features.Auth.Services;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Referral.Models;
using Nullref.HireHub.Services.Core.Features.Referral.Services;
using Nullref.HireHub.Services.Core.Features.Referral.Utilities;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Referral;

/// <summary>Making and listing referral links: the referrer is the session's candidate, the link follows the public career-site URL scheme, and the abuse rules (own address, daily cap, unknown jobs) hold.</summary>
public class CandidateReferralServiceTests : ReferralTestBase
{
    [Fact]
    public async Task ALinkForAJob_HasAnUnguessableCode_AndTheCareerSiteJobUrl()
    {
        var jobId = SeedJob();

        var link = await MakeLink(jobId);

        Assert.Equal(ReferralCodes.Length, link.Code.Length);
        Assert.Matches("^[A-Z2-7]{12}$", link.Code);
        Assert.Equal($"{SiteBase}/careers/{Slug}/jobs/{jobId}?ref={link.Code}", link.Url);
        Assert.Equal(jobId, link.JobId);
        Assert.Equal("ICU RN", link.JobTitle);
        Assert.Equal(ReferralStatusConstants.Created, link.Status);
        var row = ReferralOf(link.Code);
        Assert.Equal(CandidateParty(CandidateEmail), row.ReferrerPartyId);
        Assert.Null(row.TicketId);
    }

    [Fact]
    public async Task AGeneralLink_PointsAtTheCareerSite()
    {
        var link = await MakeLink();

        Assert.Equal($"{SiteBase}/careers/{Slug}?ref={link.Code}", link.Url);
        Assert.Null(link.JobId);
        Assert.Null(link.JobTitle);
    }

    [Fact]
    public async Task TheHint_IsStoredLowerCased_AndOwnAddressIsRefused()
    {
        var link = await MakeLink(hint: "Colleague@Example.com");
        Assert.Equal("colleague@example.com", ReferralOf(link.Code).ReferredEmail);

        var ex = await Assert.ThrowsAsync<CodedUnprocessableException>(() => MakeLink(hint: " NIA@example.com "));
        Assert.Equal("self_referral", ex.Code);
        Assert.Single(Referrals());
    }

    [Fact]
    public async Task AnUnusedLink_IsHandedBackAgain_ForTheSameJobAndHint_ButNotForAnother()
    {
        var jobId = SeedJob();
        var other = SeedJob("ER RN", specialty: "ER");

        var first = await MakeLink(jobId, "a@example.com");
        var again = await MakeLink(jobId, "A@example.com");
        var forAnotherJob = await MakeLink(other, "a@example.com");
        var forAnotherPerson = await MakeLink(jobId, "b@example.com");

        Assert.Equal(first.Id, again.Id);
        Assert.NotEqual(first.Code, forAnotherJob.Code);
        Assert.NotEqual(first.Code, forAnotherPerson.Code);
        Assert.Equal(3, Referrals().Count);
    }

    [Fact]
    public async Task ALinkForAJobThatIsNotOpenAndPosted_IsNotFound_AndWritesNothing()
    {
        var closed = SeedJob("Closed", open: false);
        var unposted = SeedJob("Unposted", posted: false);
        var confidential = SeedJob("Secret", confidential: true);

        foreach (var id in new[] { closed, unposted, confidential, Guid.NewGuid() })
            await Assert.ThrowsAsync<EntityNotFoundException>(() => MakeLink(id));

        Assert.Empty(Referrals());
    }

    [Fact]
    public async Task AtMostTwentyLinksADay_ThenACodedRefusal_AndYesterdaysDoNotCount()
    {
        for (var i = 0; i < CandidateReferralService.DailyLimit; i++)
            await MakeLink(hint: $"p{i}@example.com");

        var ex = await Assert.ThrowsAsync<CodedUnprocessableException>(() => MakeLink(hint: "one-too-many@example.com"));
        Assert.Equal("referral_limit", ex.Code);
        Assert.Equal(CandidateReferralService.DailyLimit, Referrals().Count);

        // An unused link asked for again is not a new one, so it is still answered at the limit.
        Assert.NotNull(await MakeLink(hint: "p3@example.com"));

        using (var context = OpenTenantContext())
        {
            foreach (var row in context.Referral)
                row.CreatedAt = DateTime.UtcNow.AddHours(-25);
            context.SaveChanges();
        }
        serviceConfiguration.TenantContext.ChangeTracker.Clear();

        Assert.NotNull(await MakeLink(hint: "fresh@example.com"));
    }

    [Fact]
    public async Task WithoutAPublicSiteAddress_ThereIsNoLinkToShare()
    {
        var ex = await Assert.ThrowsAsync<CodedUnprocessableException>(() => BuildReferrals(withBaseUrl: false).Create(new CreateCandidateReferralModel()));

        Assert.Equal("career_site_unavailable", ex.Code);
        Assert.Empty(Referrals());
    }

    [Fact]
    public async Task ABadHint_IsAValidationError()
    {
        await Assert.ThrowsAsync<RequestValidationException>(() => MakeLink(hint: "not-an-email"));
    }

    [Fact]
    public async Task NoSession_OrAnotherTenantsSession_CannotCreate()
    {
        Session = new CandidateContextService();
        await Assert.ThrowsAsync<ForbiddenException>(() => MakeLink());

        SignInCandidate(CandidateEmail, Guid.NewGuid());
        await Assert.ThrowsAsync<ForbiddenException>(() => MakeLink());
        Assert.Empty(Referrals());
    }

    [Fact]
    public async Task TheList_IsMyOwn_NewestFirst_WithLinkAndStatus()
    {
        var jobId = SeedJob();
        var first = await MakeLink(jobId);
        await Task.Delay(5);
        var second = await MakeLink();

        SignInCandidate("someone.else@example.com");
        var theirs = await MakeLink(hint: "x@example.com");
        Assert.Equal([theirs.Id], (await BuildReferrals().List()).Items.Select(x => x.Id));

        SignInCandidate(CandidateEmail);
        var list = await BuildReferrals().List();

        Assert.Equal([second.Id, first.Id], list.Items.Select(x => x.Id));
        Assert.Equal(first.Url, list.Items[1].Url);
        Assert.Equal("ICU RN", list.Items[1].JobTitle);
    }

    [Fact]
    public async Task TheList_ShowsAHiredReferralAsHired_EvenBeforeTheSweepRecordedIt()
    {
        var jobId = SeedJob();
        var link = await MakeLink(jobId);
        var applied = await Apply(jobId, link.Code);

        Assert.Equal(ReferralStatusConstants.Applied, (await BuildReferrals().List()).Items.Single().Status);

        Hire(applied.TicketId);

        Assert.Equal(ReferralStatusConstants.Hired, (await BuildReferrals().List()).Items.Single().Status);
        Assert.Equal(ReferralStatusConstants.Applied, ReferralOf(link.Code).Status);
    }

    [Fact]
    public async Task APersonWhoNeverMadeALink_GetsAnEmptyList_AndNoPartyIsCreatedByLooking()
    {
        SignInCandidate("brand.new@example.com");

        var list = await BuildReferrals().List();

        Assert.Empty(list.Items);
        using var context = OpenTenantContext();
        Assert.DoesNotContain(context.Party, x => x.CandidateEmail == "brand.new@example.com");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("short")]
    [InlineData("ABCDEFGHIJK0")] // 0 is not in the alphabet
    [InlineData("ABCDEFGHIJKLM")] // 13 characters
    public void AMalformedCode_NeverNormalizes(string? raw) => Assert.Null(ReferralCodes.Normalize(raw));

    [Fact]
    public void ACode_NormalizesCaseAndPastedSeparators_AndGeneratedCodesDoNotRepeat()
    {
        Assert.Equal("ABCDEFGHJKLM", ReferralCodes.Normalize(" abcd-efgh jklm "));

        var codes = Enumerable.Range(0, 2000).Select(_ => ReferralCodes.Generate()).ToHashSet();
        Assert.Equal(2000, codes.Count);
        Assert.All(codes, c => Assert.NotNull(ReferralCodes.Normalize(c)));
    }
}
