using System.Text.Json;
using System.Text.RegularExpressions;
using System.IO;

namespace Ivo.Core;

public enum QuickDropKind { Text, Link, TextFile, Image, File }
public sealed record QuickDropEntry(QuickDropKind Kind, string Label, string Source, long SizeBytes = 0);

/// <summary>Classifies user-dropped content without opening links or modifying source files.</summary>
public static class QuickDrop
{
    public const int MaxTextFileBytes = 1_048_576;
    static readonly HashSet<string> TextExtensions = new(StringComparer.OrdinalIgnoreCase)
        { ".txt", ".md", ".json", ".xml", ".csv", ".tsv", ".log", ".yaml", ".yml", ".html", ".htm", ".css", ".js", ".ts", ".cs", ".py", ".sql" };
    static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
        { ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".tif", ".tiff" };

    public static QuickDropEntry FromText(string text)
    {
        var value = (text ?? "").Trim();
        if (Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
            return new(QuickDropKind.Link, uri.Host, uri.AbsoluteUri);
        return new(QuickDropKind.Text, "Dropped text", value);
    }

    public static QuickDropEntry FromFile(string path)
    {
        var fullPath = Path.GetFullPath(path);
        var info = new FileInfo(fullPath);
        if (!info.Exists || (info.Attributes & FileAttributes.Directory) != 0) throw new FileNotFoundException("The dropped item is not an available file.", fullPath);
        var ext = info.Extension;
        var kind = ImageExtensions.Contains(ext) ? QuickDropKind.Image : TextExtensions.Contains(ext) ? QuickDropKind.TextFile : QuickDropKind.File;
        return new(kind, info.Name, fullPath, info.Length);
    }

    public static string ReadTextFile(QuickDropEntry entry)
    {
        if (entry.Kind != QuickDropKind.TextFile) throw new InvalidOperationException("Only recognized text files can be opened here.");
        using var stream = new FileStream(entry.Source, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length > MaxTextFileBytes) throw new InvalidDataException("Text files over 1 MiB are not opened in this temporary workspace.");
        var bytes = new byte[(int)stream.Length];
        stream.ReadExactly(bytes);
        using var reader = new StreamReader(new MemoryStream(bytes), detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }
}

/// <summary>Small, deterministic text transformations for Ivo Drop. Input is never persisted or transmitted.</summary>
public static partial class QuickText
{
    public static string Transform(string? input, string operation)
    {
        var text = input ?? "";
        return operation switch
        {
            "uppercase" => text.ToUpperInvariant(),
            "lowercase" => text.ToLowerInvariant(),
            "trim-lines" => string.Join(Environment.NewLine, text.Split('\n').Select(x => x.Trim())),
            "collapse-whitespace" => Whitespace().Replace(text, " ").Trim(),
            "sort-lines" => string.Join(Environment.NewLine, text.Replace("\r", "").Split('\n').Order(StringComparer.OrdinalIgnoreCase)),
            "unique-lines" => string.Join(Environment.NewLine, text.Replace("\r", "").Split('\n').Distinct(StringComparer.OrdinalIgnoreCase)),
            "url-encode" => Uri.EscapeDataString(text),
            "url-decode" => Uri.UnescapeDataString(text.Replace("+", " ", StringComparison.Ordinal)),
            "json-format" => JsonSerializer.Serialize(JsonDocument.Parse(text).RootElement, new JsonSerializerOptions { WriteIndented = true }),
            _ => throw new ArgumentOutOfRangeException(nameof(operation), "Choose a supported text transformation."),
        };
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
