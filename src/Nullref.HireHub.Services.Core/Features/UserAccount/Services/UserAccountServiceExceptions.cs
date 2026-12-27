namespace Nullref.HireHub.Services.Core.Features.UserAccount.Services;

/// <summary>Thrown when a new user's password fails PasswordPolicy. UserAccountController maps
/// this to a 400.</summary>
public class UserAccountValidationException(string message) : Exception(message);

/// <summary>Thrown when a UserAccount/UserMapping with the given email already exists (email is
/// the UserMapping federation key and must be globally unique — see UserMapping's doc comment).
/// UserAccountController maps this to a 409.</summary>
public class DuplicateUserEmailException(string message) : Exception(message);
