using Nullref.HireHub.Services.Core.Features.Pipeline.Utilities;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.Services.Core.Features.Tenant.Services;

public interface ITenantSeedDataService
{
    Task Seed(TenantDataContextType tenantContext);
}

/// <summary>
/// Inserts default tenant data into a freshly-migrated tenant schema: the full Permission
/// catalog (one row per PermissionConstants value), three default Roles (Admin, Recruiter,
/// Manager), the default hiring Pipeline with its six stages, and the credential wallet's default types. Called once by
/// TenantProvisioningService right after a new tenant's schema has been migrated.
///
/// The pipeline must exist before any Job can be created — Job.PipelineId is required and
/// defaults to the tenant's IsDefault pipeline.
/// </summary>
[ScopedLifetime]
public class TenantSeedDataService : ITenantSeedDataService
{
    public async Task Seed(TenantDataContextType tenantContext)
    {
        var permissionsByValue = new Dictionary<PermissionConstants, Nullref.HireHub.DataStorage.TenantDataContext.Entity.Permission>();

        foreach (PermissionConstants value in Enum.GetValues<PermissionConstants>())
        {
            var permission = new Nullref.HireHub.DataStorage.TenantDataContext.Entity.Permission
            {
                Name = value,
                DisplayName = GetDisplayName(value),
                Description = GetDescription(value),
                Category = GetCategory(value),
            };
            permissionsByValue[value] = permission;
            tenantContext.Permission.Add(permission);
        }

        tenantContext.Role.AddRange(
            new Nullref.HireHub.DataStorage.TenantDataContext.Entity.Role
            {
                Name = "Admin",
                IsEditable = false,
                Permissions = permissionsByValue.Keys.ToList(),
            },
            new Nullref.HireHub.DataStorage.TenantDataContext.Entity.Role
            {
                Name = "Recruiter",
                IsEditable = false,
                Permissions =
                [
                    PermissionConstants.ViewCandidates,
                    PermissionConstants.EditCandidates,
                    PermissionConstants.ViewKanbanBoard,
                    PermissionConstants.MoveTicketStage,
                    PermissionConstants.AssignTickets,
                    PermissionConstants.ManageJobs,
                    PermissionConstants.ManageClients,
                ],
            },
            new Nullref.HireHub.DataStorage.TenantDataContext.Entity.Role
            {
                Name = "Manager",
                IsEditable = false,
                Permissions =
                [
                    PermissionConstants.ViewCandidates,
                    PermissionConstants.ViewKanbanBoard,
                    PermissionConstants.MoveTicketStage,
                ],
            });

        SeedDefaultPipeline(tenantContext);
        SeedDefaultRetentionPolicy(tenantContext);
        SeedDefaultCredentialTypes(tenantContext);
        SeedDefaultCancellationReasons(tenantContext);

        await tenantContext.SaveChangesAsync();
    }

    /// <summary>
    /// The out-of-the-box pipeline. Named stages reproduce what the retired TicketStatusConstants
    /// enum used to hardcode, but as rows a tenant can rename or extend.
    ///
    /// Kind is what the product branches on, never Name. IsSelectionProcedure marks the stages
    /// where candidates are actually filtered out — captured now because which stages *were*
    /// selection procedures historically cannot be reconstructed later. TargetDays is left null:
    /// an SLA target is a tenant decision, not something to guess on their behalf.
    ///
    /// The pipeline's default workflow (PipelineTransitionDefaults: Advance, Send back, Fast-track, Extend offer, Accept offer,
    /// Reject, Reopen, ...) is persisted with it, so the tenant can see and edit the rows from day one.
    /// </summary>
    private static void SeedDefaultPipeline(TenantDataContextType tenantContext)
    {
        var pipeline = new Nullref.HireHub.DataStorage.TenantDataContext.Entity.Pipeline
        {
            Name = DefaultPipelineSeed.Name,
            Description = DefaultPipelineSeed.Description,
            IsDefault = true,
            IsActive = true,
        };

        tenantContext.Pipeline.Add(pipeline);

        var stages = new List<Nullref.HireHub.DataStorage.TenantDataContext.Entity.PipelineStage>();
        for (var ordinal = 0; ordinal < DefaultPipelineSeed.Stages.Count; ordinal++)
        {
            var (name, kind, milestone, isSelection) = DefaultPipelineSeed.Stages[ordinal];
            var stage = new Nullref.HireHub.DataStorage.TenantDataContext.Entity.PipelineStage
            {
                PipelineId = pipeline.Id,
                Name = name,
                CandidateFacingName = name,
                Ordinal = ordinal,
                Kind = kind,
                Milestone = milestone,
                IsSelectionProcedure = isSelection,
                TargetDays = null,
            };
            stages.Add(stage);
            tenantContext.PipelineStage.Add(stage);
        }

        foreach (var transition in PipelineTransitionDefaults.Build(stages))
            tenantContext.StageTransition.Add(PipelineTransitionMaintenance.ToEntity(pipeline.Id, transition));
    }

