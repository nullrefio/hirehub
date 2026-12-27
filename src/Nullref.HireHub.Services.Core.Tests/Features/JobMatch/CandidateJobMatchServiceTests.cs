using Nullref.HireHub.Services.Core.Features.CandidateAvailability.Models;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Models;
using Nullref.HireHub.Services.Core.Features.Notification.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.JobMatch;

/// <summary>Job matches and "I'm interested": the list is the candidate's own (session), ranked with reasons and paged; interest goes through the career-site apply service, once per job.</summary>
public class CandidateJobMatchServiceTests : JobMatchTestBase
{
    [Fact]
    public async Task WithoutAnAvailability_TheListIsEmpty_AndSaysSo()
    {
        SeedJob();

        var page = await BuildMatches().List(1);

        Assert.False(page.HasAvailability);
        Assert.Empty(page.Items);
        Assert.False(page.HasMore);
    }

    [Fact]
    public async Task TheList_HoldsOnlyOpenPostedPublicJobs_ThatFitWhatTheCandidateSaid_BestFirst_WithReasons()
    {
        await BuildAvailability().Save(new SaveCandidateAvailabilityModel
        {
            Windows = [new AvailabilityWindowModel { From = Today.AddDays(20), To = Today.AddDays(200) }],
            PreferredStates = ["TX"], Specialties = ["ICU"], Shift = CandidateShiftPreferenceConstants.Night,
        });
        var best = SeedJob("ICU nights Dallas", startDate: DateTime.UtcNow.AddDays(40), weeks: 13, shift: "Nights");
        var plain = SeedJob("ICU Houston", location: "Houston, TX");
        SeedJob("ER Dallas", specialty: "ER");
        SeedJob("ICU Boston", location: "Boston, MA");
        SeedJob("ICU later", startDate: DateTime.UtcNow.AddDays(400), weeks: 13);
        SeedJob("ICU unposted", posted: false);
        SeedJob("ICU closed", open: false);
        SeedJob("ICU confidential", confidential: true);
        SeedJob("ICU on another site", externalUrl: "https://example.com/job/1");

        var page = await BuildMatches().List(1);

        Assert.True(page.HasAvailability);
        Assert.Equal([best, plain], page.Items.Select(x => x.JobId));
        Assert.True(page.Items[0].Score > page.Items[1].Score);
        Assert.Contains(page.Items[0].MatchReasons, r => r.StartsWith("Your specialty"));
        Assert.Contains(page.Items[0].MatchReasons, r => r.StartsWith("Fits your dates"));
        Assert.Contains("Night shift", page.Items[0].MatchReasons);
        Assert.Equal("ICU nights Dallas", page.Items[0].Title);
        Assert.All(page.Items, x => Assert.False(x.AlreadyInterested));
    }

    [Fact]
    public async Task TheList_IsPaged25ToAPage()
    {
        await BuildAvailability().Save(Open());
        for (var i = 0; i < 30; i++)
            SeedJob($"Job {i}", postedAt: DateTime.UtcNow.AddMinutes(-i));
        var service = BuildMatches();

        var first = await service.List(1);
        var second = await service.List(2);

        Assert.Equal(25, first.Items.Count);
        Assert.True(first.HasMore);
        Assert.Equal(5, second.Items.Count);
        Assert.False(second.HasMore);
        Assert.Equal(30, first.Items.Concat(second.Items).Select(x => x.JobId).Distinct().Count());
        Assert.Equal("Job 0", first.Items[0].Title);   // newest first when the score ties
    }

    [Fact]
    public async Task AJobTheCandidateAlreadyAppliedFor_IsFlagged_WithItsApplication_AndSomeoneElsesApplicationIsNot()
    {
        await BuildAvailability().Save(Open());
        var seeded = SeedTicket(CandidateEmail);
        var other = SeedTicket("someone@example.com", jobTitle: "Other");
        using (var context = OpenTenantContext())
        {
            foreach (var jobId in new[] { seeded.JobId, other.JobId })
            {
                var job = context.Job.Single(x => x.Id == jobId);
                job.IsPosted = true;
                job.PostedAt = DateTime.UtcNow;
            }

            context.SaveChanges();
        }

        var page = await BuildMatches().List(1);

        var mine = page.Items.Single(x => x.JobId == seeded.JobId);
        Assert.True(mine.AlreadyInterested);
        Assert.Equal(seeded.TicketId, mine.ApplicationId);
        Assert.False(page.Items.Single(x => x.JobId == other.JobId).AlreadyInterested);
    }

