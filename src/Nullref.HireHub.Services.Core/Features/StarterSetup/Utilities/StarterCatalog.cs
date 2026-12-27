using Nullref.HireHub.Services.Core.Features.StarterSetup.Models;

namespace Nullref.HireHub.Services.Core.Features.StarterSetup.Utilities;

/// <summary>An e-mail template of the starter wizard. Tokens only from <c>EmailTemplateTokens.Allowed</c>.</summary>
public record StarterEmailTemplate(string Key, string Name, string Subject, string Body);

/// <summary>An outcome reason (Rejected or Withdrawn) with the key of its default e-mail template, when it has one.</summary>
public record StarterOutcomeReason(string Name, StageKindConstants StageKind, string? EmailTemplateKey);

/// <summary>An offer letter of the starter wizard. Tokens only from <c>OfferLetterTokens.Allowed</c>.</summary>
public record StarterOfferLetter(string Name, string Subject, string Body);

/// <summary>A ticket-level custom field of the starter wizard.</summary>
public record StarterCustomField(string Name, CustomFieldTypeConstants Type, bool IsRequired, bool IsConfidential, string GhostText);

/// <summary>
/// Everything the starter wizard for new (medical staffing) tenants can install, as static data: policy switches, optional
/// roles, groups of default content, e-mail templates, outcome and offer-decline reasons, offer letters and clinical
/// credential custom fields. The pipelines are <see cref="Pipeline.Utilities.PipelineTemplateCatalog"/> templates with
/// sector "medical". No mock data: nothing here is a job, candidate, application or user.
/// </summary>
public static class StarterCatalog
{
    public const string PoliciesStep = "policies";
    public const string RolesStep = "roles";
    public const string EmailsStep = "emails";
    public const string ReasonsStep = "reasons";
    public const string OffersStep = "offers";
    public const string FieldsStep = "fields";
    public const string CredentialsStep = "credentials";
    public const string PipelinesStep = "pipelines";
    public const string AutomationsStep = "automations";
    public const string ViewsStep = "views";

    /// <summary>The steps in the order the wizard calls them: reasons need the e-mail templates, automations need the
    /// "Application received" template and the views need the created stages.</summary>
    public static readonly IReadOnlyList<string> Steps =
    [
        PoliciesStep, RolesStep, EmailsStep, ReasonsStep, OffersStep, FieldsStep, CredentialsStep, PipelinesStep, AutomationsStep, ViewsStep,
    ];

    // Group keys equal the step that installs them. "reasons" is required and always runs.
    public const string ReceivedTemplateName = "Application received";
    private const string RejectEarly = "reject-early";
    private const string RejectLate = "reject-late";
    private const string PositionFilled = "position-filled";

    public static readonly IReadOnlyList<StarterPolicyOptionModel> Policies =
    [
        Policy("requireCompensationRangeForPosting", "Require a pay range to post a job", "Pay transparency: a job cannot be posted without a compensation range.", true),
        Policy("guaranteedOutcomeNotificationEnabled", "Tell every applicant the outcome", "Lists rejected or withdrawn applicants who were never e-mailed, so every applicant hears back.", true),
        Policy("showOutcomeReasonToCandidates", "Show the outcome reason to candidates", "Off keeps the reason for a rejection internal.", false),
        Policy("slaAlertingEnabled", "Alert on stalled applicants", "A nightly digest of candidates who have been in a stage longer than its target days.", true),
        Policy("automationsEnabled", "Run automations", "Needed for the default automations below to do anything.", true),
        Policy("feedbackRemindersEnabled", "Remind interviewers about feedback", "E-mails an interviewer 24 hours after an interview if their scorecard is still missing.", true),
        Policy("requireOpeningsForJobs", "Require approved openings for jobs", "A heavier approval process: a job can only open against an approved opening. Easy to switch on later.", false),
        Policy("requireOpeningsForHires", "Require an opening for every hire", "A hire must fill an approved opening. Easy to switch on later.", false),
        Policy("retentionPurgeEnabled", "Purge records after their retention period", "Permanently deletes old candidate records. Destructive, so off until the owner decides.", false),
        Policy("identityVerificationEnabled", "Identity verification", "No verification provider is connected yet, so this stays off.", false),
    ];

