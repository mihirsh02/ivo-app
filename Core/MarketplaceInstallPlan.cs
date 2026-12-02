namespace Ivo;

public enum InstallReadiness { Ready, InvalidManifest, IntegrityUnavailable, Incompatible, PermissionRequired }

public sealed record MarketplaceInstallPlan(
    MarketplaceManifest Manifest,
    InstallReadiness Readiness,
    IReadOnlyList<string> Reasons,
    IReadOnlyList<CapabilityPermission> RequestedPermissions);

public static class MarketplaceInstallPlanner
{
    public static MarketplaceInstallPlan Create(MarketplaceManifest manifest, HardwareSnapshot? hardware = null,
        IEnumerable<CapabilityPermission>? granted = null, bool integrityVerified = false)
    {
        var reasons = new List<string>();
        var validation = MarketplaceManifestValidator.Validate(manifest);
        if (!validation.Valid) reasons.AddRange(validation.Errors);
        if (string.IsNullOrWhiteSpace(manifest.PackageSha256)) reasons.Add("package integrity digest is required");
        else if (!integrityVerified) reasons.Add("package integrity has not been verified");

        var requested = manifest.Permissions
            .Where(CapabilityPermissions.Known.ContainsKey)
            .Select(p => CapabilityPermissions.Known[p]).Distinct().ToList();
        var authorized = granted is not null && requested.All(granted.Contains);
        if (requested.Count > 0 && !authorized) reasons.Add("one or more permissions require approval");
        if (hardware is not null && manifest.Type.Equals("model", StringComparison.OrdinalIgnoreCase))
            reasons.Add("model-specific requirements must be supplied before compatibility can be confirmed");

        var readiness = !validation.Valid ? InstallReadiness.InvalidManifest
            : !string.IsNullOrWhiteSpace(manifest.PackageSha256) && !integrityVerified ? InstallReadiness.IntegrityUnavailable
            : requested.Count > 0 && !authorized ? InstallReadiness.PermissionRequired
            : InstallReadiness.Ready;
        return new(manifest, readiness, reasons, requested);
    }
}
