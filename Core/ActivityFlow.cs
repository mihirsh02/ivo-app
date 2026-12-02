namespace Ivo.Core;

public enum FlowState { Running, Completed, Failed, Cancelled }

public sealed record FlowStep(string Text, DateTimeOffset At);
public sealed record FlowItem(Guid Id, string Group, string Title, string Detail, FlowState State,
    double? Progress, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, IReadOnlyList<FlowStep> Steps);

/// <summary>In-process live operations shared by long-running Ivo features and the Activity Center.</summary>
public sealed class ActivityFlow
{
    readonly object gate = new();
    readonly List<FlowItem> items = [];
    public event Action? Changed;

    public IReadOnlyList<FlowItem> Snapshot()
    {
        lock (gate) return items.OrderByDescending(x => x.UpdatedAt)
            .Select(x => x with { Steps = x.Steps.ToArray() }).ToArray();
    }

    public Guid Begin(string group, string title, string detail = "")
    {
        var now = DateTimeOffset.UtcNow;
        var item = new FlowItem(Guid.NewGuid(), Clean(group), Clean(title), Clean(detail), FlowState.Running, null, now, now, []);
        lock (gate) items.Insert(0, item);
        Changed?.Invoke();
        return item.Id;
    }

    public bool Update(Guid id, string detail, double? progress = null, string? step = null)
    {
        var changed = false;
        lock (gate)
        {
            var index = items.FindIndex(x => x.Id == id && x.State == FlowState.Running);
            if (index < 0) return false;
            var item = items[index];
            var steps = step is null ? item.Steps : item.Steps.Append(new FlowStep(Clean(step), DateTimeOffset.UtcNow)).TakeLast(32).ToArray();
            items[index] = item with { Detail = Clean(detail), Progress = progress is { } p ? Math.Clamp(p, 0, 1) : item.Progress, UpdatedAt = DateTimeOffset.UtcNow, Steps = steps };
            changed = true;
        }
        if (changed) Changed?.Invoke();
        return changed;
    }

    public bool Finish(Guid id, FlowState state, string detail)
    {
        if (state == FlowState.Running) throw new ArgumentException("Use Update for a running operation.", nameof(state));
        lock (gate)
        {
            var index = items.FindIndex(x => x.Id == id && x.State == FlowState.Running);
            if (index < 0) return false;
            items[index] = items[index] with { State = state, Detail = Clean(detail), Progress = state == FlowState.Completed ? 1 : items[index].Progress, UpdatedAt = DateTimeOffset.UtcNow };
        }
        Changed?.Invoke();
        return true;
    }

    public bool Dismiss(Guid id)
    {
        lock (gate)
        {
            var index = items.FindIndex(x => x.Id == id && x.State != FlowState.Running);
            if (index < 0) return false;
            items.RemoveAt(index);
        }
        Changed?.Invoke();
        return true;
    }

    static string Clean(string value) => (value ?? "").Trim();
}
