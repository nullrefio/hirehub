using Nullref.HireHub.Services.Core.Features.Analytics.Models;
using Nullref.HireHub.Services.Core.Features.Analytics.Services;
using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;
using Nullref.HireHub.Services.Core.Features.Assignment.Utilities;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.Candidate.Models;
using Nullref.HireHub.Services.Core.Features.Candidate.Services;
using Nullref.HireHub.Services.Core.Features.CandidateAvailability.Utilities;
using Nullref.HireHub.Services.Core.Features.Export.Models;
using Nullref.HireHub.Services.Core.Features.Export.Utilities;
using Nullref.HireHub.Services.Core.Features.Hotlist.Services;
using Nullref.HireHub.Services.Core.Features.Submittal.Models;
using Nullref.HireHub.Services.Core.Features.Submittal.Services;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;
using Nullref.HireHub.Services.Core.Features.Ticket.Services;

namespace Nullref.HireHub.Services.Core.Features.Export.Services;

public interface IExportService
{
    /// <summary>Chunk 59c: the pipeline grid as a CSV file: every row of the same query <c>GET tickets/grid</c> takes (the board's tickets for the saved view, scope and quick filters; paging is ignored), in the chosen columns and sort. A column the caller cannot see
    /// is left out, a confidential job or custom field the caller may not see is as hidden as in the grid. Audited as an Export of Ticket.</summary>
    [QueryMethod]
    Task<CsvFileModel> GetGrid(TicketGridExportQueryModel query);

    /// <summary>Chunk 59c: the candidates list as a CSV file, every candidate of the search / talent-pool / licensed-in filter, in the importer's five columns. Audited as an Export of Candidate (contact data).</summary>
    [QueryMethod]
    Task<CsvFileModel> GetCandidates(CandidateListQueryModel query);

    /// <summary>Chunk 59c: the submittals list as a CSV file, every submittal of the same filters <c>GET submittals</c> takes (the tickets the caller may see; a confidential job the caller cannot see is left out). The presented bill and pay rates are columns only for a
    /// caller who holds ViewRates tenant-wide. Audited as an Export of Submittal.</summary>
    [QueryMethod]
    Task<CsvFileModel> GetSubmittals(SubmittalListQueryModel query);

    /// <summary>Chunk 59c: one analytics table (<see cref="AnalyticsReportTables.Keys"/>) as a CSV file, from the same report call the page makes, so its small-N withholding, confidential-job exclusion and filters are the report's own (422 for an unknown report or a
    /// missing required job / stage; the spread table also needs ViewRates, which the report call checks). Audited as an Export of Report.</summary>
    [QueryMethod]
    Task<CsvFileModel> GetReport(AnalyticsExportQueryModel query);

    /// <summary>Chunk 59b: a hotlist as a CSV file, in list order, limited to the entries the caller may see (a candidate needs ViewCandidates, a job one they can open). A list that is neither theirs nor shared with the company is a 404.
    /// Audited as an Export of Hotlist (contact data when it holds candidates or contacts).</summary>
    [QueryMethod]
    Task<CsvFileModel> GetHotlist(Guid id);
}

