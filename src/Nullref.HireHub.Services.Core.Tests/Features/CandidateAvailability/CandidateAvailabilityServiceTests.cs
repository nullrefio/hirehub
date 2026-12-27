using Nullref.HireHub.Services.Core.Features.Auth.Services;
using Nullref.HireHub.Services.Models;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.CandidateAvailability.Models;
using Nullref.HireHub.Services.Core.Features.CandidateAvailability.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.CandidateAvailability;

/// <summary>The candidate side of availability and preferences: reading and saving (one row per person, a save is a confirmation), the rules a save enforces, "Still accurate", the 30-day staleness clock and who may see what.</summary>
public class CandidateAvailabilityServiceTests : AvailabilityTestBase
{
    private static async Task<CodedUnprocessableException> Refused(Func<Task> action) => await Assert.ThrowsAsync<CodedUnprocessableException>(action);

    // ---------- get ----------

    [Fact]
    public async Task Get_WhenTheCandidateNeverFilledItIn_IsAnEmptyModelThatDoesNotExist()
    {
        SeedTicket();

        var model = await BuildAvailability().Get();

        Assert.False(model.Exists);
        Assert.Empty(model.Windows);
        Assert.Empty(model.PreferredStates);
        Assert.Null(model.ConfirmedAt);
        Assert.False(model.IsStale);
    }

    [Fact]
    public async Task Get_WithoutACandidateSession_IsEmpty_NotAnError()
    {
        Session = new CandidateContextService();

        Assert.False((await BuildAvailability().Get()).Exists);
    }

    // ---------- save ----------

    [Fact]
    public async Task Save_CreatesTheRow_ForThePersonsParty_AndReturnsItConfirmedNow()
    {
        SeedTicket();

        var saved = await BuildAvailability().Save(Valid());

        Assert.True(saved.Exists);
        Assert.Equal(["TX", "OK"], saved.PreferredStates);
        Assert.Equal(CandidateShiftPreferenceConstants.Night, saved.Shift);
        Assert.Equal(8, saved.MinWeeks);
        Assert.Equal(13, saved.MaxWeeks);
        Assert.Equal(2100m, saved.MinRate);
        Assert.Equal(CompensationPeriodConstants.Weekly, saved.RatePeriod);
        Assert.Equal(["ICU", "Telemetry"], saved.Specialties);
        Assert.Equal(CandidateTravelPreferenceConstants.Both, saved.TravelPreference);
        Assert.Equal("No weekends in March.", saved.Notes);
        Assert.InRange(saved.ConfirmedAt!.Value, DateTime.UtcNow.AddMinutes(-1), DateTime.UtcNow.AddMinutes(1));
        Assert.Equal(0, saved.DaysSinceConfirmed);
        Assert.False(saved.IsStale);
        Assert.Equal(1, RowCount());
        Assert.Equal(CandidateParty(CandidateEmail), Row().PartyId);
        Assert.Equal(saved.Windows.Single().From, (await BuildAvailability().Get()).Windows.Single().From);
    }

    [Fact]
    public async Task Save_AgainReplacesTheAnswers_KeepsOneRow_AndRestartsTheClock()
    {
        SeedTicket();
        await BuildAvailability().Save(Valid());
        Age(45, reminderSentAt: DateTime.UtcNow.AddDays(-10));

        var changed = Valid();
        changed.Shift = null;
        changed.MinRate = null;
        changed.RatePeriod = null;
        changed.PreferredStates = ["CA"];
        var saved = await BuildAvailability().Save(changed);

        Assert.Equal(1, RowCount());
        Assert.Equal(["CA"], saved.PreferredStates);
        Assert.Null(saved.Shift);
        Assert.Null(saved.MinRate);
        Assert.False(saved.IsStale);
        Assert.Null(Row().StaleReminderSentAt);
        Assert.True(Row().ConfirmedAt > DateTime.UtcNow.AddMinutes(-1));
    }

    [Fact]
    public async Task Save_SortsAndMergesWindows_TrimsAndDeDuplicatesLists_AndUpperCasesStateCodes()
    {
        var model = Valid();
        model.Windows =
        [
            new AvailabilityWindowModel { From = Today.AddDays(100), To = Today.AddDays(120) },
            new AvailabilityWindowModel { From = Today.AddDays(10), To = Today.AddDays(40) },
            new AvailabilityWindowModel { From = Today.AddDays(41), To = Today.AddDays(50) },
            new AvailabilityWindowModel { From = Today.AddDays(20), To = Today.AddDays(30) },
        ];
        model.PreferredStates = [" tx ", "TX", "", "New Mexico", "new mexico"];
        model.Specialties = ["ICU ", "icu", "  "];
        model.Notes = "   ";

        var saved = await BuildAvailability().Save(model);

        Assert.Equal(2, saved.Windows.Count);
        Assert.Equal((Today.AddDays(10), Today.AddDays(50)), (saved.Windows[0].From, saved.Windows[0].To));
        Assert.Equal((Today.AddDays(100), Today.AddDays(120)), (saved.Windows[1].From, saved.Windows[1].To));
        Assert.Equal(["TX", "New Mexico"], saved.PreferredStates);
        Assert.Equal(["ICU"], saved.Specialties);
        Assert.Null(saved.Notes);
    }

