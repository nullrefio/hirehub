using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.CandidateMobile.Models;
using Nullref.HireHub.Services.Core.Features.RecordKeeping.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.CandidateMobile;

/// <summary>The Profile screen: reading the profile, changing the phone (every Candidate row of the email, nobody else's) and asking for data deletion (a request staff can
/// list).</summary>
public class CandidateProfileServiceTests : CandidateMobileTestBase
{
    private void SetPhone(Guid candidateId, string phone)
    {
        using var context = OpenTenantContext();
        context.Candidate.Single(x => x.Id == candidateId).Phone = phone;
        context.SaveChanges();
    }

    [Fact]
    public async Task Get_ReturnsTheNewestRowsNameAndPhone_TheEmailAndTheAgency()
    {
        var seeded = SeedTicket();
        SetPhone(seeded.CandidateId, "+1 214 555 0100");

        var profile = await BuildProfile().Get();

        Assert.Equal("Nia", profile.FirstName);
        Assert.Equal("Nurse", profile.LastName);
        Assert.Equal(CandidateEmail, profile.Email);
        Assert.Equal("+1 214 555 0100", profile.Phone);
        Assert.Equal("Acme Staffing", profile.CompanyName);
        Assert.Equal(Slug, profile.TenantSlug);
    }

    [Fact]
    public async Task UpdatePhone_ChangesEveryRowOfTheEmail_AndNobodyElses_AndWritesAnAuditEntryPerRow()
    {
        var first = SeedTicket();
        var second = SeedTicket();
        var other = SeedTicket(Other);
        SetPhone(other.CandidateId, "999");

        var profile = await BuildProfile().UpdatePhone(new UpdateCandidatePhoneModel { Phone = "  (214) 555-0199 " });

        Assert.Equal("(214) 555-0199", profile.Phone);
        using var context = OpenTenantContext();
        Assert.Equal("(214) 555-0199", context.Candidate.Single(x => x.Id == first.CandidateId).Phone);
        Assert.Equal("(214) 555-0199", context.Candidate.Single(x => x.Id == second.CandidateId).Phone);
        Assert.Equal("999", context.Candidate.Single(x => x.Id == other.CandidateId).Phone);
        Assert.Equal(2, context.AuditEntry.Count(x => x.SubjectId == first.CandidateId || x.SubjectId == second.CandidateId));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("12345")]
    [InlineData("call me maybe")]
    [InlineData("1234567890123456")]
    [InlineData("555+1234567")]
    [InlineData("<script>1234567</script>")]
    public async Task UpdatePhone_RejectsNonsense_AndChangesNothing(string phone)
    {
        var seeded = SeedTicket();
        SetPhone(seeded.CandidateId, "keep");

        await Assert.ThrowsAnyAsync<Exception>(() => BuildProfile().UpdatePhone(new UpdateCandidatePhoneModel { Phone = phone }));

        using var context = OpenTenantContext();
        Assert.Equal("keep", context.Candidate.Single().Phone);
    }

    [Fact]
    public async Task UpdatePhone_ForAForeignTenantSessionOrAnUnknownEmail_ChangesNothing()
    {
        var seeded = SeedTicket();
        SetPhone(seeded.CandidateId, "keep");

        SignInCandidate(CandidateEmail, Guid.NewGuid());
        await Assert.ThrowsAsync<ForbiddenException>(() => BuildProfile().UpdatePhone(new UpdateCandidatePhoneModel { Phone = "2145550100" }));
        SignInCandidate("nobody@example.com");
        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildProfile().UpdatePhone(new UpdateCandidatePhoneModel { Phone = "2145550100" }));

        using var context = OpenTenantContext();
        Assert.Equal("keep", context.Candidate.Single().Phone);
    }

    // ---------- data deletion ----------

    [Fact]
    public async Task RequestDataDeletion_CreatesAPendingRequest_AndAskingAgainReturnsThatOne()
    {
        SeedTicket();

        var first = await BuildProfile().RequestDataDeletion(new RequestDataDeletionModel { Reason = "  Moving on " });
        var again = await BuildProfile().RequestDataDeletion(new RequestDataDeletionModel());

        Assert.Equal(CandidateDataDeletionStatusConstants.Pending, first.Status);
        Assert.Equal(first.Id, again.Id);
        using var context = OpenTenantContext();
        var row = Assert.Single(context.CandidateDataDeletionRequest);
        Assert.Equal(CandidateEmail, row.EmailNormalized);
        Assert.Equal("Moving on", row.Reason);
    }

    [Fact]
    public async Task RequestDataDeletion_AfterTheFirstWasProcessed_StartsANewOne_AndEachPersonHasTheirOwn()
    {
        SeedTicket();
        SeedTicket(Other);
        var first = await BuildProfile().RequestDataDeletion(new RequestDataDeletionModel());
        using (var context = OpenTenantContext())
        {
            var row = context.CandidateDataDeletionRequest.Single();
            row.Status = CandidateDataDeletionStatusConstants.Declined;
            row.ProcessedAt = DateTime.UtcNow;
            context.SaveChanges();
        }

        var second = await BuildProfile().RequestDataDeletion(new RequestDataDeletionModel());
        SignInCandidate(Other);
        var others = await BuildProfile().RequestDataDeletion(new RequestDataDeletionModel());

        Assert.NotEqual(first.Id, second.Id);
        Assert.NotEqual(second.Id, others.Id);
    }

    [Fact]
    public async Task RequestDataDeletion_ForAForeignTenantSessionOrAnUnknownEmail_CreatesNothing()
    {
        SeedTicket();
        SignInCandidate(CandidateEmail, Guid.NewGuid());
        await Assert.ThrowsAsync<ForbiddenException>(() => BuildProfile().RequestDataDeletion(new RequestDataDeletionModel()));
        SignInCandidate("nobody@example.com");
        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildProfile().RequestDataDeletion(new RequestDataDeletionModel()));

        using var context = OpenTenantContext();
        Assert.Empty(context.CandidateDataDeletionRequest);
    }

    [Fact]
    public async Task StaffCanListTheRequests_OldestFirst_AndFilterByStatus()
    {
        SeedTicket();
        SeedTicket(Other);
        await BuildProfile().RequestDataDeletion(new RequestDataDeletionModel { Reason = "first" });
        SignInCandidate(Other);
        await BuildProfile().RequestDataDeletion(new RequestDataDeletionModel());
        using (var context = OpenTenantContext())
        {
            var done = context.CandidateDataDeletionRequest.Single(x => x.EmailNormalized == Other);
            done.Status = CandidateDataDeletionStatusConstants.Completed;
            done.ProcessedAt = DateTime.UtcNow;
            context.SaveChanges();
        }
        var records = GetService<RecordKeepingService>(GetService<Nullref.HireHub.Services.Core.Features.Audit.Services.AuditService>());

        var all = await records.ListDataDeletionRequests(null);
        var pending = await records.ListDataDeletionRequests(CandidateDataDeletionStatusConstants.Pending);

        Assert.Equal(2, all.Items.Count);
        Assert.Equal(CandidateEmail, all.Items[0].CandidateEmail);
        Assert.Equal(CandidateEmail, Assert.Single(pending.Items).CandidateEmail);
        Assert.Equal("first", pending.Items[0].Reason);
    }
}
