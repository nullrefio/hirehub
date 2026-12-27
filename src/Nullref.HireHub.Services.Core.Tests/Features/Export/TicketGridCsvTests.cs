using Nullref.HireHub.Services.Core.Features.BoardSignals.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.Export.Utilities;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;
using Nullref.HireHub.Services.Core.Features.Ticket.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Export;

/// <summary>Chunk 59c: the pipeline grid as a table: which columns an export writes (and which it drops) and what each cell holds. Pure, no database.</summary>
public class TicketGridCsvTests
{
    private static readonly DateTime Now = new(2026, 10, 9, 12, 0, 0, DateTimeKind.Utc);
    private static readonly GridCustomField Shift = new(Guid.NewGuid(), "Shift pref", CustomFieldTypeConstants.Text);
    private static readonly GridCustomField Ask = new(Guid.NewGuid(), "Pay ask", CustomFieldTypeConstants.Numeric);
    private static readonly GridCustomField Start = new(Guid.NewGuid(), "Can start", CustomFieldTypeConstants.Date);
    private static readonly GridCustomField[] Fields = [Shift, Ask, Start];

    private static string Cf(GridCustomField field) => TicketGridColumns.CustomField(field.Id);

    [Fact]
    public void ResolveColumns_Blank_IsTheGridsDefaultSet()
        => Assert.Equal(TicketGridColumns.Default, TicketGridCsv.ResolveColumns(null, Fields, canViewCandidates: true));

    [Fact]
    public void ResolveColumns_PutsTheCandidateFirst_DropsRepeatsAndUnknownKeys_AndKeepsTheRequestedOrder()
    {
        var columns = TicketGridCsv.ResolveColumns(" stage, job ,stage,nonsense,candidate,cf:not-a-guid," + Cf(Shift), Fields, true);

        Assert.Equal(["candidate", "stage", "job", Cf(Shift)], columns);
    }

    [Fact]
    public void ResolveColumns_SkipsACustomFieldTheCallerCannotSee()
    {
        var hidden = Guid.NewGuid();

        var columns = TicketGridCsv.ResolveColumns($"job,{TicketGridColumns.CustomField(hidden)},{Cf(Shift)}", [Shift], true);

        Assert.Equal(["candidate", "job", Cf(Shift)], columns);
    }

    [Fact]
    public void ResolveColumns_WithoutViewCandidates_DropsAvailabilityAndLicenceStates()
    {
        var all = string.Join(",", TicketGridColumns.BuiltIn);

        var without = TicketGridCsv.ResolveColumns(all, [], canViewCandidates: false);
        var with = TicketGridCsv.ResolveColumns(all, [], canViewCandidates: true);

        Assert.DoesNotContain("availability", without);
        Assert.DoesNotContain("licenceStates", without);
        Assert.Contains("availability", with);
        Assert.Equal(TicketGridColumns.BuiltIn.Count, with.Count);
    }

    [Fact]
    public void ResolveColumns_NeverExceedsTheGridsColumnCap()
    {
        var many = Enumerable.Range(0, 60).Select(_ => new GridCustomField(Guid.NewGuid(), "f", CustomFieldTypeConstants.Text)).ToList();

        var columns = TicketGridCsv.ResolveColumns(string.Join(",", many.Select(Cf)), many, true);

        Assert.Equal(TicketGridColumns.MaxColumns, columns.Count);
        Assert.Equal("candidate", columns[0]);
    }

    private static TicketGridRowModel Row() => new()
    {
        TicketId = Guid.NewGuid(), CandidateName = "Ada Lovelace", JobTitle = "ICU RN", ClientName = "Mercy Health", FacilityName = "Mercy North", StageName = "Interview",
        CurrentStageEnteredAt = Now.AddDays(-4).AddHours(-3), AssignedToName = "Sam Lee", BlockedReason = "Waiting on references", LastActivityAt = new DateTime(2026, 10, 8, 16, 45, 0, DateTimeKind.Utc),
        Source = "Referral", AvailableFrom = new DateOnly(2026, 11, 2), LicenceStates = ["CA", "TX"],
        CustomFieldValues = new Dictionary<Guid, string?> { [Shift.Id] = "Nights", [Ask.Id] = "-5.5", [Start.Id] = "2026-11-02" },
    };