    [Fact]
    public async Task Save_WithNothingFilledIn_IsAllowed_AndStillExists()
    {
        var saved = await BuildAvailability().Save(new SaveCandidateAvailabilityModel());

        Assert.True(saved.Exists);
        Assert.Empty(saved.Windows);
        Assert.Null(saved.MinRate);
    }

    [Fact]
    public async Task Save_DropsARatePeriodThatHasNoAmount()
    {
        var model = Valid();
        model.MinRate = null;
        model.RatePeriod = CompensationPeriodConstants.Hourly;

        var saved = await BuildAvailability().Save(model);

        Assert.Null(saved.RatePeriod);
    }

    public static IEnumerable<object[]> RefusedSaves()
    {
        static SaveCandidateAvailabilityModel With(Action<SaveCandidateAvailabilityModel> change)
        {
            var model = Valid();
            change(model);
            return model;
        }

        yield return ["window_order", With(m => m.Windows = [new AvailabilityWindowModel { From = Today.AddDays(10), To = Today.AddDays(9) }])];
        yield return ["window_out_of_range", With(m => m.Windows = [new AvailabilityWindowModel { From = new DateOnly(1999, 1, 1), To = new DateOnly(2027, 1, 1) }])];
        yield return ["too_many_windows", With(m => m.Windows = Enumerable.Range(0, AvailabilityRules.MaxWindows + 1).Select(i => new AvailabilityWindowModel { From = Today.AddDays(i * 10), To = Today.AddDays((i * 10) + 2) }).ToList())];
        yield return ["too_many_items", With(m => m.PreferredStates = Enumerable.Range(0, AvailabilityRules.MaxStates + 1).Select(i => $"State {i}").ToList())];
        yield return ["too_many_items", With(m => m.Specialties = Enumerable.Range(0, AvailabilityRules.MaxSpecialties + 1).Select(i => $"Specialty {i}").ToList())];
        yield return ["item_too_long", With(m => m.Specialties = [new string('x', 81)])];
        yield return ["weeks_out_of_range", With(m => m.MinWeeks = 0)];
        yield return ["weeks_out_of_range", With(m => m.MaxWeeks = 105)];
        yield return ["weeks_order", With(m => { m.MinWeeks = 20; m.MaxWeeks = 10; })];
        yield return ["rate_out_of_range", With(m => m.MinRate = -1m)];
        yield return ["rate_out_of_range", With(m => m.MinRate = 2_000_000m)];
        yield return ["rate_period_required", With(m => m.RatePeriod = null)];
        yield return ["shift_invalid", With(m => m.Shift = (CandidateShiftPreferenceConstants)99)];
        yield return ["travel_invalid", With(m => m.TravelPreference = (CandidateTravelPreferenceConstants)99)];
        yield return ["rate_period_invalid", With(m => m.RatePeriod = (CompensationPeriodConstants)99)];
    }

    [Theory]
    [MemberData(nameof(RefusedSaves))]
    public async Task Save_RefusesBadInput_WithACodedReason_AndWritesNothing(string code, SaveCandidateAvailabilityModel model)
    {
        var refused = await Refused(() => BuildAvailability().Save(model));

        Assert.Equal(code, refused.Code);
        Assert.Equal(0, RowCount());
        using var context = OpenTenantContext();
        Assert.False(context.Party.Any(x => x.CandidateEmail == CandidateEmail));
    }

    [Fact]
    public async Task Save_RefusesNotesLongerThanTheColumn()
    {
        var model = Valid();
        model.Notes = new string('n', 1001);

        await Assert.ThrowsAnyAsync<Exception>(() => BuildAvailability().Save(model));
        Assert.Equal(0, RowCount());
    }

    [Fact]
    public async Task Save_WithoutACandidateSession_IsForbidden()
    {
        Session = new CandidateContextService();

        await Assert.ThrowsAsync<ForbiddenException>(() => BuildAvailability().Save(Valid()));
    }

    [Fact]
    public async Task Save_ForASessionOfAnotherTenant_IsForbidden()
    {
        SignInCandidate(CandidateEmail, Guid.NewGuid());

        await Assert.ThrowsAsync<ForbiddenException>(() => BuildAvailability().Save(Valid()));
        Assert.Equal(0, RowCount());
    }

