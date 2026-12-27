using System.ComponentModel;

namespace Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;

/// <summary>
/// The four bars of the expiry radar's stacked chart (Chunk 53b), a roll-up of <see cref="CredentialCategoryConstants"/>: licences, life-support and other certifications, health items
/// (immunisations, TB, fit test) and everything else (identity documents, insurance, custom types). Value enum (CONVENTIONS.md A3), explicit and never reused; serialized as the name.
/// </summary>
public enum CredentialRadarGroupConstants
{
    [Display(Name = "Licence")]
    [Description("Category License: state licences, DEA, CDS registration")]
    Licence = 0,

    [Display(Name = "Life support")]
    [Description("Category Certification: BLS, ACLS, PALS and the other certification cards (board certification too)")]
    LifeSupport = 1,

    [Display(Name = "Health")]
    [Description("Category Health: TB test, immunisations, fit test")]
    Health = 2,

    [Display(Name = "Other")]
    [Description("Category Identity or Other, and the agency's own types")]
    Other = 3,
}

/// <summary>How many expiring credentials fall in one place of the radar, split by <see cref="CredentialRadarGroupConstants"/>. Counts only: no rate is derived from them.</summary>
public class CredentialExpiryCountsModel : IModel
{
    [Required]
    public int Licence { get; set; }

    [Required]
    public int LifeSupport { get; set; }

    [Required]
    public int Health { get; set; }

    [Required]
    public int Other { get; set; }

    [Required]
    public int Total { get; set; }
}

/// <summary>One week of the radar: the seven days from <see cref="StartsOn"/> to <see cref="EndsOn"/> (both inclusive), counted from today, so week 0 starts today.</summary>
public class CredentialExpiryWeekModel : IModel
{
    /// <summary>0 for the week that starts today.</summary>
    [Required]
    public int Index { get; set; }

    [Required]
    public DateOnly StartsOn { get; set; }

    [Required]
    public DateOnly EndsOn { get; set; }

    /// <summary>True for week 0, the one the chart marks "this week".</summary>
    [Required]
    public bool IsCurrentWeek { get; set; }

    [Required]
    public CredentialExpiryCountsModel Counts { get; set; } = new();
}

/// <summary>One credential on the radar. It states the type and the dates, never the document number, the issuing state or the file.</summary>
public class ExpiringCredentialModel : IModel
{
    [Required]
    public Guid CredentialId { get; set; }

    [Required]
    public Guid CandidateId { get; set; }

    [Required]
    public string Name { get; set; } = string.Empty;

    [Required]
    public string CredentialType { get; set; } = string.Empty;

    [Required]
    public CredentialCategoryConstants Category { get; set; }

    /// <summary>The chart bar this credential is counted in.</summary>
    [Required]
    public CredentialRadarGroupConstants Group { get; set; }

    [Required]
    public DateOnly ExpiresOn { get; set; }

    /// <summary>Whole days from today (UTC) to <see cref="ExpiresOn"/>; negative once expired.</summary>
    [Required]
    public int DaysUntilExpiry { get; set; }

    /// <summary>True when the expiry date is before today (the "Already expired" band).</summary>
    [Required]
    public bool IsExpired { get; set; }

    /// <summary>The review status of the document (Submitted or Verified; rejected documents are not on the radar).</summary>
    [Required]
    public CandidateCredentialStatusConstants Status { get; set; }

    /// <summary>When a reminder (the automatic schedule or a recruiter's "Send renewal reminder") last went to the candidate; null when none has.</summary>
    public DateTime? LastReminderAt { get; set; }

    /// <summary>The title of the candidate's most recently moved live application the caller may see; null when there is none or it is on a job the caller cannot see.</summary>
    public string? ActiveTicketJob { get; set; }

    public Guid? ActiveTicketId { get; set; }

    /// <summary>The credential lapses inside a live (Scheduled or Active) assignment of this person that the caller may see (Chunk 54a).</summary>
    [Required]
    public bool OnAssignment { get; set; }

    /// <summary>Chunk 64b: the gross profit put at risk by this credential: it expires before the last day of a live assignment of this person the caller may see, the assignment's job requires the type, and (for a licence) no other licence covers
    /// the assignment's state; the value is the spread from the day after the expiry (or today) to the last day, summed over such assignments. Null without ViewRates, when nothing is at risk, or when the assignment has no usable rates.</summary>
    public decimal? GpAtRisk { get; set; }
}

/// <summary><c>GET credentials/expiring</c>: the weekly buckets for the chart and the rows for the table, from the same data. Response-only.</summary>
public class CredentialExpiryRadarModel : IModel
{
    /// <summary>The UTC date the weeks are counted from.</summary>
    [Required]
    public DateOnly Today { get; set; }

    /// <summary>The last day the radar covers, counted from <see cref="Today"/>: the requested horizon rounded up to whole weeks, so 90 for 13 weeks.</summary>
    [Required]
    public int Days { get; set; }

    [Required]
    public List<CredentialExpiryWeekModel> Weeks { get; set; } = [];

    /// <summary>Credentials whose expiry date has already passed (within the last <see cref="LookbackDays"/> days and not renewed): the chart's leftmost band.</summary>
    [Required]
    public CredentialExpiryCountsModel AlreadyExpired { get; set; } = new();

    [Required]
    public int LookbackDays { get; set; }

    /// <summary>Expired rows first (oldest expiry first), then the coming weeks.</summary>
    [Required]
    public List<ExpiringCredentialModel> Items { get; set; } = [];

    /// <summary>The list was cut at the safety cap; the counts cover only the rows returned.</summary>
    [Required]
    public bool Truncated { get; set; }

    /// <summary>Always true since Chunk 54a: <c>OnAssignment</c> is computed from the assignment record. Kept so an older page that hides the column when it is false keeps working.</summary>
    [Required]
    public bool OnAssignmentAvailable { get; set; }

    /// <summary>Chunk 64b: the GP at risk on live assignments across the rows, each assignment counted once from its earliest at-risk expiry. Null when <see cref="GpAtRiskAvailable"/> is false or nothing is at risk.</summary>
    public decimal? TotalGpAtRisk { get; set; }

    /// <summary>True when <see cref="ExpiringCredentialModel.GpAtRisk"/> was computed (the caller holds ViewRates tenant-wide and the radar was asked for it), so the page may show the column even when every value is empty.</summary>
    [Required]
    public bool GpAtRiskAvailable { get; set; }
}

/// <summary>What <c>POST credentials/{id}/renewal-reminder</c> did.</summary>
public class RenewalReminderResultModel : IModel
{
    [Required]
    public Guid CredentialId { get; set; }

    [Required]
    public DateTime LastReminderAt { get; set; }

    /// <summary>The candidate also got an e-mail (they have no push device and have not switched e-mail off). The in-app notification is always raised.</summary>
    [Required]
    public bool EmailSent { get; set; }
}
