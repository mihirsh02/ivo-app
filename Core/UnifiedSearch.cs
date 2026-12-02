namespace Ivo.Core;

public enum SearchKind { Chat, Todo, Reminder, Task, Schedule, Memory, Project, Document, Activity, Agent, Integration }

public sealed record SearchDocument(SearchKind Kind, string Id, string Title, string Text, DateTime UpdatedAt,
    bool Archived = false, bool Private = false, bool Portal = false);

public sealed record SearchHit(SearchKind Kind, string Id, string Title, string Snippet, DateTime UpdatedAt, int Score, bool Archived);
public enum SearchSort { Relevance, Newest, Oldest }

/// <summary>Small, deterministic local search over data already loaded by Ivo. Never reads Portal or incognito records.</summary>
public static class UnifiedSearch
{
    public static IReadOnlyList<string> AddRecent(IEnumerable<string>? history, string? query, int limit = 10)
    {
        var value = (query ?? "").Trim();
        if (value.Length == 0 || limit <= 0) return (history ?? []).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase).Take(Math.Max(0, limit)).ToArray();
        return new[] { value }.Concat((history ?? []).Where(x => !string.IsNullOrWhiteSpace(x) && !x.Trim().Equals(value, StringComparison.OrdinalIgnoreCase)).Select(x => x.Trim()))
            .Distinct(StringComparer.OrdinalIgnoreCase).Take(Math.Clamp(limit, 1, 50)).ToArray();
    }

    public static IReadOnlyList<string> Suggest(string? query, IEnumerable<string> recent, IEnumerable<SearchHit> hits, int limit = 5)
    {
        var value = (query ?? "").Trim();
        if (value.Length == 0 || limit <= 0) return [];
        return recent.Where(x => x.StartsWith(value, StringComparison.OrdinalIgnoreCase) && !x.Equals(value, StringComparison.OrdinalIgnoreCase))
            .Concat(hits.Select(x => x.Title).Where(x => !string.IsNullOrWhiteSpace(x) && x.StartsWith(value, StringComparison.OrdinalIgnoreCase)))
            .Distinct(StringComparer.OrdinalIgnoreCase).Take(Math.Clamp(limit, 1, 20)).ToArray();
    }

    public static IReadOnlyList<SearchHit> Query(string? query, IEnumerable<SearchDocument> source, int limit = 100)
    {
        var terms = (query ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(x => x.Length > 1).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (terms.Length == 0 || limit <= 0) return [];

        return source.Where(x => !x.Private && !x.Portal).Select(doc =>
            {
                var title = doc.Title ?? "";
                var body = doc.Text ?? "";
                var score = 0;
                foreach (var term in terms)
                {
                    if (title.Contains(term, StringComparison.OrdinalIgnoreCase)) score += title.Equals(term, StringComparison.OrdinalIgnoreCase) ? 12 : 6;
                    if (body.Contains(term, StringComparison.OrdinalIgnoreCase)) score += 2;
                }
                var snippet = body;
                var first = terms.Select(t => body.IndexOf(t, StringComparison.OrdinalIgnoreCase)).Where(i => i >= 0).DefaultIfEmpty(0).Min();
                if (snippet.Length > 180) snippet = snippet.Substring(Math.Max(0, Math.Min(first - 55, snippet.Length - 180)), 180);
                return new SearchHit(doc.Kind, doc.Id, title, snippet, doc.UpdatedAt, score, doc.Archived);
            })
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score).ThenByDescending(x => x.UpdatedAt)
            .Take(Math.Clamp(limit, 1, 500)).ToArray();
    }

    public static IReadOnlyList<SearchHit> Refine(IEnumerable<SearchHit> hits, SearchKind? kind = null, DateTime? updatedAfter = null, SearchSort sort = SearchSort.Relevance)
    {
        var filtered = hits.Where(h => (kind == null || h.Kind == kind) && (updatedAfter == null || h.UpdatedAt >= updatedAfter));
        return sort switch
        {
            SearchSort.Newest => filtered.OrderByDescending(h => h.UpdatedAt).ThenByDescending(h => h.Score).ToArray(),
            SearchSort.Oldest => filtered.OrderBy(h => h.UpdatedAt).ThenByDescending(h => h.Score).ToArray(),
            _ => filtered.OrderByDescending(h => h.Score).ThenByDescending(h => h.UpdatedAt).ToArray(),
        };
    }
}
