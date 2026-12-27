using Nullref.HireHub.Services.Core.Features.Job.Models;

namespace Nullref.HireHub.Services.Core.Features.Job.Utilities;

/// <summary>Database-entity-to-UI-model conversions used by the Job feature's services.</summary>
public static class Extensions
{
    public static JobModel ToModel(this TenantDataContext.Entity.Job entity) => new()
    {
        Id = entity.Id,
        Title = entity.Title,
        IsOpen = entity.IsOpen,
        PipelineId = entity.PipelineId,
        IsConfidential = entity.IsConfidential,
        RecruiterUserId = entity.RecruiterUserId,
        Description = entity.Description,
        Location = entity.Location,
        IsPosted = entity.IsPosted,
        PostedAt = entity.PostedAt,
        CompensationMin = entity.CompensationMin,
        CompensationMax = entity.CompensationMax,
        CompensationCurrency = entity.CompensationCurrency,
        CompensationPeriod = entity.CompensationPeriod,
        ExternalId = entity.ExternalId,
        Specialty = entity.Specialty,
        Facility = entity.Facility,
        FacilityId = entity.FacilityId,
        ClientId = entity.ClientFacility?.ClientId,
        ClientName = entity.ClientFacility?.Client?.Name,
        Summary = entity.Summary,
        EmploymentType = entity.EmploymentType,
        StartDate = entity.StartDate,
        DurationWeeks = entity.DurationWeeks,
        Shift = entity.Shift,
        Color = entity.Color,
        IntegrationClientId = entity.IntegrationClientId,
        IntegrationClientName = entity.IntegrationClient?.Name,
        ExternalUrl = entity.ExternalUrl,
    };

    public static JobRecruiterHistoryModel ToModel(this TenantDataContext.Entity.JobRecruiterHistory entity) => new()
    {
        Id = entity.Id,
        JobId = entity.JobId,
        RecruiterUserId = entity.RecruiterUserId,
        ValidFrom = entity.ValidFrom,
        ValidTo = entity.ValidTo,
    };

    public static OpeningModel ToModel(this TenantDataContext.Entity.Opening entity) => new()
    {
        Id = entity.Id,
        JobId = entity.JobId,
        OpeningCode = entity.OpeningCode,
        ApprovalStatus = entity.ApprovalStatus,
        ApprovedAt = entity.ApprovedAt,
        ApprovedByUserId = entity.ApprovedByUserId,
        OpenedAt = entity.OpenedAt,
        ClosedAt = entity.ClosedAt,
        CloseReason = entity.CloseReason,
        FilledByTicketId = entity.FilledByTicketId,
    };

    public static JobPostingSnapshotModel ToModel(this TenantDataContext.Entity.JobPostingSnapshot entity) => new()
    {
        Id = entity.Id,
        JobId = entity.JobId,
        Title = entity.Title,
        Description = entity.Description,
        Location = entity.Location,
        CapturedAt = entity.CapturedAt,
        CompensationMin = entity.CompensationMin,
        CompensationMax = entity.CompensationMax,
        CompensationCurrency = entity.CompensationCurrency,
        CompensationPeriod = entity.CompensationPeriod,
    };
}
