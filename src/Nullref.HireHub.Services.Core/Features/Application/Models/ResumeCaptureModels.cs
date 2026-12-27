namespace Nullref.HireHub.Services.Core.Features.Application.Models;

/// <summary>What the parser could read from a captured CV (event CV capture, MOBILE-APP-PLAN.md section 11): the four fields <see cref="ParsedResumeFieldsModel"/> carries plus the first specialty and the years of
/// experience the engine derived. Every field is best effort and may be null.</summary>
public class ResumeCaptureFieldsModel : ParsedResumeFieldsModel
{
    public string? Specialty { get; set; }

    public int? YearsExperience { get; set; }
}