    [Fact]
    public async Task AnotherCandidatesAvailability_IsNeverUsed()
    {
        SignInCandidate(Other);
        await BuildAvailability().Save(new SaveCandidateAvailabilityModel { Windows = [], PreferredStates = ["TX"], Specialties = ["ICU"] });
        SeedJob();
        SignInCandidate(CandidateEmail);

        var page = await BuildMatches().List(1);

        Assert.False(page.HasAvailability);
        Assert.Empty(page.Items);
    }

    [Fact]
    public async Task ASessionOfAnotherTenant_SeesNothing_AndCannotShowInterest()
    {
        await BuildAvailability().Save(Open());
        var jobId = SeedJob();
        SeedProfile();
        SignInCandidate(CandidateEmail, Guid.NewGuid());

        Assert.Empty((await BuildMatches().List(1)).Items);
        await Assert.ThrowsAsync<ForbiddenException>(() => BuildMatches().Interest(jobId));
        Assert.Equal(0, TicketCount(jobId));
    }

    // ---------- interest ----------

    [Fact]
    public async Task Interest_AppliesWithTheProfileOnFile_AsATicketOnTheJob_LabelledAsTheApp_AndTheOwnersAreNotified()
    {
        var jobId = SeedJob(recruiter: UserId);
        var candidateId = SeedProfile();

        var result = await BuildMatches().Interest(jobId);

        Assert.False(result.AlreadyInterested);
        Assert.Equal(jobId, result.JobId);
        using var context = OpenTenantContext();
        var ticket = context.Ticket.Single(x => x.JobId == jobId);
        Assert.Equal(result.ApplicationId, ticket.Id);
        Assert.Equal(candidateId, ticket.CandidateId);
        Assert.Equal("Mobile app", ticket.Source);
        Assert.Equal(1, context.Candidate.Count(x => x.Email == CandidateEmail));
        Assert.Contains(context.TicketStageTransition, x => x.TicketId == ticket.Id && x.FromStageId == null);
        var note = Assert.Single(Rows(), x => x.Type == NotificationTypeConstants.NewApplicant);
        Assert.Equal(StaffParty(UserId), note.PartyId);
    }

    [Fact]
    public async Task Interest_IsIdempotent_PerCandidateAndJob()
    {
        var jobId = SeedJob(recruiter: UserId);
        SeedProfile();
        var service = BuildMatches();

        var first = await service.Interest(jobId);
        var second = await service.Interest(jobId);

        Assert.True(second.AlreadyInterested);
        Assert.Equal(first.ApplicationId, second.ApplicationId);
        Assert.Equal(1, TicketCount(jobId));
        Assert.Single(Rows(), x => x.Type == NotificationTypeConstants.NewApplicant);
    }

    [Fact]
    public async Task Interest_AfterApplyingAnotherWay_ReturnsThatApplication()
    {
        var seeded = SeedTicket(CandidateEmail);
        using (var context = OpenTenantContext())
        {
            context.Job.Single(x => x.Id == seeded.JobId).IsPosted = true;
            context.SaveChanges();
        }

        var result = await BuildMatches().Interest(seeded.JobId);

        Assert.True(result.AlreadyInterested);
        Assert.Equal(seeded.TicketId, result.ApplicationId);
        Assert.Equal(1, TicketCount(seeded.JobId));
    }

    [Fact]
    public async Task Interest_WithoutAResumeOnFile_Is422_ResumeRequired_AndCreatesNothing()
    {
        var jobId = SeedJob();
        SeedProfile(resume: false);

        var error = await Assert.ThrowsAsync<CodedUnprocessableException>(() => BuildMatches().Interest(jobId));

        Assert.Equal("resume_required", error.Code);
        Assert.Contains("resume", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, TicketCount(jobId));
    }

