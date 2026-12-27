using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.Submittal.Models;
using Nullref.HireHub.Services.Core.Features.Submittal.Services;
using Nullref.HireHub.Services.Core.Features.Workflow.Services;
using Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;
using Nullref.Common.ModelBases.Models;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Submittal;

/// <summary>
/// Chunk 58b: the Submittals list. The clock is the board-signals one (2026-09-30 12:00 UTC). Covers the awaiting / "No reply" rule at its edges and with the company's own window, every filter, the order, paging, who is "mine",
/// search, visibility (a confidential job is left out for someone who cannot see it) and that no rate ever leaves the list.
/// </summary>
public class SubmittalListTests : BoardSignalsTestBase
{
    private sealed class FixedClockSubmittalService(IServiceConfiguration serviceConfiguration, IJobAuthorizationService jobAuthorizationService, IAuditService auditService, ITransitionRuleEvaluationService rules)
        : SubmittalService(serviceConfiguration, jobAuthorizationService, auditService, rules)
    {
        protected override DateTime NowUtc() => Now;
    }

    private SubmittalService Service() => GetService<FixedClockSubmittalService>(GetJobAuthorizationService(), GetService<AuditService>(), GetEnforcingTransitionRuleEvaluationService());

    private Task<PaginatedResponseModel<SubmittalListItemModel>> List(SubmittalListQueryModel? query = null) => Service().List(query ?? new SubmittalListQueryModel { PageSize = 50 });

    private sealed record Setup(World World, Guid ClientId, Guid FacilityId, Guid ContactId);

    /// <summary>The world's job placed at a facility of a client, with one contact.</summary>
    private Setup SeedClientAndFacility(World world, string clientName = "Mercy Health", string facilityName = "Mercy General", string contactFirst = "Jo")
    {
        using var context = OpenTenantContext();
        var client = new TenantEntity.Client { Name = clientName };
        context.Client.Add(client);
        var facility = new TenantEntity.Facility { ClientId = client.Id, Name = facilityName };
        context.Facility.Add(facility);
        var contact = new TenantEntity.ClientContact { ClientId = client.Id, FacilityId = facility.Id, FirstName = contactFirst, LastName = "Ortiz" };
        context.ClientContact.Add(contact);
        context.Job.Single(x => x.Id == world.JobId).FacilityId = facility.Id;
        context.SaveChanges();
        return new Setup(world, client.Id, facility.Id, contact.Id);
    }

    private Guid Submit(Guid ticketId, SubmittalStatusConstants status, double hoursAgo, Guid? by = null, Guid? contactId = null, decimal? bill = null)
    {
        using var context = OpenTenantContext();
        var submittal = new TenantEntity.Submittal
        {
            TicketId = ticketId, SubmittedAt = Now.AddHours(-hoursAgo), SubmittedByUserId = by ?? Guid.NewGuid(), Status = status,
            ClientContactId = contactId, BillRatePresented = bill, PayRatePresented = bill == null ? null : bill - 20,
            ClientRespondedAt = status is SubmittalStatusConstants.Sent or SubmittalStatusConstants.ClientReviewing ? null : Now.AddHours(-hoursAgo + 5),
        };
        context.Submittal.Add(submittal);
        context.SaveChanges();
        return submittal.Id;
    }

    private Guid Candidate(World world, string first) => SeedTicket(world, candidateId: SeedCandidate(first, "Nurse"));

    // ---- the awaiting / no-reply flag

    [Fact]
    public async Task List_FlagsAwaitingAndNoReply_WithWholeDaysWaiting()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var edge = Submit(Candidate(world, "Edge"), SubmittalStatusConstants.Sent, hoursAgo: 48);
        var late = Submit(Candidate(world, "Late"), SubmittalStatusConstants.Sent, hoursAgo: 49);
        var reviewing = Submit(Candidate(world, "Reviewing"), SubmittalStatusConstants.ClientReviewing, hoursAgo: 125);
        var fresh = Submit(Candidate(world, "Fresh"), SubmittalStatusConstants.Sent, hoursAgo: 3);
        var answered = Submit(Candidate(world, "Answered"), SubmittalStatusConstants.InterviewRequested, hoursAgo: 300);
        var withdrawn = Submit(Candidate(world, "Withdrawn"), SubmittalStatusConstants.Withdrawn, hoursAgo: 300);

        var items = (await List()).Items.ToDictionary(x => x.Id);

