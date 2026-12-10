using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FluentIcons.Common;

namespace Helm.Tools.Deploy;

/// <summary>One item of a running batch, as the page and the overlay show it.</summary>
public sealed class ItemRow(ItemProgress item)
{
    public ItemProgress Item { get; } = item;

    public string Title => Item.Title;

    public string KindText => Item.Kind switch
    {
        ItemKind.Helm => "Helm",
        ItemKind.Tool => "Tool",
        _ => "Promote",
    };

    /// <summary>The stage, and "Slow" when the running step takes far longer than usual.</summary>
    public string StageText => Item.Stalled ? "Slow" : Item.StageText;

    public string StepLine => Item.Stage switch
    {
        ItemStage.Done => "Đã phát hành và kiểm tra chữ ký",
        ItemStage.Waiting => "Đợi Helm phát hành xong",
        _ => Item.StepLine + (Item.Remaining is { } r && !Item.IsOver ? $" · ~{BatchProgress.Minutes(r)} left" : ""),
    };

    public double Fraction => Item.Fraction;

    public string? Note => Item.Stalled && Item.Note is null
        ? $"Bước này đã chạy {BatchProgress.Minutes(Item.StepFor)}, thường chỉ {BatchProgress.Minutes(Item.Usual!.Value)}."
        : Item.Note;

    public bool HasNote => Note is not null;

    public MeterTone Tone => Item.Stage switch
    {
        ItemStage.Done => MeterTone.Done,
        ItemStage.Failed or ItemStage.NeedsLook => MeterTone.Danger,
        _ when Item.Stalled => MeterTone.Caution,
        _ => MeterTone.Normal,
    };

    /// <summary>Not colour alone: every stage has its own icon too.</summary>
    public Symbol Icon => Item.Stage switch
    {
        ItemStage.Done => Symbol.CheckmarkCircle,
        ItemStage.Failed => Symbol.DismissCircle,
        ItemStage.NeedsLook => Symbol.Warning,
        ItemStage.Cancelled => Symbol.RecordStop,
        ItemStage.Waiting => Symbol.HourglassHalf,
        ItemStage.Queued => Symbol.Clock,
        ItemStage.Publishing => Symbol.ArrowUp,
        ItemStage.Checking => Symbol.ShieldCheckmark,
        _ when Item.Stalled => Symbol.Warning,
        _ => Symbol.ArrowSync,
    };

    public bool IsSpinning => Item.Stage is ItemStage.Building or ItemStage.Publishing && !Item.Stalled;

    public bool IsDone => Item.Stage == ItemStage.Done;

    public bool IsDanger => Item.Stage is ItemStage.Failed or ItemStage.NeedsLook;

    public bool IsCaution => Item.Stalled;

    public bool IsWaiting => Item.Stage is ItemStage.Waiting or ItemStage.Queued;
}

/// <summary>A running batch (page card and overlay share it).</summary>
public sealed partial class BatchModel : ObservableObject
{
    public BatchModel(BatchProgress progress) => Update(progress);

    [ObservableProperty]
    private BatchProgress _progress = null!;

    public ObservableCollection<ItemRow> Rows { get; } = [];

    public string Title => Progress.Title;

    public string Summary => Progress.Summary;

    public double Fraction => Progress.Fraction;

    public string Percent => $"{Progress.Percent}%";

    public MeterTone Tone => Progress.IsOver && !Progress.HasProblem ? MeterTone.Done
        : Progress.Items.Any(i => i.Stage is ItemStage.Failed or ItemStage.NeedsLook) ? MeterTone.Danger
        : Progress.HasProblem ? MeterTone.Caution : MeterTone.Normal;

    /// <summary>The overlay's one line when collapsed: the item that matters most now.</summary>
    public string Headline
    {
        get
        {
            var focus = Progress.Items.FirstOrDefault(i => i.IsProblem) ?? Progress.Items.FirstOrDefault(i => !i.IsOver && i.Stage != ItemStage.Waiting)
                ?? Progress.Items[^1];
            return $"{focus.Title} · {(focus.Stalled ? "Slow" : focus.StageText)}";
        }
    }

