using System.Security.Cryptography;
using System.Text.Json;
using System.IO;

namespace Ivo;

public sealed record MarketplaceManifest(
    string Id,
    string Name,
    string Version,
    string Publisher,
    string Type,
    string PackageSha256,
    IReadOnlyList<string> Permissions,
    IReadOnlyList<string> Dependencies);

public sealed record ManifestValidation(bool Valid, IReadOnlyList<string> Errors);

public static class MarketplaceManifestValidator
{
    static readonly HashSet<string> Types = new(StringComparer.OrdinalIgnoreCase)
        { "model", "plugin", "integration", "skill", "mcp-server", "agent", "cli-tool", "utility" };

    public static ManifestValidation Validate(MarketplaceManifest manifest)
    {
        var errors = new List<string>();
        if (!System.Text.RegularExpressions.Regex.IsMatch(manifest.Id, "^[a-z0-9][a-z0-9._-]{1,127}$"))
            errors.Add("id must use lowercase letters, numbers, dots, underscores, or hyphens");
        if (string.IsNullOrWhiteSpace(manifest.Name)) errors.Add("name is required");
        if (!System.Text.RegularExpressions.Regex.IsMatch(manifest.Version, "^\\d+\\.\\d+\\.\\d+(?:[-+][0-9A-Za-z.-]+)?$"))
            errors.Add("version must be a semantic version");
        if (string.IsNullOrWhiteSpace(manifest.Publisher)) errors.Add("publisher is required");
        if (!Types.Contains(manifest.Type)) errors.Add("type is not supported");
        if (!string.IsNullOrWhiteSpace(manifest.PackageSha256) &&
            !System.Text.RegularExpressions.Regex.IsMatch(manifest.PackageSha256, "^[a-fA-F0-9]{64}$"))
            errors.Add("packageSha256 must be a SHA-256 hex digest");
        errors.AddRange(CapabilityPermissions.Unknown(manifest.Permissions).Select(p => $"unknown permission: {p}"));
        if (manifest.Dependencies.Any(string.IsNullOrWhiteSpace)) errors.Add("dependencies cannot contain blank ids");
        return new(errors.Count == 0, errors);
    }

    public static async Task<bool> VerifySha256Async(string file, string expected, CancellationToken ct = default)
    {
        if (!File.Exists(file) || !System.Text.RegularExpressions.Regex.IsMatch(expected ?? "", "^[a-fA-F0-9]{64}$")) return false;
        await using var stream = File.OpenRead(file);
        var actual = await SHA256.HashDataAsync(stream, ct);
        return Convert.ToHexString(actual).Equals(expected, StringComparison.OrdinalIgnoreCase);
    }

    public static MarketplaceManifest? Parse(string json)
    {
        try { return JsonSerializer.Deserialize<MarketplaceManifest>(json); }
        catch (JsonException) { return null; }
    }
}