/// <summary>
/// Chunk 59c (AGENCY-WORKFLOW-PLAN.md): the CSV exports. It never queries a list itself: each export calls the service behind the screen it exports (<see cref="ITicketGridService"/>, <see cref="ICandidateService"/>, <see cref="ISubmittalService"/>,
/// <see cref="IAnalyticsService"/>) page by page, so visibility, confidential-job rules and small-N suppression are those services' and an export can never show more than the screen. The table layout is pure (<see cref="TicketGridCsv"/>, <see cref="ListCsv"/>,
/// <see cref="AnalyticsReportTables"/>) and the file is written by <see cref="CsvExportWriter"/> (UTF-8 with a BOM, formula-injection guard, size cap). Authorization is the controller's, the same permission as the screen. Every export writes an
/// <see cref="AuditActionConstants.Export"/> audit entry after the file is built and before it is returned (a failure to audit fails the request): "export of personal data is a read".
/// </summary>
[ScopedLifetime]
public class ExportService(
    IServiceConfiguration serviceConfiguration,
    IJobAuthorizationService jobAuthorizationService,
    IAuditService auditService,
    ITicketGridService ticketGridService,
    ICandidateService candidateService,
    ISubmittalService submittalService,
    IAnalyticsService analyticsService,
    IHotlistService hotlistService,
    IPlacementOutcomesService placementOutcomesService)
    : ServiceBase(serviceConfiguration), IExportService
{
    /// <summary>The page size used to read a list: the largest the list services allow.</summary>
    public const int PageSize = 200;

    /// <summary>"Now" (UTC); virtual so a test can fix the clock.</summary>
    protected virtual DateTime NowUtc() => DateTime.UtcNow;

    public async Task<CsvFileModel> GetGrid(TicketGridExportQueryModel query)
    {
        query.Validate();

        var userId = UserContextService.UserId;
        var canViewCandidates = await jobAuthorizationService.HasTenantWidePermission(userId, PermissionConstants.ViewCandidates);
        var canViewConfidential = await jobAuthorizationService.HasTenantWidePermission(userId, PermissionConstants.ViewConfidentialFields);
        var customFields = (await TenantContext.CustomField.AsNoTracking()
                .Where(x => canViewConfidential || !x.IsConfidential)
                .OrderBy(x => x.DisplayOrder).ThenBy(x => x.Name)
                .Select(x => new GridCustomField(x.Id, x.Name, x.Type))
                .ToListAsync());
        var columns = TicketGridCsv.ResolveColumns(query.Columns, customFields, canViewCandidates);

        var rows = new List<TicketGridRowModel>();
        await ReadPages(
            page => ticketGridService.List(new TicketGridQueryModel
            {
                SavedViewId = query.SavedViewId,
                ClientId = query.ClientId,
                FacilityId = query.FacilityId,
                PipelineId = query.PipelineId,
                AssigneeIds = query.AssigneeIds,
                Unassigned = query.Unassigned,
                BlockedOnly = query.BlockedOnly,
                FlaggedOnly = query.FlaggedOnly,
                Chip = query.Chip,
                ColorMode = query.ColorMode,
                Search = query.Search,
                Order = query.Order,
                PageNumber = page,
                PageSize = PageSize,
            }),
            rows);

        var now = NowUtc();
        var table = TicketGridCsv.Build(rows, columns, customFields, now);
        return await Finish(table, now, AuditSubjectTypeConstants.Ticket, Guid.Empty, DataClassConstants.Recruiting);
    }

    public async Task<CsvFileModel> GetCandidates(CandidateListQueryModel query)
    {
        query.Validate();

        var candidates = new List<CandidateModel>();
        await ReadPages(
            page => candidateService.List(new CandidateListQueryModel
            {
                Search = query.Search,
                InTalentPoolOnly = query.InTalentPoolOnly,
                LicensedIn = query.LicensedIn,
                AvailableWithinDays = query.AvailableWithinDays,
                Specialty = query.Specialty,
                BenchState = query.BenchState,
                NearFacilityId = query.NearFacilityId,
                NearZip = query.NearZip,
                WithinMiles = query.WithinMiles,
                Order = query.Order,
                PageNumber = page,
                PageSize = PageSize,
            }),
            candidates);

        return await Finish(ListCsv.ForCandidates(candidates), NowUtc(), AuditSubjectTypeConstants.Candidate, Guid.Empty, DataClassConstants.CandidateContact);
    }

    public async Task<CsvFileModel> GetSubmittals(SubmittalListQueryModel query)
    {
        query.Validate();

        var items = new List<SubmittalListItemModel>();
        await ReadPages(
            page => submittalService.List(new SubmittalListQueryModel
            {
                Mine = query.Mine,
                Awaiting = query.Awaiting,
                NoReply = query.NoReply,
                Status = query.Status,
                ClientId = query.ClientId,
                From = query.From,
                To = query.To,
                Search = query.Search,
                Order = query.Order,
                PageNumber = page,
                PageSize = PageSize,
            }),
            items);

        // The rates are read for exactly the submittals the list returned, and only for a caller who may see rates (the same check the ticket drawer's submittal panel makes).
        IReadOnlyDictionary<Guid, SubmittalRates>? rates = null;
        if (await jobAuthorizationService.HasTenantWidePermission(UserContextService.UserId, PermissionConstants.ViewRates))
        {
            var ids = items.Select(x => x.Id).ToList();
            var found = new Dictionary<Guid, SubmittalRates>();
            foreach (var chunk in ids.Chunk(1000))
            {
                var part = await TenantContext.Submittal.AsNoTracking()
                    .Where(x => chunk.Contains(x.Id))
                    .Select(x => new { x.Id, x.BillRatePresented, x.PayRatePresented })
                    .ToListAsync();
                foreach (var rate in part)
                    found[rate.Id] = new SubmittalRates(rate.BillRatePresented, rate.PayRatePresented);
            }

            rates = found;
        }

        return await Finish(ListCsv.ForSubmittals(items, rates), NowUtc(), AuditSubjectTypeConstants.Submittal, Guid.Empty, DataClassConstants.Recruiting);
    }

    public async Task<CsvFileModel> GetReport(AnalyticsExportQueryModel query)
    {
        query.Validate();

        var key = AnalyticsReportTables.Keys.First(x => x.Equals(query.Report!.Trim(), StringComparison.OrdinalIgnoreCase));
        var range = new AnalyticsDateRangeModel { From = query.From, To = query.To };
        DateOnly? fromDay = query.From is { } f ? DateOnly.FromDateTime(f) : null;
        DateOnly? toDay = query.To is { } t ? DateOnly.FromDateTime(t) : null;

        CsvTable table;
        switch (key)
        {
            case AnalyticsReportTables.Funnel:
                table = AnalyticsReportTables.ForFunnel(await analyticsService.GetFunnel(query.JobId, range));
                break;
            case AnalyticsReportTables.SourceEffectiveness:
                table = AnalyticsReportTables.ForSourceEffectiveness(await analyticsService.GetSourceEffectiveness(query.JobId, range));
                break;
            case AnalyticsReportTables.ApplicationDropOff:
                table = AnalyticsReportTables.ForApplicationDropOff(await analyticsService.GetApplicationDropOff(query.JobId!.Value, range));
                break;
            case AnalyticsReportTables.OfferAcceptance:
                table = AnalyticsReportTables.ForOfferAcceptance(await analyticsService.GetOfferAcceptance(query.JobId, range));
                break;
            case AnalyticsReportTables.HiresOverTime:
                table = AnalyticsReportTables.ForHiresOverTime(await analyticsService.GetHiresOverTime(query.JobId, range));
                break;
            case AnalyticsReportTables.InterviewerLoad:
                table = AnalyticsReportTables.ForInterviewerLoad(await analyticsService.GetInterviewerLoad(query.JobId, range));
                break;
            case AnalyticsReportTables.PipelineCounts:
                table = AnalyticsReportTables.ForPipelineCounts(await analyticsService.GetPipelineCounts(query.JobId));
                break;
            case AnalyticsReportTables.TimeInStage:
                table = AnalyticsReportTables.ForTimeInStage(await analyticsService.GetTimeInStage(query.JobId));
                break;
            case AnalyticsReportTables.StalledTickets:
                table = AnalyticsReportTables.ForStalledTickets(await analyticsService.GetTimeInStage(query.JobId));
                break;
            case AnalyticsReportTables.StageFlow:
            {
                var (from, to) = AnalyticsRanges.Days(fromDay, toDay);
                table = AnalyticsReportTables.ForStageFlow(await analyticsService.GetStageFlow(query.JobId!.Value, from, to));
                break;
            }
            case AnalyticsReportTables.StageDurations:
            {
                var (from, to) = AnalyticsRanges.Days(fromDay, toDay);
                table = AnalyticsReportTables.ForStageDurations(await analyticsService.GetStageDurations(query.JobId!.Value, query.StageId!.Value, from, to));
                break;
            }
            case AnalyticsReportTables.SourceYield:
            {
                var (from, to) = AnalyticsRanges.Days(fromDay, toDay);
                table = AnalyticsReportTables.ForSourceYield(await analyticsService.GetSourceYield(from, to, query.Specialty));
                break;
            }
            case AnalyticsReportTables.RecruiterConversion:
            {
                var (from, to) = AnalyticsRanges.Days(fromDay, toDay);
                table = AnalyticsReportTables.ForRecruiterConversion(await analyticsService.GetRecruiterConversion(from, to));
                break;
            }
            case AnalyticsReportTables.Demand:
                table = AnalyticsReportTables.ForDemand(await analyticsService.GetDemand(query.GroupBy));
                break;
            case AnalyticsReportTables.SupplyDemand:
                table = AnalyticsReportTables.ForSupplyDemand(await analyticsService.GetSupplyDemand(query.HorizonDays ?? BenchRules.DefaultHorizonDays));
                break;
            case AnalyticsReportTables.Spread:
            {
                var (from, to) = AnalyticsRanges.Days(fromDay, toDay);
                table = AnalyticsReportTables.ForSpread(await analyticsService.GetSpread(from, to, query.GroupBy));
                break;
            }
            case AnalyticsReportTables.CrossTab:
            {
                var (from, to) = AnalyticsRanges.Days(fromDay, toDay);
                table = AnalyticsReportTables.ForCrossTab(await analyticsService.GetCrossTab(from, to, query.GroupBy));
                break;
            }
            case AnalyticsReportTables.TimeToFillChart:
            {
                var (from, to) = AnalyticsRanges.Days(fromDay, toDay);
                table = AnalyticsReportTables.ForTimeToFillChart(await analyticsService.GetTimeToFillChart(from, to));
                break;
            }
            case AnalyticsReportTables.BookedGp:
                table = AnalyticsReportTables.ForBookedGp(await analyticsService.GetBookedGp(query.Weeks ?? BookedGpRules.DefaultWeeks));
                break;
            case AnalyticsReportTables.HeadsOnBilling:
            {
                var (from, to) = HeadsOnBillingRules.Resolve(fromDay, toDay, AssignmentRules.TodayUtc());
                table = AnalyticsReportTables.ForHeadsOnBilling(await analyticsService.GetHeadsOnBilling(from, to));
                break;
            }
            case AnalyticsReportTables.ClientScorecard:
            {
                var (from, to) = AnalyticsRanges.Days(fromDay, toDay);
                table = AnalyticsReportTables.ForClientScorecard(await analyticsService.GetClientScorecard(query.ClientId!.Value, from, to));
                break;
            }
            case AnalyticsReportTables.GpConcentration:
            {
                var (from, to) = AnalyticsRanges.Days(fromDay, toDay);
                table = AnalyticsReportTables.ForGpConcentration(await analyticsService.GetGpConcentration(from, to));
                break;
            }
            case AnalyticsReportTables.ClientScorecards:
            {
                var (from, to) = AnalyticsRanges.Days(fromDay, toDay);
                table = AnalyticsReportTables.ForClientScorecards(await analyticsService.GetClientScorecards(from, to));
                break;
            }
            case AnalyticsReportTables.FallOffs:
            {
                var (from, to) = AnalyticsRanges.Months(fromDay, toDay, FallOffRules.TrendMonths);
                table = AnalyticsReportTables.ForFallOffs(await placementOutcomesService.GetFallOffs(from, to, query.GroupBy));
                break;
            }
            case AnalyticsReportTables.FallOffReasons:
            {
                var (from, to) = AnalyticsRanges.Months(fromDay, toDay, FallOffRules.TrendMonths);
                table = AnalyticsReportTables.ForFallOffReasons(await placementOutcomesService.GetFallOffs(from, to, query.GroupBy));
                break;
            }
            case AnalyticsReportTables.EvaluationFacilities:
            {
                var (from, to) = AnalyticsRanges.Months(fromDay, toDay, FallOffRules.TrendMonths);
                table = AnalyticsReportTables.ForEvaluationFacilities(await placementOutcomesService.GetEvaluations(from, to));
                break;
            }
            case AnalyticsReportTables.EvaluationRecruiters:
            {
                var (from, to) = AnalyticsRanges.Months(fromDay, toDay, FallOffRules.TrendMonths);
                table = AnalyticsReportTables.ForEvaluationRecruiters(await placementOutcomesService.GetEvaluations(from, to));
                break;
            }
            case AnalyticsReportTables.RetentionCohorts:
            {
                var (from, to) = AnalyticsRanges.Months(fromDay, toDay, RetentionRules.DefaultMonths);
                table = AnalyticsReportTables.ForRetentionCohorts(await placementOutcomesService.GetRetentionCohorts(RetentionRules.DefaultMonths, from, to));
                break;
            }
            case AnalyticsReportTables.RedeployRate:
            {
                var (from, to) = AnalyticsRanges.Months(fromDay, toDay, RetentionRules.DefaultMonths);
                table = AnalyticsReportTables.ForRedeployRate(await placementOutcomesService.GetRetentionCohorts(RetentionRules.DefaultMonths, from, to));
                break;
            }
            case AnalyticsReportTables.ClinicianLtv:
                table = AnalyticsReportTables.ForClinicianLtv(await placementOutcomesService.GetClinicianLtv(ClinicianLtvRules.DefaultTop));
                break;
            case AnalyticsReportTables.PlacementMap:
                table = AnalyticsReportTables.ForPlacementMap(await analyticsService.GetPlacementMap(false));
                break;
            case AnalyticsReportTables.SourceRoi:
            {
                var (from, to) = SourceRoiRules.SnapToMonths(fromDay, toDay, DateOnly.FromDateTime(NowUtc()));
                table = AnalyticsReportTables.ForSourceRoi(await analyticsService.GetSourceRoi(from, to));
                break;
            }
            case AnalyticsReportTables.FileCompleteness:
                table = AnalyticsReportTables.ForFileCompleteness(await analyticsService.GetFileCompleteness(MonthText(fromDay)));
                break;
            case AnalyticsReportTables.IncompleteFiles:
                table = AnalyticsReportTables.ForIncompleteFiles(await analyticsService.GetFileCompleteness(MonthText(fromDay)));
                break;
            default:
            {
                var (from, to) = AnalyticsRanges.Weeks(fromDay, toDay);
                table = AnalyticsReportTables.ForOpeningsFlow(await analyticsService.GetOpeningsFlow(from, to));
                break;
            }
        }

        return await Finish(table, NowUtc(), AuditSubjectTypeConstants.Report, AnalyticsReportTables.AuditId(key), DataClassConstants.Recruiting);
    }

    public async Task<CsvFileModel> GetHotlist(Guid id)
    {
        var (hotlist, items) = await hotlistService.ReadForExport(id);
        if (items.Count > CsvExportWriter.MaxRows)
            throw new CodedUnprocessableException("export_too_large", $"This export has more than {CsvExportWriter.MaxRows:N0} rows. Narrow the filter and try again.");

        return await Finish(ListCsv.ForHotlist(hotlist.Name, items), NowUtc(), AuditSubjectTypeConstants.Hotlist, hotlist.Id, DataClassConstants.CandidateContact);
    }

    /// <summary>Reads a list one page at a time (1-based) until its total is reached, into <paramref name="into"/>. A total above the export cap stops before the rest is read (422 <c>export_too_large</c>).</summary>
    /// <summary>Chunk 70: the month the personnel-file reports take from the export's From day (<c>yyyy-MM</c>); no day is the report's own default, the last complete month.</summary>
    private static string MonthText(DateOnly? day) => day is { } d ? d.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture) : string.Empty;

    private static async Task ReadPages<T>(Func<int, Task<PaginatedResponseModel<T>>> readPage, List<T> into) where T : class, IModel
    {
        var page = 1;
        while (true)
        {
            var result = await readPage(page);
            if (result.TotalItems > CsvExportWriter.MaxRows)
                throw new CodedUnprocessableException("export_too_large", $"This export has more than {CsvExportWriter.MaxRows:N0} rows. Narrow the filter and try again.");

            into.AddRange(result.Items);
            if (result.Items.Count == 0 || into.Count >= result.TotalItems)
                return;
            page++;
        }
    }

    /// <summary>Writes the file and then the audit entry (an export that cannot be audited is not handed out).</summary>
    private async Task<CsvFileModel> Finish(CsvTable table, DateTime nowUtc, AuditSubjectTypeConstants subject, Guid subjectId, DataClassConstants dataClass)
    {
        var content = CsvExportWriter.Write(table.Headers, table.Rows);
        await auditService.Log(subject, subjectId, AuditActionConstants.Export, dataClass, PurposeCodeConstants.RoutineRecruiting);
        return new CsvFileModel
        {
            Content = content,
            FileName = CsvExportWriter.FileName(table.FileBase, nowUtc),
            RowCount = table.Rows.Count,
        };
    }
}
