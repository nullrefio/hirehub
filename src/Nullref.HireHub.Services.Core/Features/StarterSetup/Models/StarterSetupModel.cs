namespace Nullref.HireHub.Services.Core.Features.StarterSetup.Models;

/// <summary>What the starter wizard offers, all of it static data from <c>StarterCatalog</c>. Pipelines come from
/// <c>GET pipelines/templates</c> (the templates with <c>sector == "medical"</c>).</summary>
public class StarterOptionsModel : AbstractValidatableModel, IModel
{
    public List<StarterPolicyOptionModel> Policies { get; set; } = [];
    public List<StarterRoleOptionModel> Roles { get; set; } = [];
    public List<StarterGroupOptionModel> Groups { get; set; } = [];
}

/// <summary>One company policy switch. <see cref="Key"/> is what the client sends back in
/// <see cref="StarterSelectionModel.Policies"/>.</summary>
public class StarterPolicyOptionModel : AbstractValidatableModel, IModel
{
    [Required]
    public string Key { get; set; } = string.Empty;
    [Required]
    public string Label { get; set; } = string.Empty;
    [Required]
    public string Description { get; set; } = string.Empty;
    [Required]
    public bool DefaultOn { get; set; }
}

/// <summary>An optional role the wizard can create; the built-in Admin, Recruiter and Manager roles are not listed.</summary>
public class StarterRoleOptionModel : AbstractValidatableModel, IModel
{
    [Required]
    public string Key { get; set; } = string.Empty;
    [Required]
    public string Name { get; set; } = string.Empty;
    [Required]
    public string Description { get; set; } = string.Empty;
    public List<PermissionConstants> Permissions { get; set; } = [];
    [Required]
    public bool DefaultChecked { get; set; }
}

/// <summary>A group of default content the wizard installs (e-mail templates, offer letters, ...). A <see cref="Required"/>
/// group cannot be switched off.</summary>
public class StarterGroupOptionModel : AbstractValidatableModel, IModel
{
    [Required]
    public string Key { get; set; } = string.Empty;
    [Required]
    public string Name { get; set; } = string.Empty;
    [Required]
    public string Description { get; set; } = string.Empty;
    [Required]
    public bool Required { get; set; }
    [Required]
    public bool DefaultChecked { get; set; }
}

/// <summary>The wizard's choices, sent with every step call so each step is self-contained and can be retried.</summary>
public class StarterSelectionModel : AbstractValidatableModel, IModel
{
    /// <summary>Policy key to on/off. A key that is left out keeps the company's current value.</summary>
    public Dictionary<string, bool> Policies { get; set; } = [];
    public List<string> RoleKeys { get; set; } = [];
    public List<string> PipelineKeys { get; set; } = [];
    public string? DefaultPipelineKey { get; set; }
    public List<string> GroupKeys { get; set; } = [];
}

/// <summary>What one step did. Rows that already existed (by name) are counted in <see cref="Skipped"/>.</summary>
public class StarterStepResultModel : AbstractValidatableModel, IModel
{
    [Required]
    public string Step { get; set; } = string.Empty;
    [Required]
    public int Created { get; set; }
    [Required]
    public int Skipped { get; set; }
    [Required]
    public string Message { get; set; } = string.Empty;
}
