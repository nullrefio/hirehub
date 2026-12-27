using Nullref.HireHub.Services.Core.Tests.Features.RecruiterMobile;

namespace Nullref.HireHub.Services.Core.Tests.Features.Analytics.Services;

/// <summary>Chunk 68d: seeding helpers shared by the placement map's service tests and the wallboard's.</summary>
public abstract class PlacementMapTestBase : RecruiterMobileTestBase
{
    private int _people;

    protected Guid SeedFacility(string name, string? state, double? latitude = null, double? longitude = null, string? postalCode = null)
    {
        using var context = OpenTenantContext();
        var client = new TenantEntity.Client { Name = $"{name} Health" };
        var facility = new TenantEntity.Facility { ClientId = client.Id, Name = name, State = state, Latitude = latitude, Longitude = longitude, PostalCode = postalCode };
        context.Client.Add(client);
        context.Facility.Add(facility);
        context.SaveChanges();
        return facility.Id;
    }

    /// <summary>A job at the facility (null for none); confidential when asked.</summary>
    protected Guid SeedJobAt(World world, Guid? facilityId, bool confidential = false, string title = "Travel RN")
    {
        var jobId = SeedJob(world, confidential, title);
        using var context = OpenTenantContext();
        context.Job.Single(x => x.Id == jobId).FacilityId = facilityId;
        context.SaveChanges();
        return jobId;
    }

    /// <summary>A new person on a Hired ticket with an assignment that started 10 days before <paramref name="today"/> and ends <paramref name="endsInDays"/> days after it, at the facility, rated 50/70 hourly for 36 hours (720 a week).</summary>
    protected Guid PlaceAt(World world, DateOnly today, Guid? facilityId, int endsInDays, string? homeState = null, Guid? jobId = null, AssignmentStatusConstants? stored = null, Guid? candidateId = null)
    {
        var candidate = candidateId ?? SeedCandidate($"Nurse{++_people:000}", "Traveler");
        using (var context = OpenTenantContext())
        {
            context.Candidate.Single(x => x.Id == candidate).HomeState = homeState ?? context.Candidate.Single(x => x.Id == candidate).HomeState;
            context.SaveChanges();
        }

        var ticket = SeedTicket(world, stageId: world.HiredStageId, candidateId: candidate, jobId: jobId);
        var assignment = SeedAssignment(ticket, today.AddDays(-10), today.AddDays(endsInDays), stored);
        using var rated = OpenTenantContext();
        var row = rated.Assignment.Single(x => x.Id == assignment);
        row.FacilityId = facilityId;
        row.PayRate = 50m;
        row.BillRate = 70m;
        row.RatePeriod = AssignmentRatePeriodConstants.Hourly;
        row.GuaranteedHoursPerWeek = 36m;
        rated.SaveChanges();
        return assignment;
    }

    /// <summary>An approved, opened opening of the job; closed (not reopened) when asked.</summary>
    protected void OpenOrder(Guid jobId, bool closed = false)
    {
        using var context = OpenTenantContext();
        context.Opening.Add(new TenantEntity.Opening
        {
            JobId = jobId,
            OpeningCode = $"OPN-{Guid.NewGuid():N}"[..20],
            ApprovalStatus = OpeningApprovalStatusConstants.Approved,
            OpenedAt = Now.AddDays(-20),
            ClosedAt = closed ? Now.AddDays(-5) : null,
        });
        context.SaveChanges();
    }
}
