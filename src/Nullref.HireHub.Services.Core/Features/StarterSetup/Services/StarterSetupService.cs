using Nullref.HireHub.Services.Core.Features.Automation.Models;
using Nullref.HireHub.Services.Core.Features.Automation.Services;
using Nullref.HireHub.Services.Core.Features.Company.Models;
using Nullref.HireHub.Services.Core.Features.Company.Services;
using Nullref.HireHub.Services.Core.Features.CustomField.Models;
using Nullref.HireHub.Services.Core.Features.CustomField.Services;
using Nullref.HireHub.Services.Core.Features.Email.Models;
using Nullref.HireHub.Services.Core.Features.Email.Services;
using Nullref.HireHub.Services.Core.Features.Offer.Models;
using Nullref.HireHub.Services.Core.Features.Offer.Services;
using Nullref.HireHub.Services.Core.Features.Pipeline.Models;
using Nullref.HireHub.Services.Core.Features.Pipeline.Services;
using Nullref.HireHub.Services.Core.Features.Pipeline.Utilities;
using Nullref.HireHub.Services.Core.Features.Role.Models;
using Nullref.HireHub.Services.Core.Features.Role.Services;
using Nullref.HireHub.Services.Core.Features.SavedView.Models;
using Nullref.HireHub.Services.Core.Features.SavedView.Services;
using Nullref.HireHub.Services.Core.Features.StarterSetup.Models;
using Nullref.HireHub.Services.Core.Features.StarterSetup.Utilities;

namespace Nullref.HireHub.Services.Core.Features.StarterSetup.Services;

public interface IStarterSetupService
{
    /// <summary>The policy switches, optional roles and default-content groups the wizard offers.</summary>
    [QueryMethod]
    Task<StarterOptionsModel> GetOptions();

    /// <summary>Runs one step of the starter wizard (see <see cref="StarterCatalog.Steps"/>). Each step skips rows that already
    /// exist by name, so a failed run can simply be repeated. An unknown step, key, an empty pipeline list or a default pipeline
    /// that is not in the list throws <see cref="StarterSetupException"/>.</summary>
    [CommandMethod]
    Task<StarterStepResultModel> RunStep(string step, StarterSelectionModel model);
}

