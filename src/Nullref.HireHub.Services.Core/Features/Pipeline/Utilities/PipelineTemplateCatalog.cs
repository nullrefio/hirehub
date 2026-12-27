using Nullref.HireHub.Services.Core.Features.Pipeline.Models;

namespace Nullref.HireHub.Services.Core.Features.Pipeline.Utilities;

/// <summary>
/// The starter pipelines of the first-run setup wizard (NEW-FEATURES-PLAN.md Chunk 48). Static: adding a template is a
/// code change. Every template ends with a Hired stage and a Rejected stage, like the seeded default pipeline, because
/// rejecting a candidate means moving them to a stage of kind Rejected (TicketService.MoveStage): a pipeline without one
/// cannot reject anybody. Kind and Milestone are what the product branches on, never the name (Kind: Active / Hired /
/// Rejected; Milestone maps the stage onto the canonical funnel, so "Trial shift" is an Assessment and "Onsite / panel"
/// an Onsite). IsSelectionProcedure marks the stages where candidates are filtered out. The six "medical-*" templates
/// (sector "medical", TargetDays on the active stages) are the pipelines of the starter wizard (StarterSetupService); the
/// original four have sector "general". Chunk 58a: the healthcare template and the six medical ones carry a "Submitted to client" stage (ClientSubmitted milestone, two-day target) before the interview, where the candidate is sent to the client contact. A template may end with a Withdrawn stage after Hired and Rejected.
/// </summary>
public static class PipelineTemplateCatalog
{
    public const string General = "general";
    public const string Healthcare = "healthcare";
    public const string Hourly = "hourly";
    public const string Engineering = "engineering";

    public const string Medical = "medical";
    public const string SectorGeneral = "general";

    public const string MedicalPhysician = "medical-physician";
    public const string MedicalLocum = "medical-locum";
    public const string MedicalNursing = "medical-nursing";
    public const string MedicalBehavioral = "medical-behavioral";
    public const string MedicalAllied = "medical-allied";
    public const string MedicalOffice = "medical-office";

    private static PipelineTemplateStageModel Active(string name, StageMilestoneConstants milestone, bool selection, int? targetDays = null) =>
        new() { Name = name, Kind = StageKindConstants.Active, Milestone = milestone, IsSelectionProcedure = selection, TargetDays = targetDays };

    private static PipelineTemplateStageModel Hired(string name = "Hired") =>
        new() { Name = name, Kind = StageKindConstants.Hired, Milestone = StageMilestoneConstants.Hired, IsSelectionProcedure = false };

    private static PipelineTemplateStageModel Rejected() =>
        new() { Name = "Rejected", Kind = StageKindConstants.Rejected, Milestone = StageMilestoneConstants.Archived, IsSelectionProcedure = false };

    /// <summary>Chunk 58a: the stage where the candidate has been sent to the client (Milestone ClientSubmitted, two-day target). A forward move into it records a submittal.</summary>
    private static PipelineTemplateStageModel SubmittedToClient() => Active("Submitted to client", StageMilestoneConstants.ClientSubmitted, true, 2);

    /// <summary>The closed stage for candidates who leave the process themselves (Kind Withdrawn, Milestone Archived).</summary>
    private static PipelineTemplateStageModel Withdrawn() =>
        new() { Name = "Withdrawn", Kind = StageKindConstants.Withdrawn, Milestone = StageMilestoneConstants.Archived, IsSelectionProcedure = false };

