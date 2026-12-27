namespace Nullref.HireHub.Services.Core.Features.RecruiterMobile.Models;

/// <summary><c>POST recruiter/candidates/scan</c>: the code read from a candidate's "My QR" (the last path segment of <c>https://hirehub.cc/app/badge/{code}</c>, or the code itself).</summary>
public class ScanBadgeModel : AbstractValidatableModel, IModel
{
    [Required]
    [MaxLength(64)]
    public string Code { get; set; } = string.Empty;
}

/// <summary>Who a scanned code stands for in this agency. <see cref="CandidateId"/> is set when the person is a candidate the caller may see (open the candidate card); otherwise it is null and only <see cref="Email"/> is
/// known (the person signed in to the app but is not a candidate yet, or is one the caller cannot see), so the app offers the capture form with the email filled in.</summary>
public class BadgeScanResultModel : AbstractValidatableModel, IModel
{
    public Guid? CandidateId { get; set; }

    public string? FullName { get; set; }

    [Required]
    public string Email { get; set; } = string.Empty;
}
