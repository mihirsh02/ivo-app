using System.IO;

namespace Ivo.Core;

/// <summary>Bounded, deterministic batching for file-trigger events from FileSystemWatcher.</summary>
public sealed class FileChangeBuffer(string root, int capacity = 256)
{
    readonly object gate = new();
    readonly string normalizedRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    readonly HashSet<string> paths = new(StringComparer.OrdinalIgnoreCase);
    DateTimeOffset? firstAt, lastAt;
    int omitted;

    public bool Record(string path, DateTimeOffset now)
    {
        string full;
        try { full = Path.GetFullPath(path); }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { return false; }
        var relative = Path.GetRelativePath(normalizedRoot, full);
        if (relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) || Path.IsPathRooted(relative)) return false;
        var segments = relative.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);
        if (segments.Any(s => s is ".git" or "bin" or "obj" or "node_modules" or ".ivo-cache") ||
            Path.GetFileName(full).EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) ||
            Path.GetFileName(full).EndsWith(".part", StringComparison.OrdinalIgnoreCase)) return false;
        lock (gate)
        {
            if (paths.Contains(full)) { lastAt = now; return true; }
            if (paths.Count >= Math.Max(1, capacity)) { omitted++; lastAt = now; return true; }
            paths.Add(full); firstAt ??= now; lastAt = now;
            return true;
        }
    }

    public bool TryDrain(DateTimeOffset now, TimeSpan quietPeriod, TimeSpan maximumWait, out IReadOnlyList<string> changed, out int omittedCount)
    {
        lock (gate)
        {
            changed = []; omittedCount = 0;
            if (paths.Count == 0 || firstAt is not { } first || lastAt is not { } last ||
                now - last < quietPeriod && now - first < maximumWait) return false;
            changed = paths.Order(StringComparer.OrdinalIgnoreCase).ToArray();
            omittedCount = omitted;
            paths.Clear(); omitted = 0; firstAt = lastAt = null;
            return true;
        }
    }
}