    public static readonly IReadOnlyList<StarterRoleOptionModel> Roles =
    [
        Role("recruiting-lead", "Recruiting Lead", "Runs the desk: everything a recruiter does, plus confidential jobs and fields, scorecards, pay, offers, reasons and analytics.", true,
            PermissionConstants.ViewCandidates, PermissionConstants.EditCandidates, PermissionConstants.ViewKanbanBoard, PermissionConstants.MoveTicketStage,
            PermissionConstants.AssignTickets, PermissionConstants.ManageJobs, PermissionConstants.ViewConfidentialJobs, PermissionConstants.ViewConfidentialFields,
            PermissionConstants.ViewScorecards, PermissionConstants.ViewCompensation, PermissionConstants.ExtendOffer, PermissionConstants.ManageOutcomeReasons,
            PermissionConstants.ViewAnalytics, PermissionConstants.ManageClients),
        Role("credentialing-specialist", "Credentialing Specialist", "Verifies licenses and documents and can see confidential credential fields.", true,
            PermissionConstants.ViewCandidates, PermissionConstants.EditCandidates, PermissionConstants.ViewKanbanBoard, PermissionConstants.MoveTicketStage,
            PermissionConstants.ViewConfidentialFields),
        Role("hiring-manager", "Hiring Manager (Medical Director)", "Reviews candidates, submits scorecards and approves openings.", true,
            PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard, PermissionConstants.MoveTicketStage, PermissionConstants.ViewScorecards,
            PermissionConstants.SubmitScorecard, PermissionConstants.ApproveOpenings, PermissionConstants.ViewCompensation, PermissionConstants.ViewAnalytics),
        Role("offer-coordinator", "Offer Coordinator", "Prepares and extends offers.", true,
            PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard, PermissionConstants.ViewCompensation, PermissionConstants.ExtendOffer),
        Role("offer-approver", "Offer Approver", "Approves or rejects offers. Kept separate from Offer Coordinator so separation of duties works.", true,
            PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard, PermissionConstants.ViewScorecards, PermissionConstants.ViewCompensation,
            PermissionConstants.ApproveOffer),
        Role("executive", "Executive (read-only)", "Sees the board, pay and analytics but changes nothing.", true,
            PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard, PermissionConstants.ViewAnalytics, PermissionConstants.ViewCompensation),
        Role("coordinator-scheduler", "Coordinator / Scheduler", "Keeps candidates moving and assigned.", false,
            PermissionConstants.ViewCandidates, PermissionConstants.EditCandidates, PermissionConstants.ViewKanbanBoard, PermissionConstants.MoveTicketStage,
            PermissionConstants.AssignTickets),
        Role("clinical-interviewer", "Clinical Interviewer", "Sees candidates and submits interview scorecards.", false,
            PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard, PermissionConstants.SubmitScorecard),
        Role("compliance-officer", "Compliance Officer", "Audit log, demographic aggregates, retention and application integrity.", false,
            PermissionConstants.ViewCandidates, PermissionConstants.ViewAuditLog, PermissionConstants.ViewDemographicAggregates,
            PermissionConstants.ManageRecordRetention, PermissionConstants.ManageApplicationIntegrity, PermissionConstants.ViewAnalytics),
    ];

