using System.ComponentModel.DataAnnotations;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Candidate.Models;
using Nullref.HireHub.Services.Core.Features.Candidate.Services;
using Nullref.HireHub.Services.Core.Features.SavedView.Utilities;
using Nullref.HireHub.Services.Core.Filtering;
using Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;
using Nullref.HireHub.Services.Core.Tests.Features.Candidate.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.CandidateCredential;

/// <summary>
/// Chunk 53c: "Who can I send to this Texas job?". The <c>LicensedIn</c> filter field in the ticket filter (so saved views, board chips, automation conditions and transition rules all get it) and the
/// <c>licensedIn</c> candidate-list filter: Verified, unexpired licences only, a compact licence counting for every member state, an expired licence never counting (it is still drawn on the map,
/// see <see cref="LicenceStateServiceTests"/>), and an unknown state code refused rather than silently matching nobody.
/// Four candidates on one job: Tess (single-state TX), Flo (compact, home FL, so TX too), Ed (TX licence expired) and Nia (no licence at all).
/// </summary>
public class LicenceStateFilterTests : CredentialReadinessTestBase
{
    private static readonly DateOnly RealToday = DateOnly.FromDateTime(DateTime.UtcNow);

    private sealed record Cast(World World, Guid Tess, Guid Flo, Guid Ed, Guid Nia, Guid TessTicket, Guid FloTicket, Guid EdTicket, Guid NiaTicket);

    private CandidateService BuildCandidateService() => GetService<CandidateService>(
        GetService<Nullref.HireHub.Services.Core.Features.Audit.Services.AuditService>(),
        new FakeResumeStorageService(), new FakeResumeParsingService(null), GetJobAuthorizationService(), GetAutomationTriggerService());

    private Guid LicenceType(string name, CredentialCategoryConstants category = CredentialCategoryConstants.License)
    {
        using var context = OpenTenantContext();
        var type = new TenantEntity.CredentialType { Name = name, Category = category, RequiresIssuingState = true };
        context.CredentialType.Add(type);
        context.SaveChanges();
        return type.Id;
    }

    private void GiveLicence(string email, Guid typeId, string issuingState, DateOnly? expiresOn)
    {
        var id = Give(email, typeId, CandidateCredentialStatusConstants.Verified, expiresOn);
        using var context = OpenTenantContext();
        context.CandidateCredential.Single(x => x.Id == id).IssuingState = issuingState;
        context.SaveChanges();
    }

    private Cast SeedCast()
    {
        var world = SeedWorld();
        var state = LicenceType("State licence (RN, LPN, APRN, MD, DO, PA, PT, OT, SLP)");
        var compact = LicenceType("Compact (NLC) licence");

        Guid Person(string first, string email)
        {
            var id = SeedCandidate(first, "Nurse");
            SetEmail(id, email);
            return id;
        }

        var tess = Person("Tess", "tess@candidate.test");
        var flo = Person("Flo", "flo@candidate.test");
        var ed = Person("Ed", "ed@candidate.test");
        var nia = Person("Nia", "nia@candidate.test");
        GiveLicence("tess@candidate.test", state, "TX", RealToday.AddDays(300));
        GiveLicence("flo@candidate.test", compact, "FL", RealToday.AddDays(300));
        GiveLicence("ed@candidate.test", state, "TX", RealToday.AddDays(-30));

        return new Cast(world, tess, flo, ed, nia,
            SeedTicket(world, world.ActiveStageId, candidateId: tess), SeedTicket(world, world.ActiveStageId, candidateId: flo),
            SeedTicket(world, world.ActiveStageId, candidateId: ed), SeedTicket(world, world.ActiveStageId, candidateId: nia));
    }

    private static FilterNodeModel LicensedIn(string value, FilterOperatorConstants op = FilterOperatorConstants.Equals)
        => new() { NodeType = FilterNodeTypeConstants.Compare, Field = FilterFieldConstants.LicensedIn, Operator = op, Value = value };

    private async Task<List<Guid>> Matching(FilterNodeModel node)
    {
        using var context = OpenTenantContext();
        var query = await new TicketFilterEvaluator().Apply(context.Ticket.AsNoTracking(), node, context);
        return await query.Select(x => x.Id).ToListAsync();
    }