    [Fact]
    public async Task Interest_ForSomeoneWithNoCandidateRowAtAll_AlsoAsksForAResume()
    {
        var jobId = SeedJob();

        var error = await Assert.ThrowsAsync<CodedUnprocessableException>(() => BuildMatches().Interest(jobId));

        Assert.Equal("resume_required", error.Code);
    }

    [Fact]
    public async Task Interest_WhenAnotherRowOfThePersonHasTheResume_UsesIt()
    {
        var jobId = SeedJob();
        SeedProfile(resume: false);
        SeedProfile(resume: true);

        var result = await BuildMatches().Interest(jobId);

        Assert.False(result.AlreadyInterested);
        Assert.Equal(1, TicketCount(jobId));
    }

    [Fact]
    public async Task Interest_InAJobThatAsksRequiredQuestions_Is422_QuestionsRequired()
    {
        var jobId = SeedJob();
        SeedProfile();
        using (var context = OpenTenantContext())
        {
            var field = new TenantEntity.CustomField { Name = "License number", Type = CustomFieldTypeConstants.Text, IsRequired = true };
            context.CustomField.Add(field);
            context.JobCustomField.Add(new TenantEntity.JobCustomField { JobId = jobId, CustomFieldId = field.Id, DisplayOrder = 0 });
            context.SaveChanges();
        }

        var error = await Assert.ThrowsAsync<CodedUnprocessableException>(() => BuildMatches().Interest(jobId));

        Assert.Equal("questions_required", error.Code);
        Assert.Equal(0, TicketCount(jobId));
    }

    [Theory]
    [InlineData(false, true, false, false)]
    [InlineData(true, false, false, false)]
    [InlineData(true, true, true, false)]
    [InlineData(true, true, false, true)]
    public async Task Interest_InAJobThatIsNotOpenAndPostedAndPublic_Is404(bool posted, bool open, bool confidential, bool external)
    {
        var jobId = SeedJob(posted: posted, open: open, confidential: confidential, externalUrl: external ? "https://example.com/x" : null);
        SeedProfile();

        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildMatches().Interest(jobId));
        Assert.Equal(0, TicketCount(jobId));
    }

    [Fact]
    public async Task Interest_InAJobThatDoesNotExist_Is404()
    {
        SeedProfile();

        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildMatches().Interest(Guid.NewGuid()));
    }

    [Fact]
    public async Task Interest_OnABlocklistedEmail_IsRefused_WithACodedError()
    {
        var jobId = SeedJob();
        SeedProfile();
        using (var context = OpenTenantContext())
        {
            context.SpamBlocklistEntry.Add(new TenantEntity.SpamBlocklistEntry { Type = SpamBlocklistEntryTypeConstants.Email, Value = CandidateEmail, AddedByUserId = Guid.NewGuid() });
            context.SaveChanges();
        }

        var error = await Assert.ThrowsAsync<CodedUnprocessableException>(() => BuildMatches().Interest(jobId));

        Assert.Equal("not_accepting", error.Code);
    }

    [Fact]
    public async Task Interest_AfterARejection_MayApplyAgain_LikeOnTheCareerSite()
    {
        var seeded = SeedTicket(CandidateEmail);
        using (var context = OpenTenantContext())
        {
            context.Job.Single(x => x.Id == seeded.JobId).IsPosted = true;
            var rejected = new TenantEntity.PipelineStage { PipelineId = context.Job.Single(x => x.Id == seeded.JobId).PipelineId, Name = "Rejected", Ordinal = 99, Kind = StageKindConstants.Rejected };
            context.PipelineStage.Add(rejected);
            context.Ticket.Single(x => x.Id == seeded.TicketId).CurrentStageId = rejected.Id;
            context.Candidate.Single(x => x.Id == seeded.CandidateId).ResumeUrl = Guid.NewGuid().ToString("N");
            context.SaveChanges();
        }
        serviceConfiguration.TenantContext.ChangeTracker.Clear();

        var result = await BuildMatches().Interest(seeded.JobId);

        Assert.False(result.AlreadyInterested);
        Assert.NotEqual(seeded.TicketId, result.ApplicationId);
        Assert.Equal(2, TicketCount(seeded.JobId));
    }
}
