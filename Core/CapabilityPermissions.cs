namespace Ivo;

public enum CapabilityPermission
{
    ReadFiles,
    WriteFiles,
    RunProcess,
    Network,
    ReadClipboard,
    UseMicrophone,
    UseCamera,
    AccessLocation,
    AccessIdentity,
    AccessKnowledge,
    SendMessages
}

public static class CapabilityPermissions
{
    public static readonly IReadOnlyDictionary<string, CapabilityPermission> Known =
        new Dictionary<string, CapabilityPermission>(StringComparer.OrdinalIgnoreCase)
        {
            ["read-files"] = CapabilityPermission.ReadFiles,
            ["write-files"] = CapabilityPermission.WriteFiles,
            ["filesystem"] = CapabilityPermission.ReadFiles,
            ["process"] = CapabilityPermission.RunProcess,
            ["workspace"] = CapabilityPermission.WriteFiles,
            ["network"] = CapabilityPermission.Network,
            ["clipboard"] = CapabilityPermission.ReadClipboard,
            ["microphone"] = CapabilityPermission.UseMicrophone,
            ["camera"] = CapabilityPermission.UseCamera,
            ["location"] = CapabilityPermission.AccessLocation,
            ["identity"] = CapabilityPermission.AccessIdentity,
            ["knowledge"] = CapabilityPermission.AccessKnowledge,
            ["messages"] = CapabilityPermission.SendMessages,
        };

    public static bool IsKnown(string permission) => Known.ContainsKey(permission.Trim());
    public static IReadOnlyList<string> Unknown(IEnumerable<string> permissions) =>
        permissions.Where(p => !IsKnown(p)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(p => p).ToList();
}
