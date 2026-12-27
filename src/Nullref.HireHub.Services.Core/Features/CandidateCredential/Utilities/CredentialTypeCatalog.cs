using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;

/// <summary>The medical defaults of the credential wallet (MOBILE-APP-PLAN.md section 6.3): static data, installed by ICredentialTypeService.EnsureDefaults (at tenant provisioning, by the
/// starter wizard's "credentials" step, and lazily the first time an older tenant lists its types). Every type gets the default reminder schedule 60/30/14/7/0.</summary>
public static class CredentialTypeCatalog
{
    public static readonly IReadOnlyList<int> DefaultReminderDays = [60, 30, 14, 7, 0];

    /// <summary>Chunk 70: the default whose role is competency (Joint Commission "evidence of current competency"; renewed annually, so it requires an expiry date).</summary>
    public const string CompetencyName = "Skills checklist / competency";

    /// <summary>Chunk 70: the default whose role is a background check (the result the agency ran, not the candidate's consent form).</summary>
    public const string BackgroundCheckName = "Background check";

    /// <summary>The role a default carries (Chunk 70), by name; null for every other name.</summary>
    public static CredentialTypeRoleConstants? RoleOf(string name)
        => string.Equals(name, CompetencyName, StringComparison.OrdinalIgnoreCase) ? CredentialTypeRoleConstants.Competency
            : string.Equals(name, BackgroundCheckName, StringComparison.OrdinalIgnoreCase) ? CredentialTypeRoleConstants.BackgroundCheck
            : null;

    /// <summary>The default catalog, in picker order.</summary>
    public static IReadOnlyList<SaveCredentialTypeModel> Defaults { get; } =
    [
        Type("State licence (RN, LPN, APRN, MD, DO, PA, PT, OT, SLP)", "Your professional licence in the state you work in.", CredentialCategoryConstants.License, true, true, true),
        Type("Compact (NLC) licence", "A multistate nurse licensure compact licence.", CredentialCategoryConstants.License, true, true, true),
        Type(PhysicalTherapyCompact.CredentialTypeName, "A privilege to practise physical therapy in a remote state under the PT Compact. Enter the state the privilege is for as the issuing state.", CredentialCategoryConstants.License, true, true, true),
        Type(OccupationalTherapyCompact.CredentialTypeName, "A privilege to practise occupational therapy in a remote state under the OT Compact. Enter the state the privilege is for as the issuing state.", CredentialCategoryConstants.License, true, true, true),
        Type(AudiologySpeechLanguageCompact.CredentialTypeName, "A privilege to practise audiology or speech-language pathology in a remote state under the ASLP-IC. Enter the state the privilege is for as the issuing state.", CredentialCategoryConstants.License, true, true, true),
        Type(CounselingCompact.CredentialTypeName, "A privilege to practise counseling in a remote state under the Counseling Compact. Enter the state the privilege is for as the issuing state.", CredentialCategoryConstants.License, true, true, true),
        Type("DEA registration", "Federal registration to prescribe controlled substances.", CredentialCategoryConstants.License, true, true, false),
        Type("Controlled substance (CDS) registration", "State controlled substance registration.", CredentialCategoryConstants.License, true, true, true),
        Type("Board certification", "Specialty board certification.", CredentialCategoryConstants.Certification, true, false, false),
        Type("BLS", "Basic Life Support card.", CredentialCategoryConstants.Certification, true, false, false),
        Type("ACLS", "Advanced Cardiac Life Support card.", CredentialCategoryConstants.Certification, true, false, false),
        Type("PALS", "Pediatric Advanced Life Support card.", CredentialCategoryConstants.Certification, true, false, false),
        Type("NRP", "Neonatal Resuscitation Program card.", CredentialCategoryConstants.Certification, true, false, false),
        Type("TNCC", "Trauma Nursing Core Course card.", CredentialCategoryConstants.Certification, true, false, false),
        Type("TB test (PPD or QuantiFERON)", "Tuberculosis screening result.", CredentialCategoryConstants.Health, true, false, false),
        Type("MMR immunisation", "Measles, mumps and rubella record or titer.", CredentialCategoryConstants.Health, false, false, false),
        Type("Hepatitis B immunisation", "Hepatitis B series record or titer.", CredentialCategoryConstants.Health, false, false, false),
        Type("Varicella immunisation", "Varicella (chickenpox) record or titer.", CredentialCategoryConstants.Health, false, false, false),
        Type("Tdap immunisation", "Tetanus, diphtheria and pertussis booster.", CredentialCategoryConstants.Health, false, false, false),
        Type("Influenza (flu) vaccination", "This season's flu shot.", CredentialCategoryConstants.Health, true, false, false),
        Type("COVID-19 vaccination", "Vaccination record.", CredentialCategoryConstants.Health, false, false, false),
        Type("Fit test (N95)", "Respirator fit test result.", CredentialCategoryConstants.Health, true, false, false),
        Type("Driver's licence", "A government photo ID.", CredentialCategoryConstants.Identity, true, true, true),
        Type(CompetencyName, "A skills checklist or competency assessment for your discipline, renewed every year.", CredentialCategoryConstants.Certification, true, false, false),
        Type(BackgroundCheckName, "The result of the pre-employment background check the agency ran.", CredentialCategoryConstants.Other, false, false, false),
        Type("Other", "Any other document your recruiter asked for.", CredentialCategoryConstants.Other, false, false, false),
    ];

    /// <summary>The entities for <paramref name="existingNames"/>-missing defaults, in picker order starting at <paramref name="firstSortOrder"/>. A default that carries a role (Chunk 70) is also skipped when
    /// <paramref name="existingRoles"/> already holds that role: a tenant that renamed or replaced the default keeps one type per role instead of getting a second.</summary>
    public static List<TenantEntity.CredentialType> Missing(ISet<string> existingNames, int firstSortOrder, ISet<CredentialTypeRoleConstants>? existingRoles = null)
    {
        var rows = new List<TenantEntity.CredentialType>();
        var order = firstSortOrder;
        foreach (var model in Defaults)
        {
            order++;
            var role = RoleOf(model.Name);
            if (existingNames.Contains(model.Name) || (role != null && existingRoles != null && existingRoles.Contains(role.Value)))
                continue;

            rows.Add(new TenantEntity.CredentialType
            {
                Name = model.Name,
                Description = model.Description,
                Category = model.Category,
                RequiresExpiry = model.RequiresExpiry,
                RequiresNumber = model.RequiresNumber,
                RequiresIssuingState = model.RequiresIssuingState,
                ReminderDays = [.. model.ReminderDays],
                SortOrder = order,
                IsActive = true,
                Role = role,
            });
        }

        return rows;
    }

    private static SaveCredentialTypeModel Type(string name, string description, CredentialCategoryConstants category, bool expiry, bool number, bool state) => new()
    {
        Name = name,
        Description = description,
        Category = category,
        RequiresExpiry = expiry,
        RequiresNumber = number,
        RequiresIssuingState = state,
        ReminderDays = [.. DefaultReminderDays],
        IsActive = true,
    };
}
