using System.IO;

namespace Ivo.Core;

public sealed record StoredReport(Guid Id, string Path, DateTime CreatedLocal, long SizeBytes);

/// <summary>Local report archive storage. Reports remain until the user explicitly removes them.</summary>
public sealed class ReportCenter(string dataDirectory)
{
    readonly string root = Path.GetFullPath(Path.Combine(dataDirectory, "reports"));

    public IReadOnlyList<StoredReport> List()
    {
        if (!Directory.Exists(root)) return [];
        return Directory.EnumerateFiles(root, "report-*.zip", SearchOption.TopDirectoryOnly)
            .Select(path => (Path: path, Parsed: Guid.TryParse(Path.GetFileNameWithoutExtension(path).AsSpan("report-".Length), out var id), Id: id))
            .Where(x => x.Parsed)
            .Select(x => new FileInfo(x.Path) is var f ? new StoredReport(x.Id, f.FullName, f.LastWriteTime, f.Length) : null)
            .OfType<StoredReport>().OrderByDescending(x => x.CreatedLocal).ToArray();
    }

    public StoredReport Save(ReadOnlySpan<byte> archive)
    {
        if (archive.IsEmpty) throw new InvalidDataException("A report archive cannot be empty.");
        Directory.CreateDirectory(root);
        var id = Guid.NewGuid();
        var path = Path.Combine(root, $"report-{id:N}.zip");
        var temp = path + ".tmp";
        try
        {
            File.WriteAllBytes(temp, archive.ToArray());
            File.Move(temp, path);
            var f = new FileInfo(path);
            return new StoredReport(id, path, f.LastWriteTime, f.Length);
        }
        finally { try { if (File.Exists(temp)) File.Delete(temp); } catch { } }
    }

    public bool Delete(Guid id)
    {
        var path = Path.Combine(root, $"report-{id:N}.zip");
        if (!File.Exists(path)) return false;
        File.Delete(path);
        return true;
    }

    public void ExportCopy(Guid id, string destination)
    {
        var source = Path.Combine(root, $"report-{id:N}.zip");
        if (!File.Exists(source)) throw new FileNotFoundException("That report is no longer available.");
        var target = Path.GetFullPath(destination);
        if (File.Exists(target)) throw new IOException("The selected file already exists.");
        File.Copy(source, target);
    }
}
