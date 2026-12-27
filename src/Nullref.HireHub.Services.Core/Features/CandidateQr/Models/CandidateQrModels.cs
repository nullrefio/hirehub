namespace Nullref.HireHub.Services.Core.Features.CandidateQr.Models;

/// <summary>The code behind the candidate's "My QR" (<c>POST candidate/qr</c>). The app draws <c>https://hirehub.cc/app/badge/{Code}</c> as a QR; the code is opaque (no name, email or id), unique in the agency and valid until
/// <see cref="ExpiresAt"/>, after which the app asks again for a fresh one.</summary>
public class CandidateQrModel : AbstractValidatableModel, IModel
{
    [Required]
    public string Code { get; set; } = string.Empty;

    [Required]
    public DateTime ExpiresAt { get; set; }
}
