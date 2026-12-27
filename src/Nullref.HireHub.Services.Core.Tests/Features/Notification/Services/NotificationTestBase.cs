using Nullref.HireHub.Services.Core.Features.Auth.Services;
using Nullref.HireHub.Services.Core.Features.Notification.Services;
using Nullref.HireHub.Services.Core.Tests.Features.MobileAuth;

namespace Nullref.HireHub.Services.Core.Tests.Features.Notification.Services;

/// <summary>Shared arrangement for the notification tests: the "acme" tenant (slug in the admin database) with the recruiter Jane of
/// <see cref="MobileAuthTestBase"/>, the real publisher, events and inbox service over the in-memory databases, and small seed helpers.</summary>
public abstract class NotificationTestBase : MobileAuthTestBase
{
    protected const string CandidateEmail = "nia@example.com";

    protected NotificationPublisher BuildPublisher() => GetService<NotificationPublisher>(OpenAdminContext());

    protected NotificationEvents BuildEvents(INotificationPublisher? publisher = null)
        => GetService<NotificationEvents>(publisher ?? BuildPublisher(), GetJobAuthorizationService());

    /// <summary>The inbox service for a recruiter (no candidate context) or, with an email, for that candidate on the ambient tenant.</summary>
    protected NotificationService BuildService(string? candidateEmail = null)
        => GetService<NotificationService>(candidateEmail == null
            ? new CandidateContextService()
            : new CandidateContextService { Email = candidateEmail, TenantId = TenantId, Slug = Slug });

    protected List<TenantEntity.Notification> Rows()
    {
        using var context = OpenTenantContext();
        return context.Notification.AsNoTracking().OrderBy(x => x.CreatedAt).ThenBy(x => x.Id).ToList();
    }

    protected List<TenantEntity.Notification> RowsOf(Guid partyId) => Rows().Where(x => x.PartyId == partyId).ToList();

    protected Guid StaffParty(Guid userId)
    {
        using var context = OpenTenantContext();
        return context.Party.AsNoTracking().Single(x => x.StaffUserId == userId).Id;
    }

    protected Guid? FindStaffParty(Guid userId)
    {
        using var context = OpenTenantContext();
        return context.Party.AsNoTracking().Where(x => x.StaffUserId == userId).Select(x => (Guid?)x.Id).SingleOrDefault();
    }

    protected Guid CandidateParty(string email)
    {
        using var context = OpenTenantContext();
        return context.Party.AsNoTracking().Single(x => x.CandidateEmail == email).Id;
    }

    /// <summary>A new active account holding exactly the given permissions; the signed-in user stays whoever it was.</summary>
    protected Guid NewUser(params PermissionConstants[] permissions)
    {
        var before = userContext.UserId;
        var id = SignInAsUserWithPermissions(permissions);
        SignInAs(before);
        return id;
    }

    protected sealed record Seeded(Guid CandidateId, Guid JobId, Guid TicketId, Guid FirstStageId);

    protected Seeded SeedTicket(
        string? candidateEmail = CandidateEmail,
        Guid? jobRecruiter = null,
        Guid? assignedTo = null,
        bool confidential = false,
        string jobTitle = "ICU RN, Dallas")
    {
        using var context = OpenTenantContext();
        var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
        var stageId = context.PipelineStage.Where(x => x.PipelineId == pipelineId).OrderBy(x => x.Ordinal).First().Id;

        var candidate = new TenantEntity.Candidate { FirstName = "Nia", LastName = "Nurse", Email = candidateEmail };
        var job = new TenantEntity.Job { Title = jobTitle, PipelineId = pipelineId, RecruiterUserId = jobRecruiter, IsConfidential = confidential };
        context.Candidate.Add(candidate);
        context.Job.Add(job);
        var ticket = new TenantEntity.Ticket
        {
            Title = "t",
            CandidateId = candidate.Id,
            JobId = job.Id,
            CurrentStageId = stageId,
            CurrentStageEnteredAt = DateTime.UtcNow,
            AssignedToUserId = assignedTo,
            PortalToken = Guid.NewGuid().ToString("N"),
        };
        context.Ticket.Add(ticket);
        context.SaveChanges();
        return new Seeded(candidate.Id, job.Id, ticket.Id, stageId);
    }

    /// <summary>Titles and bodies must never carry the candidate's name.</summary>
    protected static void AssertGeneric(TenantEntity.Notification row)
    {
        Assert.DoesNotContain("Nia", row.Title + row.Body);
        Assert.DoesNotContain("Nurse", row.Title + row.Body);
        Assert.DoesNotContain(CandidateEmail, row.Title + row.Body);
    }
}