    public string Started => $"Started {Progress.StartedAt.ToLocalTime():HH:mm}";

    public void Update(BatchProgress progress)
    {
        Progress = progress;
        Rows.Clear();
        foreach (var item in progress.Items) Rows.Add(new ItemRow(item));
        foreach (var name in new[] { nameof(Title), nameof(Summary), nameof(Fraction), nameof(Percent), nameof(Tone), nameof(Headline), nameof(Started) })
            OnPropertyChanged(name);
    }
}

/// <summary>Something offered for the next batch, with its tick and channel.</summary>
public sealed partial class CandidateRow(Candidate candidate) : ObservableObject
{
    public Candidate Candidate { get; } = candidate;

    [ObservableProperty]
    private bool _isSelected = true;

    [ObservableProperty]
    private bool _stable = candidate.Stable;

    public string Title => Candidate.Title;

    public string Versions => Candidate.From is { } from ? $"{from} → {Candidate.To}" : $"New · {Candidate.To}";

    public string KindText => Candidate.Kind switch
    {
        ItemKind.Helm => "Helm",
        ItemKind.Tool => "Tool",
        _ => "Promote",
    };

    public bool IsTool => Candidate.Kind == ItemKind.Tool;

    public string ChangesLine => Candidate.Changes.Count == 0 ? "Không có thay đổi mới." : string.Join("\n", Candidate.Changes.Take(3).Select(c => "• " + c))
        + (Candidate.Changes.Count > 3 ? $"\n… và {Candidate.Changes.Count - 3} thay đổi khác" : "");
}

public sealed class CheckRow(PreCheck check)
{
    public string Name => check.Name;

    public string Detail => check.Detail;

    public bool Ok => check.Ok;

    public bool Blocks => !check.Ok && check.Blocking;

    public bool Warns => !check.Ok && !check.Blocking;

    public Symbol Icon => check.Ok ? Symbol.CheckmarkCircle : check.Blocking ? Symbol.DismissCircle : Symbol.Warning;
}

public sealed class ToolRow(ToolVersions tool)
{
    public ToolVersions Tool { get; } = tool;

    public string Name => Tool.Name;

    public string Initial => Tool.Name[..1];

    public Avalonia.Media.IBrush Color => Avalonia.Media.Brush.Parse(Tool.Color);

    public string? Stable => Tool.Stable is { } s ? $"Stable {s}" : null;

    public string? Preview => Tool.Preview is { } p ? $"Preview {p}" : null;

    public bool HasStable => Tool.Stable is not null;

    public bool HasPreview => Tool.Preview is not null;

    public bool CanPromote => Tool.Preview is not null;

    public string Detail => Tool.Unreleased > 0
        ? $"{Tool.Unreleased} commit chưa phát hành → {Tool.NextVersion}"
        : "Không có gì mới từ lần phát hành trước.";

    public string Older => Tool.Older.Count == 0 ? "" : "Older: " + string.Join(" · ", Tool.Older);

    public bool HasOlder => Tool.Older.Count > 0;
}

public sealed class ReleaseRow(HelmRelease release)
{
    public string Version => "v" + release.Version;

    public string Date => release.Date.ToLocalTime().ToString("dd/MM/yyyy");

    public string Summary => release.Summary;

    public bool Latest => release.Latest;
}

public sealed class HistoryRow(HistoryEntry entry)
{
    public string Title => entry.Title;

    public string When => entry.At.ToLocalTime().ToString("dd/MM HH:mm") + " · " + BatchProgress.Minutes(entry.Took);

    public string Detail => entry.Detail;

    public bool Ok => entry.Ok;

    public Symbol Icon => entry.Ok ? Symbol.CheckmarkCircle : Symbol.DismissCircle;
}

public enum DeployTab
{
    Batch,
    Versions,
    History,
}

