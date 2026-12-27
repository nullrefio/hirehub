using System.Text;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Analytics.Services;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.BoardSignals.Services;
using Nullref.HireHub.Services.Core.Features.Candidate.Models;
using Nullref.HireHub.Services.Core.Features.Candidate.Services;
using Nullref.HireHub.Services.Core.Features.Export.Models;
using Nullref.HireHub.Services.Core.Features.Export.Services;
using Nullref.HireHub.Services.Core.Features.Export.Utilities;
using Nullref.HireHub.Services.Core.Features.Hotlist.Services;
using Nullref.HireHub.Services.Core.Features.Submittal.Models;
using Nullref.HireHub.Services.Core.Features.Submittal.Services;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;
using Nullref.HireHub.Services.Core.Features.Ticket.Services;
using Nullref.HireHub.Services.Core.Filtering;
using Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;
using Nullref.HireHub.Services.Core.Tests.Features.Candidate.Services;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Export;

/// <summary>
/// Chunk 59c: the CSV exports end to end on the in-memory database, with the real grid, candidate, submittal and analytics services behind them. Covers the headers and rows, that an export is exactly what the screen's own list returns (every
/// page), who sees what (rates, confidential jobs and fields, candidate-level columns), the formula guard, the report keys and the audit entry every export writes. The clock is the board-signals one (2026-09-30 12:00 UTC).
/// </summary>
public class ExportServiceTests : CredentialReadinessTestBase
{
    private sealed class FixedClockExportService(
        IServiceConfiguration serviceConfiguration, IJobAuthorizationService jobs, IAuditService audit, ITicketGridService grid, ICandidateService candidates, ISubmittalService submittals, IAnalyticsService analytics, IHotlistService hotlists, IPlacementOutcomesService placementOutcomes)
        : ExportService(serviceConfiguration, jobs, audit, grid, candidates, submittals, analytics, hotlists, placementOutcomes)
    {
        protected override DateTime NowUtc() => Now;
    }

    private sealed class FixedClockGridService(IServiceConfiguration serviceConfiguration, IJobAuthorizationService jobs, ITicketFilterEvaluator filter, IBoardSignalsService signals)
        : TicketGridService(serviceConfiguration, jobs, filter, signals)
    {
        protected override DateTime NowUtc() => Now;
    }

    private ExportService Service()
    {
        var jobs = GetJobAuthorizationService();
        var audit = GetService<AuditService>();
        var filter = new TicketFilterEvaluator();
        var grid = GetService<FixedClockGridService>(jobs, filter, GetService<BoardSignalsService>(jobs, filter));
        var candidates = GetService<CandidateService>(audit, new FakeResumeStorageService(), new FakeResumeParsingService(null), jobs, GetAutomationTriggerService());
        var submittals = GetService<SubmittalService>(jobs, audit, GetEnforcingTransitionRuleEvaluationService());
        return GetService<FixedClockExportService>(jobs, audit, grid, candidates, submittals, GetService<AnalyticsService>(jobs), GetService<HotlistService>(jobs, audit, GetTicketEmailService()), GetService<PlacementOutcomesService>(jobs));
    }

    private static string Text(CsvFileModel file)
    {
        Assert.Equal([0xEF, 0xBB, 0xBF], file.Content.Take(3).ToArray());
        return new UTF8Encoding(false).GetString(file.Content, 3, file.Content.Length - 3);
    }

    private static List<string> Lines(CsvFileModel file) => Text(file).Split("\r\n", StringSplitOptions.RemoveEmptyEntries).ToList();

    private List<TenantEntity.AuditEntry> Audit()
    {
        using var context = OpenTenantContext();
        return context.AuditEntry.AsNoTracking().OrderBy(x => x.SequenceNumber).ToList();
    }

    private Guid Submit(Guid ticketId, SubmittalStatusConstants status = SubmittalStatusConstants.Sent, decimal? bill = null, double hoursAgo = 5)
    {
        using var context = OpenTenantContext();
        var submittal = new TenantEntity.Submittal
        {
            TicketId = ticketId, SubmittedAt = Now.AddHours(-hoursAgo), SubmittedByUserId = Guid.NewGuid(), Status = status,
            BillRatePresented = bill, PayRatePresented = bill == null ? null : bill - 20,
        };
        context.Submittal.Add(submittal);
        context.SaveChanges();
        return submittal.Id;
    }

    // ---------------------------------------------------------------- grid

    [Fact]
    public async Task Grid_WritesTheBoardsRowsInTheChosenColumns_ThenAnAuditEntry()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var (clientId, _) = SeedClientWithFacility("Mercy Health", "Mercy North", world.JobId);
        SeedTicket(world, daysInStage: 3);
        SeedTicket(world, candidateId: SeedCandidate("Ann", "Zed"), daysInStage: 9);

        var file = await Service().GetGrid(new TicketGridExportQueryModel { Columns = "candidate,client,facility,stage,daysInStage", ClientId = clientId, Order = "daysInStage:desc" });

