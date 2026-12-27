using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.Common.ModelBases.Exceptions;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;

/// <summary>Entity to wire model, and the validation rules shared by the candidate and staff services.</summary>
internal static class CredentialMapping
{
    public static DateOnly TodayUtc() => DateOnly.FromDateTime(DateTime.UtcNow);

    public static CredentialTypeModel ToModel(this TenantEntity.CredentialType type) => new()
    {
        Id = type.Id,
        Name = type.Name,
        Description = type.Description,
        Category = type.Category,
        RequiresExpiry = type.RequiresExpiry,
        RequiresNumber = type.RequiresNumber,
        RequiresIssuingState = type.RequiresIssuingState,
        ReminderDays = [.. type.ReminderDays],
        IsActive = type.IsActive,
        Role = type.Role,
    };

    /// <summary>The model of a credential whose <see cref="TenantEntity.CandidateCredential.CredentialType"/> is loaded. <paramref name="forStaff"/> adds the reviewer.</summary>
    public static CandidateCredentialModel ToModel(this TenantEntity.CandidateCredential credential, DateOnly today, bool forStaff = false, string? reviewedByName = null) => new()
    {
        Id = credential.Id,
        CredentialTypeId = credential.CredentialTypeId,
        TypeName = credential.CredentialType?.Name ?? string.Empty,
        Category = credential.CredentialType?.Category ?? CredentialCategoryConstants.Other,
        Number = credential.Number,
        IssuingState = credential.IssuingState,
        IssuedOn = credential.IssuedOn,
        ExpiresOn = credential.ExpiresOn,
        Status = credential.Status,
        ExpiryState = CredentialExpiry.StateOf(credential.ExpiresOn, today),
        DaysUntilExpiry = CredentialExpiry.DaysUntil(credential.ExpiresOn, today),
        RejectionReason = credential.Status == CandidateCredentialStatusConstants.Rejected ? credential.RejectionReason : null,
        ReviewedAt = credential.ReviewedAt,
        FileName = credential.FileName,
        ContentType = credential.ContentType,
        SizeBytes = credential.SizeBytes,
        UploadedVia = credential.UploadedVia,
        CreatedAt = credential.CreatedTimestamp,
        UpdatedAt = credential.ModifiedTimestamp,
        ReviewedByUserId = forStaff ? credential.ReviewedByUserId : null,
        ReviewedByName = forStaff ? reviewedByName : null,
    };

    /// <summary>Trims the free-text fields (empty becomes null) and checks the details against the type's Requires* flags and against each other. Throws a coded 422.</summary>
    public static CredentialDetailsModel CheckDetails(CredentialDetailsModel details, TenantEntity.CredentialType type, DateOnly today)
    {
        details.Validate();

        var number = string.IsNullOrWhiteSpace(details.Number) ? null : details.Number.Trim();
        var state = string.IsNullOrWhiteSpace(details.IssuingState) ? null : details.IssuingState.Trim();

        if (type.RequiresNumber && number == null)
            throw new CodedUnprocessableException("number_required", $"A {type.Name} needs its number.");
        if (type.RequiresIssuingState && state == null)
            throw new CodedUnprocessableException("issuing_state_required", $"A {type.Name} needs the state it was issued by.");
        if (type.RequiresExpiry && details.ExpiresOn == null)
            throw new CodedUnprocessableException("expiry_required", $"A {type.Name} needs its expiry date.");

        if (details.IssuedOn != null && details.IssuedOn.Value > today.AddDays(1))
            throw new CodedUnprocessableException("issue_date_in_future", "The issue date cannot be in the future.");
        if (details.IssuedOn != null && details.ExpiresOn != null && details.ExpiresOn.Value < details.IssuedOn.Value)
            throw new CodedUnprocessableException("expiry_before_issue", "The expiry date cannot be before the issue date.");
        if (details.ExpiresOn != null && (details.ExpiresOn.Value.Year < 1990 || details.ExpiresOn.Value.Year > 2100))
            throw new CodedUnprocessableException("expiry_out_of_range", "Check the expiry date.");
        if (details.IssuedOn != null && details.IssuedOn.Value.Year < 1930)
            throw new CodedUnprocessableException("issue_date_out_of_range", "Check the issue date.");

        return new CredentialDetailsModel { Number = number, IssuingState = state, IssuedOn = details.IssuedOn, ExpiresOn = details.ExpiresOn };
    }

    /// <summary>Checks size, declared type and magic bytes; returns the file with the content type the bytes prove. Throws a coded 422.</summary>
    public static CredentialFileUploadModel CheckFile(CredentialFileUploadModel file)
    {
        file.Validate();

        if (file.Content.Length == 0)
            throw new CodedUnprocessableException("file_empty", "The file is empty.");
        if (file.Content.LongLength > CredentialFileRules.MaxBytes)
            throw new CodedUnprocessableException("file_too_large", $"The file is larger than {CredentialFileRules.MaxBytes / (1024 * 1024)} MB.");

        var declared = CredentialFileRules.NormalizeDeclared(file.ContentType);
        if (!CredentialFileRules.AllowedContentTypes.Contains(declared))
            throw new CodedUnprocessableException("file_type_not_allowed", "Only PDF, JPEG, PNG and HEIC files can be uploaded.");

        var detected = CredentialFileRules.DetectContentType(file.Content);
        if (detected == null || detected != declared && !(detected is CredentialFileRules.Heic or CredentialFileRules.Heif && declared is CredentialFileRules.Heic or CredentialFileRules.Heif))
            throw new CodedUnprocessableException("file_content_mismatch", "The file is not what its type says it is.");

        return new CredentialFileUploadModel { FileName = CleanFileName(file.FileName), ContentType = detected, Content = file.Content };
    }

    /// <summary>The client's file name reduced to something safe to show and to send back as a download name: no path, no control characters, at most the column length.</summary>
    public static string CleanFileName(string? name)
    {
        var last = (name ?? string.Empty).Replace('\\', '/').Split('/').LastOrDefault() ?? string.Empty;
        var cleaned = new string(last.Where(c => !char.IsControl(c) && c != '"').ToArray()).Trim();
        if (cleaned.Length == 0)
            cleaned = "document";
        var max = TenantEntity.CandidateCredential.MaxLengthValues.FileName;
        return cleaned.Length <= max ? cleaned : cleaned[^max..];
    }
}
