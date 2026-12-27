namespace Nullref.HireHub.Services.Core.Features.Audit.Models;

/// <summary>One entry of <see cref="Services.IAuditService.LogMany"/>: the arguments of a single <c>Log</c> call.</summary>
public readonly record struct AuditLogEntry(AuditSubjectTypeConstants SubjectType, Guid SubjectId, AuditActionConstants Action,
    DataClassConstants DataClass, PurposeCodeConstants PurposeCode, AuditResultConstants Result = AuditResultConstants.Success);