    private Guid SeedLicenceView(string state, SavedViewShareScopeConstants scope = SavedViewShareScopeConstants.Tenant)
    {
        using var context = OpenTenantContext();
        var view = new TenantEntity.SavedView
        {
            Name = $"Licensed in {state}", OwnerUserId = Guid.NewGuid(), ShareScope = scope, Subject = SavedViewSubjectConstants.TicketBoard,
            FilterAst = new TenantEntity.FilterNode { NodeType = FilterNodeTypeConstants.Compare, Field = FilterFieldConstants.LicensedIn, Operator = FilterOperatorConstants.Equals, Value = state },
        };
        context.SavedView.Add(view);
        context.SaveChanges();
        return view.Id;
    }

    // ---- the ticket filter

    [Fact]
    public async Task Equals_KeepsTheTicketsOfCandidatesLicensedInThatState_CompactIncluded_ExpiredAndUnlicensedLeftOut()
    {
        var cast = SeedCast();

        var texas = await Matching(LicensedIn("TX"));

        Assert.Equal(new[] {cast.TessTicket, cast.FloTicket}.OrderBy(x => x), texas.OrderBy(x => x));
    }

    [Fact]
    public async Task Equals_IsCaseInsensitiveOnTheCode()
    {
        var cast = SeedCast();

        Assert.Equal(2, (await Matching(LicensedIn("tx"))).Count);
        Assert.Contains(cast.TessTicket, await Matching(LicensedIn("Tx")));
    }

    [Fact]
    public async Task ACompactLicence_CoversEveryMemberState_ButNotAStateOutsideTheCompact()
    {
        var cast = SeedCast();

        Assert.Equal([cast.FloTicket], await Matching(LicensedIn("GA")));
        Assert.Empty(await Matching(LicensedIn("OR")));
        Assert.Empty(await Matching(LicensedIn("CA")));
    }

    [Fact]
    public async Task In_KeepsCandidatesLicensedInAnyOfTheStates()
    {
        var cast = SeedCast();
        var oregon = SeedCandidate("Oz", "Nurse");
        SetEmail(oregon, "oz@candidate.test");
        GiveLicence("oz@candidate.test", LicenceType("Oregon licence"), "Oregon", null);
        var ozTicket = SeedTicket(cast.World, cast.World.ActiveStageId, candidateId: oregon);

        var either = await Matching(LicensedIn("OR, TX", FilterOperatorConstants.In));

        Assert.Equal(new[] {cast.TessTicket, cast.FloTicket, ozTicket}.OrderBy(x => x), either.OrderBy(x => x));
    }

    [Fact]
    public async Task NotEquals_KeepsTheOthers_IncludingTheExpiredAndTheUnlicensed()
    {
        var cast = SeedCast();

        var rest = await Matching(LicensedIn("TX", FilterOperatorConstants.NotEquals));

        Assert.Equal(new[] {cast.EdTicket, cast.NiaTicket}.OrderBy(x => x), rest.OrderBy(x => x));
    }

    [Fact]
    public async Task AnExpiredLicence_IsExcludedFromTheFilter_ButStillDrawnOnTheMap()
    {
        var cast = SeedCast();

        Assert.DoesNotContain(cast.EdTicket, await Matching(LicensedIn("TX")));

        var map = (await GetService<Nullref.HireHub.Services.Core.Features.CandidateCredential.Services.LicenceStateService>().GetForCandidate(cast.Ed)).States;
        var texas = Assert.Single(map);
        Assert.Equal("TX", texas.State);
        Assert.Equal(Nullref.HireHub.Services.Core.Features.CandidateCredential.Models.LicenceStatusConstants.Expired, texas.Status);
    }

    [Fact]
    public async Task AnUnknownStateCode_MatchesNobody()
    {
        SeedCast();

        Assert.Empty(await Matching(LicensedIn("ZZ")));
    }

