using System.ComponentModel.DataAnnotations;
using System.Text;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Candidate.Models;
using Nullref.HireHub.Services.Core.Features.Candidate.Services;
using Nullref.HireHub.Services.Core.Features.Export.Models;
using Nullref.HireHub.Services.Core.Features.Export.Services;
using Nullref.HireHub.Services.Core.Features.Hotlist.Services;
using Nullref.HireHub.Services.Core.Features.BoardSignals.Services;
using Nullref.HireHub.Services.Core.Features.Submittal.Services;
using Nullref.HireHub.Services.Core.Features.Ticket.Services;
using Nullref.HireHub.Services.Core.Features.Analytics.Services;
using Nullref.HireHub.Services.Core.Filtering;
using Nullref.HireHub.Services.Core.Tests.Features.Analytics.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Candidate.Services;

/// <summary>
/// Chunk 66a: the candidate-list filters <c>availableWithinDays</c>, <c>specialty</c> and <c>benchState</c> (and the CSV export forwarding them). The list reads the real clock, so this class's arrangement does too. A cell of the supply-vs-demand grid
/// and the list it links to must hold the same people: the seven ICU nurses of "ICU x TX" are the seven candidates the filter returns.
/// </summary>
public class CandidateBenchFilterTests : SupplyDemandTestBase
{
    protected override DateTime Now => DateTime.UtcNow;

    private CandidateService BuildCandidateService() => GetService<CandidateService>(
        GetService<AuditService>(), new FakeResumeStorageService(), new FakeResumeParsingService(null), GetJobAuthorizationService(), GetAutomationTriggerService());

    private static List<string> Errors(CandidateListQueryModel query) => query.Validate(new ValidationContext(query)).SelectMany(x => x.MemberNames).ToList();

    private async Task<List<string>> Names(CandidateListQueryModel query)
    {
        query.PageSize = 100;
        query.PageNumber = 1;
        return (await BuildCandidateService().List(query)).Items.Select(x => x.FirstName + x.LastName).OrderBy(x => x, StringComparer.Ordinal).ToList();
    }

    /// <summary>The cast: 3 ICU nurses (NLC home TX, prefer TX), 2 Med/Surg nurses (OR licence, prefer OR), one Telemetry nurse with no licence, one stale ICU nurse, one ICU nurse whose window starts in 60 days, one candidate with no availability.</summary>
    private void SeedCast()
    {
        Bench(3, "Icu", ["ICU"], CompactLicenceName, "TX", ["TX"]);
        Bench(2, "Med", ["Med/Surg"], StateLicenceName, "OR", ["OR"]);
        Bench(1, "Tele", ["Telemetry"], string.Empty, string.Empty, ["OR"]);
        Person("stale@bench.test", "Stale", "Icu");
        Availability("stale@bench.test", 5, 60, ["ICU"], ["TX"], confirmedAt: Now.AddDays(-45));
        Licence("stale@bench.test", CompactLicenceName, "TX", 300);
        Person("later@bench.test", "Later", "Icu");
        Availability("later@bench.test", 60, 120, ["ICU"], ["TX"]);
        Licence("later@bench.test", CompactLicenceName, "TX", 300);
        Person("none@bench.test", "No", "Availability");
    }

    // ---- validation

    [Fact]
    public void Validation_AvailableWithinDays_IsOneTo180()
    {
        Assert.Empty(Errors(new CandidateListQueryModel { AvailableWithinDays = 1 }));
        Assert.Empty(Errors(new CandidateListQueryModel { AvailableWithinDays = 180 }));
        Assert.Equal(["AvailableWithinDays"], Errors(new CandidateListQueryModel { AvailableWithinDays = 0 }));
        Assert.Equal(["AvailableWithinDays"], Errors(new CandidateListQueryModel { AvailableWithinDays = 181 }));
    }

