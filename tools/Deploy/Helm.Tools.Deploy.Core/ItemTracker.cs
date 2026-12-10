using System.Text.Json;

namespace Helm.Tools.Deploy;

/// <summary>A run as the tracker needs it (status: queued, in_progress, waiting, completed…).</summary>
public sealed record RunView(long Id, string Status, string? Conclusion, string Url);

public sealed record StepView(string Job, string Name, string Status, string? Conclusion, DateTimeOffset? StartedAt, DateTimeOffset? CompletedAt)
{
    public bool IsDone => Status == "completed";

    public bool IsRunning => Status == "in_progress";
}

/// <summary>Where the batch has taken an item (the run's own state comes on top).</summary>
public enum ItemPhase
{
    /// <summary>The release commit and tags are being made, the pattern drawn, the push sent.</summary>
    Preparing,
    /// <summary>Pushed (or started): its run builds and waits for approval.</summary>
    Running,
    /// <summary>Its run waits for approval, but the batch holds it until Helm is published.</summary>
    HeldForHelm,
    /// <summary>Approved by the batch: the protected part runs.</summary>
    Approved,
    /// <summary>The run succeeded: the result is being checked.</summary>
    Checking,
    Done,
    Failed,
    Cancelled,
    /// <summary>The batch refused to approve its run.</summary>
    Refused,
}

/// <summary>How long steps usually take (learned from finished runs), kept as JSON in the tool's folder.</summary>
public sealed class StepTimes
{
    private readonly Dictionary<string, double> _seconds;
    private readonly Dictionary<string, int> _counts;

    public StepTimes(Dictionary<string, double>? seconds = null, Dictionary<string, int>? counts = null)
    {
        _seconds = seconds ?? [];
        _counts = counts ?? [];
    }

    public static string Key(string workflow, string job, string step) => $"{workflow}|{job}|{step}";

    public TimeSpan? Usual(string workflow, StepView step) =>
        _seconds.TryGetValue(Key(workflow, step.Job, step.Name), out var s) ? TimeSpan.FromSeconds(s) : null;

    /// <summary>How many steps the workflow's run had last time (jobs not started yet list no steps).</summary>
    public int? StepCount(string workflow) => _counts.TryGetValue(workflow, out var n) ? n : null;

    /// <summary>Learns from a finished, successful run (a running average leaning to recent runs).</summary>
    public void Learn(string workflow, IReadOnlyList<StepView> steps)
    {
        foreach (var s in steps)
        {
            if (s is not { IsDone: true, StartedAt: { } start, CompletedAt: { } end } || end < start) continue;
            var key = Key(workflow, s.Job, s.Name);
            var took = (end - start).TotalSeconds;
            _seconds[key] = _seconds.TryGetValue(key, out var old) ? old * 0.6 + took * 0.4 : took;
        }
        _counts[workflow] = steps.Count;
    }

    public string ToJson() => JsonSerializer.Serialize(new Saved(_seconds, _counts));

    public static StepTimes FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new StepTimes();
        try
        {
            var saved = JsonSerializer.Deserialize<Saved>(json);
            return new StepTimes(saved?.Seconds, saved?.Counts);
        }
        catch (JsonException)
        {
            return new StepTimes();
        }
    }

    private sealed record Saved(Dictionary<string, double> Seconds, Dictionary<string, int> Counts);
}

/// <summary>Turns an item's phase, its run and its steps into the <see cref="ItemProgress"/> the page and the overlay show.</summary>
public static class ItemTracker
{
    public static ItemProgress Describe(string key, string title, ItemKind kind, string workflow, ItemPhase phase, RunView? run,
        IReadOnlyList<StepView> steps, StepTimes times, DateTimeOffset now, string? note)
    {
        var total = Math.Max(steps.Count, times.StepCount(workflow) ?? 0);
        if (total == 0) total = 1;
        var done = Math.Min(steps.Count(s => s.IsDone), total);
        var running = steps.FirstOrDefault(s => s.IsRunning);
        TimeSpan? usual = running is null ? null : times.Usual(workflow, running);
        var stepFor = running?.StartedAt is { } started ? now - started : TimeSpan.Zero;
        var remaining = Remaining(workflow, steps, total, times, running, stepFor);

        ItemProgress Make(ItemStage stage, string? n = null, bool withStep = true) =>
            new(key, title, kind, stage, stage == ItemStage.Done ? total : done, total, withStep ? running?.Name : null,
                stage is ItemStage.Done or ItemStage.Failed or ItemStage.Cancelled ? TimeSpan.Zero : remaining,
                withStep ? usual : null, withStep ? stepFor : TimeSpan.Zero, n ?? note);

        switch (phase)
        {
            case ItemPhase.Done:
                return Make(ItemStage.Done, withStep: false);
            case ItemPhase.Failed:
                return Make(ItemStage.Failed, note ?? "Run thất bại: mở run trên GitHub để xem bước nào lỗi.", withStep: false);
            case ItemPhase.Cancelled:
                return Make(ItemStage.Cancelled, withStep: false);
            case ItemPhase.Refused:
                return Make(ItemStage.NeedsLook, withStep: false);
            case ItemPhase.Checking:
                return Make(ItemStage.Checking, "Đã phát hành: đang kiểm tra bản trên GitHub.", withStep: false);
            case ItemPhase.Preparing:
                return Make(ItemStage.Queued, note ?? "Đang tạo commit, tag và đẩy lên.", withStep: false);
            case ItemPhase.HeldForHelm:
                return Make(ItemStage.Waiting, note ?? "Đã build xong, chờ Helm phát hành rồi mới duyệt.", withStep: false);
        }

        if (run is null) return Make(ItemStage.Queued, note ?? "Chờ GitHub bắt đầu run.", withStep: false);
        if (run.Status == "waiting") return Make(ItemStage.Queued, note ?? "Run chờ duyệt: Helm đang duyệt.", withStep: false);
        if (run.Status is "queued" or "requested" or "pending") return Make(ItemStage.Queued, note, withStep: false);
        var stage = phase == ItemPhase.Approved && kind != ItemKind.Helm ? ItemStage.Publishing : ItemStage.Building;
        return Make(stage);
    }

    /// <summary>The usual time of the steps left (the running one minus what it has run); null when one is unknown.</summary>
    private static TimeSpan? Remaining(string workflow, IReadOnlyList<StepView> steps, int total, StepTimes times, StepView? running, TimeSpan stepFor)
    {
        var left = TimeSpan.Zero;
        foreach (var s in steps.Where(s => !s.IsDone))
        {
            if (times.Usual(workflow, s) is not { } usual) return null;
            left += s == running ? (usual > stepFor ? usual - stepFor : TimeSpan.FromSeconds(30)) : usual;
        }
        // Jobs not started yet list no steps: count them at the average of the known ones.
        var unseen = total - steps.Count;
        if (unseen > 0)
        {
            var known = steps.Select(s => times.Usual(workflow, s)).OfType<TimeSpan>().ToList();
            if (known.Count == 0) return null;
            left += TimeSpan.FromSeconds(known.Average(t => t.TotalSeconds) * unseen);
        }
        return left;
    }
}
