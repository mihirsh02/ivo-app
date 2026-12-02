using System.Collections.Concurrent;
using System.IO;

namespace Ivo;

public sealed record HardwareSnapshot(
    long TotalMemoryBytes,
    int LogicalCores,
    long AvailableDiskBytes,
    string? GpuName = null,
    long? GpuMemoryBytes = null,
    DateTime? CapturedAtUtc = null)
{
    public bool HasKnownGpu => !string.IsNullOrWhiteSpace(GpuName) && GpuMemoryBytes is > 0;
}

public sealed record ModelRequirements(
    long RequiredMemoryBytes,
    long RequiredDiskBytes,
    long? RequiredGpuMemoryBytes = null,
    bool RequiresGpu = false);

public sealed record CompatibilityResult(
    bool Compatible,
    string Confidence,
    IReadOnlyList<string> Reasons);

// Hardware inspection is intentionally on-demand and process-local. It provides conservative hints only;
// model installation and runtime backends remain authoritative.
public static class HardwareCompatibility
{
    static readonly ConcurrentDictionary<string, HardwareSnapshot> Cache = new();

    public static HardwareSnapshot Scan(string? dataPath = null, bool refresh = false)
    {
        var key = dataPath ?? Store.Dir;
        if (!refresh && Cache.TryGetValue(key, out var cached)) return cached;
        var memory = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
        var root = Path.GetPathRoot(Path.GetFullPath(dataPath ?? Store.Dir)) ?? Path.DirectorySeparatorChar.ToString();
        long disk = 0;
        try { disk = new DriveInfo(root).AvailableFreeSpace; } catch { }
        var snapshot = new HardwareSnapshot(memory, Environment.ProcessorCount, disk, CapturedAtUtc: DateTime.UtcNow);
        Cache[key] = snapshot;
        return snapshot;
    }

    public static CompatibilityResult Evaluate(HardwareSnapshot hardware, ModelRequirements requirements)
    {
        var reasons = new List<string>();
        if (requirements.RequiredMemoryBytes > 0 && hardware.TotalMemoryBytes < requirements.RequiredMemoryBytes)
            reasons.Add("system memory is below the model estimate");
        if (requirements.RequiredDiskBytes > 0 && hardware.AvailableDiskBytes < requirements.RequiredDiskBytes)
            reasons.Add("available disk space is below the model estimate");
        if (requirements.RequiresGpu && !hardware.HasKnownGpu)
            reasons.Add("a compatible GPU could not be verified");
        if (requirements.RequiredGpuMemoryBytes is > 0 && (!hardware.HasKnownGpu || hardware.GpuMemoryBytes < requirements.RequiredGpuMemoryBytes))
            reasons.Add("GPU memory could not be verified or is below the model estimate");
        if (reasons.Count > 0) return new(false, hardware.HasKnownGpu ? "estimated" : "unknown", reasons);
        var confidence = hardware.HasKnownGpu || requirements.RequiredGpuMemoryBytes is null ? "estimated" : "unknown";
        return new(true, confidence, ["hardware meets the available estimates; the runtime may still reject the model"]);
    }

    public static void ClearCache() => Cache.Clear();
}
