namespace Nullref.HireHub.Services.Core.Features.DemoSite.Models;

/// <summary>Whether demo sign-in is switched on (DemoSite:StaffLoginsEnabled).</summary>
public class DemoStatusModel : AbstractValidatableModel, IModel
{
    public bool Enabled { get; set; }
}

/// <summary>One persona card on the demo page. Deliberately carries NO email: the visitor picks a
/// person and is signed in, and never sees (or types) a credential.</summary>
public class DemoStaffAccountModel : AbstractValidatableModel, IModel
{
    /// <summary>Config key (DemoSite:StaffAccounts[].key) to post back to staff-login.</summary>
    [Required]
    public string Key { get; set; } = string.Empty;

    [Required]
    public string TenantSlug { get; set; } = string.Empty;

    [Required]
    public string TenantName { get; set; } = string.Empty;

    [Required]
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>Job title, from config (UserAccount has no title column).</summary>
    public string? Title { get; set; }

    /// <summary>"Admin", "Recruiter", "Hiring manager" or "Interviewer" (free text from config).</summary>
    [Required]
    public string Persona { get; set; } = string.Empty;

    /// <summary>One line on what this person can see.</summary>
    public string? Blurb { get; set; }
}

public class DemoStaffLoginRequestModel : AbstractValidatableModel, IModel
{
    [Required]
    public string Key { get; set; } = string.Empty;
}
