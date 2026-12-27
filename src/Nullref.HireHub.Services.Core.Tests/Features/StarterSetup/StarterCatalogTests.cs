using Nullref.HireHub.Services.Core.Features.Email.Utilities;
using Nullref.HireHub.Services.Core.Features.Offer.Utilities;
using Nullref.HireHub.Services.Core.Features.Pipeline.Utilities;
using Nullref.HireHub.Services.Core.Features.StarterSetup.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.StarterSetup;

/// <summary>The starter wizard's static content: tokens, keys, permissions and the medical pipeline templates.</summary>
public class StarterCatalogTests
{
    private static readonly string[] MedicalKeys =
    [
        PipelineTemplateCatalog.MedicalPhysician, PipelineTemplateCatalog.MedicalLocum, PipelineTemplateCatalog.MedicalNursing,
        PipelineTemplateCatalog.MedicalBehavioral, PipelineTemplateCatalog.MedicalAllied, PipelineTemplateCatalog.MedicalOffice,
    ];

    [Fact]
    public void Steps_AreInTheDependencyOrder()
    {
        Assert.Equal(["policies", "roles", "emails", "reasons", "offers", "fields", "credentials", "pipelines", "automations", "views"], StarterCatalog.Steps);
    }

    [Fact]
    public void EmailTemplates_UseOnlyAllowedTokensAndHaveUniqueKeysAndNames()
    {
        Assert.Equal(11, StarterCatalog.EmailTemplates.Count);
        Assert.Equal(StarterCatalog.EmailTemplates.Count, StarterCatalog.EmailTemplates.Select(x => x.Key).Distinct().Count());
        Assert.Equal(StarterCatalog.EmailTemplates.Count, StarterCatalog.EmailTemplates.Select(x => x.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Contains(StarterCatalog.EmailTemplates, x => x.Name == StarterCatalog.ReceivedTemplateName);

        foreach (var template in StarterCatalog.EmailTemplates)
        {
            Assert.Empty(EmailTemplateTokens.FindDisallowedTokens(template.Subject));
            Assert.Empty(EmailTemplateTokens.FindDisallowedTokens(template.Body));
            Assert.False(string.IsNullOrWhiteSpace(template.Body));
            Assert.InRange(template.Name.Length, 1, 200);
            Assert.InRange(template.Subject.Length, 1, 300);
        }
    }

    [Fact]
    public void OfferLetters_UseOnlyAllowedTokensAndCarryCompensationAndStartDate()
    {
        Assert.Equal(4, StarterCatalog.OfferLetters.Count);
        Assert.Equal(4, StarterCatalog.OfferLetters.Select(x => x.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());

        foreach (var letter in StarterCatalog.OfferLetters)
        {
            Assert.Empty(OfferLetterTokens.FindDisallowedTokens(letter.Subject));
            Assert.Empty(OfferLetterTokens.FindDisallowedTokens(letter.Body));
            Assert.Contains("{{offer.compensation}}", letter.Body);
            Assert.Contains("{{offer.start_date}}", letter.Body);
        }
    }

    [Fact]
    public void Reasons_EveryDefaultEmailTemplateExistsAndRejectedReasonsHaveOne()
    {
        var rejected = StarterCatalog.OutcomeReasons.Where(x => x.StageKind == StageKindConstants.Rejected).ToList();
        var withdrawn = StarterCatalog.OutcomeReasons.Where(x => x.StageKind == StageKindConstants.Withdrawn).ToList();
        Assert.Equal(7, rejected.Count);
        Assert.Equal(5, withdrawn.Count);
        Assert.Equal(5, StarterCatalog.OfferDeclineReasons.Count);
        Assert.Equal(StarterCatalog.OutcomeReasons.Count, StarterCatalog.OutcomeReasons.Select(x => (x.Name.ToLowerInvariant(), x.StageKind)).Distinct().Count());
        Assert.Equal(StarterCatalog.OfferDeclineReasons.Count, StarterCatalog.OfferDeclineReasons.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(StarterCatalog.OutcomeReasons, x => Assert.Equal(x.StageKind == StageKindConstants.Rejected, x.EmailTemplateKey != null));
        Assert.All(StarterCatalog.OutcomeReasons.Where(x => x.EmailTemplateKey != null), x => Assert.NotNull(StarterCatalog.FindEmailTemplate(x.EmailTemplateKey)));
    }

    [Fact]
    public void Roles_HaveUniqueKeysAndNamesAndRealDistinctPermissions()
    {
        Assert.Equal(9, StarterCatalog.Roles.Count);
        Assert.Equal(9, StarterCatalog.Roles.Select(x => x.Key).Distinct().Count());
        var names = StarterCatalog.Roles.Select(x => x.Name).ToList();
        Assert.Equal(9, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.DoesNotContain(names, x => x is "Admin" or "Recruiter" or "Manager");

        foreach (var role in StarterCatalog.Roles)
        {
            Assert.NotEmpty(role.Permissions);
            Assert.Equal(role.Permissions.Count, role.Permissions.Distinct().Count());
            Assert.All(role.Permissions, p => Assert.True(Enum.IsDefined(p)));
        }

        Assert.Equal(["Coordinator / Scheduler", "Clinical Interviewer", "Compliance Officer"],
            StarterCatalog.Roles.Where(x => !x.DefaultChecked).Select(x => x.Name));
        var approver = StarterCatalog.Roles.Single(x => x.Key == "offer-approver");
        Assert.Contains(PermissionConstants.ApproveOffer, approver.Permissions);
        Assert.DoesNotContain(PermissionConstants.ExtendOffer, approver.Permissions);
    }

    [Fact]
    public void Policies_HaveUniqueKeysAndTheAgreedDefaults()
    {
        Assert.Equal(StarterCatalog.Policies.Count, StarterCatalog.Policies.Select(x => x.Key).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        var on = StarterCatalog.Policies.Where(x => x.DefaultOn).Select(x => x.Key).ToHashSet();
        Assert.Equal(
            new HashSet<string>
            {
                "requireCompensationRangeForPosting", "guaranteedOutcomeNotificationEnabled", "slaAlertingEnabled",
                "automationsEnabled", "feedbackRemindersEnabled",
            },
            on);
        Assert.All(StarterCatalog.Policies, x => Assert.False(string.IsNullOrWhiteSpace(x.Description)));
    }

    [Fact]
    public void Groups_OnlyReasonsIsRequiredAndKeysMatchSteps()
    {
        Assert.Equal(["reasons"], StarterCatalog.Groups.Where(x => x.Required).Select(x => x.Key));
        Assert.All(StarterCatalog.Groups, x => Assert.Contains(x.Key, StarterCatalog.Steps));
        Assert.All(StarterCatalog.Groups, x => Assert.True(x.DefaultChecked));
    }

    [Fact]
    public void CustomFields_AreElevenWithUniqueNamesAndFitTheLimits()
    {
        Assert.Equal(11, StarterCatalog.CustomFields.Count);
        Assert.Equal(11, StarterCatalog.CustomFields.Select(x => x.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(StarterCatalog.CustomFields, x => Assert.InRange(x.Name.Length, 1, 150));
        Assert.All(StarterCatalog.CustomFields, x => Assert.InRange(x.GhostText.Length, 1, 200));
        Assert.Equal("Medical license number", Assert.Single(StarterCatalog.CustomFields, x => x.IsRequired).Name);
        Assert.Equal(["DEA registration", "Malpractice history", "Desired compensation"], StarterCatalog.CustomFields.Where(x => x.IsConfidential).Select(x => x.Name));
    }

    [Fact]
    public void MedicalPipelines_AreSixWithUniqueKeysNamesAndTheFirstThreePreselected()
    {
        var medical = PipelineTemplateCatalog.All.Where(x => x.Sector == PipelineTemplateCatalog.Medical).ToList();

        Assert.Equal(MedicalKeys, medical.Select(x => x.Key));
        Assert.Equal(PipelineTemplateCatalog.All.Count, PipelineTemplateCatalog.All.Select(x => x.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(MedicalKeys.Take(3), medical.Where(x => x.Preselected).Select(x => x.Key));
        Assert.All(PipelineTemplateCatalog.All.Where(x => x.Sector != PipelineTemplateCatalog.Medical), x =>
        {
            Assert.Equal(PipelineTemplateCatalog.SectorGeneral, x.Sector);
            Assert.False(x.Preselected);
        });
    }

    [Fact]
    public void MedicalPipelines_EndWithHiredRejectedAndWithdrawnAndHaveTargetDaysOnActiveStages()
    {
        foreach (var key in MedicalKeys)
        {
            var template = PipelineTemplateCatalog.Find(key)!;
            var stages = template.Stages;

            Assert.Equal([StageKindConstants.Hired, StageKindConstants.Rejected, StageKindConstants.Withdrawn], stages.TakeLast(3).Select(x => x.Kind));
            Assert.Equal(stages.Count, stages.Select(x => x.Name).Distinct().Count());
            Assert.Equal(StageMilestoneConstants.Hired, stages[^3].Milestone);
            Assert.Equal(StageMilestoneConstants.Archived, stages[^2].Milestone);
            Assert.Equal(StageMilestoneConstants.Archived, stages[^1].Milestone);
            Assert.Equal("Withdrawn", stages[^1].Name);
            Assert.All(stages.Where(x => x.Kind == StageKindConstants.Active), x => Assert.InRange(x.TargetDays ?? 0, 2, 10));
            Assert.All(stages.Where(x => x.Kind != StageKindConstants.Active), x => Assert.Null(x.TargetDays));
            Assert.Equal(StageMilestoneConstants.Applied, stages[0].Milestone);
            Assert.Contains(stages, x => x.Milestone == StageMilestoneConstants.Offer);
        }
    }

    [Fact]
    public void MedicalPipelines_UseTheAgreedStageNames()
    {
        Assert.Equal(
            ["Applied", "Recruiter screen", "Credential check", "Submitted to client", "Interview", "Site visit", "Reference check", "Offer", "Hired", "Rejected", "Withdrawn"],
            PipelineTemplateCatalog.Find(PipelineTemplateCatalog.MedicalPhysician)!.Stages.Select(x => x.Name));
        Assert.Equal(
            ["Applied", "Availability and rate match", "Credentialing and privileging", "Submitted to client", "Client presentation", "Assignment offer", "Placed", "Rejected", "Withdrawn"],
            PipelineTemplateCatalog.Find(PipelineTemplateCatalog.MedicalLocum)!.Stages.Select(x => x.Name));
        Assert.Equal(
            ["Applied", "Screen", "Submitted to client", "Interview", "Offer", "Hired", "Rejected", "Withdrawn"],
            PipelineTemplateCatalog.Find(PipelineTemplateCatalog.MedicalOffice)!.Stages.Select(x => x.Name));
    }
}