    [Fact]
    public void Build_WritesTheHeadersAndTheTypedCellsOfEveryColumn()
    {
        var row = Row();
        row.Signals = new BoardCardSignalsModel
        {
            DaysInStage = 4,
            DueAt = new DateTime(2026, 10, 10, 8, 0, 0, DateTimeKind.Utc),
            DueState = BoardDueStateConstants.DueSoon,
            Readiness = new CredentialReadinessModel { Required = 3, Satisfied = 2 },
            LatestSubmittal = new BoardSubmittalSignalModel { SubmittedAt = new DateTime(2026, 10, 1, 9, 0, 0, DateTimeKind.Utc), ContactName = "Jo Ortiz", Status = SubmittalStatusConstants.InterviewRequested },
        };
        var columns = TicketGridColumns.BuiltIn.Concat([Cf(Shift), Cf(Ask), Cf(Start)]).ToList();

        var table = TicketGridCsv.Build([row], columns, Fields, Now);

        Assert.Equal(
            ["Candidate", "Job", "Client", "Facility", "Stage", "Days in stage", "Due (UTC)", "Assignee", "Credentials", "Latest submittal", "Available from", "Licensed in", "Blocked reason", "Last activity (UTC)", "Source", "Shift pref", "Pay ask", "Can start"],
            table.Headers);
        Assert.Equal(
            new object?[]
            {
                "Ada Lovelace", "ICU RN", "Mercy Health", "Mercy North", "Interview", 4, new DateTime(2026, 10, 10, 8, 0, 0, DateTimeKind.Utc), "Sam Lee", "2 of 3", "Interview requested 2026-10-01 (Jo Ortiz)", new DateOnly(2026, 11, 2), "CA, TX", "Waiting on references",
                new DateTime(2026, 10, 8, 16, 45, 0, DateTimeKind.Utc), "Referral", "Nights", -5.5m, new DateOnly(2026, 11, 2),
            },
            table.Rows.Single());
        Assert.Equal("pipeline-grid", table.FileBase);
    }

    [Fact]
    public void Build_WithoutSignals_WorksOutDaysFromTheStageEntryTime_AndLeavesCredentialsAndSubmittalBlank()
    {
        var table = TicketGridCsv.Build([Row()], ["candidate", "daysInStage", "readiness", "submittal"], [], Now);

        Assert.Equal(new object?[] { "Ada Lovelace", 4, null, null }, table.Rows.Single());
        Assert.Null(TicketGridCsv.Build([Row()], ["candidate", "due"], [], Now).Rows.Single()[1]);
    }

    [Fact]
    public void Build_AJobWithNoRequiredCredentials_LeavesTheCredentialsCellBlank_NeverZeroOfZero()
    {
        var row = Row();
        row.Signals = new BoardCardSignalsModel { DaysInStage = 1, Readiness = new CredentialReadinessModel { Required = 0, Satisfied = 0 } };

        var table = TicketGridCsv.Build([row], ["candidate", "readiness"], [], Now);

        Assert.Null(table.Rows.Single()[1]);
    }

    [Fact]
    public void Build_UsesTheIntegrationClientNameAsTheSource_WhenThereIsOne()
    {
        var row = Row();
        row.IntegrationClientName = "Indeed";

        Assert.Equal("Indeed", TicketGridCsv.Build([row], ["candidate", "source"], [], Now).Rows.Single()[1]);
    }

    [Fact]
    public void Build_AValueThatDoesNotParseForItsFieldType_IsWrittenAsItIs()
    {
        var row = Row();
        row.CustomFieldValues[Ask.Id] = "about 100";
        row.CustomFieldValues[Start.Id] = "soon";

        var cells = TicketGridCsv.Build([row], ["candidate", Cf(Ask), Cf(Start)], Fields, Now).Rows.Single();

        Assert.Equal(["about 100", "soon"], cells.Skip(1));
    }

    [Fact]
    public void Build_ACustomFieldNamedLikeAFormula_IsGuardedInTheHeaderWhenWritten()
    {
        var evil = new GridCustomField(Guid.NewGuid(), "=HYPERLINK(\"http://x\")", CustomFieldTypeConstants.Text);
        var table = TicketGridCsv.Build([Row()], ["candidate", Cf(evil)], [evil], Now);

        var text = System.Text.Encoding.UTF8.GetString(CsvExportWriter.Write(table.Headers, table.Rows));

        Assert.Contains("'=HYPERLINK", text);
        Assert.DoesNotContain(",=HYPERLINK", text);
    }
}
