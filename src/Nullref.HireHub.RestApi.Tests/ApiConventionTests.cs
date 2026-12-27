using Nullref.HireHub.Hosting.Controllers;

namespace Nullref.HireHub.RestApi.Tests;

/// <summary>
/// Every action name starts with a DefaultApiResponses verb (Get, Create, Update, Upsert, Delete, Upload, Execute, Queue) or ends in
/// Accepted, so the shared convention (<c>[assembly: ApiConventionType]</c> in Program.cs) documents its responses and no action needs
/// [ProducesResponseType]. The failure message lists every offending Controller.Action.
/// </summary>
public class ApiConventionTests
{
    [Fact]
    public void EveryAction_IsNamedForTheDefaultApiResponsesConvention()
        => DefaultApiResponses.CheckControllerActions(typeof(ApiControllerBase).Assembly);
}