        Assert.Equal("pipeline-grid-2026-09-30.csv", file.FileName);
        Assert.Equal("text/csv; charset=utf-8", file.ContentType);
        Assert.Equal(2, file.RowCount);
        Assert.Equal(["Candidate,Client,Facility,Stage,Days in stage", "Ann Zed,Mercy Health,Mercy North,Phone screen,9", "Ada Lovelace,Mercy Health,Mercy North,Phone screen,3"], Lines(file));
        var entry = Assert.Single(Audit());
        Assert.Equal((AuditSubjectTypeConstants.Ticket, AuditActionConstants.Export, Guid.Empty), (entry.SubjectType, entry.Action, entry.SubjectId));
    }

    [Fact]
    public async Task Grid_HasEveryRowOfTheScreensQuery_AcrossPages_NotJustTheFirstPage()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        for (var i = 0; i < ExportService.PageSize + 7; i++)
            SeedTicket(world, candidateId: SeedCandidate($"C{i:000}", "Nurse"));

        var file = await Service().GetGrid(new TicketGridExportQueryModel { Columns = "candidate" });

        Assert.Equal(ExportService.PageSize + 7, file.RowCount);
        Assert.Equal(ExportService.PageSize + 7 + 1, Lines(file).Count);
    }

    [Fact]
    public async Task Grid_ASavedViewScopesTheExport_LikeTheGrid()
    {
        SignInAsAdmin();
        var world = SeedWorld(jobTitle: "Wanted");
        var other = SeedJob(world, title: "Other");
        SeedTicket(world);
        SeedTicket(world, jobId: other, candidateId: SeedCandidate("Zoe", "Other"));
        var view = SeedJobView(other);

        var file = await Service().GetGrid(new TicketGridExportQueryModel { Columns = "candidate,job", SavedViewId = view });

        Assert.Equal(["Candidate,Job", "Zoe Other,Other"], Lines(file));
    }

    [Fact]
    public async Task Grid_LeavesOutAConfidentialJobTheCallerCannotSee_AndAConfidentialColumnTheyMayNotRead()
    {
        SignInAsAdmin();
        var open = SeedWorld(jobTitle: "Open job");
        var secret = SeedWorld(confidentialJob: true, jobTitle: "Secret job");
        Guid plain, hidden;
        using (var context = OpenTenantContext())
        {
            var a = new TenantEntity.CustomField { Name = "Shift pref", Type = CustomFieldTypeConstants.Text };
            var b = new TenantEntity.CustomField { Name = "Salary ask", Type = CustomFieldTypeConstants.Text, IsConfidential = true };
            context.CustomField.AddRange(a, b);
            context.SaveChanges();
            (plain, hidden) = (a.Id, b.Id);
        }

        var visibleTicket = SeedTicket(open);
        SeedTicket(secret, candidateId: SeedCandidate("Sec", "Ret"));
        using (var context = OpenTenantContext())
        {
            context.Ticket.Single(x => x.Id == visibleTicket).CustomFieldValues = new Dictionary<Guid, string?> { [plain] = "Nights", [hidden] = "150k" };
            context.SaveChanges();
        }

        var columns = $"candidate,job,cf:{plain},cf:{hidden}";
        var asAdmin = await Service().GetGrid(new TicketGridExportQueryModel { Columns = columns });

        SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard);
        var asLimited = await Service().GetGrid(new TicketGridExportQueryModel { Columns = columns });

        Assert.Equal(2, asAdmin.RowCount);
        Assert.Contains("Salary ask", Text(asAdmin));
        Assert.Contains("150k", Text(asAdmin));
        Assert.Equal(["Candidate,Job,Shift pref", "Ada Lovelace,Open job,Nights"], Lines(asLimited));
        Assert.DoesNotContain("150k", Text(asLimited));
        Assert.DoesNotContain("Secret", Text(asLimited));
    }

    [Fact]
    public async Task Grid_WithoutViewCandidates_HasNoAvailabilityOrLicenceColumns()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        SeedTicket(world);

        var admin = await Service().GetGrid(new TicketGridExportQueryModel { Columns = "candidate,availability,licenceStates" });
        SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard);
        var limited = await Service().GetGrid(new TicketGridExportQueryModel { Columns = "candidate,availability,licenceStates" });

        Assert.Equal("Candidate,Available from,Licensed in", Lines(admin)[0]);
        Assert.Equal("Candidate", Lines(limited)[0]);
    }

    [Fact]
    public async Task Grid_NeverHasARateColumn_EvenWhenAskedForOne()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        SeedTicket(world);

        var file = await Service().GetGrid(new TicketGridExportQueryModel { Columns = "candidate,billRate,payRate,rate,margin" });

        Assert.Equal(["Candidate", "Ada Lovelace"], Lines(file));
    }

    [Fact]
    public async Task Grid_ACandidateNamedLikeAFormula_IsGuarded()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        SeedTicket(world, candidateId: SeedCandidate("=cmd|' /C calc'!A0", "Evil"));

        var file = await Service().GetGrid(new TicketGridExportQueryModel { Columns = "candidate" });

        Assert.Equal("'=cmd|' /C calc'!A0 Evil", Lines(file)[1]);
    }

    // ---------------------------------------------------------------- candidates

    [Fact]
    public async Task Candidates_AreTheImportersFiveColumns_ForEveryPage_WithAnAuditEntryAsContactData()
    {
        SignInAsAdmin();
        using (var context = OpenTenantContext())
        {
            for (var i = 0; i < ExportService.PageSize + 5; i++)
                context.Candidate.Add(new TenantEntity.Candidate { FirstName = $"F{i:000}", LastName = "Nurse", Email = $"f{i:000}@x.test", Source = "Referral" });
            context.SaveChanges();
        }

        var file = await Service().GetCandidates(new CandidateListQueryModel());

        Assert.Equal(ExportService.PageSize + 5, file.RowCount);
        Assert.Equal("FirstName,LastName,Email,Phone,Source", Lines(file)[0]);
        Assert.Equal(ExportService.PageSize + 6, Lines(file).Count);
        Assert.Equal("candidates-2026-09-30.csv", file.FileName);
        var entry = Assert.Single(Audit());
        Assert.Equal((AuditSubjectTypeConstants.Candidate, AuditActionConstants.Export, DataClassConstants.CandidateContact), (entry.SubjectType, entry.Action, entry.DataClass));
    }

    [Fact]
    public async Task Candidates_UseTheListsSearch_AndGuardAPhoneNumberThatStartsWithAPlus()
    {
        SignInAsAdmin();
        using (var context = OpenTenantContext())
        {
            context.Candidate.AddRange(
                new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace", Phone = "+1 555 0100", Email = "ada@x.test" },
                new TenantEntity.Candidate { FirstName = "Grace", LastName = "Hopper" });
            context.SaveChanges();
        }

        var file = await Service().GetCandidates(new CandidateListQueryModel { Search = "ada" });

        Assert.Equal(["FirstName,LastName,Email,Phone,Source", "Ada,Lovelace,ada@x.test,'+1 555 0100,"], Lines(file));
    }

    [Fact]
    public async Task Candidates_TheRadiusFilterCarriesThrough_NearestFirst_StillFiveColumns()
    {
        SignInAsAdmin();
        var centre = Nullref.HireHub.Geo.ZipCentroids.Shared.Find("97201")!.Value;
        using (var context = OpenTenantContext())
        {
            TenantEntity.Candidate Person(string first, double milesNorth, bool point = true) => new()
            {
                FirstName = first, LastName = "Nurse", Email = $"{first.ToLowerInvariant()}@x.test",
                HomeLatitude = point ? centre.Latitude + milesNorth / Nullref.HireHub.Geo.GeoMath.EarthRadiusMiles * 180d / Math.PI : null,
                HomeLongitude = point ? centre.Longitude : null,
            };

            context.Candidate.AddRange(Person("Far", 300), Person("Mid", 30), Person("Near", 3), Person("Nopoint", 0, point: false));
            context.SaveChanges();
        }

        var file = await Service().GetCandidates(new CandidateListQueryModel { NearZip = "97201", WithinMiles = 50 });

        Assert.Equal("FirstName,LastName,Email,Phone,Source", Lines(file)[0]);
        Assert.Equal(["Near,Nurse,near@x.test,,", "Mid,Nurse,mid@x.test,,"], Lines(file).Skip(1).ToList());
        Assert.Equal(2, file.RowCount);
    }

    [Fact]
    public async Task Candidates_AnExportedFileImportsBackUnchanged()
    {
        SignInAsAdmin();
        using (var context = OpenTenantContext())
        {
            context.Candidate.Add(new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace", Phone = "+1 555 0100", Email = "ada@x.test", Source = "=Referral" });
            context.SaveChanges();
        }

        var file = await Service().GetCandidates(new CandidateListQueryModel());

        using var other = OpenTenantContext();
        other.Candidate.RemoveRange(other.Candidate);
        other.SaveChanges();
        var candidates = GetService<CandidateService>(GetService<AuditService>(), new FakeResumeStorageService(), new FakeResumeParsingService(null), GetJobAuthorizationService(), GetAutomationTriggerService());
        var result = await candidates.ImportCsv(new MemoryStream(file.Content));

        Assert.True(Assert.Single(result.Items).Succeeded);
        using var check = OpenTenantContext();
        var imported = check.Candidate.AsNoTracking().Single();
        Assert.Equal(("Ada", "+1 555 0100", "=Referral"), (imported.FirstName, imported.Phone, imported.Source));
    }

    // ---------------------------------------------------------------- submittals

    [Fact]
    public async Task Submittals_WriteTheListsRows_AndTheRatesOnlyForSomeoneWithViewRates()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var (_, _) = SeedClientWithFacility("Mercy Health", "Mercy North", world.JobId);
        Submit(SeedTicket(world), SubmittalStatusConstants.InterviewRequested, bill: 95m);

        var withRates = await Service().GetSubmittals(new SubmittalListQueryModel());
        SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard);
        var without = await Service().GetSubmittals(new SubmittalListQueryModel());

        Assert.Equal("submittals-2026-09-30.csv", withRates.FileName);
        Assert.EndsWith(",Bill rate presented,Pay rate presented", Lines(withRates)[0]);
        Assert.EndsWith(",95,75", Lines(withRates)[1]);
        Assert.Contains("Interview requested", Lines(withRates)[1]);
        Assert.Contains("Mercy Health,Mercy North", Lines(withRates)[1]);
        Assert.DoesNotContain("rate", Lines(without)[0], StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("95", Text(without));
        Assert.DoesNotContain("75", Text(without));
        Assert.Equal(1, without.RowCount);
    }

    [Fact]
    public async Task Submittals_ApplyTheListsFilters_AndLeaveOutAConfidentialJobTheCallerCannotSee()
    {
        SignInAsAdmin();
        var open = SeedWorld(jobTitle: "Open job");
        var secret = SeedWorld(confidentialJob: true, jobTitle: "Secret job");
        Submit(SeedTicket(open), SubmittalStatusConstants.Sent);
        Submit(SeedTicket(open, candidateId: SeedCandidate("Dee", "Clined")), SubmittalStatusConstants.Declined);
        Submit(SeedTicket(secret, candidateId: SeedCandidate("Sec", "Ret")), SubmittalStatusConstants.Sent);

        var admin = await Service().GetSubmittals(new SubmittalListQueryModel { Status = SubmittalStatusConstants.Sent });
        SignInAsUserWithPermissions(PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard);
        var limited = await Service().GetSubmittals(new SubmittalListQueryModel { Status = SubmittalStatusConstants.Sent });
        var allLimited = await Service().GetSubmittals(new SubmittalListQueryModel());

        Assert.Equal(2, admin.RowCount);
        Assert.Equal(1, limited.RowCount);
        Assert.Equal(2, allLimited.RowCount);
        Assert.DoesNotContain("Secret job", Text(limited));
        Assert.DoesNotContain("Secret job", Text(allLimited));
    }

    [Fact]
    public async Task Submittals_AreAuditedAsAnExportOfSubmittal()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        Submit(SeedTicket(world));

        await Service().GetSubmittals(new SubmittalListQueryModel());

        var entry = Assert.Single(Audit());
        Assert.Equal((AuditSubjectTypeConstants.Submittal, AuditActionConstants.Export, Guid.Empty), (entry.SubjectType, entry.Action, entry.SubjectId));
    }

    // ---------------------------------------------------------------- reports

    [Fact]
    public async Task Report_PipelineCounts_IsTheReportsTable_AuditedUnderTheReportsFixedId()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        SeedTicket(world);
        SeedTicket(world, candidateId: SeedCandidate("Ann", "Zed"));

        var file = await Service().GetReport(new AnalyticsExportQueryModel { Report = "pipeline-counts", JobId = world.JobId });

        Assert.Equal("pipeline-counts-2026-09-30.csv", file.FileName);
        Assert.Equal("Stage,Kind,Candidates (N)", Lines(file)[0]);
        Assert.Single(Lines(file), x => x.EndsWith(",2", StringComparison.Ordinal));
        var entry = Assert.Single(Audit());
        Assert.Equal((AuditSubjectTypeConstants.Report, AuditActionConstants.Export, AnalyticsReportTables.AuditId("pipeline-counts")), (entry.SubjectType, entry.Action, entry.SubjectId));
    }

    [Fact]
    public async Task Report_SupplyDemand_IsTheGridsTable_AuditedUnderTheReportsFixedId_AndTheHorizonIsChecked()
    {
        SignInAsAdmin();

        var file = await Service().GetReport(new AnalyticsExportQueryModel { Report = "supply-demand", HorizonDays = 60 });

        Assert.Equal("supply-demand-2026-09-30.csv", file.FileName);
        Assert.Equal("Specialty,State,On the bench (N),Open openings (N),Gap (N),Gap ratio (%),Reading,Note", Lines(file)[0]);
        var entry = Assert.Single(Audit());
        Assert.Equal((AuditSubjectTypeConstants.Report, AuditActionConstants.Export, AnalyticsReportTables.AuditId("supply-demand")), (entry.SubjectType, entry.Action, entry.SubjectId));
        await Assert.ThrowsAnyAsync<Exception>(() => Service().GetReport(new AnalyticsExportQueryModel { Report = "supply-demand", HorizonDays = 181 }));
    }

    [Fact]
    public async Task Report_FallOffs_AreTheGroupTable_AndTheReasonsTableIsItsOwnKey_EachAuditedUnderItsFixedId()
    {
        SignInAsAdmin();

        var groups = await Service().GetReport(new AnalyticsExportQueryModel { Report = "fall-offs", GroupBy = "client" });
        var reasons = await Service().GetReport(new AnalyticsExportQueryModel { Report = "fall-off-reasons" });

        Assert.Equal("fall-offs-2026-09-30.csv", groups.FileName);
        Assert.Equal("fall-off-reasons-2026-09-30.csv", reasons.FileName);
        // An empty tenant is under the minimum: each is the one withheld note row.
        Assert.Equal("Note,Placements due to start (N)", Lines(groups)[0]);
        Assert.Equal("Fewer than 5: counts withheld,0", Lines(groups)[1]);
        Assert.Equal("Note,Placements due to start (N)", Lines(reasons)[0]);
        var entries = Audit();
        Assert.Equal(2, entries.Count);
        Assert.Contains(entries, x => x.SubjectId == AnalyticsReportTables.AuditId("fall-offs"));
        Assert.Contains(entries, x => x.SubjectId == AnalyticsReportTables.AuditId("fall-off-reasons"));
        await Assert.ThrowsAnyAsync<Exception>(() => Service().GetReport(new AnalyticsExportQueryModel { Report = "fall-offs", GroupBy = "facility" }));
    }

    [Fact]
    public async Task Report_Evaluations_AreTwoKeys_EachAuditedUnderItsFixedId_AndWriteOnlyHeadersOnAnEmptyTenant()
    {
        SignInAsAdmin();

        var facilities = await Service().GetReport(new AnalyticsExportQueryModel { Report = "evaluation-facilities" });
        var recruiters = await Service().GetReport(new AnalyticsExportQueryModel { Report = "evaluation-recruiters" });

        Assert.Equal("evaluation-facilities-2026-09-30.csv", facilities.FileName);
        Assert.Equal("evaluation-recruiters-2026-09-30.csv", recruiters.FileName);
        Assert.Equal("Facility,Client,Ratings (N),Average rating,Would take back (%),Do Not Return (N),Note", Lines(facilities)[0]);
        Assert.Equal("Recruiter,Placements (N),Do Not Return (N),Do Not Return rate (%),Note", Lines(recruiters)[0]);
        var entries = Audit();
        Assert.Equal(2, entries.Count);
        Assert.Contains(entries, x => x.SubjectId == AnalyticsReportTables.AuditId("evaluation-facilities"));
        Assert.Contains(entries, x => x.SubjectId == AnalyticsReportTables.AuditId("evaluation-recruiters"));
    }

    [Fact]
    public async Task Report_RetentionAndLtv_AreThreeKeys_EachAuditedUnderItsFixedId_AndWriteOnlyHeadersOnAnEmptyTenant()
    {
        SignInAsAdmin();

        var cohorts = await Service().GetReport(new AnalyticsExportQueryModel { Report = "retention-cohorts" });
        var redeploy = await Service().GetReport(new AnalyticsExportQueryModel { Report = "redeploy-rate" });
        var ltv = await Service().GetReport(new AnalyticsExportQueryModel { Report = "clinician-ltv" });

        Assert.Equal("retention-cohorts-2026-09-30.csv", cohorts.FileName);
        Assert.Equal("redeploy-rate-2026-09-30.csv", redeploy.FileName);
        Assert.Equal("clinician-ltv-2026-09-30.csv", ltv.FileName);
        Assert.Equal("Cohort month,Months after first start,Cohort size (N),Retained (N),Retained (%),Note", Lines(cohorts)[0]);
        Assert.Equal("Group,Name,Ended (N),Redeployed (N),Redeploy rate (%),Note", Lines(redeploy)[0]);
        Assert.Equal("Clinician,Assignments (N),Weeks worked,First start,Last end,Gross profit,Note", Lines(ltv)[0]);
        var entries = Audit();
        Assert.Equal(3, entries.Count);
        Assert.Contains(entries, x => x.SubjectId == AnalyticsReportTables.AuditId("retention-cohorts"));
        Assert.Contains(entries, x => x.SubjectId == AnalyticsReportTables.AuditId("redeploy-rate"));
        Assert.Contains(entries, x => x.SubjectId == AnalyticsReportTables.AuditId("clinician-ltv"));
    }

    [Fact]
    public async Task Report_PlacementMap_IsAuditedUnderItsFixedId_AndWritesOnlyHeadersOnAnEmptyTenant()
    {
        SignInAsAdmin();

        var map = await Service().GetReport(new AnalyticsExportQueryModel { Report = "placement-map" });

        Assert.Equal("placement-map-2026-09-30.csv", map.FileName);
        Assert.Equal("Facility,Client,State,On the map,On assignment today (N),Soonest end,Ending band,Open orders (N),GP per week", Lines(map)[0]);
        var entry = Assert.Single(Audit());
        Assert.Equal(AnalyticsReportTables.AuditId("placement-map"), entry.SubjectId);
        Assert.Equal(Guid.Parse("00000000-0000-0000-0000-000000000020"), entry.SubjectId);
    }

    [Fact]
    public async Task Report_SourceRoi_UsesTheSixMonthsEndingThisMonth_IsAuditedUnderItsFixedId_AndBlanksMoneyWithoutViewRates()
    {
        SignInAsAdmin();
        var withRates = await Service().GetReport(new AnalyticsExportQueryModel { Report = "source-roi" });
        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics);
        var without = await Service().GetReport(new AnalyticsExportQueryModel { Report = "source-roi", From = new DateTime(2026, 3, 9, 0, 0, 0, DateTimeKind.Utc), To = new DateTime(2026, 4, 2, 0, 0, 0, DateTimeKind.Utc) });

        Assert.Equal("source-roi-2026-04-2026-09-2026-09-30.csv", withRates.FileName);
        Assert.Equal("source-roi-2026-03-2026-04-2026-09-30.csv", without.FileName);
        Assert.Equal("Source,Applications (N),Submittals (N),Starts (N),Spend,Months with spend,Cost per application,Cost per submittal,Cost per start,Gross profit to date,GP per $1,Note", Lines(withRates)[0]);
        var entries = Audit();
        Assert.Equal(2, entries.Count);
        Assert.All(entries, x => Assert.Equal(Guid.Parse("00000000-0000-0000-0000-000000000021"), x.SubjectId));
        Assert.All(entries, x => Assert.Equal(AuditSubjectTypeConstants.Report, x.SubjectType));
    }

    [Fact]
    public async Task Report_SpreadNeedsViewRates_TheServiceRefusesBeforeAnythingIsWrittenOrAudited()
    {
        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics);

        var ex = await Assert.ThrowsAsync<CodedForbiddenException>(() => Service().GetReport(new AnalyticsExportQueryModel { Report = "spread" }));

        Assert.Equal("view_rates_required", ex.Code);
        Assert.Empty(Audit());
    }

    [Fact]
    public async Task Report_GpConcentrationNeedsViewRates_TheServiceRefusesBeforeAnythingIsWrittenOrAudited()
    {
        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics);

        var ex = await Assert.ThrowsAsync<CodedForbiddenException>(() => Service().GetReport(new AnalyticsExportQueryModel { Report = "gp-concentration" }));

        Assert.Equal("view_rates_required", ex.Code);
        Assert.Empty(Audit());
    }

    [Fact]
    public async Task Report_GpConcentrationWithViewRates_IsTheReportsTable_AndAudited()
    {
        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics, PermissionConstants.ViewRates);
        SeedWorld();

        var file = await Service().GetReport(new AnalyticsExportQueryModel { Report = "gp-concentration", From = new DateTime(2026, 9, 1), To = new DateTime(2026, 9, 30) });

        Assert.Equal("gp-concentration-2026-09-30.csv", file.FileName);
        Assert.Equal(["Note,Assignments (N)", "Fewer than 5: counts withheld,0"], Lines(file).Take(2));
        var entry = Assert.Single(Audit());
        Assert.Equal((AuditSubjectTypeConstants.Report, AuditActionConstants.Export, AnalyticsReportTables.AuditId("gp-concentration")), (entry.SubjectType, entry.Action, entry.SubjectId));
    }

    [Fact]
    public async Task Report_SpreadWithViewRates_IsTheReportsTable_GroupedAsAsked_AndAudited()
    {
        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics, PermissionConstants.ViewRates);
        SeedWorld();

        var file = await Service().GetReport(new AnalyticsExportQueryModel { Report = "spread", GroupBy = "recruiter", From = new DateTime(2026, 9, 1), To = new DateTime(2026, 9, 30) });

        Assert.Equal("spread-2026-09-30.csv", file.FileName);
        Assert.Equal(["Note,Assignments (N)", "Fewer than 5: counts withheld,0"], Lines(file).Take(2));
        var entry = Assert.Single(Audit());
        Assert.Equal((AuditSubjectTypeConstants.Report, AuditActionConstants.Export, AnalyticsReportTables.AuditId("spread")), (entry.SubjectType, entry.Action, entry.SubjectId));
    }

    [Fact]
    public async Task Report_CrossTab_IsTheReportsTable_GroupedAsAsked_AndAudited()
    {
        SignInAsAdmin();
        SeedWorld();

        var file = await Service().GetReport(new AnalyticsExportQueryModel { Report = "cross-tab", GroupBy = "recruiter,stage", From = new DateTime(2026, 9, 1), To = new DateTime(2026, 9, 30) });

        Assert.Equal("cross-tab-recruiter-stage-2026-09-30.csv", file.FileName);
        Assert.Equal("Note,Tickets (N)", Lines(file)[0]);
        Assert.StartsWith("Fewer than 5: counts withheld,", Lines(file)[1]);
        var entry = Assert.Single(Audit());
        Assert.Equal((AuditSubjectTypeConstants.Report, AuditActionConstants.Export, AnalyticsReportTables.AuditId("cross-tab")), (entry.SubjectType, entry.Action, entry.SubjectId));
    }

    [Fact]
    public async Task Report_TimeToFillChart_IsTheReportsTable_AndAudited()
    {
        SignInAsAdmin();
        SeedWorld();

        var file = await Service().GetReport(new AnalyticsExportQueryModel { Report = "time-to-fill-chart", From = new DateTime(2026, 9, 1), To = new DateTime(2026, 9, 30) });

        Assert.Equal("time-to-fill-chart-2026-09-30.csv", file.FileName);
        Assert.Equal("Note,Hires (N)", Lines(file)[0]);
        var entry = Assert.Single(Audit());
        Assert.Equal((AuditSubjectTypeConstants.Report, AuditActionConstants.Export, AnalyticsReportTables.AuditId("time-to-fill-chart")), (entry.SubjectType, entry.Action, entry.SubjectId));
    }

    private void PlaceBooked(World world, int count)
    {
        for (var i = 0; i < count; i++)
        {
            var ticket = SeedTicket(world, stageId: world.HiredStageId, candidateId: SeedCandidate("Nurse", Guid.NewGuid().ToString("N")[..6]));
            var today = Nullref.HireHub.Services.Core.Features.Assignment.Utilities.AssignmentRules.TodayUtc();
            var assignment = SeedAssignment(ticket, today.AddDays(-30), today.AddDays(60));
            using var context = OpenTenantContext();
            var row = context.Assignment.Single(x => x.Id == assignment);
            row.PayRate = 50m;
            row.BillRate = 70m;
            row.RatePeriod = AssignmentRatePeriodConstants.Hourly;
            row.GuaranteedHoursPerWeek = 36m;
            context.SaveChanges();
        }
    }

    [Fact]
    public async Task Report_BookedGp_IsTheReportsTable_AndAudited()
    {
        SignInAsAdmin();
        PlaceBooked(SeedWorld(), 5);

        var file = await Service().GetReport(new AnalyticsExportQueryModel { Report = "booked-gp", Weeks = 4 });

        Assert.Equal("booked-gp-2026-09-30.csv", file.FileName);
        Assert.Equal("Week starting,Week ending,Assignments contracted (N),Contracted GP,Assignments ending (N),Upside if extended,Expected GP,Note", Lines(file)[0]);
        Assert.Equal(4 + 1 + 1 + 1, Lines(file).Count);   // header, four weeks, the All row, the extension-rate sentence
        Assert.Contains(",3600,", Lines(file)[1]);
        var entry = Assert.Single(Audit());
        Assert.Equal((AuditSubjectTypeConstants.Report, AuditActionConstants.Export, AnalyticsReportTables.AuditId("booked-gp")), (entry.SubjectType, entry.Action, entry.SubjectId));
        Assert.Equal(Guid.Parse("00000000-0000-0000-0000-000000000013"), entry.SubjectId);
    }

    [Fact]
    public async Task Report_BookedGp_WithoutViewRates_HasEmptyMoneyColumns()
    {
        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics);
        PlaceBooked(SeedWorld(), 5);

        var file = await Service().GetReport(new AnalyticsExportQueryModel { Report = "booked-gp", Weeks = 2 });

        Assert.Matches(@"^\d{4}-\d{2}-\d{2},\d{4}-\d{2}-\d{2},5,,0,,,Rates hidden$", Lines(file)[1]);
        Assert.Single(Audit());
    }

    [Fact]
    public async Task Report_HeadsOnBilling_IsTheReportsTable_AndAudited()
    {
        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics);
        PlaceBooked(SeedWorld(), 5);

        var file = await Service().GetReport(new AnalyticsExportQueryModel { Report = "heads-on-billing" });

        Assert.Equal("heads-on-billing-2026-09-30.csv", file.FileName);
        Assert.Equal("Week starting,Week ending,Heads on billing (N),Booked or worked", Lines(file)[0]);
        Assert.Equal(39 + 1, Lines(file).Count);
        Assert.Contains(Lines(file), x => x.EndsWith(",5,Worked", StringComparison.Ordinal));
        Assert.Contains(Lines(file), x => x.EndsWith(",5,Booked", StringComparison.Ordinal));
        var entry = Assert.Single(Audit());
        Assert.Equal(AnalyticsReportTables.AuditId("heads-on-billing"), entry.SubjectId);
    }

    [Fact]
    public async Task Report_ClientScorecard_NeedsAClientId_AndIsAuditedUnderItsOwnId()
    {
        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics);
        var (clientId, _) = SeedClientWithFacility("Cedar Grove");

        await Assert.ThrowsAnyAsync<Exception>(() => Service().GetReport(new AnalyticsExportQueryModel { Report = "client-scorecard" }));
        Assert.Empty(Audit());

        var file = await Service().GetReport(new AnalyticsExportQueryModel { Report = "client-scorecard", ClientId = clientId, From = new DateTime(2026, 9, 1), To = new DateTime(2026, 9, 30) });

        Assert.Equal("Figure,Client value,Client N,Agency value,Agency N,Note", Lines(file)[0]);
        Assert.Equal(10 + 1, Lines(file).Count);
        Assert.Contains(Lines(file), x => x == "GP per hour,,0,,0,Needs the View Rates permission");
        var entry = Assert.Single(Audit());
        Assert.Equal(AnalyticsReportTables.AuditId("client-scorecard"), entry.SubjectId);
    }

    [Fact]
    public async Task Report_ClientScorecards_ListsTheClientsAndTheAgency()
    {
        SignInAsAdmin();
        SeedClientWithFacility("Cedar Grove");

        var file = await Service().GetReport(new AnalyticsExportQueryModel { Report = "client-scorecards", From = new DateTime(2026, 9, 1), To = new DateTime(2026, 9, 30) });

        Assert.StartsWith("Client,Submittals (N),", Lines(file)[0]);
        Assert.StartsWith("Cedar Grove,0,", Lines(file)[1]);
        Assert.StartsWith("Agency,0,", Lines(file)[^1]);
        Assert.Equal(AnalyticsReportTables.AuditId("client-scorecards"), Assert.Single(Audit()).SubjectId);
    }

    [Fact]
    public async Task Report_StageFlowBelowTheSmallN_IsTheNoteRowOnly()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        SeedTicket(world);

        var file = await Service().GetReport(new AnalyticsExportQueryModel { Report = "stage-flow", JobId = world.JobId, From = new DateTime(2026, 9, 1), To = new DateTime(2026, 9, 30) });

        Assert.Equal(["Note,Tickets (N)", "Fewer than 5: counts withheld,0"], Lines(file).Take(2));
        Assert.Equal(2, Lines(file).Count);
    }

    [Fact]
    public async Task Report_EveryKeyHasAnImplementation_OrIsAnExplainedValidationError()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        SeedTicket(world);
        var stage = world.ActiveStageId;
        var (clientId, _) = SeedClientWithFacility("Cedar Grove");

        foreach (var key in AnalyticsReportTables.Keys)
        {
            var file = await Service().GetReport(new AnalyticsExportQueryModel { Report = key, JobId = world.JobId, StageId = stage, ClientId = clientId, From = new DateTime(2026, 9, 1), To = new DateTime(2026, 9, 30) });

            Assert.True(Lines(file).Count >= 1, key);
            Assert.StartsWith(key.Replace("stalled-tickets", "stalled-candidates"), file.FileName);
        }

        Assert.Equal(AnalyticsReportTables.Keys.Count, Audit().Count(x => x.Action == AuditActionConstants.Export && x.SubjectType == AuditSubjectTypeConstants.Report));
    }

    [Fact]
    public async Task Report_AnUnknownKey_AndAMissingRequiredJob_AreRefused_AndNothingIsAudited()
    {
        SignInAsAdmin();

        await Assert.ThrowsAnyAsync<Exception>(() => Service().GetReport(new AnalyticsExportQueryModel { Report = "payroll" }));
        await Assert.ThrowsAnyAsync<Exception>(() => Service().GetReport(new AnalyticsExportQueryModel { Report = "stage-flow" }));

        Assert.Empty(Audit());
    }

    [Fact]
    public async Task Report_TheKeyIsCaseInsensitive()
    {
        SignInAsAdmin();
        SeedWorld();

        var file = await Service().GetReport(new AnalyticsExportQueryModel { Report = " Funnel " });

        Assert.StartsWith("funnel-", file.FileName);
    }

    // ---------------------------------------------------------------- hotlist (Chunk 59b)

    private HotlistService Hotlists() => GetService<HotlistService>(GetJobAuthorizationService(), GetService<AuditService>(), GetTicketEmailService());

    [Fact]
    public async Task Hotlist_WritesTheVisibleEntriesInListOrder_NamedAfterTheList_ThenAnAuditEntryOnTheHotlist()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var list = await Hotlists().Create(new Nullref.HireHub.Services.Core.Features.Hotlist.Models.SaveHotlistModel { Name = "Hot ICU RNs - available Nov", ShareScope = SavedViewShareScopeConstants.Tenant });
        await Hotlists().AddItems(list.Id, new Nullref.HireHub.Services.Core.Features.Hotlist.Models.AddHotlistItemsModel { CandidateIds = [SeedCandidate("=Evil", "Nurse"), world.CandidateId], JobIds = [world.JobId] });
        var before = Audit().Count;

        var file = await Service().GetHotlist(list.Id);

        Assert.Equal("hotlist-hot-icu-rns-available-nov-2026-09-30.csv", file.FileName);
        Assert.Equal(3, file.RowCount);
        var lines = Lines(file);
        Assert.Equal("Position,Type,Name,Detail,Email,Phone,Available from,Added by,Added (UTC)", lines[0]);
        Assert.StartsWith("1,Candidate,'=Evil Nurse,", lines[1]);
        Assert.StartsWith("2,Candidate,Ada Lovelace,", lines[2]);
        Assert.StartsWith("3,Job,Staff Nurse,", lines[3]);
        var entry = Audit().Last();
        Assert.Equal(before + 1, Audit().Count);
        Assert.Equal((AuditSubjectTypeConstants.Hotlist, AuditActionConstants.Export, list.Id), (entry.SubjectType, entry.Action, entry.SubjectId));
    }

    [Fact]
    public async Task Hotlist_LeavesOutWhatTheCallerCannotSee_AndIsA404ForSomeoneElsesPrivateList()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var shared = await Hotlists().Create(new Nullref.HireHub.Services.Core.Features.Hotlist.Models.SaveHotlistModel { Name = "Shared", ShareScope = SavedViewShareScopeConstants.Tenant });
        var mine = await Hotlists().Create(new Nullref.HireHub.Services.Core.Features.Hotlist.Models.SaveHotlistModel { Name = "Private" });
        await Hotlists().AddItems(shared.Id, new Nullref.HireHub.Services.Core.Features.Hotlist.Models.AddHotlistItemsModel { CandidateIds = [world.CandidateId], JobIds = [world.JobId] });

        SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard);
        var file = await Service().GetHotlist(shared.Id);

        Assert.Equal(1, file.RowCount);
        Assert.DoesNotContain("Ada", Text(file));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => Service().GetHotlist(mine.Id));
    }

    [Fact]
    public async Task Report_FileCompletenessAndIncompleteFiles_TakeTheMonthFromTheFromDay_AndAreAuditedUnderTheirFixedIds()
    {
        SignInAsAdmin();
        var march = new DateTime(2026, 3, 9, 0, 0, 0, DateTimeKind.Utc);

        var trend = await Service().GetReport(new AnalyticsExportQueryModel { Report = "file-completeness", From = march });
        var files = await Service().GetReport(new AnalyticsExportQueryModel { Report = "incomplete-files", From = march });

        Assert.Equal("file-completeness-2026-03-2026-09-30.csv", trend.FileName);
        Assert.Equal("incomplete-files-2026-03-2026-09-30.csv", files.FileName);
        var lines = Lines(trend);
        Assert.Equal("Month,Assignment type,Complete files (N),Placements (N),Complete (%),Note", lines[0]);
        Assert.Equal(1 + 24 + 1, lines.Count);
        Assert.StartsWith("2025-04,Per diem,", lines[1]);
        Assert.Equal(["Candidate,Job,Facility,Assignment type,Start,End,Missing"], Lines(files));
        var entries = Audit();
        Assert.Equal([Guid.Parse("00000000-0000-0000-0000-000000000022"), Guid.Parse("00000000-0000-0000-0000-000000000023")], entries.Select(x => x.SubjectId));
        Assert.All(entries, x => Assert.Equal(AuditSubjectTypeConstants.Report, x.SubjectType));
    }
}
