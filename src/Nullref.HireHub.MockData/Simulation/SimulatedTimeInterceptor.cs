using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Nullref.HireHub.MockData.Simulation;

/// <summary>
/// Rewrites every DateTime/DateTime? value a service stamped from the real clock during the current
/// simulation step to <see cref="SimulationClock.Now"/>, just before it is written. Registered only
/// on the seeder's own tenant/demographic DbContextOptions - never used by the API.
///
/// Scope, per entry: Added entities - every date property; Modified entities - only properties
/// actually marked modified. A value is only touched when <see cref="SimulationClock.WasStampedThisStep"/>
/// says it came from DateTime.UtcNow during this step, so seeder-supplied values (future interview
/// times, offer start dates, slot-offer expiries) pass through unchanged.
///
/// AuditEntry is safe to rewrite: AuditService.Log inserts the row, THEN computes Hash from the
/// in-memory entity (whose OccurredAt this interceptor already rewrote) and saves again, so the hash
/// chain verifies against the simulated timestamps.
/// </summary>
public sealed class SimulatedTimeInterceptor(SimulationClock clock) : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Rewrite(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Rewrite(eventData.Context);
        return ValueTask.FromResult(result);
    }

    private void Rewrite(DbContext? context)
    {
        if (context == null || !clock.IsActive) return;

        foreach (var entry in context.ChangeTracker.Entries())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified)) continue;

            foreach (var property in entry.Properties)
            {
                var clrType = property.Metadata.ClrType;
                if (clrType != typeof(DateTime) && clrType != typeof(DateTime?)) continue;
                if (entry.State == EntityState.Modified && !property.IsModified) continue;
                if (property.CurrentValue is not DateTime value) continue;
                if (!clock.WasStampedThisStep(value)) continue;

                SetValue(property, clock.Now);
            }
        }
    }

    private static void SetValue(PropertyEntry property, DateTime value)
    {
        // CreatedTimestamp/ModifiedTimestamp have protected setters on AuditableEntityBase; going
        // through the PropertyEntry sets the backing value regardless. (They are normally already
        // simulated via ContextBase.CurrentDate - see TenantSeeder - this is the belt to that.)
        property.CurrentValue = value;
    }
}