    [Fact]
    public void Validation_BenchState_NeedsTheHorizon_AndAStateCodeOrUnknown()
    {
        Assert.Equal(["BenchState"], Errors(new CandidateListQueryModel { BenchState = "TX" }));
        Assert.Equal(["BenchState"], Errors(new CandidateListQueryModel { AvailableWithinDays = 30, BenchState = "ZZ" }));
        Assert.Empty(Errors(new CandidateListQueryModel { AvailableWithinDays = 30, BenchState = "tx" }));
        Assert.Empty(Errors(new CandidateListQueryModel { AvailableWithinDays = 30, BenchState = "unknown" }));
        Assert.Empty(Errors(new CandidateListQueryModel { AvailableWithinDays = 30, BenchState = "  " }));
        Assert.Empty(Errors(new CandidateListQueryModel { BenchState = "" }));
    }

    [Fact]
    public void Validation_Specialty_IsAtMost80Characters()
    {
        Assert.Empty(Errors(new CandidateListQueryModel { Specialty = new string('a', 80) }));
        Assert.Equal(["Specialty"], Errors(new CandidateListQueryModel { Specialty = new string('a', 81) }));
    }

    // ---- the list

    [Fact]
    public async Task AvailableWithinDays_KeepsTheBench_NotStaleNotLaterNotWithoutAvailability()
    {
        SeedCast();

        var names = await Names(new CandidateListQueryModel { AvailableWithinDays = 30 });

        Assert.Equal(["IcuN0", "IcuN1", "IcuN2", "MedN0", "MedN1", "TeleN0"], names);
        Assert.Equal(7, (await Names(new CandidateListQueryModel { AvailableWithinDays = 90 })).Count);
    }

    [Fact]
    public async Task ASpecialtyAndAState_ReturnExactlyTheCellsPeople()
    {
        SeedCast();

        var names = await Names(new CandidateListQueryModel { AvailableWithinDays = 30, Specialty = "Critical Care (ICU)", BenchState = "TX" });

        Assert.Equal(["IcuN0", "IcuN1", "IcuN2"], names);
    }

    [Fact]
    public async Task TheSpecialtyMatchesLikeTheJobMatch_AndNoneMeansNoSpecialty()
    {
        SeedCast();

        Assert.Equal(3, (await Names(new CandidateListQueryModel { AvailableWithinDays = 30, Specialty = "ICU" })).Count);
        Assert.Equal(3, (await Names(new CandidateListQueryModel { AvailableWithinDays = 30, Specialty = "critical care (icu)" })).Count);
        Assert.Equal(2, (await Names(new CandidateListQueryModel { AvailableWithinDays = 30, Specialty = "Med/Surg" })).Count);
        Assert.Empty(await Names(new CandidateListQueryModel { AvailableWithinDays = 30, Specialty = "~none~" }));
    }

    [Fact]
    public async Task BenchState_ReturnsThePeopleTheGridCountsInThatState()
    {
        SeedCast();

        Assert.Equal(3, (await Names(new CandidateListQueryModel { AvailableWithinDays = 30, BenchState = "TX" })).Count);
        Assert.Equal(2, (await Names(new CandidateListQueryModel { AvailableWithinDays = 30, BenchState = "or" })).Count);
        // The NLC licence is valid in Arizona too, but these nurses prefer TX only: not counted there.
        Assert.Empty(await Names(new CandidateListQueryModel { AvailableWithinDays = 30, BenchState = "AZ" }));
        var unknown = await Names(new CandidateListQueryModel { AvailableWithinDays = 30, BenchState = "unknown" });
        Assert.Equal(["TeleN0"], unknown);
    }

    [Fact]
    public async Task ASpecialtyAlone_IsNotABenchFilter_ItMatchesAnyoneWhoseAvailabilityNamesIt()
    {
        SeedCast();

        var icu = await Names(new CandidateListQueryModel { Specialty = "ICU" });

        Assert.Equal(5, icu.Count);
        Assert.Contains("StaleIcu", icu);
        Assert.Contains("LaterIcu", icu);
    }

