namespace Nullref.HireHub.Services.Core.Features.StarterSetup.Utilities;

/// <summary>The caller's selection or step name is not valid; the controller maps it to 400.</summary>
public class StarterSetupException(string message) : Exception(message);
