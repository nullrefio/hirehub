namespace Nullref.HireHub.IntegrationApi.Models;

/// <summary>Answer of <c>GET /api/v1/ping</c>, the token self-check: the integration client the token acts as
/// (<c>clientName</c>/<c>clientSlug</c>, null for a legacy token bound to no client), which token the caller
/// presented and when it stops working (null = never). Carries no secret and no tenant id.</summary>
public class PingModel : AbstractValidatableModel, IModel
{
    [System.ComponentModel.Description("The integration client this token acts as; null for a legacy token bound to no client.")]
    public string? ClientName { get; set; }
    [System.ComponentModel.Description("The client's permanent slug; null for a legacy token bound to no client.")]
    public string? ClientSlug { get; set; }
    [System.ComponentModel.DataAnnotations.Required]
    [System.ComponentModel.Description("The name given to the token when it was created.")]
    public string TokenName { get; set; } = string.Empty;
    [System.ComponentModel.Description("When the token stops working (UTC); null = never.")]
    public DateTime? TokenExpiresAt { get; set; }
}