    [Fact]
    public async Task ItComposesWithTheOtherFields()
    {
        var cast = SeedCast();
        var both = new FilterNodeModel
        {
            NodeType = FilterNodeTypeConstants.And,
            Clauses =
            [
                LicensedIn("TX"),
                new FilterNodeModel { NodeType = FilterNodeTypeConstants.Compare, Field = FilterFieldConstants.CandidateId, Operator = FilterOperatorConstants.Equals, Value = cast.Flo.ToString() },
            ],
        };

        Assert.Equal([cast.FloTicket], await Matching(both));
    }

    // ---- saved views and board chips

    [Fact]
    public async Task ASavedView_FilteredByLicensedIn_KeepsOnlyTheLicensedCandidatesTickets()
    {
        var cast = SeedCast();
        var userId = SignInAsAdmin();
        var view = SeedLicenceView("TX");

        using var context = OpenTenantContext();
        var kept = await (await SavedViewTicketFilter.Apply(new TicketFilterEvaluator(), context, userId, context.Ticket.AsNoTracking(), view)).Select(x => x.Id).ToListAsync();

        Assert.Equal(new[] {cast.TessTicket, cast.FloTicket}.OrderBy(x => x), kept.OrderBy(x => x));
    }

    [Fact]
    public async Task ABoardChip_FilteredByLicensedIn_NarrowsTheCardSignalsToTheSameTickets()
    {
        var cast = SeedCast();
        SignInAsAdmin();
        var view = SeedLicenceView("TX");

        var ids = (await BuildService().ListSignals(Now, null, view)).Items.Select(x => x.TicketId).ToHashSet();

        Assert.Equal(new[] {cast.TessTicket, cast.FloTicket}.OrderBy(x => x), ids.OrderBy(x => x));
    }

    // ---- validation of the filter node

    [Theory]
    [InlineData("TX", FilterOperatorConstants.Equals, true)]
    [InlineData("tx", FilterOperatorConstants.Equals, true)]
    [InlineData("TX,OR", FilterOperatorConstants.In, true)]
    [InlineData("TX", FilterOperatorConstants.NotEquals, true)]
    [InlineData("Texas", FilterOperatorConstants.Equals, false)]
    [InlineData("T1", FilterOperatorConstants.Equals, false)]
    [InlineData("TX", FilterOperatorConstants.GreaterThan, false)]
    [InlineData("TX", FilterOperatorConstants.IsNull, false)]
    [InlineData("", FilterOperatorConstants.Equals, false)]
    public void TheFilterNode_OnlyAcceptsStateCodesWithEqualityOperators(string value, FilterOperatorConstants op, bool valid)
    {
        var node = LicensedIn(value, op);

        Assert.Equal(valid, node.Validate(new ValidationContext(node)).Count() == 0);
    }

    // ---- the candidate list

    [Fact]
    public async Task TheCandidateList_LicensedIn_KeepsOnlyCandidatesWithAValidLicenceThere()
    {
        var cast = SeedCast();

        var texas = await BuildCandidateService().List(new CandidateListQueryModel { LicensedIn = "TX" });

        Assert.Equal(new[] {cast.Tess, cast.Flo}.OrderBy(x => x), texas.Items.Select(x => x.Id).OrderBy(x => x));
        Assert.Equal(2, texas.TotalItems);
    }

    [Fact]
    public async Task TheCandidateList_LicensedIn_AcceptsAListAndAnyCase()
    {
        var cast = SeedCast();

        var result = await BuildCandidateService().List(new CandidateListQueryModel { LicensedIn = " fl , tx" });

        Assert.Equal(new[] {cast.Tess, cast.Flo}.OrderBy(x => x), result.Items.Select(x => x.Id).OrderBy(x => x));
    }

    [Fact]
    public async Task TheCandidateList_LicensedIn_AStateNobodyHolds_IsAnEmptyPage_NotTheUnfilteredList()
    {
        SeedCast();

        var result = await BuildCandidateService().List(new CandidateListQueryModel { LicensedIn = "OR" });

        Assert.Empty(result.Items);
        Assert.Equal(0, result.TotalItems);
    }

