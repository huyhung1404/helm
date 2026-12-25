namespace Helm.Tools.Deploy;

public enum ItemKind
{
    Helm,
    Tool,
    Promote,
}

/// <summary>Where one item of a batch is.</summary>
public enum ItemStage
{
    /// <summary>Waits for another item first (a tool that needs Helm's new SDK).</summary>
    Waiting,
    Queued,
    Building,
    /// <summary>Approved by the batch; the protected job (signing, publishing) runs.</summary>
    Publishing,
    /// <summary>Published; Helm downloads it and checks hashes and signatures.</summary>
    Checking,
    Done,
    Failed,
    Cancelled,
    /// <summary>The batch refused to approve its run (it did not match): Hùng must look.</summary>
    NeedsLook,
}

/// <summary>One item's progress, as the overlay and the page show it.</summary>
/// <param name="StepsDone">Steps finished across the item's jobs.</param>
/// <param name="Step">The step running now ("Build Android"); null when none.</param>
/// <param name="Usual">How long this step usually takes (from earlier runs); null when unknown.</param>
/// <param name="StepFor">How long the running step has run.</param>
/// <param name="Note">A Vietnamese sentence for a problem or a wait; null when none.</param>
public sealed record ItemProgress(string Key, string Title, ItemKind Kind, ItemStage Stage, int StepsDone, int StepsTotal, string? Step,
    TimeSpan? Remaining, TimeSpan? Usual = null, TimeSpan StepFor = default, string? Note = null, bool CanRerun = false)
{
    /// <summary>0–1: finished steps, the running one counted by its usual time.</summary>
    public double Fraction
    {
        get
        {
            if (Stage is ItemStage.Done) return 1;
            if (StepsTotal <= 0) return 0;
            var running = Step is not null && Usual is { } usual && usual > TimeSpan.Zero ? Math.Min(0.95, StepFor / usual) : 0;
            return Math.Clamp((StepsDone + running) / StepsTotal, 0, 1);
        }
    }

    /// <summary>The running step has taken more than twice its usual time (and at least a minute).</summary>
    public bool Stalled => Step is not null && Usual is { } usual && StepFor > usual * 2 && StepFor > TimeSpan.FromMinutes(1);

    /// <summary>Nothing more happens to it in this batch (one that needs a look waits for Hùng, not for the batch).</summary>
    public bool IsOver => Stage is ItemStage.Done or ItemStage.Failed or ItemStage.Cancelled or ItemStage.NeedsLook;

    public bool IsProblem => Stage is ItemStage.Failed or ItemStage.NeedsLook || Stalled;

    /// <summary>The stage in a word or two (English, a term).</summary>
    public string StageText => Stage switch
    {
        ItemStage.Waiting => "Đang đợi",
        ItemStage.Queued => "Xếp hàng",
        ItemStage.Building => "Đang build",
        ItemStage.Publishing => "Đang phát hành",
        ItemStage.Checking => "Đang kiểm tra",
        ItemStage.Done => "Xong",
        ItemStage.Failed => "Lỗi",
        ItemStage.Cancelled => "Đã hủy",
        _ => "Cần xem",
    };

    /// <summary>"Build Android · 4/9".</summary>
    public string StepLine => Step is null ? $"{StepsDone}/{StepsTotal}" : $"{Step} · {StepsDone + 1}/{StepsTotal}";
}

/// <summary>A batch's progress: its items, how far it is overall and the time left.</summary>
public sealed record BatchProgress(string Title, DateTimeOffset StartedAt, IReadOnlyList<ItemProgress> Items)
{
    /// <summary>The average of the items' fractions, weighted by their step counts.</summary>
    public double Fraction
    {
        get
        {
            var total = Items.Sum(i => Math.Max(1, i.StepsTotal));
            return total == 0 ? 0 : Items.Sum(i => i.Fraction * Math.Max(1, i.StepsTotal)) / total;
        }
    }

    public int Percent => (int)Math.Floor(Fraction * 100);

    public int DoneCount => Items.Count(i => i.Stage == ItemStage.Done);

    public bool IsOver => Items.All(i => i.IsOver);

    public bool HasProblem => Items.Any(i => i.IsProblem);

    /// <summary>The batch is over and part of it can run again (its failed runs, a new pattern).</summary>
    public bool CanRerun => IsOver && Items.Any(i => i.CanRerun);

    /// <summary>The longest of the items' times left (they run side by side), plus what waiting items will need.</summary>
    public TimeSpan? Remaining
    {
        get
        {
            var running = Items.Where(i => !i.IsOver && i.Stage != ItemStage.Waiting).Select(i => i.Remaining).ToList();
            if (running.Count == 0 || running.Any(r => r is null)) return running.Count == 0 && IsOver ? TimeSpan.Zero : null;
            var longest = running.Max(r => r!.Value);
            var after = Items.Where(i => i.Stage == ItemStage.Waiting).Select(i => i.Remaining ?? TimeSpan.Zero).DefaultIfEmpty().Max();
            return longest + after;
        }
    }

    /// <summary>"2/3 done · ~6 min left" (terms in English, as the page shows them).</summary>
    public string Summary
    {
        get
        {
            var left = Remaining is { } r && !IsOver ? $" · còn ~{Minutes(r)}" : "";
            return $"{DoneCount}/{Items.Count} xong{left}";
        }
    }

    public static string Minutes(TimeSpan t) => t.TotalMinutes < 1 ? "<1 phút" : $"{Math.Ceiling(t.TotalMinutes):0} phút";
}
