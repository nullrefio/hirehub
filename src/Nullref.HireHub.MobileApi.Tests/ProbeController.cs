using Microsoft.AspNetCore.Mvc;

namespace Nullref.HireHub.MobileApi.Tests;

/// <summary>Test-only controller with NO authorization attribute at all: the host's fallback policy must make it a 401.</summary>
[ApiController]
[ApiExplorerSettings(IgnoreApi = true)] // keep it out of the published OpenAPI document
[Route("api/v1/probe")]
public class ProbeController : ControllerBase
{
    [HttpGet]
    public IActionResult Get() => Ok("reached");
}
