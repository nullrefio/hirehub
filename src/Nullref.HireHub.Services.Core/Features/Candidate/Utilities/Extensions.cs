using Nullref.HireHub.Services.Core.Features.Candidate.Models;

namespace Nullref.HireHub.Services.Core.Features.Candidate.Utilities;

/// <summary>Database-entity-to-UI-model conversions used by the Candidate feature's services.</summary>
public static class Extensions
{
    public static CandidateModel ToModel(this TenantDataContext.Entity.Candidate entity) => new()
    {
        Id = entity.Id,
        FirstName = entity.FirstName,
        LastName = entity.LastName,
        Email = entity.Email,
        Phone = entity.Phone,
        Source = entity.Source,
        ResumeUrl = entity.ResumeUrl,
        ResumeFileName = entity.ResumeFileName,
        Tags = entity.Tags,
        HomeCity = entity.HomeCity,
        HomeState = entity.HomeState,
        HomePostalCode = entity.HomePostalCode,
        HasHomePoint = entity.HomeLatitude != null && entity.HomeLongitude != null,
    };

    public static CandidateSourceHistoryModel ToModel(this TenantDataContext.Entity.CandidateSourceHistory entity) => new()
    {
        Id = entity.Id,
        CandidateId = entity.CandidateId,
        Source = entity.Source,
        ValidFrom = entity.ValidFrom,
        ValidTo = entity.ValidTo,
    };

    public static CandidateNoteModel ToModel(this TenantDataContext.Entity.CandidateNote entity) => new()
    {
        Id = entity.Id,
        CandidateId = entity.CandidateId,
        AuthorUserId = entity.AuthorUserId,
        Body = entity.Body,
        CreatedTimestamp = entity.CreatedTimestamp,
        Kind = entity.Kind,
        Outcome = entity.Outcome,
        DurationSeconds = entity.DurationSeconds,
    };
}
