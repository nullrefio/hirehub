using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.Job.Models;
using Nullref.HireHub.Services.Core.Features.Job.Services;
using Nullref.HireHub.Services.Core.Features.JobKickoff.Services;
using Nullref.HireHub.Services.Core.Features.Offer.Models;
using Nullref.HireHub.Services.Core.Features.Offer.Services;
using Nullref.HireHub.Services.Core.Features.Offer.Utilities;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Models;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Utilities;
using Nullref.HireHub.Services.Core.Features.UserAccount.Services;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.RecruiterMobile.Services;

public interface IRecruiterApprovalService
{
    /// <summary>Offers, openings and kickoffs waiting for the caller's decision. A section the caller has no right to is empty.</summary>
    [QueryMethod]
    Task<RecruiterApprovalsModel> List();

    /// <summary>Approves an offer pending approval: <c>ApproveOffer</c> is enforced at the controller; the state check, the separation of duties (nobody approves the
    /// offer of a ticket they submitted a scorecard on), the confidentiality rule and the audit entry are <see cref="IOfferService.Approve"/>'s, the same
    /// call the email approval links make, minus the token.</summary>
    [CommandMethod]
    Task<ApprovalDecisionResultModel> ApproveOffer(Guid offerId, MobileApproveModel model);

    /// <summary>Rejects an offer pending approval (terminal, like on the web); the note is its rejection reason.</summary>
    [CommandMethod]
    Task<ApprovalDecisionResultModel> RejectOffer(Guid offerId, MobileRejectApprovalModel model);

    /// <summary>Approves a pending opening (<c>ApproveOpenings</c> at the controller): <see cref="IJobService.ApproveOpening"/>.</summary>
    [CommandMethod]
    Task<ApprovalDecisionResultModel> ApproveOpening(Guid openingId, MobileApproveModel model);

    /// <summary>Rejects a pending opening; the note is its close reason.</summary>
    [CommandMethod]
    Task<ApprovalDecisionResultModel> RejectOpening(Guid openingId, MobileRejectApprovalModel model);

    /// <summary>Signs the job kickoff in one of the caller's roles on the job (<see cref="IJobKickoffService"/>).</summary>
    [CommandMethod]
    Task<ApprovalDecisionResultModel> SignKickoff(Guid jobId, MobileSignKickoffModel model);
}

