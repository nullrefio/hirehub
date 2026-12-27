using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.SourceSpend.Models;
using Nullref.HireHub.Services.Core.Features.SourceSpend.Services;
using Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.SourceSpend;

/// <summary>Chunk 69: the spend grid and its one write: upsert by (source key, month), case-insensitive matching, clearing a cell, integration clients by id, the ViewRates rule, and which rows the grid offers.</summary>
public class SourceSpendServiceTests : BoardSignalsTestBase
{
    private static readonly DateOnly Oct = new(2026, 10, 1);
    private static readonly DateOnly Nov = new(2026, 11, 1);

    private sealed class ClockedService(IServiceConfiguration configuration, IJobAuthorizationService auth, DateTime now) : SourceSpendService(configuration, auth)
    {
        protected override DateTime NowUtc() => now;
    }

    private SourceSpendService Build() => GetService<SourceSpendService>(GetJobAuthorizationService());

    private static SaveSourceSpendModel Text(string source, DateOnly month, decimal? amount, string currency = "USD", string? note = null)
        => new() { Source = source, Month = month, Amount = amount, Currency = currency, Note = note };

    private int Rows()
    {
        using var context = OpenTenantContext();
        return context.SourceSpend.Count();
    }

    private void TicketFrom(World world, string? source, Guid? clientId = null)
    {
        var ticket = SeedTicket(world);
        using var context = OpenTenantContext();
        var row = context.Ticket.Single(x => x.Id == ticket);
        row.Source = source;
        row.IntegrationClientId = clientId;
        context.SaveChanges();
    }

    [Fact]
    public async Task Save_CreatesTheCell_ThenUpdatesTheSameKeyAndMonth()
    {
        SignInAsAdmin();

        var first = await Build().Save(Text("Indeed", Oct, 1200m, note: "Spring promo"));
        var second = await Build().Save(Text("Indeed", Oct, 1350.5m, "usd", "  Featured listing  "));

        Assert.Equal(first.Id, second.Id);
        Assert.Equal(1350.5m, second.Amount);
        Assert.Equal("USD", second.Currency);
        Assert.Equal("Featured listing", second.Note);
        Assert.Equal(Oct, second.Month);
        Assert.Equal(1, Rows());

        await Build().Save(Text("Indeed", Nov, 900m));
        Assert.Equal(2, Rows());
    }

    [Fact]
    public async Task Save_MatchesTheSourceIgnoringCaseAndSpaces_SoItUpdatesInsteadOfInserting()
    {
        SignInAsAdmin();
        await Build().Save(Text("Indeed", Oct, 100m));

        var again = await Build().Save(Text("  INDEED ", Oct, 250m));

        Assert.Equal(1, Rows());
        Assert.Equal(250m, again.Amount);
        using var context = OpenTenantContext();
        var row = context.SourceSpend.Single();
        Assert.Equal("Indeed", row.Source); // the spelling first typed is kept
        Assert.Equal("source:indeed", row.SourceKey);
        Assert.Null(row.IntegrationClientId);
    }

    [Fact]
    public async Task Save_AnAmountOfNull_DeletesTheRow_AndClearingAnEmptyCellIsFine()
    {
        SignInAsAdmin();
        await Build().Save(Text("Indeed", Oct, 100m, note: "x"));

        var cleared = await Build().Save(Text("indeed", Oct, null));
        var again = await Build().Save(Text("indeed", Oct, null));

        Assert.Equal(0, Rows());
        Assert.Null(cleared.Id);
        Assert.Null(cleared.Amount);
        Assert.Null(cleared.Note);
        Assert.Equal(Oct, again.Month);
    }

    [Fact]
    public async Task Save_ForAClient_StoresItsLabelAndItsIdKey_AndFollowsARename()
    {
        SignInAsAdmin();
        var clientId = SeedIntegrationClient("northwind-therapy", "Northwind Therapy Partners");
        using (var context = OpenTenantContext())
        {
            context.IntegrationClient.Single(x => x.Id == clientId).SourceLabel = "Northwind Therapy";
            context.SaveChanges();
        }

        await Build().Save(new SaveSourceSpendModel { IntegrationClientId = clientId, Month = Oct, Amount = 1200m });
        using (var context = OpenTenantContext())
        {
            context.IntegrationClient.Single(x => x.Id == clientId).SourceLabel = "Northwind Therapy (new)";
            context.SaveChanges();
        }

        await Build().Save(new SaveSourceSpendModel { IntegrationClientId = clientId, Month = Oct, Amount = 1300m });

        using var check = OpenTenantContext();
        var row = check.SourceSpend.Single();
        Assert.Equal("client:" + clientId.ToString("N"), row.SourceKey);
        Assert.Equal(clientId, row.IntegrationClientId);
        Assert.Equal("Northwind Therapy (new)", row.Source);
        Assert.Equal(1300m, row.Amount);
    }

    [Fact]
    public async Task Save_AnUnknownClient_Is404()
    {
        SignInAsAdmin();

        await Assert.ThrowsAsync<EntityNotFoundException>(() => Build().Save(new SaveSourceSpendModel { IntegrationClientId = Guid.NewGuid(), Month = Oct, Amount = 5m }));
        Assert.Equal(0, Rows());
    }