    public static readonly IReadOnlyList<StarterGroupOptionModel> Groups =
    [
        Group(ReasonsStep, "Outcome and offer-decline reasons", "Why a candidate was rejected, withdrew or declined an offer. Required: moving a candidate to Rejected needs a reason.", true),
        Group(EmailsStep, "E-mail templates", "Eleven candidate e-mails: application received, screen and interview invitations, credentialing request, rejections and more.", false),
        Group(OffersStep, "Offer letter templates", "Physician employment, advanced practice, nursing and locum assignment letters.", false),
        Group(FieldsStep, "Clinical credential fields", "License, NPI, DEA, specialty, malpractice history, start date and other fields recruiters ask for.", false),
        Group(CredentialsStep, "Candidate document types", "The documents candidates keep in the HireHub app's wallet: state and compact licences, PT / OT / ASLP-IC / Counseling compact privileges, DEA, BLS/ACLS/PALS, TB test, immunisations, a skills checklist, a background check and more, with expiry reminders.", false),
        Group(AutomationsStep, "Automations", "Send the received e-mail, nudge applications waiting 14+ days and tag new candidates as Inbound.", false),
        Group(ViewsStep, "Board saved views", "Needs credentialing, Offers in flight and Unassigned applications.", false),
    ];

    public static StarterOptionsModel Options() => new()
    {
        Policies = Policies.ToList(),
        Roles = Roles.ToList(),
        Groups = Groups.ToList(),
    };

    public static readonly IReadOnlyList<StarterEmailTemplate> EmailTemplates =
    [
        new("received", ReceivedTemplateName, "We received your application for {{job.title}}",
            "Hi {{candidate.first_name}},\n\nThank you for applying for the {{job.title}} opportunity with {{company.name}}. We have your application and a recruiter is reviewing it now. "
            + "You can expect to hear from us within a few business days. In the meantime, feel free to reply to this message if anything about your availability or licensure changes.\n\n"
            + "Warm regards,\nThe {{company.name}} recruiting team"),
        new("screen-invite", "Recruiter screen invitation", "Let's talk about the {{job.title}} role",
            "Hi {{candidate.first_name}},\n\nThanks for your interest in the {{job.title}} position at {{company.name}}. We would like to set up a short call to hear about your experience, "
            + "your preferred schedule and what you are looking for next. Please reply with a few times that suit you over the coming days.\n\n"
            + "Best,\nThe {{company.name}} recruiting team"),
        new("credentials-request", "Credentialing documents request", "Documents we need for {{job.title}}",
            "Hi {{candidate.first_name}},\n\nTo keep your application for {{job.title}} moving, we need a few documents for credentialing: your current license, board certification, "
            + "CV, and any required certifications. Please reply with copies at your earliest convenience. "
            + "Credentialing can take time, so the sooner we have them the sooner we can move ahead.\n\nThank you,\n{{company.name}} recruiting"),
        new("submitted-to-client", "Submitted to client", "Your profile has been submitted for {{job.title}}",
            "Hi {{candidate.first_name}},\n\nGood news: we have submitted your profile to our client for the {{job.title}} opportunity. "
            + "We will let you know as soon as we hear back, and we will help you prepare if they ask to speak with you. Thank you for your patience.\n\n"
            + "Best,\n{{company.name}} recruiting"),
        new("interview-invite", "Interview invitation", "Interview for {{job.title}} at {{company.name}}",
            "Hi {{candidate.first_name}},\n\nWe enjoyed our conversation and would like to arrange an interview for the {{job.title}} role. "
            + "Someone from our team will send you a scheduling link shortly. If you have any questions before then, just reply to this message.\n\n"
            + "Best,\nThe {{company.name}} recruiting team"),
        new("reference-request", "Reference request", "Reference check for {{job.title}}",
            "Hi {{candidate.first_name}},\n\nYou are moving along nicely for the {{job.title}} role. The next step is a reference check. "
            + "Please send us the names and contact details of two or three clinical references who have worked with you recently, "
            + "and let them know we will be in touch.\n\nThank you,\n{{company.name}} recruiting"),
        new(RejectEarly, "Rejection - early", "Your application for {{job.title}}",
            "Hi {{candidate.first_name}},\n\nThank you for your interest in {{company.name}} and for the time you put into applying for {{job.title}}. "
            + "After careful review we will not be moving forward with your application for this role. "
            + "We will keep your details on file and reach out if a better match comes up.\n\nKind regards,\nThe {{company.name}} recruiting team"),
        new(RejectLate, "Rejection - after interviews", "Update on the {{job.title}} role",
            "Hi {{candidate.first_name}},\n\nThank you for the time you spent interviewing with us for {{job.title}}. It was a close decision, "
            + "but we have decided to move forward with another candidate. We genuinely enjoyed getting to know you "
            + "and would be glad to stay in touch about future opportunities.\n\nWarmly,\n{{company.name}} recruiting"),
        new(PositionFilled, "Position filled", "The {{job.title}} role at {{company.name}}",
            "Hi {{candidate.first_name}},\n\nWe wanted to let you know that the {{job.title}} position has now been filled, so we will not be progressing further applications for it. "
            + "Thank you for your interest in {{company.name}}. We will keep you in mind for similar openings.\n\nBest wishes,\n{{company.name}} recruiting"),
        new("welcome", "Welcome aboard", "Welcome to {{company.name}}, {{candidate.first_name}}!",
            "Hi {{candidate.first_name}},\n\nWelcome aboard! We are delighted that you have accepted the {{job.title}} position. "
            + "Our onboarding team will be in touch shortly with next steps, including any remaining credentialing paperwork and your start-date details.\n\n"
            + "Everyone at {{company.name}} is glad to have you."),
        new("nudge", "Still interested?", "Are you still interested in {{job.title}}?",
            "Hi {{candidate.first_name}},\n\nWe have not heard from you in a little while and wanted to check in about the {{job.title}} opportunity. "
            + "If you are still interested, reply to this message and we will pick things up right where we left off. "
            + "If your plans have changed, no problem at all, just let us know.\n\nBest,\n{{company.name}} recruiting"),
    ];