    [Fact]
    public async Task TheCandidateList_WithoutTheFilter_ReturnsEveryone_AndItComposesWithSearch()
    {
        var cast = SeedCast();
        var service = BuildCandidateService();

        int everyone;
        using (var context = OpenTenantContext())
            everyone = context.Candidate.Count();
        Assert.True(everyone >= 5);     // the world's Ada plus the four
        Assert.Equal(everyone, (await service.List(new CandidateListQueryModel())).TotalItems);
        Assert.Equal(new[] {cast.Flo}, (await service.List(new CandidateListQueryModel { LicensedIn = "TX", Search = "flo" })).Items.Select(x => x.Id).ToArray());
    }

    [Theory]
    [InlineData("Texas")]
    [InlineData("ZZ")]
    [InlineData("TX,Q")]
    public async Task TheCandidateList_LicensedIn_ARealStateCodeIsRequired(string value)
    {
        SeedCast();

        await Assert.ThrowsAsync<RequestValidationException>(() => BuildCandidateService().List(new CandidateListQueryModel { LicensedIn = value }));
    }

    [Fact]
    public void TheCandidateListQuery_ReadsTheStateCodes()
    {
        Assert.Empty(new CandidateListQueryModel().LicensedInStates());
        Assert.Empty(new CandidateListQueryModel { LicensedIn = "  " }.LicensedInStates());
        Assert.Equal(new[] {"TX", "OR"}, new CandidateListQueryModel { LicensedIn = "tx, OR ,tx" }.LicensedInStates().ToArray());
    }

    // ---- compact privileges (Chunk 66b): picked up by the ticket filter and the candidate list for their own state only

    [Fact]
    public async Task APtCompactPrivilege_IsLicensedInItsOwnStateOnly_ForTheTicketFilterAndTheCandidateList_NeverExpanded()
    {
        var cast = SeedCast();
        var pt = SeedCandidate("Pia", "Therapist");
        SetEmail(pt, "pia@candidate.test");
        GiveLicence("pia@candidate.test", LicenceType("PT Compact privilege"), "OR", RealToday.AddDays(200));
        var ptTicket = SeedTicket(cast.World, cast.World.ActiveStageId, candidateId: pt);

        Assert.Equal([ptTicket], await Matching(LicensedIn("OR")));
        Assert.DoesNotContain(ptTicket, await Matching(LicensedIn("TX")));
        Assert.DoesNotContain(ptTicket, await Matching(LicensedIn("CA")));

        var oregon = await BuildCandidateService().List(new CandidateListQueryModel { LicensedIn = "OR" });
        Assert.Equal([pt], oregon.Items.Select(x => x.Id));
        var california = await BuildCandidateService().List(new CandidateListQueryModel { LicensedIn = "CA" });
        Assert.Empty(california.Items);
    }

    [Fact]
    public async Task AnExpiredPtPrivilege_IsNotLicensedInAnywhere()
    {
        var cast = SeedCast();
        var pt = SeedCandidate("Pia", "Therapist");
        SetEmail(pt, "pia@candidate.test");
        GiveLicence("pia@candidate.test", LicenceType("PT Compact privilege"), "OR", RealToday.AddDays(-3));
        SeedTicket(cast.World, cast.World.ActiveStageId, candidateId: pt);

        Assert.Empty(await Matching(LicensedIn("OR")));
        Assert.Empty((await BuildCandidateService().List(new CandidateListQueryModel { LicensedIn = "OR" })).Items);
    }

    [Fact]
    public async Task TheGenericStateLicence_NamingPtOtSlp_StaysSingle_ForTheTicketFilterAndTheCandidateList()
    {
        var cast = SeedCast();

        // Tess holds only the generic state licence (TX): it counts for TX alone, whatever "PT, OT, SLP" in its name.
        Assert.Equal([cast.Tess], (await BuildCandidateService().List(new CandidateListQueryModel { LicensedIn = "TX" })).Items.Where(x => x.Id == cast.Tess).Select(x => x.Id));
        Assert.Empty(await Matching(LicensedIn("OR")));
        var map = (await GetService<Nullref.HireHub.Services.Core.Features.CandidateCredential.Services.LicenceStateService>().GetForCandidate(cast.Tess)).States;
        var texas = Assert.Single(map);
        Assert.Equal(Nullref.HireHub.Services.Core.Features.CandidateCredential.Models.LicenceKindConstants.Single, texas.Kind);
        Assert.Null(texas.CompactKey);
    }
}