    [Fact]
    public async Task Save_InvalidInput_Is422_AndWritesNothing()
    {
        SignInAsAdmin();

        await Assert.ThrowsAsync<RequestValidationException>(() => Build().Save(Text("Manual (recruiter-added)", Oct, 5m)));
        await Assert.ThrowsAsync<RequestValidationException>(() => Build().Save(Text("Indeed", new DateOnly(2026, 10, 15), 5m)));
        await Assert.ThrowsAsync<RequestValidationException>(() => Build().Save(new SaveSourceSpendModel { Month = Oct, Amount = 5m }));
        Assert.Equal(0, Rows());
    }

    [Fact]
    public async Task WithoutViewRates_BothActionsAre403_ViewRatesRequired()
    {
        SignInAsUserWithPermissions(PermissionConstants.ManageSourceSpend);

        var save = await Assert.ThrowsAsync<CodedForbiddenException>(() => Build().Save(Text("Indeed", Oct, 5m)));
        var list = await Assert.ThrowsAsync<CodedForbiddenException>(() => Build().List(Oct, Nov));

        Assert.Equal("view_rates_required", save.Code);
        Assert.Equal("view_rates_required", list.Code);
        Assert.Equal(0, Rows());
    }

    [Fact]
    public async Task List_HasEveryClient_EveryTextSource_AndEverySourceWithSpend_NeverManual()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var therapy = SeedIntegrationClient("jt", "Northwind Therapy");
        var idle = SeedIntegrationClient("idle", "Idle Board", isActive: false);
        TicketFrom(world, "Referral");
        TicketFrom(world, "referral ");
        TicketFrom(world, "Career Site");
        TicketFrom(world, null);
        TicketFrom(world, "");
        TicketFrom(world, "Manual (recruiter-added)");
        TicketFrom(world, "Northwind Therapy / Travel", therapy); // a client's ticket: the client row, not a text row
        await Build().Save(Text("Indeed Sponsored", Oct, 900m)); // spend but no ticket

        var grid = await Build().List(new DateOnly(2026, 9, 10), new DateOnly(2026, 11, 20));

        Assert.Equal(new DateOnly(2026, 9, 1), grid.From);
        Assert.Equal(new DateOnly(2026, 11, 1), grid.To);
        Assert.Equal([new DateOnly(2026, 9, 1), Oct, Nov], grid.Months);
        Assert.Equal(["Career Site", "Idle Board", "Indeed Sponsored", "Northwind Therapy", "Referral"], grid.Sources.Select(x => x.Name));
        Assert.Equal([false, true, false, true, false], grid.Sources.Select(x => x.IsIntegrationClient));
        Assert.Equal(idle, grid.Sources[1].IntegrationClientId);
        Assert.All(grid.Sources, x => Assert.Equal(3, x.Cells.Count));
        var sponsored = grid.Sources.Single(x => x.Name == "Indeed Sponsored");
        Assert.Equal("source:indeed sponsored", sponsored.SourceKey);
        Assert.Equal([null, 900m, null], sponsored.Cells.Select(x => x.Amount));
        Assert.Equal(900m, sponsored.Total);
        Assert.Null(grid.Sources.Single(x => x.Name == "Referral").Total);
        Assert.DoesNotContain(grid.Sources, x => x.Name.StartsWith("Manual"));
    }

    [Fact]
    public async Task List_TotalsACurrency_ButNeverMixesTwo_AndOffersTheCommonCurrency()
    {
        SignInAsAdmin();
        await Build().Save(Text("Indeed", Oct, 100m));
        await Build().Save(Text("Indeed", Nov, 50m));
        await Build().Save(Text("Monster", Oct, 100m, "CAD"));
        await Build().Save(Text("Monster", Nov, 100m, "USD"));
        await Build().Save(Text("Dice", Oct, 70m, "CAD"));

        var grid = await Build().List(Oct, Nov);

        Assert.Equal(150m, grid.Sources.Single(x => x.Name == "Indeed").Total);
        Assert.Null(grid.Sources.Single(x => x.Name == "Monster").Total);
        Assert.Equal(70m, grid.Sources.Single(x => x.Name == "Dice").Total);
        Assert.Equal("USD", grid.DefaultCurrency);
        Assert.Equal("CAD", (await Build().List(Oct, Oct)).DefaultCurrency); // 2 of the 3 October rows
        Assert.Equal("USD", (await Build().List(new DateOnly(2027, 5, 1), new DateOnly(2027, 5, 1))).DefaultCurrency);
    }

    [Fact]
    public async Task List_ASourceSeenOnTicketsOnlyInTheLast24Months_IsOffered()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        TicketFrom(world, "Referral");
        var future = new ClockedServiceFactory(this).At(DateTime.UtcNow.AddMonths(30));

        var now = await Build().List(Oct, Oct);
        var later = await future.List(Oct, Oct);

        Assert.Contains(now.Sources, x => x.Name == "Referral");
        Assert.DoesNotContain(later.Sources, x => x.Name == "Referral");
    }

    [Fact]
    public async Task List_RefusesABackwardsOrTooLongWindow()
    {
        SignInAsAdmin();

        await Assert.ThrowsAsync<RequestValidationException>(() => Build().List(Nov, Oct));
        await Assert.ThrowsAsync<RequestValidationException>(() => Build().List(new DateOnly(2024, 10, 1), new DateOnly(2026, 10, 1)));
        var ok = await Build().List(new DateOnly(2024, 11, 1), new DateOnly(2026, 10, 1));
        Assert.Equal(24, ok.Months.Count);
    }

    private sealed class ClockedServiceFactory(SourceSpendServiceTests test)
    {
        public SourceSpendService At(DateTime now) => test.GetService<ClockedService>(test.GetJobAuthorizationService(), now);
    }
}
