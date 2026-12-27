using Nullref.HireHub.Services.Core.Features.Calendar.Models;
using Nullref.HireHub.Services.Core.Features.Calendar.Utilities;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Calendar;

/// <summary>Chunk 61: the pure rules of the Calendar.</summary>
public class CalendarRulesTests
{
    [Fact]
    public void Window_62DaysIsTheLongest_ReversedAndLongerAreRefused()
    {
        var from = new DateOnly(2026, 10, 1);

        Assert.Equal(from.AddDays(61), CalendarRules.ResolveWindow(from, from.AddDays(61), null).To);
        Assert.Equal("range_too_large", Assert.Throws<CodedUnprocessableException>(() => CalendarRules.ResolveWindow(from, from.AddDays(62), null)).Code);
        Assert.Equal("invalid_range", Assert.Throws<CodedUnprocessableException>(() => CalendarRules.ResolveWindow(from, from.AddDays(-1), null)).Code);
        Assert.Equal(from, CalendarRules.ResolveWindow(from, from, null).To);
    }

    [Fact]
    public void Window_SpansTheLocalDaysInUtc_AndAnUnknownZoneIsUtc()
    {
        var day = new DateOnly(2026, 10, 1);

        var chicago = CalendarRules.ResolveWindow(day, day, "America/Chicago");
        var utc = CalendarRules.ResolveWindow(day, day, "Nowhere/Land");

        Assert.Equal(new DateTime(2026, 10, 1, 5, 0, 0, DateTimeKind.Utc), chicago.StartUtc);
        Assert.Equal(new DateTime(2026, 10, 2, 5, 0, 0, DateTimeKind.Utc), chicago.EndUtc);
        Assert.Equal(new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc), utc.StartUtc);
        Assert.Equal(new DateTime(2026, 10, 2, 0, 0, 0, DateTimeKind.Utc), utc.EndUtc);
    }

    [Fact]
    public void Window_ADaylightSavingDayIsStillMidnightToMidnight()
    {
        var change = new DateOnly(2026, 11, 1);                                              // clocks go back in the US

        var window = CalendarRules.ResolveWindow(change, change, "America/Chicago");

        Assert.Equal(new DateTime(2026, 11, 1, 5, 0, 0, DateTimeKind.Utc), window.StartUtc);
        Assert.Equal(new DateTime(2026, 11, 2, 6, 0, 0, DateTimeKind.Utc), window.EndUtc);
    }

    [Fact]
    public void AnAllDayEvent_IsItsDateAtUtcMidnight()
        => Assert.Equal(new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc), CalendarRules.DayStartUtc(new DateOnly(2026, 10, 1)));

    [Fact]
    public void Titles_NameThePersonAndWhatIsHappening_AndNeverCarryARate()
    {
        Assert.Equal("Interview: Ada Lovelace, Travel RN", CalendarRules.InterviewTitle("Ada Lovelace", "Travel RN"));
        Assert.Equal("Times offered to Ada Lovelace, Travel RN", CalendarRules.OfferedTimeTitle("Ada Lovelace", "Travel RN"));
        Assert.Equal("Starts: Ada Lovelace at Mercy North", CalendarRules.AssignmentStartTitle("Ada Lovelace", "Mercy North"));
        Assert.Equal("Ends: Ada Lovelace at Mercy North", CalendarRules.AssignmentEndTitle("Ada Lovelace", "Mercy North"));
        Assert.Equal("BLS expires: Ada Lovelace", CalendarRules.CredentialTitle("Ada Lovelace", "BLS", false));
        Assert.Equal("BLS expired: Ada Lovelace", CalendarRules.CredentialTitle("Ada Lovelace", "BLS", true));
        Assert.Equal("Sent to client: Ada Lovelace, Travel RN", CalendarRules.SubmittalTitle("Ada Lovelace", "Travel RN", " "));
        Assert.Equal("Sent to Grace Hopper: Ada Lovelace, Travel RN", CalendarRules.SubmittalTitle("Ada Lovelace", "Travel RN", " Grace Hopper "));
        Assert.Equal("Ada", CalendarRules.PersonName("Ada", null));
    }

    [Fact]
    public void Sort_IsByStart_ThenKind_ThenTitle()
    {
        var at = new DateTime(2026, 10, 1, 9, 0, 0, DateTimeKind.Utc);
        var events = new[]
        {
            new CalendarEventModel { Kind = CalendarEventKindConstants.Submittal, Start = at, Title = "b" },
            new CalendarEventModel { Kind = CalendarEventKindConstants.Interview, Start = at.AddHours(1), Title = "a" },
            new CalendarEventModel { Kind = CalendarEventKindConstants.Interview, Start = at, Title = "z" },
            new CalendarEventModel { Kind = CalendarEventKindConstants.Interview, Start = at, Title = "c" },
        };

        Assert.Equal(["c", "z", "b", "a"], CalendarRules.Sort(events).Select(x => x.Title));
    }
}
