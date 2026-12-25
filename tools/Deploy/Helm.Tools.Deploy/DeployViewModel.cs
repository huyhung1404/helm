using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FluentIcons.Common;

namespace Helm.Tools.Deploy;

/// <summary>One item of a running batch, as the page and the overlay show it.</summary>
public sealed class ItemRow(ItemProgress item) : ObservableObject
{
    public ItemProgress Item { get; private set; } = item;

    /// <summary>The same item further on: the row stays, so its track moves on from where it was.</summary>
    public void Update(ItemProgress item)
    {
        if (item == Item) return;
        Item = item;
        OnPropertyChanged(string.Empty);
    }

    public Avalonia.Media.IBrush Color => Avalonia.Media.Brush.Parse(Voyage.ColourOf(Item.Key));

    public double Position => Deploy.Voyage.PositionOf(Item);

    public string TrackName => $"{Title}: {StageText}";

    public string Title => Item.Title;

    public string KindText => Item.Kind switch
    {
        ItemKind.Helm => "Helm",
        ItemKind.Tool => "Tool",
        _ => "Lên stable",
    };

    /// <summary>The stage, and "Slow" when the running step takes far longer than usual.</summary>
    public string StageText => Item.Stalled ? "Chậm" : Item.StageText;

    public string StepLine => Item.Stage switch
    {
        ItemStage.Done => "Đã phát hành và kiểm tra chữ ký",
        ItemStage.Waiting => "Đợi Helm phát hành xong",
        _ => Item.StepLine + (Item.Remaining is { } r && !Item.IsOver ? $" · còn ~{BatchProgress.Minutes(r)}" : ""),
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

    /// <summary>
    /// The icon breathes (opacity) while CI works on the item. It does not turn: a turning arrow looked silly (Anh, 15/12).
    /// </summary>
    public bool IsWorking => Item.Stage is ItemStage.Building or ItemStage.Publishing && !Item.Stalled;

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

    /// <summary>The scene's ships.</summary>
    [ObservableProperty]
    private IReadOnlyList<VoyageItem> _voyage = [];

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
            return $"{focus.Title} · {(focus.Stalled ? "Chậm" : focus.StageText)}";
        }
    }

    /// <summary>The scene's eyebrow.</summary>
    public string Phase => !Progress.IsOver ? "Đang chạy" : Progress.Items.All(i => i.Stage == ItemStage.Done) ? "Đã ra hết" : "Đã kết thúc";

    public string Started => $"Bắt đầu {Progress.StartedAt.ToLocalTime():HH:mm}";

    public bool IsOver => Progress.IsOver;

    /// <summary>Over, with runs that failed: they can run again.</summary>
    public bool CanRerun => Progress.CanRerun;

    public void Update(BatchProgress progress)
    {
        Progress = progress;
        if (Rows.Select(r => r.Item.Key).SequenceEqual(progress.Items.Select(i => i.Key)))
        {
            for (var i = 0; i < Rows.Count; i++) Rows[i].Update(progress.Items[i]);
        }
        else
        {
            Rows.Clear();
            foreach (var item in progress.Items) Rows.Add(new ItemRow(item));
        }
        Voyage = progress.Items.Select(Deploy.Voyage.Of).ToList();
        foreach (var name in new[] { nameof(Title), nameof(Summary), nameof(Fraction), nameof(Percent), nameof(Tone), nameof(Headline), nameof(Started), nameof(IsOver), nameof(Phase), nameof(CanRerun) })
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

    public string From => Candidate.From ?? "Mới";

    public string To => Candidate.To;

    public string Initial => Candidate.Title[..1];

    public Avalonia.Media.IBrush Color => Avalonia.Media.Brush.Parse(Voyage.ColourOf(Candidate.Key));

    public string KindText => Candidate.Kind switch
    {
        ItemKind.Helm => "Helm",
        ItemKind.Tool => "Tool",
        _ => "Lên stable",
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

/// <param name="canPromote">The preview is offered in the next batch (its promotion is a candidate).</param>
public sealed class ToolRow(ToolVersions tool, bool canPromote)
{
    public ToolVersions Tool { get; } = tool;

    public string Name => Tool.Name;

    public string Initial => Tool.Name[..1];

    public Avalonia.Media.IBrush Color => Avalonia.Media.Brush.Parse(Tool.Color);

    public string Next => Tool.NextVersion ?? "—";

    public string Preview => Tool.Preview ?? "—";

    public string Stable => Tool.Stable ?? "—";

    public bool HasNext => Tool.NextVersion is not null;

    public bool HasStable => Tool.Stable is not null;

    public bool HasPreview => Tool.Preview is not null;

    public bool CanPromote => canPromote;

    public string Detail => Tool.Unreleased > 0
        ? $"{Tool.Unreleased} commit chưa phát hành."
        : "Không có gì mới từ lần phát hành trước.";

    public string Older => Tool.Older.Count == 0 ? "" : "Bản cũ: " + string.Join(" · ", Tool.Older);

    public bool HasOlder => Tool.Older.Count > 0;
}

public sealed class ReleaseRow(HelmRelease release)
{
    public string Version => "v" + release.Version;

    public string Date => release.Date.ToLocalTime().ToString("dd/MM/yyyy");

    public string Summary => release.Summary;

    public bool Latest => release.Latest;
}

/// <param name="longest">The longest batch in the log: the bars are drawn against it.</param>
/// <param name="day">The day's heading, on the first entry of a day.</param>
public sealed class HistoryRow(HistoryEntry entry, TimeSpan longest, string? day)
{
    public HistoryEntry Entry => entry;

    public string? Day => day;

    public bool HasDay => day is not null;

    public string Took => BatchProgress.Minutes(entry.Took);

    public double Share => longest > TimeSpan.Zero ? entry.Took / longest : 0;

    public MeterTone Tone => entry.Ok ? MeterTone.Normal : MeterTone.Danger;

    public static IReadOnlyList<HistoryRow> Of(IEnumerable<HistoryEntry> entries)
    {
        var all = entries.ToList();
        var longest = all.Select(e => e.Took).DefaultIfEmpty().Max();
        DateTime? last = null;
        return all.Select(e =>
        {
            var date = e.At.ToLocalTime().Date;
            var row = new HistoryRow(e, longest, date == last ? null : date.ToString("dd/MM/yyyy"));
            last = date;
            return row;
        }).ToList();
    }

    public string Title => entry.Title;

    public string When => entry.At.ToLocalTime().ToString("HH:mm");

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

/// <summary>What the page shows after a refresh.</summary>
/// <param name="Problem">Why nothing can be released now (no repository folder…); null when fine.</param>
public sealed record DeployData(IReadOnlyList<Candidate> Candidates, IReadOnlyList<PreCheck> Checks, IReadOnlyList<HelmRelease> Releases,
    IReadOnlyList<ToolVersions> Tools, IReadOnlyList<HistoryEntry> History, string? Problem);

/// <summary>The real Deploy behind the page (the Gallery has none: its data is made up).</summary>
public interface IDeployBackend
{
    string Repository { get; }

    bool Sandbox { get; }

    bool TokenSet { get; }

    string? RepoFolder { get; set; }

    BatchModel? Running { get; }

    /// <summary>The running batch as last read (any thread), for agents; by default what the page shows.</summary>
    BatchProgress? Progress => Running?.Progress;

    bool IsRunning { get; }

    /// <summary>The running batch changed (UI thread).</summary>
    event EventHandler? Changed;

    Task<DeployData> LoadAsync(CancellationToken ct = default);

    /// <summary>Starts a batch; what went wrong, "" when cancelled, null when it runs.</summary>
    Task<string?> StartAsync(IReadOnlyList<CandidateRow> picked);

    /// <summary>Runs what failed in the last batch again (a new pattern); answers like <see cref="StartAsync"/>.</summary>
    Task<string?> RerunAsync() => Task.FromResult<string?>("Không có phần nào hỏng để chạy lại.");

    void Stop();

    void ShowOverlay();

    void OpenTokenSettings();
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
        Tools = new(tools.Select(ToolRowOf));
        History = new(HistoryRow.Of(history));
        TokenSet = tokenSet;
        foreach (var c in Candidates) c.PropertyChanged += (_, _) => OnCandidateChanged();
    }

    /// <summary>The real page: empty until <see cref="RefreshCommand"/> has run.</summary>
    public DeployViewModel(IDeployBackend backend) : this(backend.Running, [], [], [], [], [], backend.TokenSet)
    {
        Backend = backend;
        _repoFolder = backend.RepoFolder ?? "";
        backend.Changed += (_, _) =>
        {
            Running = backend.Running;
            OnPropertyChanged(nameof(CanStart));
            OnPropertyChanged(nameof(IsRunningNow));
            OnPropertyChanged(nameof(CountsLine));
        };
    }

    public IDeployBackend? Backend { get; }

    public bool IsLive => Backend is not null;

    /// <summary>The repository folder (the real page).</summary>
    [ObservableProperty]
    private string _repoFolder = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMessage))]
    private string _message = "";

    [ObservableProperty]
    private bool _messageIsProblem;

    public bool HasMessage => Message.Length > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStart))]
    private bool _isBusy;

    /// <summary>Asking "stop the batch?" (a second press stops).</summary>
    [ObservableProperty]
    private bool _confirmStop;

    public bool IsRunningNow => Backend?.IsRunning ?? HasRunning;

    public bool ShowTokenButton => IsLive && !(Backend?.TokenSet ?? true);

    public string RepositoryLine => Backend is { } b ? (b.Sandbox ? $"{b.Repository} · repo thử (chế độ dev)" : b.Repository) : "";

    /// <summary>Asks the view for a folder picker.</summary>
    public event EventHandler? ChooseFolderRequested;

    private ToolRow ToolRowOf(ToolVersions t) => new(t, Candidates.Any(c => c.Candidate.Key == t.Id + ":stable"));

    private void OnCandidateChanged()
    {
        foreach (var name in new[] { nameof(StartText), nameof(CanStart), nameof(AtDock), nameof(DockTitle) }) OnPropertyChanged(name);
    }

    /// <summary>The scene while nothing runs: the releases picked, at the dock.</summary>
    public IReadOnlyList<VoyageItem> AtDock => Candidates.Where(c => c.IsSelected).Select(c => Voyage.Of(c.Candidate)).ToList();

    public string DockTitle => Candidates.Count(c => c.IsSelected) switch
    {
        0 => HasCandidates ? "Chọn bản để phát hành" : "Bến đang trống",
        var n => $"{n} tàu ở bến",
    };

    /// <summary>The checks in one line, for the scene.</summary>
    public string ChecksLine
    {
        get
        {
            if (Checks.Count == 0) return "";
            var (blocks, warns) = (Checks.Count(c => c.Blocks), Checks.Count(c => c.Warns));
            return blocks > 0 ? $"Chưa sẵn sàng · {blocks} mục không đạt"
                : warns > 0 ? $"Sẵn sàng · {warns} cảnh báo" : $"Sẵn sàng · đạt {Checks.Count}/{Checks.Count}";
        }
    }

    public bool ChecksOk => Checks.Count > 0 && !Blocked;

    public bool HasChecks => Checks.Count > 0;

    /// <summary>Versions → Promote: only this promotion picked, on the Batch tab (nothing starts by itself).</summary>
    [RelayCommand]
    private void Promote(ToolRow tool)
    {
        foreach (var c in Candidates) c.IsSelected = c.Candidate.Key == tool.Tool.Id + ":stable";
        Tab = DeployTab.Batch;
    }

    public bool HasHistory => History.Count > 0;

    public string HistoryCount => History.Count.ToString();

    public string HistoryOk => History.Count == 0 ? "—" : $"{100 * History.Count(h => h.Ok) / History.Count}%";

    public string HistoryAverage => History.Where(h => h.Ok).Select(h => h.Entry.Took.TotalMinutes).ToList() is { Count: > 0 } all
        ? BatchProgress.Minutes(TimeSpan.FromMinutes(all.Average())) : "—";

    [RelayCommand]
    public async Task RefreshAsync()
    {
        if (Backend is null || IsBusy) return;
        IsBusy = true;
        Say("Đang đọc repo và GitHub…", false);
        try
        {
            var data = await Backend.LoadAsync();
            Replace(Candidates, data.Candidates.Select(c => new CandidateRow(c)));
            foreach (var c in Candidates) c.PropertyChanged += (_, _) => OnCandidateChanged();
            Replace(Checks, data.Checks.Select(c => new CheckRow(c)));
            Replace(Releases, data.Releases.Select(r => new ReleaseRow(r)));
            Replace(Tools, data.Tools.Select(ToolRowOf));
            Replace(History, HistoryRow.Of(data.History));
            Say(data.Problem ?? (data.Candidates.Count == 0 ? "Không có gì mới để phát hành." : ""), data.Problem is not null);
        }
        catch (Exception e)
        {
            Say("Không đọc được: " + e.Message, true);
        }
        finally
        {
            IsBusy = false;
            foreach (var name in new[] { nameof(HasCandidates), nameof(Blocked), nameof(CanStart), nameof(StartText), nameof(CountsLine), nameof(LatestHelm), nameof(ShowTokenButton),
                nameof(AtDock), nameof(DockTitle), nameof(ChecksLine), nameof(ChecksOk), nameof(HasChecks), nameof(HasHistory), nameof(HistoryCount), nameof(HistoryOk), nameof(HistoryAverage) })
                OnPropertyChanged(name);
        }
    }

    [RelayCommand]
    private async Task SaveFolderAsync()
    {
        if (Backend is null) return;
        Backend.RepoFolder = RepoFolder.Trim();
        await RefreshAsync();
    }

    [RelayCommand]
    private void ChooseFolder() => ChooseFolderRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void Stop()
    {
        if (!ConfirmStop)
        {
            ConfirmStop = true;
            return;
        }
        ConfirmStop = false;
        Backend?.Stop();
    }

    [RelayCommand]
    private void OpenTokenSettings() => Backend?.OpenTokenSettings();

    private void Say(string text, bool problem)
    {
        Message = text;
        MessageIsProblem = problem;
    }

    private static void Replace<T>(ObservableCollection<T> target, IEnumerable<T> items)
    {
        target.Clear();
        foreach (var i in items) target.Add(i);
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

    public bool CanStart => (Backend?.TokenSet ?? TokenSet) && !Blocked && !IsBusy && !IsRunningNow && Candidates.Any(c => c.IsSelected);

    public string StartText
    {
        get
        {
            var n = Candidates.Count(c => c.IsSelected);
            return n == 0 ? "Chọn thứ cần phát hành" : $"Bắt đầu lô · {n} mục";
        }
    }

    /// <summary>The page's eyebrow: counts only.</summary>
    public string CountsLine
    {
        get
        {
            var parts = new List<string>();
            if (Running is { IsOver: false } r) parts.Add($"1 lô đang chạy · {r.Percent}");
            var ready = Candidates.Count;
            if (ready > 0) parts.Add($"{ready} bản sẵn sàng");
            var previews = Tools.Count(t => t.CanPromote);
            if (previews > 0) parts.Add($"{previews} bản preview");
            return string.Join(" · ", parts);
        }
    }

    public string LatestHelm => Releases.FirstOrDefault(r => r.Latest)?.Version ?? "—";

    /// <summary>Asks for the batch (the real one shows Helm's pattern prompt).</summary>
    public event EventHandler? StartRequested;

    public event EventHandler? OverlayRequested;

    [RelayCommand]
    private Task StartAsync()
    {
        StartRequested?.Invoke(this, EventArgs.Empty);
        return RunAsync("Đang tạo commit release, rồi Helm hỏi hình…", b => b.StartAsync(Candidates.Where(c => c.IsSelected).ToList()),
            "Đã huỷ: không có gì được đẩy lên.");
    }

    /// <summary>What failed runs again, in the same runs on GitHub: Helm asks for the pattern, nothing is committed or pushed.</summary>
    [RelayCommand]
    private Task RerunAsync() =>
        RunAsync("Helm hỏi hình để chạy lại phần hỏng…", b => b.RerunAsync(), "Đã huỷ: không chạy lại gì.");

    /// <summary>Starts a batch through the backend and says how it went.</summary>
    private async Task RunAsync(string asking, Func<IDeployBackend, Task<string?>> start, string cancelled)
    {
        if (Backend is null || IsBusy) return;
        IsBusy = true;
        Say(asking, false);
        string? problem;
        try
        {
            problem = await start(Backend);
        }
        finally
        {
            IsBusy = false;
        }
        if (problem is null)
        {
            Say("Lô đang chạy. Helm tự duyệt từng mục khi run của nó chờ duyệt.", false);
            Running = Backend.Running;
            OnPropertyChanged(nameof(IsRunningNow));
            OnPropertyChanged(nameof(CanStart));
        }
        else
        {
            Say(problem.Length == 0 ? cancelled : problem, problem.Length > 0);
        }
    }

    [RelayCommand]
    private void ShowOverlay()
    {
        OverlayRequested?.Invoke(this, EventArgs.Empty);
        Backend?.ShowOverlay();
    }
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

    public event EventHandler? CloseRequested;

    [RelayCommand]
    private void Close() => CloseRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void Toggle() => IsCollapsed = !IsCollapsed;

    [RelayCommand]
    private void MoveTo(OverlayCorner corner) => MoveRequested?.Invoke(this, corner);

    [RelayCommand]
    private void OpenPage() => OpenPageRequested?.Invoke(this, EventArgs.Empty);
}