    /// <summary>The credential wallet's medical defaults (MOBILE-APP-PLAN.md section 6.3), so a new tenant's candidates can add documents from day one. Older tenants get the same rows
    /// lazily (ICredentialTypeService.EnsureDefaults) and the starter wizard's "credentials" step adds any that are missing by name.</summary>
    private static void SeedDefaultCredentialTypes(TenantDataContextType tenantContext)
        => tenantContext.CredentialType.AddRange(Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities.CredentialTypeCatalog.Missing(new HashSet<string>(), 0));

    /// <summary>The seven default reasons for calling a placement off (Chunk 67a). Older tenants get them lazily (IAssignmentCancellationReasonService.EnsureDefaults) and the starter wizard's Reasons step adds any that are missing by name.</summary>
    private static void SeedDefaultCancellationReasons(TenantDataContextType tenantContext)
        => tenantContext.AssignmentCancellationReason.AddRange(Nullref.HireHub.Services.Core.Features.Assignment.Utilities.CancellationReasonCatalog.Missing(new HashSet<string>()));

    /// <summary>The out-of-the-box retention policy for a candidate's application record
    /// (TIER0-CHUNK21-SPEC.md §0 Decision 10/11, FEATURES.md §8.1) — a direct, literal
    /// implementation of 29 CFR 1602.14's one-year floor. SetByUserId is Guid.Empty: no
    /// UserAccount exists yet at seed time, same reasoning already implicit in this service's
    /// role/permission seeding. Jurisdiction is left null (tenant-wide default) — no
    /// jurisdiction rules engine exists to target a narrower one (FEATURES.md §8.3).</summary>
    private static void SeedDefaultRetentionPolicy(TenantDataContextType tenantContext)
    {
        tenantContext.RetentionPolicy.Add(new Nullref.HireHub.DataStorage.TenantDataContext.Entity.RetentionPolicy
        {
            RecordClass = RecordClassConstants.TicketApplicationRecord,
            DurationDays = 365,
            Basis = "29 CFR 1602.14",
            Jurisdiction = null,
            SetByUserId = Guid.Empty,
            ValidFrom = DateTime.UtcNow,
            ValidTo = null,
        });
    }

    private static string GetDisplayName(PermissionConstants value)
    {
        var member = typeof(PermissionConstants).GetMember(value.ToString())[0];
        var display = (System.ComponentModel.DataAnnotations.DisplayAttribute?)Attribute.GetCustomAttribute(
            member, typeof(System.ComponentModel.DataAnnotations.DisplayAttribute));
        return display?.Name ?? value.ToString();
    }

    private static string? GetDescription(PermissionConstants value)
    {
        var member = typeof(PermissionConstants).GetMember(value.ToString())[0];
        var description = (System.ComponentModel.DescriptionAttribute?)Attribute.GetCustomAttribute(
            member, typeof(System.ComponentModel.DescriptionAttribute));
        return description?.Description;
    }

    private static PermissionCategoryConstants GetCategory(PermissionConstants value) => value switch
    {
        PermissionConstants.ManageUsers or PermissionConstants.ManageRoles or PermissionConstants.ManagePipelines
            or PermissionConstants.ViewDemographicAggregates or PermissionConstants.ViewAuditLog
            or PermissionConstants.ManageOutcomeReasons or PermissionConstants.ViewAnalytics
            or PermissionConstants.ManageAutomations or PermissionConstants.ManageRecordRetention
            or PermissionConstants.ManageApplicationIntegrity or PermissionConstants.ManageSourceSpend
            => PermissionCategoryConstants.Administration,
        PermissionConstants.ManageCustomFields => PermissionCategoryConstants.CustomFields,
        PermissionConstants.ManageCompanySettings => PermissionCategoryConstants.CompanySettings,
        _ => PermissionCategoryConstants.CandidatePipeline,
    };
}

/// <summary>
/// The default pipeline a new tenant is seeded with, as data. Shared so SetupService (Chunk 48) can tell
/// "the tenant still has the pipeline it was given" from "the tenant has changed it" by comparing against the
/// very same definition the seed wrote, instead of a copy that could drift.
/// </summary>
public static class DefaultPipelineSeed
{
    public const string Name = "Default hiring pipeline";
    public const string Description = "The standard six-stage pipeline every new job uses unless another is chosen.";

    public static readonly IReadOnlyList<(string Name, StageKindConstants Kind, StageMilestoneConstants Milestone, bool IsSelection)> Stages =
    [
        ("New",       StageKindConstants.Active,   StageMilestoneConstants.Applied,   false),
        ("Screening", StageKindConstants.Active,   StageMilestoneConstants.Screen,    true),
        ("Interview", StageKindConstants.Active,   StageMilestoneConstants.Interview, true),
        ("Offer",     StageKindConstants.Active,   StageMilestoneConstants.Offer,     true),
        ("Hired",     StageKindConstants.Hired,    StageMilestoneConstants.Hired,     false),
        ("Rejected",  StageKindConstants.Rejected, StageMilestoneConstants.Archived,  false),
    ];
}
