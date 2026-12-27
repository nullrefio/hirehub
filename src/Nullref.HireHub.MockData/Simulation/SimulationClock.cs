namespace Nullref.HireHub.MockData.Simulation;

/// <summary>
/// The simulated "now" the whole seeding run executes under.
///
/// Why it exists: Services.Core has no clock abstraction - every domain timestamp
/// (TicketStageTransition.OccurredAt, Ticket.CurrentStageEnteredAt, Offer.ExtendedAt,
/// ScorecardSubmission.SubmittedAt, JobEvent.OccurredAt, AuditEntry.OccurredAt, ...) is raw
/// DateTime.UtcNow, and almost every analytics report is keyed off exactly those columns
/// (maturity-gated cohorts, time-in-stage medians, hires over time, offer acceptance). Data seeded
/// "now" makes every dashboard empty or flat. So the seeder runs as a discrete-event simulation:
/// each story step is scheduled at a simulated instant, <see cref="Timeline"/> runs the steps in
/// time order, sets <see cref="Now"/> before each one, and <see cref="SimulatedTimeInterceptor"/>
/// rewrites whatever that step stamped from the real clock to <see cref="Now"/> on its way into the
/// database. The services themselves are untouched and every business rule still fires.
/// </summary>
public sealed class SimulationClock
{
    /// <summary>The simulated instant of the step currently executing. Always UTC.</summary>
    public DateTime Now { get; private set; } = DateTime.UtcNow;

    /// <summary>Real wall-clock time the current step started executing. Anything a service stamped
    /// from DateTime.UtcNow during the step falls in [StepStartedReal, real now].</summary>
    public DateTime StepStartedReal { get; private set; } = DateTime.UtcNow;

    /// <summary>False outside of a step (e.g. while building the plan) - the interceptor then
    /// leaves every value alone.</summary>
    public bool IsActive { get; private set; }

    public void Enter(DateTime simulatedNow)
    {
        // Whole seconds: Postgres keeps microseconds, .NET ticks are 100ns - anything hashed from the
        // in-memory value (AuditEntry.Hash includes OccurredAt) must survive the round trip.
        Now = new DateTime(simulatedNow.Ticks - simulatedNow.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Utc);
        StepStartedReal = DateTime.UtcNow.AddMilliseconds(-5);
        IsActive = true;
    }

    public void Exit() => IsActive = false;

    /// <summary>True when <paramref name="value"/> was, in all likelihood, stamped from the real
    /// clock during the current step. The seeder's own inputs (interview times, offer start dates,
    /// slot-offer expiries) are always whole quarter-hours or days away from the real run, so they
    /// never land in this few-millisecond-to-second window.</summary>
    public bool WasStampedThisStep(DateTime value)
    {
        if (!IsActive) return false;
        var utc = value.Kind == DateTimeKind.Local ? value.ToUniversalTime() : value;
        return utc >= StepStartedReal && utc <= DateTime.UtcNow.AddMilliseconds(5);
    }
}