        Assert.Equal((true, false, 2), (items[edge].IsAwaiting, items[edge].IsNoReply, items[edge].DaysWaiting ?? -1));
        Assert.Equal((true, true, 2), (items[late].IsAwaiting, items[late].IsNoReply, items[late].DaysWaiting ?? -1));
        Assert.Equal((true, true, 5), (items[reviewing].IsAwaiting, items[reviewing].IsNoReply, items[reviewing].DaysWaiting ?? -1));
        Assert.Equal((true, false, 0), (items[fresh].IsAwaiting, items[fresh].IsNoReply, items[fresh].DaysWaiting ?? -1));
        Assert.Equal((false, false, (int?)null), (items[answered].IsAwaiting, items[answered].IsNoReply, items[answered].DaysWaiting));
        Assert.Equal((false, false, (int?)null), (items[withdrawn].IsAwaiting, items[withdrawn].IsNoReply, items[withdrawn].DaysWaiting));
    }

    [Fact]
    public async Task List_NoReplyUsesTheCompanysFeedbackHours()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        using (var context = OpenTenantContext())
        {
            context.Company.Add(new TenantEntity.Company { Name = "Acme", SubmittalFeedbackHours = 24 });
            context.SaveChanges();
        }

        var late = Submit(Candidate(world, "Late"), SubmittalStatusConstants.Sent, hoursAgo: 25);
        var edge = Submit(Candidate(world, "Edge"), SubmittalStatusConstants.Sent, hoursAgo: 24);

        var all = await List();
        var noReply = await List(new SubmittalListQueryModel { NoReply = true, PageSize = 50 });

        Assert.True(all.Items.Single(x => x.Id == late).IsNoReply);
        Assert.False(all.Items.Single(x => x.Id == edge).IsNoReply);
        Assert.Equal([late], noReply.Items.Select(x => x.Id));
    }

    // ---- filters, order, paging

    [Fact]
    public async Task List_AwaitingFilter_KeepsEveryWaitingSubmittal_OldestFirst_AndNoReplyKeepsOnlyThePastTheWindowOnes()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var three = Submit(Candidate(world, "Three"), SubmittalStatusConstants.Sent, hoursAgo: 72);
        var five = Submit(Candidate(world, "Five"), SubmittalStatusConstants.ClientReviewing, hoursAgo: 120);
        var fresh = Submit(Candidate(world, "Fresh"), SubmittalStatusConstants.Sent, hoursAgo: 5);
        Submit(Candidate(world, "Declined"), SubmittalStatusConstants.Declined, hoursAgo: 200);
        Submit(Candidate(world, "Withdrawn"), SubmittalStatusConstants.Withdrawn, hoursAgo: 200);

        var awaiting = await List(new SubmittalListQueryModel { Awaiting = true, PageSize = 50 });
        var noReply = await List(new SubmittalListQueryModel { NoReply = true, PageSize = 50 });

        Assert.Equal([five, three, fresh], awaiting.Items.Select(x => x.Id));
        Assert.Equal(3, awaiting.TotalItems);
        Assert.Equal([five, three], noReply.Items.Select(x => x.Id));
    }

    [Fact]
    public async Task List_WithoutFilters_IsNewestFirst_AndPages()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var ids = new List<Guid>();
        for (var i = 5; i >= 1; i--)
            ids.Add(Submit(Candidate(world, $"N{i}"), SubmittalStatusConstants.Sent, hoursAgo: i * 10));   // N5 oldest ... N1 newest

        var first = await List(new SubmittalListQueryModel { PageSize = 2, PageNumber = 1 });
        var last = await List(new SubmittalListQueryModel { PageSize = 2, PageNumber = 3 });

        Assert.Equal(5, first.TotalItems);
        Assert.Equal(2, first.PageSize);
        Assert.Equal([ids[4], ids[3]], first.Items.Select(x => x.Id));
        Assert.Equal([ids[0]], last.Items.Select(x => x.Id));
    }

    [Fact]
    public async Task List_StatusFilter_AndTheDateRange_FromInclusive_ToExclusive()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var declined = Submit(Candidate(world, "Declined"), SubmittalStatusConstants.Declined, hoursAgo: 100);
        Submit(Candidate(world, "Sent"), SubmittalStatusConstants.Sent, hoursAgo: 100);
        var onFrom = Submit(Candidate(world, "OnFrom"), SubmittalStatusConstants.Sent, hoursAgo: 72);
        var inside = Submit(Candidate(world, "Inside"), SubmittalStatusConstants.Sent, hoursAgo: 60);
        Submit(Candidate(world, "OnTo"), SubmittalStatusConstants.Sent, hoursAgo: 48);

        var byStatus = await List(new SubmittalListQueryModel { Status = SubmittalStatusConstants.Declined, PageSize = 50 });
        var range = await List(new SubmittalListQueryModel { From = Now.AddHours(-72), To = Now.AddHours(-48), PageSize = 50 });

        Assert.Equal([declined], byStatus.Items.Select(x => x.Id));
        Assert.Equal([inside, onFrom], range.Items.Select(x => x.Id));
    }

    [Fact]
    public async Task List_ClientFilter_KeepsOnlyJobsAtThatClientsFacilities()
    {
        SignInAsAdmin();
        var mercyWorld = SeedWorld(jobTitle: "ICU RN");
        var mercy = SeedClientAndFacility(mercyWorld);
        var otherWorld = SeedWorld(jobTitle: "ER RN");
        SeedClientAndFacility(otherWorld, "Other Health", "Other General", "Zed");
        var noFacility = SeedWorld(jobTitle: "Legacy");
        var inMercy = Submit(Candidate(mercyWorld, "A"), SubmittalStatusConstants.Sent, hoursAgo: 5);
        Submit(Candidate(otherWorld, "B"), SubmittalStatusConstants.Sent, hoursAgo: 5);
        Submit(Candidate(noFacility, "C"), SubmittalStatusConstants.Sent, hoursAgo: 5);

        var list = await List(new SubmittalListQueryModel { ClientId = mercy.ClientId, PageSize = 50 });

        Assert.Equal([inMercy], list.Items.Select(x => x.Id));
    }

    [Fact]
    public async Task List_Mine_IsWhatISentOrWhatSitsOnMyTicketsAndJobs()
    {
        var me = SignInAsAdmin();
        var world = SeedWorld(jobTitle: "Mine job");
        var otherWorld = SeedWorld(jobTitle: "Their job");
        using (var context = OpenTenantContext())
        {
            context.Job.Single(x => x.Id == world.JobId).RecruiterUserId = me;
            context.SaveChanges();
        }

        var someoneElse = SeedUser("Olga");
        var sentByMe = Submit(Candidate(otherWorld, "Sent"), SubmittalStatusConstants.Sent, hoursAgo: 5, by: me);
        var onMyJob = Submit(Candidate(world, "OnMyJob"), SubmittalStatusConstants.Sent, hoursAgo: 6, by: someoneElse);
        var assigned = SeedTicket(otherWorld, candidateId: SeedCandidate("Assigned", "Nurse"));
        using (var context = OpenTenantContext())
        {
            context.Ticket.Single(x => x.Id == assigned).AssignedToUserId = me;
            context.SaveChanges();
        }

        var onMyTicket = Submit(assigned, SubmittalStatusConstants.Sent, hoursAgo: 7, by: someoneElse);
        Submit(Candidate(otherWorld, "Theirs"), SubmittalStatusConstants.Sent, hoursAgo: 8, by: someoneElse);

        var mine = await List(new SubmittalListQueryModel { Mine = true, PageSize = 50 });
        var everyone = await List(new SubmittalListQueryModel { PageSize = 50 });

        Assert.Equal([sentByMe, onMyJob, onMyTicket], mine.Items.Select(x => x.Id));
        Assert.Equal(4, everyone.TotalItems);
    }

    [Fact]
    public async Task List_Search_MatchesCandidateJobFacilityAndClient_CaseInsensitively()
    {
        SignInAsAdmin();
        var world = SeedWorld(jobTitle: "ICU Night RN");
        SeedClientAndFacility(world, "Mercy Health", "Riverside Campus");
        var other = SeedWorld(jobTitle: "Radiology Tech");
        var ada = Submit(SeedTicket(world), SubmittalStatusConstants.Sent, hoursAgo: 5);
        var grace = Submit(SeedTicket(other, candidateId: SeedCandidate("Grace", "Hopper")), SubmittalStatusConstants.Sent, hoursAgo: 6);

        async Task<List<Guid>> Ids(string search) => (await List(new SubmittalListQueryModel { Search = search, PageSize = 50 })).Items.Select(x => x.Id).ToList();

        Assert.Equal([ada], await Ids("LOVELACE"));
        Assert.Equal([grace], await Ids("hopper"));
        Assert.Equal([ada], await Ids("icu night"));
        Assert.Equal([ada], await Ids("riverside"));
        Assert.Equal([ada], await Ids("mercy"));
        Assert.Empty(await Ids("nobody"));
    }

    // ---- the row

    [Fact]
    public async Task List_RowCarriesCandidateJobFacilityClientContactAndSender_AndNoRate()
    {
        SignInAsAdmin();
        var me = SeedUser("Devon");

        var world = SeedWorld(jobTitle: "ICU Night RN");
        var setup = SeedClientAndFacility(world);
        var ticket = SeedTicket(world);
        var id = Submit(ticket, SubmittalStatusConstants.ClientReviewing, hoursAgo: 80, by: me, contactId: setup.ContactId, bill: 95m);
        using (var context = OpenTenantContext())
        {
            context.Submittal.Single(x => x.Id == id).ClientResponseNote = "They like her";
            context.SaveChanges();
        }

        var item = Assert.Single((await List()).Items);

        Assert.Equal(id, item.Id);
        Assert.Equal(ticket, item.TicketId);
        Assert.Equal(world.CandidateId, item.CandidateId);
        Assert.Equal("Ada Lovelace", item.CandidateName);
        Assert.Equal(world.JobId, item.JobId);
        Assert.Equal("ICU Night RN", item.JobTitle);
        Assert.Equal((setup.FacilityId, "Mercy General"), (item.FacilityId, item.FacilityName));
        Assert.Equal((setup.ClientId, "Mercy Health"), (item.ClientId, item.ClientName));
        Assert.Equal((setup.ContactId, "Jo Ortiz"), (item.ClientContactId, item.ContactName));
        Assert.Equal((me, "Devon User"), (item.SubmittedByUserId, item.SubmittedByName));
        Assert.Equal(Now.AddHours(-80), item.SubmittedAt);
        Assert.Equal(SubmittalStatusConstants.ClientReviewing, item.Status);
        Assert.Equal("They like her", item.ClientResponseNote);
        Assert.DoesNotContain(typeof(SubmittalListItemModel).GetProperties(), p => p.Name.Contains("Rate", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task List_AJobWithOnlyTheFacilityText_ShowsItAsTheFacility_WithNoClient()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        using (var context = OpenTenantContext())
        {
            context.Job.Single(x => x.Id == world.JobId).Facility = "Old Hospital";
            context.SaveChanges();
        }

        Submit(SeedTicket(world), SubmittalStatusConstants.Sent, hoursAgo: 5);

        var item = Assert.Single((await List()).Items);

        Assert.Equal("Old Hospital", item.FacilityName);
        Assert.Null(item.FacilityId);
        Assert.Null(item.ClientId);
        Assert.Null(item.ClientName);
        Assert.Null(item.ContactName);
    }

    [Fact]
    public async Task List_EmptyTenant_IsAnEmptyPage()
    {
        SignInAsAdmin();

        var page = await List();

        Assert.Empty(page.Items);
        Assert.Equal(0, page.TotalItems);
    }

    // ---- visibility

    [Fact]
    public async Task List_LeavesOutAConfidentialJobTheCallerCannotSee_ButAdminSeesIt()
    {
        SignInAsAdmin();
        var open = SeedWorld(jobTitle: "Open job");
        var secret = SeedWorld(confidentialJob: true, jobTitle: "Secret job");
        var visible = Submit(SeedTicket(open), SubmittalStatusConstants.Sent, hoursAgo: 5);
        var hidden = Submit(SeedTicket(secret), SubmittalStatusConstants.Sent, hoursAgo: 6);

        var asAdmin = await List();

        SignInAsUserWithPermissions(PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard);
        var asRecruiter = await List();

        Assert.Equal([visible, hidden], asAdmin.Items.Select(x => x.Id));
        Assert.Equal([visible], asRecruiter.Items.Select(x => x.Id));
        Assert.Equal(1, asRecruiter.TotalItems);
    }

    [Fact]
    public async Task List_ForACallerWithJobScopedAccessOnly_ShowsOnlyThoseJobs_AndNeverAConfidentialOneWithoutAGrant()
    {
        SignInAsAdmin();
        var world = SeedWorld(jobTitle: "Granted job");
        var other = SeedJob(world, title: "Other job");
        var secret = SeedJob(world, confidential: true, title: "Secret job");
        var granted = Submit(SeedTicket(world), SubmittalStatusConstants.Sent, hoursAgo: 5);
        Submit(SeedTicket(world, jobId: other), SubmittalStatusConstants.Sent, hoursAgo: 6);
        Submit(SeedTicket(world, jobId: secret), SubmittalStatusConstants.Sent, hoursAgo: 7);

        var userId = SignInAsUserWithPermissions();
        GrantJobRole(world.JobId, userId);

        var page = await List();

        Assert.Equal([granted], page.Items.Select(x => x.Id));
    }
}
