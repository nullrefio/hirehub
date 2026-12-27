using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Integration.Models;

namespace Nullref.HireHub.Services.Core.Features.Integration.Utilities;

/// <summary>
/// The error of one failed item of a batch (<c>POST /users:batch</c>, <c>POST /jobs:batch</c>): the same stable code and HTTP status the
/// item's own single route would have answered. Only the exceptions a single route turns into a 4xx are item failures; anything else
/// is a server fault and is rethrown so the whole call fails with a 500 instead of hiding it inside one item.
/// </summary>
public static class IntegrationBatchErrors
{
    /// <summary>The exceptions that fail ONE item and let the rest of the batch carry on.</summary>
    public static bool IsItemFailure(Exception ex)
        => ex is RequestValidationException or ConflictException or CodedNotFoundException or CodedUnprocessableException or CodedForbiddenException;

    public static IntegrationBatchErrorModel ToError(Exception ex) => ex switch
    {
        ConflictException c => new IntegrationBatchErrorModel { Code = c.Code, Status = 409, Message = c.Message },
        CodedNotFoundException n => new IntegrationBatchErrorModel { Code = n.Code, Status = 404, Message = n.Message },
        CodedUnprocessableException u => new IntegrationBatchErrorModel { Code = u.Code, Status = 422, Message = u.Message },
        CodedForbiddenException f => new IntegrationBatchErrorModel { Code = f.Code, Status = 403, Message = f.Message },
        RequestValidationException v => new IntegrationBatchErrorModel
        {
            Code = "validation_failed",
            Status = 422,
            Message = string.Join(" ", v.Errors.SelectMany(e => e.Value.Select(m => m.Message))),
        },
        _ => throw ex,
    };
}
