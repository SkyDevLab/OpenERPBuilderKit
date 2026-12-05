using OpenERPBuilderKit.Core.Domain;

namespace OpenERPBuilderKit.Modules.Identity.Domain;

/// <summary>
/// Minimal user account entity establishing the Identity module persistence foundation.
/// Authentication and RBAC workflows are deferred to Milestone 3.
/// </summary>
public sealed class UserAccount : EntityBase
{
    private UserAccount()
    {
    }

    public UserAccount(string email, string displayName)
    {
        Email = email;
        DisplayName = displayName;
        IsActive = true;
    }

    public string Email { get; private set; } = string.Empty;

    public string DisplayName { get; private set; } = string.Empty;

    public bool IsActive { get; private set; }
}
