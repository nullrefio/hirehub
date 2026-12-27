using System.Text;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Candidate.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Candidate.Services;

/// <summary>Covers CandidateService.ImportCsv (TIER0-CHUNK14-SPEC.md §0 Decisions 2/5/6) — the
/// fixed FirstName,LastName,Email,Phone,Source schema, per-row partial success, the blank-Source
/// default, and the row-count cap.</summary>
public class CandidateImportCsvTests : TestBase
{
    private CandidateService BuildService() => GetService<CandidateService>(
        GetService<AuditService>(), new FakeResumeStorageService(), new FakeResumeParsingService(null), GetJobAuthorizationService(), GetAutomationTriggerService());

    private static Stream ToStream(string csv) => new MemoryStream(Encoding.UTF8.GetBytes(csv));

    [Fact]
    public async Task ImportCsv_CleanFile_EveryRowSucceeds()
    {
        var service = BuildService();
        var csv = "FirstName,LastName,Email,Phone,Source\n" +
                  "Ada,Lovelace,ada@example.com,555-1000,LinkedIn\n" +
                  "Grace,Hopper,grace@example.com,555-2000,Referral\n";

        var results = (await service.ImportCsv(ToStream(csv))).Items;

        Assert.Equal(2, results.Count);
        Assert.All(results, r => Assert.True(r.Succeeded));
        Assert.All(results, r => Assert.NotNull(r.CandidateId));

        var ada = await service.Get(results[0].CandidateId!.Value);
        Assert.Equal("Ada", ada.FirstName);
        Assert.Equal("LinkedIn", ada.Source);
    }

    [Fact]
    public async Task ImportCsv_OneMalformedRow_MissingLastName_IsAPerRowFailure_OthersStillImport()
    {
        var service = BuildService();
        var csv = "FirstName,LastName,Email,Phone,Source\n" +
                  "Ada,,ada@example.com,555-1000,LinkedIn\n" +
                  "Grace,Hopper,grace@example.com,555-2000,Referral\n";

        var results = (await service.ImportCsv(ToStream(csv))).Items;

        Assert.Equal(2, results.Count);
        Assert.Equal(1, results.Count(r => r.RowNumber == 2));
        var failedRow = results.Single(r => r.RowNumber == 2);
        var succeededRow = results.Single(r => r.RowNumber == 3);
        Assert.False(failedRow.Succeeded);
        Assert.NotNull(failedRow.Error);
        Assert.True(succeededRow.Succeeded);
    }

    [Fact]
    public async Task ImportCsv_BlankSource_DefaultsToCsvImport()
    {
        var service = BuildService();
        var csv = "FirstName,LastName,Email,Phone,Source\n" +
                  "Ada,Lovelace,,,\n";

        var results = (await service.ImportCsv(ToStream(csv))).Items;

        var row = Assert.Single(results);
        Assert.True(row.Succeeded);
        var candidate = await service.Get(row.CandidateId!.Value);
        Assert.Equal("CSV Import", candidate.Source);
    }

    [Fact]
    public async Task ImportCsv_ExceedingCsvImportMaxRows_RejectedUpFront_NoPartialWrites()
    {
        var service = BuildService();
        var sb = new StringBuilder("FirstName,LastName,Email,Phone,Source\n");
        for (var i = 0; i <= CandidateService.CsvImportMaxRows; i++)
            sb.AppendLine($"First{i},Last{i},,,");

        await Assert.ThrowsAsync<ArgumentException>(() => service.ImportCsv(ToStream(sb.ToString())));

        var count = (await service.List(new Nullref.HireHub.Services.Core.Features.Candidate.Models.CandidateListQueryModel { PageSize = 1 })).TotalItems;
        Assert.Equal(0, count);
    }

    [Fact]
    public async Task ImportCsv_EmptyStream_ReturnsNoRows()
    {
        var service = BuildService();
        var results = (await service.ImportCsv(ToStream(""))).Items;
        Assert.Empty(results);
    }

    [Fact]
    public async Task ImportCsv_HeaderOnly_ReturnsNoRows()
    {
        var service = BuildService();
        var results = (await service.ImportCsv(ToStream("FirstName,LastName,Email,Phone,Source\n"))).Items;
        Assert.Empty(results);
    }
}
