using Nullref.HireHub.Services.Core.Features.Auth.Services;
using Nullref.HireHub.Services.Core.Features.CandidateAvailability.Models;
using Nullref.HireHub.Services.Core.Features.CandidateAvailability.Services;
using Nullref.HireHub.Services.Core.Tests.Features.CandidateMobile;

namespace Nullref.HireHub.Services.Core.Tests.Features.CandidateAvailability;

/// <summary>Arrangement for the availability tests: the candidate-mobile base (tenant "acme", candidate nia@example.com signed in) plus builders and a valid example save.</summary>
public abstract class AvailabilityTestBase : CandidateMobileTestBase
{
    protected CandidateAvailabilityService BuildAvailability() => GetService<CandidateAvailabilityService>(Session);

    protected StaffCandidateAvailabilityService BuildStaffAvailability() => GetService<StaffCandidateAvailabilityService>();

    protected AvailabilityReminderService BuildReminders() => GetService<AvailabilityReminderService>(BuildEvents());

    protected static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    protected static SaveCandidateAvailabilityModel Valid() => new()
    {
        Windows = [new AvailabilityWindowModel { From = Today.AddDays(30), To = Today.AddDays(120) }],
        PreferredStates = ["TX", "OK"],
        Shift = CandidateShiftPreferenceConstants.Night,
        MinWeeks = 8,
        MaxWeeks = 13,
        MinRate = 2100m,
        RatePeriod = CompensationPeriodConstants.Weekly,
        Specialties = ["ICU", "Telemetry"],
        TravelPreference = CandidateTravelPreferenceConstants.Both,
        Notes = "No weekends in March.",
    };

    protected TenantEntity.CandidateAvailability Row(string email = CandidateEmail)
    {
        using var context = OpenTenantContext();
        var partyId = context.Party.AsNoTracking().Single(x => x.CandidateEmail == email).Id;
        return context.CandidateAvailability.AsNoTracking().Single(x => x.PartyId == partyId);
    }

    protected int RowCount()
    {
        using var context = OpenTenantContext();
        return context.CandidateAvailability.Count();
    }

    /// <summary>Pretends the candidate last confirmed it this many days ago (and that the reminder state is as given).</summary>
    protected void Age(int daysAgo, DateTime? reminderSentAt = null, string email = CandidateEmail)
    {
        using var context = OpenTenantContext();
        var partyId = context.Party.Single(x => x.CandidateEmail == email).Id;
        var row = context.CandidateAvailability.Single(x => x.PartyId == partyId);
        row.ConfirmedAt = DateTime.UtcNow.AddDays(-daysAgo).AddMinutes(-5);
        row.StaleReminderSentAt = reminderSentAt;
        context.SaveChanges();

        // The services under test share one long-lived context; a real request has a fresh one, so forget what it tracked before this arrangement.
        serviceConfiguration.TenantContext.ChangeTracker.Clear();
    }

    protected List<TenantEntity.Notification> Checks() => Rows().Where(x => x.Type == NotificationTypeConstants.AvailabilityCheck).ToList();
}
