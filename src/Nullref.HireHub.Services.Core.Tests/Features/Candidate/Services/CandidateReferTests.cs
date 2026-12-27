using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Candidate.Models;
using Nullref.HireHub.Services.Core.Features.Candidate.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Candidate.Services;

/// <summary>Covers CandidateService.Refer (TIER0-CHUNK14-SPEC.md §0 Decisions 7-9) — creates a
/// ticket-less Candidate with Source == "Referral" and ReferredByUserId set to the caller, and
/// specifically proves Decision 7's intent: a bare authenticated user with NO permissions at all
/// can still call it successfully.</summary>
public class CandidateReferTests : TestBase
{
    private CandidateService BuildService() => GetService<CandidateService>(
        GetService<AuditService>(), new FakeResumeStorageService(), new FakeResumeParsingService(null), GetJobAuthorizationService(), GetAutomationTriggerService());

    [Fact]
    public async Task Refer_CreatesATicketlessCandidateWithSourceReferralAndReferredByUserIdSetToTheCaller()
    {
        var callerId = SignInAsUserWithPermissions(); // no permissions at all
        var service = BuildService();

        var created = await service.Refer(new ReferCandidateModel { FirstName = "Ada", LastName = "Lovelace", Email = "ada@example.com" });

        Assert.Equal("Referral", created.Source);

        using var context = OpenTenantContext();
        var entity = context.Candidate.Single(x => x.Id == created.Id);
        Assert.Equal(callerId, entity.ReferredByUserId);
        Assert.Empty(entity.Tickets);
    }

    [Fact]
    public async Task Refer_ACallerWithNoPermissionsAtAll_CanStillCallItSuccessfully()
    {
        // Decision 7's own intent, not just its mechanics: an empty RoleList (zero permissions
        // tenant-wide, zero JobRoleActor grants) must not be forbidden by the SERVICE — the
        // controller's [HasPermissionSkipValidate] is what makes this reachable at all, and this
        // method must not re-impose a check the spec deliberately left out.
        SignInAsUserWithPermissions();
        var service = BuildService();

        var created = await service.Refer(new ReferCandidateModel { FirstName = "Anyone", LastName = "AtAll" });

        Assert.NotEqual(Guid.Empty, created.Id);
        Assert.Equal("Referral", created.Source);
    }

    [Fact]
    public async Task Refer_WithANote_AddsItAsACandidateNote()
    {
        SignInAsUserWithPermissions();
        var service = BuildService();

        var created = await service.Refer(new ReferCandidateModel { FirstName = "Ada", LastName = "Lovelace", Note = "Worked with her at Acme." });

        var notes = (await service.GetNotes(created.Id)).Items;
        var note = Assert.Single(notes);
        Assert.Equal("Worked with her at Acme.", note.Body);
    }

    [Fact]
    public async Task Refer_WithNoNote_AddsNoCandidateNote()
    {
        SignInAsUserWithPermissions();
        var service = BuildService();

        var created = await service.Refer(new ReferCandidateModel { FirstName = "Ada", LastName = "Lovelace" });

        var notes = (await service.GetNotes(created.Id)).Items;
        Assert.Empty(notes);
    }

    [Fact]
    public async Task Refer_MissingFirstName_IsRejected()
    {
        SignInAsUserWithPermissions();
        var service = BuildService();

        await Assert.ThrowsAnyAsync<Exception>(() => service.Refer(new ReferCandidateModel { FirstName = "", LastName = "Lovelace" }));
    }
}
