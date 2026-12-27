namespace Nullref.HireHub.Hosting.Authentication;

/// <summary>Name of the machine-to-machine API-token authentication scheme (Chunk 45). It is the
/// ONLY (and default) scheme of the IntegrationApi host and is not registered at all in RestApi
/// (Chunk 46a), so a token can never authenticate a staff or candidate request.</summary>
public static class ApiTokenAuthDefaults
{
    public const string Scheme = "ApiToken";
}