    public static readonly IReadOnlyList<StarterOutcomeReason> OutcomeReasons =
    [
        new("License not active in required state", StageKindConstants.Rejected, RejectEarly),
        new("Board certification missing", StageKindConstants.Rejected, RejectEarly),
        new("Credentialing not passed", StageKindConstants.Rejected, RejectEarly),
        new("Malpractice history", StageKindConstants.Rejected, RejectEarly),
        new("Did not meet interview bar", StageKindConstants.Rejected, RejectLate),
        new("Moved forward with another candidate", StageKindConstants.Rejected, RejectLate),
        new("Position filled", StageKindConstants.Rejected, PositionFilled),
        new("Accepted another position", StageKindConstants.Withdrawn, null),
        new("Call schedule", StageKindConstants.Withdrawn, null),
        new("Relocation", StageKindConstants.Withdrawn, null),
        new("Compensation", StageKindConstants.Withdrawn, null),
        new("Stopped responding", StageKindConstants.Withdrawn, null),
    ];

    public static readonly IReadOnlyList<string> OfferDeclineReasons =
    [
        "Call schedule",
        "Compensation",
        "Sign-on or loan repayment",
        "Location",
        "Partnership track",
    ];

    public static readonly IReadOnlyList<StarterOfferLetter> OfferLetters =
    [
        new("Physician employment offer", "Your employment offer from {{company.name}}",
            "Dear Dr. {{candidate.last_name}},\n\nOn behalf of {{company.name}}, we are pleased to offer you the position of {{job.title}}.\n\n"
            + "Compensation: {{offer.compensation}}\nStart date: {{offer.start_date}}\n\n"
            + "This offer is contingent on completion of credentialing, license verification and our standard background checks. Please sign below to accept.\n\nSincerely,\n{{company.name}}"),
        new("Advanced practice offer", "Your offer to join {{company.name}}",
            "Dear {{candidate.first_name}} {{candidate.last_name}},\n\nWe are delighted to offer you the advanced practice position of {{job.title}} at {{company.name}}.\n\n"
            + "Compensation: {{offer.compensation}}\nStart date: {{offer.start_date}}\n\n"
            + "This offer is contingent on active licensure, required collaborating or supervising arrangements, credentialing and background checks. Please sign below to accept.\n\nSincerely,\n{{company.name}}"),
        new("Nursing offer", "Your nursing offer from {{company.name}}",
            "Dear {{candidate.first_name}} {{candidate.last_name}},\n\nWe are happy to offer you the position of {{job.title}} with {{company.name}}.\n\n"
            + "Compensation: {{offer.compensation}}\nStart date: {{offer.start_date}}\n\n"
            + "This offer is contingent on a valid license, current certifications, health clearances and background checks. Please sign below to accept.\n\nSincerely,\n{{company.name}}"),
        new("Locum assignment offer", "Your assignment with {{company.name}}",
            "Dear {{candidate.first_name}} {{candidate.last_name}},\n\nWe are pleased to offer you the locum assignment of {{job.title}} through {{company.name}}.\n\n"
            + "Compensation: {{offer.compensation}}\nAssignment start date: {{offer.start_date}}\n\n"
            + "This assignment is contingent on facility credentialing and privileging, license verification and background checks. Please sign below to accept.\n\nSincerely,\n{{company.name}}"),
    ];