/// <summary>
/// The starter wizard for new tenants (STARTER-WIZARD-PLAN.md): installs roles, pipelines, e-mail templates, reasons, offer
/// letters, custom fields, automations and saved views by calling the same feature services the admin screens use, one step per
/// call. ManageCompanySettings-gated at the controller. Creates no mock data (no jobs, candidates, applications or users).
/// Idempotent: a row whose name already exists is skipped and counted, never overwritten.
/// </summary>
[ScopedLifetime]
public class StarterSetupService(
    IServiceConfiguration serviceConfiguration,
    ICompanyService companyService,
    IRoleService roleService,
    IEmailTemplateService emailTemplateService,
    IOutcomeReasonService outcomeReasonService,
    IOfferDeclineReasonService offerDeclineReasonService,
    IOfferLetterTemplateService offerLetterTemplateService,
    ICustomFieldService customFieldService,
    IPipelineService pipelineService,
    IAutomationService automationService,
    ISavedViewService savedViewService)
    : ServiceBase(serviceConfiguration), IStarterSetupService
{
    public Task<StarterOptionsModel> GetOptions() => Task.FromResult(StarterCatalog.Options());

    public async Task<StarterStepResultModel> RunStep(string step, StarterSelectionModel model)
    {
        model ??= new StarterSelectionModel();
        var name = (step ?? string.Empty).Trim().ToLowerInvariant();
        if (!StarterCatalog.Steps.Contains(name))
            throw new StarterSetupException($"Unknown step '{step}'. The steps are: {string.Join(", ", StarterCatalog.Steps)}.");

        foreach (var group in model.GroupKeys)
        {
            if (!StarterCatalog.Groups.Any(x => Same(x.Key, group)))
                throw new StarterSetupException($"Unknown group '{group}'.");
        }

        return name switch
        {
            StarterCatalog.PoliciesStep => await Policies(model),
            StarterCatalog.RolesStep => await Roles(model),
            StarterCatalog.EmailsStep => await Emails(model),
            StarterCatalog.ReasonsStep => await Reasons(),
            StarterCatalog.OffersStep => await OfferLetters(model),
            StarterCatalog.FieldsStep => await Fields(model),
            StarterCatalog.CredentialsStep => await Credentials(model),
            StarterCatalog.PipelinesStep => await Pipelines(model),
            StarterCatalog.AutomationsStep => await Automations(model),
            _ => await Views(model),
        };
    }

    // ---- policies ----

    private async Task<StarterStepResultModel> Policies(StarterSelectionModel model)
    {
        foreach (var key in model.Policies.Keys)
        {
            if (!StarterCatalog.Policies.Any(x => Same(x.Key, key)))
                throw new StarterSetupException($"Unknown policy '{key}'.");
        }

        // PUT company replaces every field, so read the current company here instead of trusting the client's copy.
        var company = await companyService.Get();
        var update = ToUpdate(company);
        int created = 0, skipped = 0;
        foreach (var (key, value) in model.Policies)
        {
            if (SetPolicy(update, key, value))
                created++;
            else
                skipped++;
        }

        if (created > 0)
            await companyService.Update(update);

        return Result(StarterCatalog.PoliciesStep, created, skipped, $"Updated {created} policy switch(es); {skipped} already as chosen.");
    }

    /// <summary>Sets the switch and returns whether its value changed.</summary>
    private static bool SetPolicy(UpdateCompanyModel model, string key, bool value)
    {
        bool current;
        switch (key.Trim().ToLowerInvariant())
        {
            case "requirecompensationrangeforposting": current = model.RequireCompensationRangeForPosting; model.RequireCompensationRangeForPosting = value; break;
            case "guaranteedoutcomenotificationenabled": current = model.GuaranteedOutcomeNotificationEnabled; model.GuaranteedOutcomeNotificationEnabled = value; break;
            case "showoutcomereasontocandidates": current = model.ShowOutcomeReasonToCandidates; model.ShowOutcomeReasonToCandidates = value; break;
            case "slaalertingenabled": current = model.SlaAlertingEnabled; model.SlaAlertingEnabled = value; break;
            case "automationsenabled": current = model.AutomationsEnabled; model.AutomationsEnabled = value; break;
            case "feedbackremindersenabled": current = model.FeedbackRemindersEnabled; model.FeedbackRemindersEnabled = value; break;
            case "requireopeningsforjobs": current = model.RequireOpeningsForJobs; model.RequireOpeningsForJobs = value; break;
            case "requireopeningsforhires": current = model.RequireOpeningsForHires; model.RequireOpeningsForHires = value; break;
            case "retentionpurgeenabled": current = model.RetentionPurgeEnabled; model.RetentionPurgeEnabled = value; break;
            case "identityverificationenabled": current = model.IdentityVerificationEnabled; model.IdentityVerificationEnabled = value; break;
            default: throw new StarterSetupException($"Unknown policy '{key}'.");
        }

        return current != value;
    }

    private static UpdateCompanyModel ToUpdate(CompanyModel company) => new()
    {
        Name = company.Name,
        Website = company.Website,
        Address = company.Address,
        RequireOpeningsForJobs = company.RequireOpeningsForJobs,
        RequireOpeningsForHires = company.RequireOpeningsForHires,
        RequireCompensationRangeForPosting = company.RequireCompensationRangeForPosting,
        GuaranteedOutcomeNotificationEnabled = company.GuaranteedOutcomeNotificationEnabled,
        ShowOutcomeReasonToCandidates = company.ShowOutcomeReasonToCandidates,
        SlaAlertingEnabled = company.SlaAlertingEnabled,
        AutomationsEnabled = company.AutomationsEnabled,
        RetentionPurgeEnabled = company.RetentionPurgeEnabled,
        IdentityVerificationEnabled = company.IdentityVerificationEnabled,
        FeedbackRemindersEnabled = company.FeedbackRemindersEnabled,
        FeedbackReminderAfterHours = company.FeedbackReminderAfterHours,
        BoardHideClosedAfterDays = company.BoardHideClosedAfterDays,
        BoardCardColorMode = company.BoardCardColorMode,
        BoardCardPills = company.BoardCardPills,
        BlockSubmitWhenCredentialsMissing = company.BlockSubmitWhenCredentialsMissing,
        SubmittalFeedbackHours = company.SubmittalFeedbackHours,
        SubmittalOwnershipDays = company.SubmittalOwnershipDays,
        BlockDuplicateSubmittals = company.BlockDuplicateSubmittals,
        WallboardShowsNames = company.WallboardShowsNames,
        ShowHcssMeasureIds = company.ShowHcssMeasureIds,
        LocalRadiusMiles = company.LocalRadiusMiles,
        LogoUrl = company.LogoUrl,
        PrimaryColorHex = company.PrimaryColorHex,
        Headline = company.Headline,
        CareerSiteDescription = company.CareerSiteDescription,
    };

    // ---- roles ----

    private async Task<StarterStepResultModel> Roles(StarterSelectionModel model)
    {
        var options = new List<StarterRoleOptionModel>();
        foreach (var key in model.RoleKeys.Select(x => x?.Trim() ?? string.Empty).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            options.Add(StarterCatalog.Roles.FirstOrDefault(x => Same(x.Key, key))
                ?? throw new StarterSetupException($"Unknown role '{key}'."));
        }

        var existing = await Names(TenantContext.Role.AsNoTracking().Select(x => x.Name));
        int created = 0, skipped = 0;
        foreach (var option in options)
        {
            if (!existing.Add(option.Name))
            {
                skipped++;
                continue;
            }

            await roleService.Create(new CreateRoleModel { Name = option.Name, Permissions = option.Permissions.ToList() });
            created++;
        }

        return Result(StarterCatalog.RolesStep, created, skipped, $"Created {created} role(s); {skipped} already there.");
    }

    // ---- e-mail templates ----

    private async Task<StarterStepResultModel> Emails(StarterSelectionModel model)
    {
        if (!Selected(model, StarterCatalog.EmailsStep))
            return NotSelected(StarterCatalog.EmailsStep);

        var existing = await Names(TenantContext.EmailTemplate.AsNoTracking().Select(x => x.Name));
        int created = 0, skipped = 0;
        foreach (var template in StarterCatalog.EmailTemplates)
        {
            if (!existing.Add(template.Name))
            {
                skipped++;
                continue;
            }

            await emailTemplateService.Create(new SaveEmailTemplateModel { Name = template.Name, Subject = template.Subject, Body = template.Body });
            created++;
        }

        return Result(StarterCatalog.EmailsStep, created, skipped, $"Created {created} e-mail template(s); {skipped} already there.");
    }

    // ---- outcome and offer-decline reasons (always run: moving a candidate to Rejected needs a reason) ----

    private async Task<StarterStepResultModel> Reasons()
    {
        var templateIds = await TenantContext.EmailTemplate.AsNoTracking()
            .Select(x => new { x.Id, x.Name })
            .ToListAsync();

        var existingReasons = (await TenantContext.OutcomeReason.AsNoTracking().Select(x => new { x.Name, x.StageKind }).ToListAsync())
            .Select(x => (x.Name.ToLowerInvariant(), x.StageKind))
            .ToHashSet();
        int created = 0, skipped = 0;
        foreach (var reason in StarterCatalog.OutcomeReasons)
        {
            if (!existingReasons.Add((reason.Name.ToLowerInvariant(), reason.StageKind)))
            {
                skipped++;
                continue;
            }

            Guid? templateId = null;
            var templateName = StarterCatalog.FindEmailTemplate(reason.EmailTemplateKey)?.Name;
            if (templateName != null)
                templateId = templateIds.FirstOrDefault(x => Same(x.Name, templateName))?.Id;

            await outcomeReasonService.Create(new SaveOutcomeReasonModel
            {
                Name = reason.Name,
                StageKind = reason.StageKind,
                DefaultEmailTemplateId = templateId,
            });
            created++;
        }

        var existingDeclines = await Names(TenantContext.OfferDeclineReason.AsNoTracking().Select(x => x.Name));
        foreach (var name in StarterCatalog.OfferDeclineReasons)
        {
            if (!existingDeclines.Add(name))
            {
                skipped++;
                continue;
            }

            await offerDeclineReasonService.Create(new SaveOfferDeclineReasonModel { Name = name });
            created++;
        }

        // Chunk 67a: the reasons for calling a placement off, added by name like the others (a tenant that renamed or retired a default keeps its own).
        var currentCancellation = await TenantContext.AssignmentCancellationReason.AsNoTracking().Select(x => new { x.Name, x.SortOrder }).ToListAsync();
        var missingCancellation = Nullref.HireHub.Services.Core.Features.Assignment.Utilities.CancellationReasonCatalog.Missing(currentCancellation.Select(x => x.Name.ToLowerInvariant()).ToHashSet());
        var sortOffset = currentCancellation.Count == 0 ? 0 : currentCancellation.Max(x => x.SortOrder);
        foreach (var row in missingCancellation)
            row.SortOrder += sortOffset;

        TenantContext.AssignmentCancellationReason.AddRange(missingCancellation);
        await TenantContext.SaveChangesAsync();
        created += missingCancellation.Count;
        skipped += Nullref.HireHub.Services.Core.Features.Assignment.Utilities.CancellationReasonCatalog.Defaults.Count - missingCancellation.Count;

        return Result(StarterCatalog.ReasonsStep, created, skipped, $"Created {created} reason(s); {skipped} already there.");
    }

    // ---- offer letters ----

    private async Task<StarterStepResultModel> OfferLetters(StarterSelectionModel model)
    {
        if (!Selected(model, StarterCatalog.OffersStep))
            return NotSelected(StarterCatalog.OffersStep);

        var existing = await Names(TenantContext.OfferLetterTemplate.AsNoTracking().Select(x => x.Name));
        int created = 0, skipped = 0;
        foreach (var letter in StarterCatalog.OfferLetters)
        {
            if (!existing.Add(letter.Name))
            {
                skipped++;
                continue;
            }

            await offerLetterTemplateService.Create(new SaveOfferLetterTemplateModel { Name = letter.Name, Subject = letter.Subject, Body = letter.Body });
            created++;
        }

        return Result(StarterCatalog.OffersStep, created, skipped, $"Created {created} offer letter template(s); {skipped} already there.");
    }

    // ---- custom fields ----

    private async Task<StarterStepResultModel> Fields(StarterSelectionModel model)
    {
        if (!Selected(model, StarterCatalog.FieldsStep))
            return NotSelected(StarterCatalog.FieldsStep);

        var current = await TenantContext.CustomField.AsNoTracking().Select(x => new { x.Name, x.DisplayOrder }).ToListAsync();
        var existing = current.Select(x => x.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var order = current.Count == 0 ? 0 : current.Max(x => x.DisplayOrder) + 1;
        int created = 0, skipped = 0;
        foreach (var field in StarterCatalog.CustomFields)
        {
            if (!existing.Add(field.Name))
            {
                skipped++;
                continue;
            }

            await customFieldService.Create(new CreateCustomFieldModel
            {
                Name = field.Name,
                Type = field.Type,
                IsRequired = field.IsRequired,
                DisplayOrder = order++,
                IsConfidential = field.IsConfidential,
                GhostText = field.GhostText,
            });
            created++;
        }

        return Result(StarterCatalog.FieldsStep, created, skipped, $"Created {created} custom field(s); {skipped} already there.");
    }

    // ---- credential types (the mobile wallet's document types) ----

    private async Task<StarterStepResultModel> Credentials(StarterSelectionModel model)
    {
        if (!Selected(model, StarterCatalog.CredentialsStep))
            return NotSelected(StarterCatalog.CredentialsStep);

        // New tenants already have the defaults from provisioning, so this normally just reports them as already there; it adds any a tenant lacks, by name.
        var current = await TenantContext.CredentialType.AsNoTracking().Select(x => new { x.Name, x.SortOrder, x.Role }).ToListAsync();
        var existing = current.Select(x => x.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // Chunk 70: a type that already holds a role (a renamed "Background check") stops the default of that role from being added a second time.
        var existingRoles = current.Where(x => x.Role != null).Select(x => x.Role!.Value).ToHashSet();
        var missing = Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities.CredentialTypeCatalog.Missing(existing, current.Count == 0 ? 0 : current.Max(x => x.SortOrder), existingRoles);
        TenantContext.CredentialType.AddRange(missing);
        await TenantContext.SaveChangesAsync();

        var skipped = Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities.CredentialTypeCatalog.Defaults.Count - missing.Count;
        return Result(StarterCatalog.CredentialsStep, missing.Count, skipped, $"Created {missing.Count} document type(s); {skipped} already there.");
    }

    // ---- pipelines ----

    private async Task<StarterStepResultModel> Pipelines(StarterSelectionModel model)
    {
        var templates = ResolvePipelineTemplates(model);
        if (templates.Count == 0)
            throw new StarterSetupException("Pick at least one pipeline.");

        var defaultKey = model.DefaultPipelineKey?.Trim();
        var defaultTemplate = templates.FirstOrDefault(x => Same(x.Key, defaultKey));
        if (defaultTemplate == null)
            throw new StarterSetupException("The default pipeline must be one of the selected pipelines.");

        var existing = await TenantContext.Pipeline.AsNoTracking().Select(x => new { x.Id, x.Name }).ToListAsync();
        int created = 0, skipped = 0;
        foreach (var template in templates)
        {
            if (existing.Any(x => Same(x.Name, template.Name)))
            {
                skipped++;
                continue;
            }

            await pipelineService.CreateFromTemplate(new CreatePipelineFromTemplateModel
            {
                TemplateKey = template.Key,
                MakeDefault = ReferenceEquals(template, defaultTemplate),
            });
            created++;
        }

        // A retry after a partial run: the chosen default was created earlier but did not become the default.
        var existingDefault = existing.FirstOrDefault(x => Same(x.Name, defaultTemplate.Name));
        if (existingDefault != null)
            await EnsureDefault(existingDefault.Id);

        return Result(StarterCatalog.PipelinesStep, created, skipped, $"Created {created} pipeline(s); {skipped} already there.");
    }

    private async Task EnsureDefault(Guid pipelineId)
    {
        if (await TenantContext.Pipeline.AsNoTracking().AnyAsync(x => x.Id == pipelineId && x.IsDefault))
            return;

        Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? transaction = null;
        if (TenantContext.Database.IsRelational())
            transaction = await TenantContext.Database.BeginTransactionAsync();

        try
        {
            var current = await TenantContext.Pipeline.Where(x => x.IsDefault && x.Id != pipelineId).ToListAsync();
            foreach (var pipeline in current)
                pipeline.IsDefault = false;
            await TenantContext.SaveChangesAsync();

            var target = await TenantContext.Pipeline.FirstAsync(x => x.Id == pipelineId);
            target.IsDefault = true;
            await TenantContext.SaveChangesAsync();

            if (transaction != null)
                await transaction.CommitAsync();
        }
        finally
        {
            if (transaction != null)
                await transaction.DisposeAsync();
        }
    }

    private static List<PipelineTemplateModel> ResolvePipelineTemplates(StarterSelectionModel model)
    {
        var templates = new List<PipelineTemplateModel>();
        foreach (var key in model.PipelineKeys.Select(x => x?.Trim() ?? string.Empty).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var template = PipelineTemplateCatalog.Find(key)
                ?? throw new StarterSetupException($"Unknown pipeline '{key}'.");
            templates.Add(template);
        }

        return templates;
    }

    // ---- automations ----

    private async Task<StarterStepResultModel> Automations(StarterSelectionModel model)
    {
        if (!Selected(model, StarterCatalog.AutomationsStep))
            return NotSelected(StarterCatalog.AutomationsStep);

        var existing = await Names(TenantContext.AutomationRule.AsNoTracking().Select(x => x.Name));
        int created = 0, skipped = 0;
        var notes = new List<string>();

        if (existing.Add(StarterCatalog.ReceivedAutomationName))
        {
            var receivedTemplate = await TenantContext.EmailTemplate.AsNoTracking()
                .Where(x => x.Name == StarterCatalog.ReceivedTemplateName)
                .Select(x => new { x.Id })
                .FirstOrDefaultAsync();
            if (receivedTemplate == null)
            {
                skipped++;
                notes.Add($"'{StarterCatalog.ReceivedAutomationName}' needs the '{StarterCatalog.ReceivedTemplateName}' e-mail template, which is not installed.");
            }
            else
            {
                var rule = await automationService.Create(new CreateAutomationRuleModel
                {
                    Name = StarterCatalog.ReceivedAutomationName,
                    TriggerKind = AutomationTriggerKindConstants.TicketCreated,
                    IsActive = true,
                });
                await automationService.AddAction(rule.Id, new CreateAutomationActionModel
                {
                    ActionKind = AutomationActionKindConstants.SendEmail,
                    Ordinal = 0,
                    Config = new AutomationActionConfigModel { EmailTemplateId = receivedTemplate.Id },
                });
                created++;
            }
        }
        else
        {
            skipped++;
        }

        if (existing.Add(StarterCatalog.NudgeAutomationName))
        {
            var rule = await automationService.Create(new CreateAutomationRuleModel
            {
                Name = StarterCatalog.NudgeAutomationName,
                TriggerKind = AutomationTriggerKindConstants.DaysInStageAtLeast,
                TriggerDays = 14,
                Condition = Compare(FilterFieldConstants.CurrentStageKind, FilterOperatorConstants.Equals, "Active"),
                IsActive = true,
            });
            await automationService.AddAction(rule.Id, new CreateAutomationActionModel
            {
                ActionKind = AutomationActionKindConstants.AddNote,
                Ordinal = 0,
                Config = new AutomationActionConfigModel { Value = StarterCatalog.NudgeNote },
            });
            created++;
        }
        else
        {
            skipped++;
        }

        if (existing.Add(StarterCatalog.InboundAutomationName))
        {
            var rule = await automationService.Create(new CreateAutomationRuleModel
            {
                Name = StarterCatalog.InboundAutomationName,
                TriggerKind = AutomationTriggerKindConstants.CandidateCreated,
                IsActive = true,
            });
            await automationService.AddAction(rule.Id, new CreateAutomationActionModel
            {
                ActionKind = AutomationActionKindConstants.AddTag,
                Ordinal = 0,
                Config = new AutomationActionConfigModel { Value = StarterCatalog.InboundTag },
            });
            created++;
        }
        else
        {
            skipped++;
        }

        if (!(await companyService.Get()).AutomationsEnabled)
            notes.Add("Automations are switched off in company settings, so these rules will not run yet.");

        return Result(StarterCatalog.AutomationsStep, created, skipped,
            string.Join(" ", new[] { $"Created {created} automation(s); {skipped} already there or not possible." }.Concat(notes)));
    }

    // ---- board saved views ----

    private async Task<StarterStepResultModel> Views(StarterSelectionModel model)
    {
        if (!Selected(model, StarterCatalog.ViewsStep))
            return NotSelected(StarterCatalog.ViewsStep);

        var pipelineNames = ResolvePipelineTemplates(model).Select(x => x.Name).ToList();
        var stages = pipelineNames.Count == 0
            ? []
            : await TenantContext.PipelineStage.AsNoTracking()
                .Where(x => x.Kind == StageKindConstants.Active && pipelineNames.Contains(x.Pipeline!.Name))
                .Select(x => new { x.Id, x.Milestone })
                .ToListAsync();
        var assessmentStages = stages.Where(x => x.Milestone == StageMilestoneConstants.Assessment).Select(x => x.Id.ToString()).ToList();
        var offerStages = stages.Where(x => x.Milestone == StageMilestoneConstants.Offer).Select(x => x.Id.ToString()).ToList();

        var existing = await Names(TenantContext.SavedView.AsNoTracking()
            .Where(x => x.Subject == SavedViewSubjectConstants.TicketBoard && x.ShareScope == SavedViewShareScopeConstants.Tenant)
            .Select(x => x.Name));
        int created = 0, skipped = 0;
        var notes = new List<string>();

        async Task Add(string viewName, FilterNodeModel? filter)
        {
            if (!existing.Add(viewName))
            {
                skipped++;
                return;
            }

            if (filter == null)
            {
                skipped++;
                notes.Add($"'{viewName}' needs the selected pipelines' stages, which were not found.");
                return;
            }

            await savedViewService.Create(new CreateSavedViewModel
            {
                Name = viewName,
                ShareScope = SavedViewShareScopeConstants.Tenant,
                Subject = SavedViewSubjectConstants.TicketBoard,
                FilterAst = filter,
            });
            created++;
        }

        await Add(StarterCatalog.NeedsCredentialingViewName, assessmentStages.Count == 0 ? null
            : Compare(FilterFieldConstants.CurrentStageId, FilterOperatorConstants.In, string.Join(",", assessmentStages)));
        await Add(StarterCatalog.OffersInFlightViewName, offerStages.Count == 0 ? null
            : Compare(FilterFieldConstants.CurrentStageId, FilterOperatorConstants.In, string.Join(",", offerStages)));
        await Add(StarterCatalog.UnassignedViewName, new FilterNodeModel
        {
            NodeType = FilterNodeTypeConstants.Compare,
            Field = FilterFieldConstants.AssignedToUserId,
            Operator = FilterOperatorConstants.IsNull,
        });

        return Result(StarterCatalog.ViewsStep, created, skipped,
            string.Join(" ", new[] { $"Created {created} saved view(s); {skipped} already there or not possible." }.Concat(notes)));
    }

    // ---- helpers ----

    private static FilterNodeModel Compare(FilterFieldConstants field, FilterOperatorConstants op, string value) =>
        new() { NodeType = FilterNodeTypeConstants.Compare, Field = field, Operator = op, Value = value };

    private static bool Same(string? a, string? b) => string.Equals(a?.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);

    private static bool Selected(StarterSelectionModel model, string group) => model.GroupKeys.Any(x => Same(x, group));

    private static StarterStepResultModel NotSelected(string step) => Result(step, 0, 0, "Not selected, nothing to do.");

    private static StarterStepResultModel Result(string step, int created, int skipped, string message) =>
        new() { Step = step, Created = created, Skipped = skipped, Message = message };

    private static async Task<HashSet<string>> Names(IQueryable<string> query) =>
        (await query.ToListAsync()).ToHashSet(StringComparer.OrdinalIgnoreCase);
}