/// <summary>
/// The decisions of the recruiter app's Approvals screen (MOBILE-APP-PLAN.md section 5.2). It adds only what the web's services do not give a phone: one list
/// across the three kinds, an opening looked up by its own id (the web route also carries the job), and the state and ownership checks answered as a coded
/// 409 or 403 instead of the argument and invalid-operation exceptions the web's services throw (which the web surfaces as a 500). The decisions themselves
/// go through the web's services, so the permissions, the offer state machine, the audit trail and the confidentiality rule are the web's.
/// </summary>
[ScopedLifetime]
public class RecruiterApprovalService(
    IServiceConfiguration serviceConfiguration,
    IJobAuthorizationService jobAuthorizationService,
    IUserAccountService userAccountService,
    IOfferService offerService,
    IJobService jobService,
    IJobKickoffService jobKickoffService)
    : ServiceBase(serviceConfiguration), IRecruiterApprovalService
{
    public async Task<RecruiterApprovalsModel> List()
    {
        var userId = UserContextService.UserId;
        var permissions = await userAccountService.GetEffectivePermissions(userId);
        var model = new RecruiterApprovalsModel();

        var seesAllConfidential = await jobAuthorizationService.HasTenantWidePermission(userId, PermissionConstants.ViewConfidentialJobs);
        var grantedJobIds = seesAllConfidential ? [] : await jobAuthorizationService.GetJobIdsWithActorGrant(userId);

        if (permissions.Contains(PermissionConstants.ApproveOffer))
            await FillOffers(model, userId);
        if (permissions.Contains(PermissionConstants.ApproveOpenings))
            await FillOpenings(model, seesAllConfidential, grantedJobIds);
        await FillKickoffs(model, userId, seesAllConfidential, grantedJobIds);

        model.Total = model.Offers.Count + model.Openings.Count + model.Kickoffs.Count;
        return model;
    }

    private async Task FillOffers(RecruiterApprovalsModel model, Guid userId)
    {
        var pending = (await offerService.ListPendingApproval()).Items;
        var mine = await ApprovalRules.OffersForApprover(TenantContext, userId, pending);
        if (mine.Count == 0)
            return;

        var jobIds = mine.Select(x => x.JobId).Distinct().ToList();
        var locations = await TenantContext.Job.AsNoTracking()
            .Where(j => jobIds.Contains(j.Id))
            .Select(j => new { j.Id, j.Location })
            .ToDictionaryAsync(x => x.Id, x => x.Location);

        model.Offers = mine.Select(x => new ApprovalOfferModel
        {
            OfferId = x.OfferId,
            TicketId = x.TicketId,
            CandidateId = x.CandidateId,
            CandidateName = x.CandidateDisplayName,
            JobId = x.JobId,
            JobTitle = x.JobTitle,
            JobLocation = locations.GetValueOrDefault(x.JobId),
            CompensationAmount = x.CompensationAmount,
            CompensationCurrency = x.CompensationCurrency,
            StartDate = x.StartDate,
            SubmittedAt = x.SubmittedForApprovalAt,
        }).ToList();
    }

    private async Task FillOpenings(RecruiterApprovalsModel model, bool seesAllConfidential, HashSet<Guid> grantedJobIds)
    {
        var rows = await TenantContext.Opening.AsNoTracking()
            .Where(o => o.ApprovalStatus == OpeningApprovalStatusConstants.Pending && o.ClosedAt == null
                && (seesAllConfidential || !o.Job!.IsConfidential || grantedJobIds.Contains(o.JobId)))
            .OrderBy(o => o.CreatedTimestamp)
            .Take(100)
            .Select(o => new ApprovalOpeningModel
            {
                OpeningId = o.Id,
                OpeningCode = o.OpeningCode,
                JobId = o.JobId,
                JobTitle = o.Job!.Title,
                JobLocation = o.Job.Location,
                RequestedAt = o.CreatedTimestamp,
            })
            .ToListAsync();
        model.Openings = rows;
    }

    private async Task FillKickoffs(RecruiterApprovalsModel model, Guid userId, bool seesAllConfidential, HashSet<Guid> grantedJobIds)
    {
        var roles = await TenantContext.JobRoleActor.AsNoTracking()
            .Where(a => a.UserId == userId
                && (a.JobRole == JobRoleConstants.HiringManager || a.JobRole == JobRoleConstants.Recruiter || a.JobRole == JobRoleConstants.Coordinator))
            .Select(a => new { a.JobId, a.JobRole })
            .ToListAsync();
        if (roles.Count == 0)
            return;

        var jobIds = roles.Select(r => r.JobId).Distinct().ToList();
        var kickoffs = await TenantContext.JobKickoff.AsNoTracking()
            .Where(k => jobIds.Contains(k.JobId) && k.Job!.IsOpen && (seesAllConfidential || !k.Job.IsConfidential || grantedJobIds.Contains(k.JobId)))
            .Select(k => new
            {
                k.JobId, JobTitle = k.Job!.Title, k.Job.Location, k.Objectives, k.Qualifications, k.CreatedTimestamp,
                k.HiringManagerApprovedAt, k.RecruiterApprovedAt, k.CoordinatorApprovedAt,
            })
            .ToListAsync();

        foreach (var kickoff in kickoffs.OrderBy(k => k.CreatedTimestamp))
        {
            var mine = roles.Where(r => r.JobId == kickoff.JobId).Select(r => r.JobRole).Distinct()
                .Where(role => role switch
                {
                    JobRoleConstants.HiringManager => kickoff.HiringManagerApprovedAt == null,
                    JobRoleConstants.Recruiter => kickoff.RecruiterApprovedAt == null,
                    _ => kickoff.CoordinatorApprovedAt == null,
                })
                .OrderBy(role => role)
                .ToList();
            if (mine.Count == 0)
                continue;

            model.Kickoffs.Add(new ApprovalKickoffModel
            {
                JobId = kickoff.JobId,
                JobTitle = kickoff.JobTitle,
                JobLocation = kickoff.Location,
                RolesToSign = mine,
                Objectives = kickoff.Objectives,
                Qualifications = kickoff.Qualifications,
                SignedCount = new[] { kickoff.HiringManagerApprovedAt, kickoff.RecruiterApprovedAt, kickoff.CoordinatorApprovedAt }.Count(x => x != null),
            });
        }
    }

    public async Task<ApprovalDecisionResultModel> ApproveOffer(Guid offerId, MobileApproveModel model)
    {
        var offer = await LoadPendingOffer(offerId, nameof(ApproveOffer));
        if (await OfferSeparationOfDuties.HasScorecardConflict(TenantContext, UserContextService.UserId, offer.TicketId))
            throw new ConflictException("separation_of_duties", "You submitted a scorecard for this candidate, so you cannot also approve their offer.");

        var result = await offerService.Approve(offer.TicketId, new ApproveOfferModel { OfferId = offerId });
        return new ApprovalDecisionResultModel
        {
            Id = offerId, Kind = ApprovalDecisionKindConstants.Offer, Status = result.Status.ToString(), DecidedAt = result.ApprovedAt ?? DateTime.UtcNow,
        };
    }

    public async Task<ApprovalDecisionResultModel> RejectOffer(Guid offerId, MobileRejectApprovalModel model)
    {
        model.Validate();
        var offer = await LoadPendingOffer(offerId, nameof(RejectOffer));

        var result = await offerService.Reject(offer.TicketId, new RejectOfferModel { OfferId = offerId, RejectionReason = model.Note.Trim() });
        return new ApprovalDecisionResultModel
        {
            Id = offerId, Kind = ApprovalDecisionKindConstants.Offer, Status = result.Status.ToString(), DecidedAt = result.RejectedAt ?? DateTime.UtcNow,
        };
    }

    public async Task<ApprovalDecisionResultModel> ApproveOpening(Guid openingId, MobileApproveModel model)
    {
        var opening = await LoadPendingOpening(openingId, nameof(ApproveOpening));
        var result = await jobService.ApproveOpening(opening.JobId, new ApproveOpeningJobModel { OpeningId = openingId });
        return new ApprovalDecisionResultModel
        {
            Id = openingId, Kind = ApprovalDecisionKindConstants.Opening, Status = result.ApprovalStatus.ToString(), DecidedAt = result.ApprovedAt ?? DateTime.UtcNow,
        };
    }

    public async Task<ApprovalDecisionResultModel> RejectOpening(Guid openingId, MobileRejectApprovalModel model)
    {
        model.Validate();
        var opening = await LoadPendingOpening(openingId, nameof(RejectOpening));
        var result = await jobService.RejectOpening(opening.JobId, new RejectOpeningModel { OpeningId = openingId, Reason = model.Note.Trim() });
        return new ApprovalDecisionResultModel
        {
            Id = openingId, Kind = ApprovalDecisionKindConstants.Opening, Status = result.ApprovalStatus.ToString(), DecidedAt = DateTime.UtcNow,
        };
    }

    public async Task<ApprovalDecisionResultModel> SignKickoff(Guid jobId, MobileSignKickoffModel model)
    {
        model.Validate();
        var userId = UserContextService.UserId;

        var job = await TenantContext.Job.AsNoTracking().Where(j => j.Id == jobId).Select(j => new { j.IsConfidential }).FirstOrDefaultAsync();
        job.ThrowIfNotFound(nameof(SignKickoff));
        if (job!.IsConfidential && !await jobAuthorizationService.CanViewConfidentialJob(userId, jobId))
            throw new EntityNotFoundException(nameof(SignKickoff));

        var kickoff = await TenantContext.JobKickoff.AsNoTracking().FirstOrDefaultAsync(k => k.JobId == jobId);
        kickoff.ThrowIfNotFound(nameof(SignKickoff));

        var holdsRole = await TenantContext.JobRoleActor.AsNoTracking().AnyAsync(a => a.JobId == jobId && a.UserId == userId && a.JobRole == model.Role);
        if (!holdsRole)
            throw new CodedForbiddenException("not_job_role_holder", $"You do not hold the {model.Role} role on this job, so you cannot sign its kickoff in that role.");

        var alreadySigned = model.Role switch
        {
            JobRoleConstants.HiringManager => kickoff!.HiringManagerApprovedAt != null,
            JobRoleConstants.Recruiter => kickoff!.RecruiterApprovedAt != null,
            _ => kickoff!.CoordinatorApprovedAt != null,
        };
        if (alreadySigned)
            throw new ConflictException("kickoff_already_signed", $"The {model.Role} slot of this kickoff is already signed.");

        var result = model.Role switch
        {
            JobRoleConstants.HiringManager => await jobKickoffService.SignAsHiringManager(jobId),
            JobRoleConstants.Recruiter => await jobKickoffService.SignAsRecruiter(jobId),
            _ => await jobKickoffService.SignAsCoordinator(jobId),
        };
        var signedAt = model.Role switch
        {
            JobRoleConstants.HiringManager => result.HiringManagerApprovedAt,
            JobRoleConstants.Recruiter => result.RecruiterApprovedAt,
            _ => result.CoordinatorApprovedAt,
        };
        return new ApprovalDecisionResultModel { Id = jobId, Kind = ApprovalDecisionKindConstants.Kickoff, Status = "Signed", DecidedAt = signedAt ?? DateTime.UtcNow };
    }

    /// <summary>The offer when it is pending approval and visible; 404 for an unknown offer and for one on a confidential job the caller may not see, 409 when it
    /// has been decided (or withdrawn) in the meantime, so a stale card on a phone gets a clear answer instead of a server error.</summary>
    private async Task<TenantEntity.Offer> LoadPendingOffer(Guid offerId, string operation)
    {
        var offer = await TenantContext.Offer.AsNoTracking().FirstOrDefaultAsync(o => o.Id == offerId);
        offer.ThrowIfNotFound(operation);

        var ticket = await TenantContext.Ticket.AsNoTracking().Where(t => t.Id == offer!.TicketId).Select(t => new { t.JobId, t.Job!.IsConfidential }).FirstOrDefaultAsync();
        if (ticket == null || (ticket.IsConfidential && !await jobAuthorizationService.CanViewConfidentialJob(UserContextService.UserId, ticket.JobId)))
            throw new EntityNotFoundException(operation);

        if (offer!.Status != OfferStatusConstants.PendingApproval)
            throw new ConflictException("offer_not_pending_approval", $"This offer is no longer waiting for approval (it is {offer.Status}).");

        return offer;
    }

    private async Task<TenantEntity.Opening> LoadPendingOpening(Guid openingId, string operation)
    {
        var opening = await TenantContext.Opening.AsNoTracking().Include(o => o.Job).FirstOrDefaultAsync(o => o.Id == openingId);
        opening.ThrowIfNotFound(operation);

        if (opening!.Job == null || (opening.Job.IsConfidential && !await jobAuthorizationService.CanViewConfidentialJob(UserContextService.UserId, opening.JobId)))
            throw new EntityNotFoundException(operation);

        if (opening.ApprovalStatus != OpeningApprovalStatusConstants.Pending || opening.ClosedAt != null)
            throw new ConflictException("opening_not_pending_approval", "This opening is no longer waiting for approval.");

        return opening;
    }
}
