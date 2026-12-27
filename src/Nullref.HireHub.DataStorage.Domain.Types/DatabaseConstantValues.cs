namespace Nullref.HireHub.DataStorage.Domain.Types;

/// <summary>
/// Case-insensitive ICU collation used for all string columns/keys.
/// </summary>
public static class DatabaseConstantValues
{
    public const string CollationName = "hirehub_ci";
    public const string CollationLocale = "en-u-ks-primary";
}
