using System.Net.Mime;
using Nullref.HireHub.Services.Core.Features.Export.Models;

namespace Nullref.HireHub.RestApi.Controllers;

[ApiController]
[ApiVersion("1")]
[Consumes(MediaTypeNames.Application.Json)]
[Produces(MediaTypeNames.Application.Json)]
public abstract class ApiControllerBase : ControllerBase
{
    /// <summary>A CSV export (Chunk 59c) as a file download: never cached (it can hold personal data) and never sniffed into another type.</summary>
    protected FileContentResult CsvFile(CsvFileModel file)
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(file.Content, file.ContentType, file.FileName);
    }
}
