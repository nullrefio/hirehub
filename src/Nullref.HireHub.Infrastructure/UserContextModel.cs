namespace Nullref.HireHub.Infrastructure;

public class UserContextModel : BaseUserContextService
{
    public override bool HasUserValue => UserId != Guid.Empty;
}
