namespace Ivo.Core;

/// <summary>
/// In-memory authorization decision helper for capability consumers.
/// It deliberately does not persist grants or perform identity/cryptographic work.
/// </summary>
public sealed class CapabilityAuthorization
{
    private readonly HashSet<CapabilityPermission> _grants = [];

    public CapabilityAuthorization(IEnumerable<CapabilityPermission>? grants = null)
    {
        if (grants is not null)
        {
            _grants.UnionWith(grants);
        }
    }

    public IReadOnlySet<CapabilityPermission> Grants => _grants;

    public bool IsAllowed(CapabilityPermission permission) => _grants.Contains(permission);

    public bool AreAllowed(IEnumerable<CapabilityPermission> permissions)
        => permissions.All(IsAllowed);

    public void Grant(CapabilityPermission permission) => _grants.Add(permission);

    public void Revoke(CapabilityPermission permission) => _grants.Remove(permission);

    public void RevokeAll() => _grants.Clear();
}