    [Fact]
    public async Task EachCandidate_SeesOnlyTheirOwn_AndTheEmailCaseDoesNotMatter()
    {
        await BuildAvailability().Save(Valid());

        SignInCandidate(Other);
        Assert.False((await BuildAvailability().Get()).Exists);
        var theirs = Valid();
        theirs.PreferredStates = ["WA"];
        await BuildAvailability().Save(theirs);
        Assert.Equal(["WA"], (await BuildAvailability().Get()).PreferredStates);

        SignInCandidate("NIA@Example.com");
        Assert.Equal(["TX", "OK"], (await BuildAvailability().Get()).PreferredStates);
        Assert.Equal(2, RowCount());
    }

    [Fact]
    public async Task Get_ForASessionOfAnotherTenant_IsEmpty()
    {
        await BuildAvailability().Save(Valid());
        SignInCandidate(CandidateEmail, Guid.NewGuid());

        Assert.False((await BuildAvailability().Get()).Exists);
    }

    // ---------- confirm ----------

    [Fact]
    public async Task Confirm_RestartsTheClock_KeepsEveryAnswer_AndClearsTheReminderMark()
    {
        await BuildAvailability().Save(Valid());
        Age(40, reminderSentAt: DateTime.UtcNow.AddDays(-9));
        Assert.True((await BuildAvailability().Get()).IsStale);

        var confirmed = await BuildAvailability().Confirm();

        Assert.False(confirmed.IsStale);
        Assert.Equal(0, confirmed.DaysSinceConfirmed);
        Assert.Equal(["TX", "OK"], confirmed.PreferredStates);
        Assert.Equal(CandidateShiftPreferenceConstants.Night, confirmed.Shift);
        Assert.Null(Row().StaleReminderSentAt);
        Assert.False((await BuildAvailability().Get()).IsStale);
    }

    [Fact]
    public async Task Confirm_TwiceIsHarmless()
    {
        await BuildAvailability().Save(Valid());

        await BuildAvailability().Confirm();
        var again = await BuildAvailability().Confirm();

        Assert.True(again.Exists);
        Assert.Equal(1, RowCount());
    }

    [Fact]
    public async Task Confirm_WhenThereIsNothingToConfirm_IsNotFound()
    {
        SeedTicket();

        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildAvailability().Confirm());
        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildAvailability().Confirm());
        Assert.Equal(0, RowCount());
    }

    [Fact]
    public async Task Confirm_DoesNotTouchSomeoneElsesAvailability()
    {
        await BuildAvailability().Save(Valid());
        Age(40);

        SignInCandidate(Other);
        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildAvailability().Confirm());

        SignInCandidate(CandidateEmail);
        Assert.True((await BuildAvailability().Get()).IsStale);
    }

    // ---------- staleness ----------

    [Theory]
    [InlineData(0, false)]
    [InlineData(29, false)]
    [InlineData(30, true)]
    [InlineData(31, true)]
    [InlineData(120, true)]
    public async Task IsStale_FromThirtyDaysAfterTheLastConfirmation(int daysAgo, bool stale)
    {
        await BuildAvailability().Save(Valid());
        Age(daysAgo);

        var model = await BuildAvailability().Get();

        Assert.Equal(stale, model.IsStale);
        Assert.Equal(daysAgo, model.DaysSinceConfirmed);
    }

    // ---------- staff (read-only) ----------

    [Fact]
    public async Task Staff_ReadTheCandidatesAvailability_WithLastConfirmed_ByAnyOfTheirApplications()
    {
        var first = SeedTicket();
        var second = SeedTicket();
        await BuildAvailability().Save(Valid());
        Age(12);

        foreach (var candidateId in new[] { first.CandidateId, second.CandidateId })
        {
            var model = await BuildStaffAvailability().Get(candidateId);
            Assert.True(model.Exists);
            Assert.Equal(["TX", "OK"], model.PreferredStates);
            Assert.Equal(12, model.DaysSinceConfirmed);
            Assert.NotNull(model.ConfirmedAt);
        }
    }

    [Fact]
    public async Task Staff_SeeAnEmptyModel_ForACandidateWhoNeverFilledItIn_OrHasNoEmail_AndNotFoundForAnUnknownId()
    {
        var plain = SeedTicket();
        var noEmail = SeedTicket(candidateEmail: null);

        Assert.False((await BuildStaffAvailability().Get(plain.CandidateId)).Exists);
        Assert.False((await BuildStaffAvailability().Get(noEmail.CandidateId)).Exists);
        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildStaffAvailability().Get(Guid.NewGuid()));
    }

    [Fact]
    public async Task Staff_DoNotSeeAnotherPersonsAvailability()
    {
        var other = SeedTicket(candidateEmail: Other);
        await BuildAvailability().Save(Valid());

        Assert.False((await BuildStaffAvailability().Get(other.CandidateId)).Exists);
    }
}