/// <summary>The Deploy page: the running batch and the next one, the versions out, the log.</summary>
public sealed partial class DeployViewModel : ObservableObject
{
    public DeployViewModel(BatchModel? running, IEnumerable<Candidate> candidates, IEnumerable<PreCheck> checks, IEnumerable<HelmRelease> releases,
        IEnumerable<ToolVersions> tools, IEnumerable<HistoryEntry> history, bool tokenSet = true)
    {
        Running = running;
        Candidates = new(candidates.Select(c => new CandidateRow(c)));
        Checks = new(checks.Select(c => new CheckRow(c)));
        Releases = new(releases.Select(r => new ReleaseRow(r)));
        Tools = new(tools.Select(t => new ToolRow(t)));
        History = new(history.Select(h => new HistoryRow(h)));
        TokenSet = tokenSet;
        foreach (var c in Candidates) c.PropertyChanged += (_, _) => OnPropertyChanged(nameof(StartText));
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBatchTab), nameof(IsVersionsTab), nameof(IsHistoryTab))]
    private DeployTab _tab;

    public bool IsBatchTab => Tab == DeployTab.Batch;

    public bool IsVersionsTab => Tab == DeployTab.Versions;

    public bool IsHistoryTab => Tab == DeployTab.History;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRunning), nameof(CountsLine))]
    private BatchModel? _running;

    public bool HasRunning => Running is not null;

    public bool TokenSet { get; }

    public ObservableCollection<CandidateRow> Candidates { get; }

    public ObservableCollection<CheckRow> Checks { get; }

    public ObservableCollection<ReleaseRow> Releases { get; }

    public ObservableCollection<ToolRow> Tools { get; }

    public ObservableCollection<HistoryRow> History { get; }

    public bool HasCandidates => Candidates.Count > 0;

    public bool Blocked => Checks.Any(c => c.Blocks);

    public bool CanStart => TokenSet && !Blocked && !HasRunning && Candidates.Any(c => c.IsSelected);

    public string StartText
    {
        get
        {
            var n = Candidates.Count(c => c.IsSelected);
            return n == 0 ? "Pick something to release" : $"Start batch · {n} item{(n == 1 ? "" : "s")}";
        }
    }

    /// <summary>The page's eyebrow: counts only.</summary>
    public string CountsLine
    {
        get
        {
            var parts = new List<string>();
            if (Running is { } r) parts.Add($"1 batch running · {r.Percent}");
            var ready = Candidates.Count;
            if (ready > 0) parts.Add($"{ready} ready to release");
            var previews = Tools.Count(t => t.CanPromote);
            if (previews > 0) parts.Add($"{previews} in preview");
            return string.Join(" · ", parts);
        }
    }

    public string LatestHelm => Releases.FirstOrDefault(r => r.Latest)?.Version ?? "—";

    /// <summary>Asks for the batch (the real one shows Helm's pattern prompt).</summary>
    public event EventHandler? StartRequested;

    public event EventHandler? OverlayRequested;

    [RelayCommand]
    private void Start() => StartRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void ShowOverlay() => OverlayRequested?.Invoke(this, EventArgs.Empty);
}

public enum OverlayCorner
{
    TopLeft,
    TopRight,
    BottomLeft,
    BottomRight,
}

/// <summary>The floating progress bar: one batch, open or shrunk to a ring; it moves by dragging or by a corner menu.</summary>
public sealed partial class DeployOverlayModel(BatchModel batch) : ObservableObject
{
    public BatchModel Batch { get; } = batch;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOpen))]
    private bool _isCollapsed;

    public bool IsOpen => !IsCollapsed;

    /// <summary>Asks the window to move to a corner of its monitor (dragging is the other way).</summary>
    public event EventHandler<OverlayCorner>? MoveRequested;

    public event EventHandler? OpenPageRequested;

    [RelayCommand]
    private void Toggle() => IsCollapsed = !IsCollapsed;

    [RelayCommand]
    private void MoveTo(OverlayCorner corner) => MoveRequested?.Invoke(this, corner);

    [RelayCommand]
    private void OpenPage() => OpenPageRequested?.Invoke(this, EventArgs.Empty);
}
