namespace Nullref.HireHub.MockData.Simulation;

/// <summary>
/// An ordered queue of simulation steps. Every story (a job's lifecycle, a candidate's application)
/// schedules its steps up front with their simulated instants; <see cref="Run"/> then executes all of
/// them in global time order (ties broken by scheduling order, so a story's own steps never
/// reorder). Running globally ordered - rather than story by story - keeps cross-story state coherent
/// (an opening is approved before a hire fills it, the audit log's SequenceNumber order matches its
/// OccurredAt order, "now"-relative service checks see the world as it was at that instant).
///
/// A step can schedule further steps (e.g. "candidate replies two days after the offer is extended")
/// as long as they are not earlier than the step itself.
/// </summary>
public sealed class Timeline(SimulationClock clock, ILogger logger, DateTime latest)
{
    private readonly PriorityQueue<Step, (DateTime At, long Order)> _queue = new();
    private long _order;
    private DateTime _current = DateTime.MinValue;

    public int ExecutedCount { get; private set; }

    public void At(DateTime at, string description, Func<Task> action)
    {
        at = DateTime.SpecifyKind(at, DateTimeKind.Utc);
        // Nothing in the simulated history may happen after "now". Clamping keeps a story's own
        // order (ties run in scheduling order) while guaranteeing no future-dated activity.
        if (at > latest) at = latest;
        // SimulationClock.Now is truncated to whole seconds, so a service can schedule a follow-up at the clock's "now" a few
        // hundred milliseconds before the sub-second instant of the step that is running. Same second = same moment.
        if (at < _current && _current - at < TimeSpan.FromSeconds(1)) at = _current;
        if (at < _current)
            throw new InvalidOperationException($"Step '{description}' scheduled at {at:O}, before the step currently executing ({_current:O}).");
        _queue.Enqueue(new Step(at, description, action), (at, _order++));
    }

    /// <param name="afterEachStep">Runs after every step (the seeder uses it to clear the change
    /// tracker so one long-lived DbContext doesn't accumulate thousands of tracked rows).</param>
    public async Task Run(Action afterEachStep)
    {
        var total = _queue.Count;
        var overall = System.Diagnostics.Stopwatch.StartNew();
        var lastProgress = TimeSpan.Zero;
        logger.LogInformation("Timeline starting: {Total} steps queued", total);

        while (_queue.TryDequeue(out var step, out _))
        {
            _current = step.At;
            clock.Enter(step.At);
            var stepWatch = System.Diagnostics.Stopwatch.StartNew();
            using var heartbeat = new CancellationTokenSource();
            var description = step.Description;
            var at = step.At;
            var executed = ExecutedCount;
            _ = Task.Run(async () =>
            {
                try
                {
                    while (true)
                    {
                        await Task.Delay(TimeSpan.FromSeconds(15), heartbeat.Token);
                        logger.LogWarning("  ... still running after {Seconds:N0}s: step {Number}/{Total} '{Description}' (simulated {At:yyyy-MM-dd HH:mm})",
                            stepWatch.Elapsed.TotalSeconds, executed + 1, total, description, at);
                    }
                }
                catch (OperationCanceledException)
                {
                }
            });
            try
            {
                logger.LogDebug("  > step {Number}/{Total}: {Description} (simulated {At:yyyy-MM-dd HH:mm})", executed + 1, total, description, at);
                await step.Action();
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"Mock data step failed at {step.At:yyyy-MM-dd HH:mm} UTC: {step.Description}", ex);
            }
            finally
            {
                heartbeat.Cancel();
                clock.Exit();
                afterEachStep();
            }

            ExecutedCount++;
            if (stepWatch.Elapsed > TimeSpan.FromSeconds(5))
                logger.LogWarning("  ... slow step took {Seconds:N1}s: '{Description}'", stepWatch.Elapsed.TotalSeconds, description);

            if (ExecutedCount % 250 == 0 || overall.Elapsed - lastProgress > TimeSpan.FromSeconds(30))
            {
                lastProgress = overall.Elapsed;
                var estimatedTotal = TimeSpan.FromTicks(overall.Elapsed.Ticks * total / ExecutedCount);
                logger.LogInformation("  ... {Count}/{Total} steps executed ({Percent:P0}); {Elapsed:hh\\:mm\\:ss} of ~{EstimatedTotal:hh\\:mm\\:ss} done, ~{Remaining:hh\\:mm\\:ss} left (simulated time {At:yyyy-MM-dd}); last: {Description}",
                    ExecutedCount, total, (double)ExecutedCount / total, overall.Elapsed, estimatedTotal, estimatedTotal - overall.Elapsed, step.At, description);
            }
        }

        logger.LogInformation("Timeline finished: {Count} steps in {Elapsed:mm\\:ss}", ExecutedCount, overall.Elapsed);
    }

    private sealed record Step(DateTime At, string Description, Func<Task> Action);
}