    private static readonly IReadOnlyList<PipelineTemplateModel> Templates =
    [
        new()
        {
            Key = General,
            Name = "General",
            Description = "A straightforward process for most roles.",
            Stages =
            [
                Active("Applied", StageMilestoneConstants.Applied, false),
                Active("Screen", StageMilestoneConstants.Screen, true),
                Active("Interview", StageMilestoneConstants.Interview, true),
                Active("Final interview", StageMilestoneConstants.Onsite, true),
                Active("Offer", StageMilestoneConstants.Offer, true),
                Hired(),
                Rejected(),
            ],
        },
        new()
        {
            Key = Healthcare,
            Name = "Healthcare / clinical",
            Description = "Adds a credential check and a reference check, which clinical hiring expects.",
            Stages =
            [
                Active("Applied", StageMilestoneConstants.Applied, false),
                Active("Screen", StageMilestoneConstants.Screen, true),
                Active("Credential check", StageMilestoneConstants.Assessment, true),
                SubmittedToClient(),
                Active("Interview", StageMilestoneConstants.Interview, true),
                Active("Reference check", StageMilestoneConstants.Assessment, true),
                Active("Offer", StageMilestoneConstants.Offer, true),
                Hired(),
                Rejected(),
            ],
        },
        new()
        {
            Key = Hourly,
            Name = "Hourly / local business",
            Description = "Quick and in person: a phone call, a meeting and a paid trial shift.",
            Stages =
            [
                Active("Applied", StageMilestoneConstants.Applied, false),
                Active("Phone screen", StageMilestoneConstants.Screen, true),
                Active("Meet in person", StageMilestoneConstants.Interview, true),
                Active("Trial shift", StageMilestoneConstants.Assessment, true),
                Active("Offer", StageMilestoneConstants.Offer, true),
                Hired(),
                Rejected(),
            ],
        },
        new()
        {
            Key = Engineering,
            Name = "Engineering",
            Description = "A recruiter screen, a technical interview and an onsite or panel round.",
            Stages =
            [
                Active("Applied", StageMilestoneConstants.Applied, false),
                Active("Recruiter screen", StageMilestoneConstants.Screen, true),
                Active("Technical interview", StageMilestoneConstants.Interview, true),
                Active("Onsite / panel", StageMilestoneConstants.Onsite, true),
                Active("Offer", StageMilestoneConstants.Offer, true),
                Hired(),
                Rejected(),
            ],
        },
        new()
        {
            Key = MedicalPhysician,
            Name = "Physicians and advanced practice",
            Description = "MD, DO, NP, PA and CRNA hiring: credential check, site visit and references before an offer.",
            Sector = Medical,
            Preselected = true,
            Stages =
            [
                Active("Applied", StageMilestoneConstants.Applied, false, 2),
                Active("Recruiter screen", StageMilestoneConstants.Screen, true, 3),
                Active("Credential check", StageMilestoneConstants.Assessment, true, 7),
                SubmittedToClient(),
                Active("Interview", StageMilestoneConstants.Interview, true, 7),
                Active("Site visit", StageMilestoneConstants.Onsite, true, 10),
                Active("Reference check", StageMilestoneConstants.Assessment, true, 5),
                Active("Offer", StageMilestoneConstants.Offer, true, 5),
                Hired(),
                Rejected(),
                Withdrawn(),
            ],
        },
        new()
        {
            Key = MedicalLocum,
            Name = "Locum tenens and per-diem",
            Description = "Short-term assignments: match availability and rate, credential and privilege, then present to the client.",
            Sector = Medical,
            Preselected = true,
            Stages =
            [
                Active("Applied", StageMilestoneConstants.Applied, false, 2),
                Active("Availability and rate match", StageMilestoneConstants.Screen, true, 2),
                Active("Credentialing and privileging", StageMilestoneConstants.Assessment, true, 10),
                SubmittedToClient(),
                Active("Client presentation", StageMilestoneConstants.Interview, true, 3),
                Active("Assignment offer", StageMilestoneConstants.Offer, true, 3),
                Hired("Placed"),
                Rejected(),
                Withdrawn(),
            ],
        },
        new()
        {
            Key = MedicalNursing,
            Name = "Nursing",
            Description = "RN, LPN and CNA hiring, including travel nurses: license and certification check, clinical interview and skills.",
            Sector = Medical,
            Preselected = true,
            Stages =
            [
                Active("Applied", StageMilestoneConstants.Applied, false, 2),
                Active("Recruiter screen", StageMilestoneConstants.Screen, true, 3),
                Active("License and certification check", StageMilestoneConstants.Assessment, true, 5),
                SubmittedToClient(),
                Active("Clinical interview", StageMilestoneConstants.Interview, true, 5),
                Active("Skills and references", StageMilestoneConstants.Assessment, true, 5),
                Active("Offer", StageMilestoneConstants.Offer, true, 4),
                Hired(),
                Rejected(),
                Withdrawn(),
            ],
        },
        new()
        {
            Key = MedicalBehavioral,
            Name = "Behavioral health and therapy",
            Description = "Counselors, social workers and therapists: license verification, clinical interview and a team meet.",
            Sector = Medical,
            Stages =
            [
                Active("Applied", StageMilestoneConstants.Applied, false, 2),
                Active("Recruiter screen", StageMilestoneConstants.Screen, true, 3),
                Active("License verification", StageMilestoneConstants.Assessment, true, 5),
                SubmittedToClient(),
                Active("Clinical interview", StageMilestoneConstants.Interview, true, 7),
                Active("Team meet", StageMilestoneConstants.Onsite, true, 7),
                Active("Reference check", StageMilestoneConstants.Assessment, true, 5),
                Active("Offer", StageMilestoneConstants.Offer, true, 5),
                Hired(),
                Rejected(),
                Withdrawn(),
            ],
        },
        new()
        {
            Key = MedicalAllied,
            Name = "Allied health and technicians",
            Description = "PT, OT, SLP, imaging, lab and pharmacy roles: credential check, interview and a skills demonstration.",
            Sector = Medical,
            Stages =
            [
                Active("Applied", StageMilestoneConstants.Applied, false, 2),
                Active("Screen", StageMilestoneConstants.Screen, true, 3),
                Active("Credential check", StageMilestoneConstants.Assessment, true, 5),
                SubmittedToClient(),
                Active("Interview", StageMilestoneConstants.Interview, true, 7),
                Active("Skills demonstration", StageMilestoneConstants.Onsite, true, 7),
                Active("Offer", StageMilestoneConstants.Offer, true, 5),
                Hired(),
                Rejected(),
                Withdrawn(),
            ],
        },
        new()
        {
            Key = MedicalOffice,
            Name = "Office and support staff",
            Description = "Front desk, billing and administrative roles: a quick screen and interview.",
            Sector = Medical,
            Stages =
            [
                Active("Applied", StageMilestoneConstants.Applied, false, 2),
                Active("Screen", StageMilestoneConstants.Screen, true, 3),
                SubmittedToClient(),
                Active("Interview", StageMilestoneConstants.Interview, true, 7),
                Active("Offer", StageMilestoneConstants.Offer, true, 4),
                Hired(),
                Rejected(),
                Withdrawn(),
            ],
        },
    ];

    public static IReadOnlyList<PipelineTemplateModel> All => Templates;

    public static PipelineTemplateModel? Find(string? key) =>
        Templates.FirstOrDefault(x => string.Equals(x.Key, key?.Trim(), StringComparison.OrdinalIgnoreCase));
}
