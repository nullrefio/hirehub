using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Models;
using Nullref.HireHub.Services.Core.Features.UserAccount.Services;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;

namespace Nullref.HireHub.Services.Core.Features.RecruiterMobile.Services;

public interface IRecruiterMobileService
{
    /// <summary>The signed-in recruiter's profile (name, agency, permissions). No permission is required: a user must always be able to see who they are
    /// and what they may do, the same reasoning as <c>IUserAccountService.GetCurrent</c>.</summary>
    [QueryMethod]
    Task<MobileStaffProfileModel> GetMe();
}

/// <summary>Screen aggregates of the recruiter side of the mobile app (MOBILE-APP-PLAN.md section 7.2). M2 starts the slice with the profile; the
/// Today, jobs and candidate-card aggregates are added by the recruiter chunks.</summary>
[ScopedLifetime]
public class RecruiterMobileService(IServiceConfiguration serviceConfiguration, IUserAccountService userAccountService, AdminDataContextType adminContext)
    : ServiceBase(serviceConfiguration), IRecruiterMobileService
{
    public async Task<MobileStaffProfileModel> GetMe()
    {
        var current = await userAccountService.GetCurrent();
        var tenantName = await adminContext.Tenant.AsNoTracking()
            .Where(x => x.Id == current.TenantId)
            .Select(x => x.Name)
            .FirstOrDefaultAsync() ?? string.Empty;

        return new MobileStaffProfileModel
        {
            UserId = current.UserId,
            Email = current.Email,
            FirstName = current.FirstName,
            LastName = current.LastName,
            TenantId = current.TenantId,
            TenantName = tenantName,
            TenantSlug = current.TenantSlug,
            Permissions = current.Permissions.Order().ToList(),
        };
    }
}