    [Fact]
    public async Task AFilterThatMatchesNobody_IsAnEmptyPage_NotTheUnfilteredList()
    {
        SeedCast();

        Assert.Empty(await Names(new CandidateListQueryModel { AvailableWithinDays = 30, Specialty = "Oncology" }));
        Assert.Empty(await Names(new CandidateListQueryModel { Specialty = "Oncology" }));
        Assert.Empty(await Names(new CandidateListQueryModel { AvailableWithinDays = 1 }));
    }

    [Fact]
    public async Task EveryCandidateRecordOfAMatchingPerson_IsListed()
    {
        SeedCast();
        Person("icu0@bench.test", "Icu0", "Second");

        var names = await Names(new CandidateListQueryModel { AvailableWithinDays = 30, Specialty = "ICU", BenchState = "TX" });

        Assert.Equal(4, names.Count);
    }

    [Fact]
    public async Task TheBenchFilter_CombinesWithLicensedIn()
    {
        SeedCast();
        Licence("med0@bench.test", CompactLicenceName, "TX", 300);

        var names = await Names(new CandidateListQueryModel { AvailableWithinDays = 30, LicensedIn = "TX" });

        Assert.Equal(4, names.Count); // the three ICU nurses and the Med/Surg nurse who also holds an NLC licence
    }

    // ---- the CSV export

    private ExportService BuildExport()
    {
        var jobs = GetJobAuthorizationService();
        var audit = GetService<AuditService>();
        var filter = new TicketFilterEvaluator();
        var grid = GetService<TicketGridService>(jobs, filter, GetService<BoardSignalsService>(jobs, filter));
        var candidates = BuildCandidateService();
        var submittals = GetService<SubmittalService>(jobs, audit, GetEnforcingTransitionRuleEvaluationService());
        return GetService<ExportService>(jobs, audit, grid, candidates, submittals, GetService<AnalyticsService>(jobs), GetService<HotlistService>(jobs, audit, GetTicketEmailService()), GetService<PlacementOutcomesService>(jobs));
    }

    private static string Text(CsvFileModel file) => new UTF8Encoding(false).GetString(file.Content, 3, file.Content.Length - 3);

    [Fact]
    public async Task TheCandidateExport_ForwardsTheThreeFilters()
    {
        SeedCast();
        SignInAsAdmin();

        var file = await BuildExport().GetCandidates(new CandidateListQueryModel { AvailableWithinDays = 30, Specialty = "ICU", BenchState = "TX" });

        var lines = Text(file).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(1 + 3, lines.Length);
        Assert.All(lines.Skip(1), x => Assert.Contains("icu", x, StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(lines, x => x.Contains("Med", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TheSupplyDemandReportExport_IsOneRowPerCell_AuditedUnderTheReportsFixedId()
    {
        var pipeline = Pipeline();
        Demand(pipeline, "Med/Surg", "Seattle, WA", 2);
        Bench(5, "Icu", ["ICU"], CompactLicenceName, "TX", ["TX"]);
        SignInAsAdmin();

        var file = await BuildExport().GetReport(new AnalyticsExportQueryModel { Report = "supply-demand" });

        var lines = Text(file).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.StartsWith("supply-demand-", file.FileName, StringComparison.Ordinal);
        Assert.Equal("Specialty,State,On the bench (N),Open openings (N),Gap (N),Gap ratio (%),Reading,Note", lines[0]);
        Assert.Contains("Med/Surg,WA,0,2,-2,-100,Strong unmet,", lines);
        Assert.Contains("ICU,TX,5,0,5,100,Strong surplus,", lines);
        using var context = OpenTenantContext();
        var entry = Assert.Single(context.AuditEntry.AsNoTracking().ToList());
        Assert.Equal((AuditSubjectTypeConstants.Report, AuditActionConstants.Export, Nullref.HireHub.Services.Core.Features.Export.Utilities.AnalyticsReportTables.AuditId("supply-demand")), (entry.SubjectType, entry.Action, entry.SubjectId));
    }
}