    public static readonly IReadOnlyList<StarterCustomField> CustomFields =
    [
        new("Medical license number", CustomFieldTypeConstants.Text, true, false, "License ID as printed on your license"),
        new("License state(s)", CustomFieldTypeConstants.Text, false, false, "e.g. TX, FL, NY"),
        new("Specialty / board certification", CustomFieldTypeConstants.Text, false, false, "e.g. Internal medicine, ABIM"),
        new("NPI number", CustomFieldTypeConstants.Text, false, false, "10-digit NPI"),
        new("DEA registration", CustomFieldTypeConstants.Text, false, true, "Registration number, if you have one"),
        new("Malpractice history", CustomFieldTypeConstants.Multiline, false, true, "Any claims or actions, or 'None'"),
        new("Years in practice", CustomFieldTypeConstants.Numeric, false, false, "e.g. 8"),
        new("Earliest start date", CustomFieldTypeConstants.Date, false, false, "When you could begin"),
        new("Schedule preference", CustomFieldTypeConstants.Text, false, false, "e.g. Days, nights, 4x10"),
        new("Willing to relocate", CustomFieldTypeConstants.Text, false, false, "Yes, No or Open to discuss"),
        new("Desired compensation", CustomFieldTypeConstants.Numeric, false, true, "Annual amount, e.g. 250000"),
    ];

    /// <summary>The names of the three default automations (the service creates them by name).</summary>
    public const string ReceivedAutomationName = "Send Application received automatically";
    public const string NudgeAutomationName = "Nudge on applications waiting 14+ days";
    public const string InboundAutomationName = "Tag new candidates as Inbound";
    public const string NudgeNote = "Automated reminder: this application has been in the same stage for 14+ days.";
    public const string InboundTag = "Inbound";

    public const string NeedsCredentialingViewName = "Needs credentialing";
    public const string OffersInFlightViewName = "Offers in flight";
    public const string UnassignedViewName = "Unassigned applications";

    public static StarterEmailTemplate? FindEmailTemplate(string? key) =>
        EmailTemplates.FirstOrDefault(x => string.Equals(x.Key, key, StringComparison.OrdinalIgnoreCase));

    private static StarterPolicyOptionModel Policy(string key, string label, string description, bool defaultOn) =>
        new() { Key = key, Label = label, Description = description, DefaultOn = defaultOn };

    private static StarterRoleOptionModel Role(string key, string name, string description, bool defaultChecked, params PermissionConstants[] permissions) =>
        new() { Key = key, Name = name, Description = description, DefaultChecked = defaultChecked, Permissions = permissions.ToList() };

    private static StarterGroupOptionModel Group(string key, string name, string description, bool required) =>
        new() { Key = key, Name = name, Description = description, Required = required, DefaultChecked = true };
}
