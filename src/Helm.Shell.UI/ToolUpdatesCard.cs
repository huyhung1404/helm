using System.Collections.ObjectModel;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Helm.General;

/// <summary>
/// One tool in General → Updates: its picture, name and version on the left, its state as a tag on the right, and
/// under them whether it updates on its own and, when a version is offered, "Update".
/// </summary>
public sealed partial class ToolUpdateRow : ObservableObject
{
    private readonly IToolUpdates _updates;
    private bool _loading;

    public ToolUpdateRow(IToolUpdates updates, ToolUpdateLine line, IImage? image)
    {
        _updates = updates;
        Line = line;
        Image = image;
        _loading = true;
        AutoUpdate = line.AutoUpdate;
        _loading = false;
    }

    public ToolUpdateLine Line { get; }

    public string Id => Line.Id;

    public string Name => Line.Name;

    /// <summary>The tool's own icon (as in the menu); null for a tool not in the menu yet: its initial is shown.</summary>
    public IImage? Image { get; }

    public bool HasImage => Image is not null;

    public string Initial => Line.Name.Length > 0 ? char.ToUpperInvariant(Line.Name[0]).ToString() : "?";

    public string VersionText => Line.Version is { } v ? $"Version {v}" : "Not running yet";

    /// <summary>The state in two or three words, for the tag.</summary>
    public string StateText => Line.Kind switch
    {
        ToolUpdateKind.UpToDate => "Up to date",
        ToolUpdateKind.Available => $"{Line.Target} is out",
        ToolUpdateKind.WaitsForRestart => $"{Line.Target} ready",
        ToolUpdateKind.Problem => "Needs a look",
        ToolUpdateKind.Development => "Developer mode",
        _ => "Not checked",
    };

    public string? Detail => Line.Detail;

    /// <summary>The second line: version and state, then what to know ("v0.1.1 · Up to date · Updated at 13:54…").</summary>
    public string StatusLine => string.Join(" · ", new[] { Line.Version is { } v ? $"v{v}" : "Not running yet", StateText, Line.Detail }
        .Where(part => !string.IsNullOrWhiteSpace(part)));

    public bool HasDetail => !string.IsNullOrWhiteSpace(Line.Detail);

    public bool IsOk => Line.Kind == ToolUpdateKind.UpToDate;

    public bool IsNews => Line.Kind is ToolUpdateKind.Available or ToolUpdateKind.WaitsForRestart;

    public bool IsProblem => Line.Kind == ToolUpdateKind.Problem;

    /// <summary>Whether updating is up to this switch (not for a tool in developer mode).</summary>
    public bool CanChooseAuto => Line.Kind != ToolUpdateKind.Development;

    public bool CanUpdate => Line.Kind == ToolUpdateKind.Available;

    [ObservableProperty]
    private bool _autoUpdate;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UpdateLabel))]
    [NotifyCanExecuteChangedFor(nameof(UpdateCommand))]
    private bool _isUpdating;

    public string UpdateLabel => IsUpdating ? "Updating…" : "Update";

    partial void OnAutoUpdateChanged(bool value)
    {
        if (!_loading) _updates.SetAutoUpdate(Id, value);
    }

    [RelayCommand(CanExecute = nameof(CanRunUpdate))]
    private async Task UpdateAsync()
    {
        IsUpdating = true;
        try
        {
            await _updates.UpdateNowAsync(Id).ConfigureAwait(true);
        }
        finally
        {
            IsUpdating = false;
        }
    }

    private bool CanRunUpdate() => !IsUpdating;
}

/// <summary>
/// General → Updates' "Tools" card, under Helm's own update: one row per packaged tool, when the last check was,
/// "Check now", and "Restart Helm" when a new tool or version is waiting (a PC).
/// </summary>
public sealed partial class ToolUpdatesCard : ObservableObject
{
    private readonly IToolUpdates _updates;
    private readonly Func<string, IImage?> _icon;

    /// <param name="icon">A tool's icon by its id (the menu's), null when it has none yet.</param>
    public ToolUpdatesCard(IToolUpdates updates, Func<string, IImage?> icon)
    {
        _updates = updates;
        _icon = icon;
        _updates.Changed += (_, _) => Dispatcher.UIThread.Post(Refresh);
        Refresh();
    }

    public ObservableCollection<ToolUpdateRow> Rows { get; } = [];

    public bool HasRows => Rows.Count > 0;

    [ObservableProperty] private string _summary = "";

    [ObservableProperty] private bool _summaryIsProblem;

    [ObservableProperty] private string _checkedLine = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CheckLabel))]
    [NotifyCanExecuteChangedFor(nameof(CheckCommand))]
    private bool _isChecking;

    public string CheckLabel => IsChecking ? "Checking…" : "Check now";

    /// <summary>Something waits for a restart and Helm can restart from here.</summary>
    [ObservableProperty] private bool _canRestartNow;

    /// <summary>Something waits, and this platform starts it when Helm next opens.</summary>
    [ObservableProperty] private bool _startsNextTime;

    public void Refresh()
    {
        var lines = _updates.Lines;
        // Rows are made again only when something changed: a switch being turned keeps its place.
        if (Rows.Count != lines.Count || Rows.Zip(lines).Any(p => p.First.Line != p.Second))
        {
            Rows.Clear();
            foreach (var line in lines) Rows.Add(new ToolUpdateRow(_updates, line, _icon(line.Id)));
        }
        var waiting = lines.Count(l => l.Kind == ToolUpdateKind.WaitsForRestart);
        var offered = lines.Count(l => l.Kind == ToolUpdateKind.Available);
        var problems = lines.Count(l => l.Kind == ToolUpdateKind.Problem);
        Summary = IsChecking ? "Checking…"
            : _updates.LastError is { } error ? $"Could not check: {error}"
            : waiting > 0 ? (waiting == 1 ? "1 tool waits for a restart" : $"{waiting} tools wait for a restart")
            : offered > 0 ? (offered == 1 ? "1 update to install" : $"{offered} updates to install")
            : problems > 0 ? (problems == 1 ? "1 tool needs a look" : $"{problems} tools need a look")
            : _updates.LastChecked is null ? "Not checked yet"
            : "All up to date";
        // Red only when the line itself is about something wrong.
        SummaryIsProblem = !IsChecking && (_updates.LastError is not null || waiting == 0 && offered == 0 && problems > 0);
        var channel = _updates.Channel == "preview" ? "Preview" : "Stable";
        CheckedLine = _updates.LastChecked is { } at
            ? $"Checked {at.ToLocalTime():HH:mm} · {channel} channel"
            : $"Checks soon after Helm starts, then every 6 hours · {channel}";
        CanRestartNow = waiting > 0 && _updates.CanRestart;
        StartsNextTime = waiting > 0 && !_updates.CanRestart;
        OnPropertyChanged(nameof(HasRows));
    }

    [RelayCommand(CanExecute = nameof(CanCheck))]
    private async Task CheckAsync()
    {
        IsChecking = true;
        Refresh();
        try
        {
            await _updates.CheckAsync().ConfigureAwait(true);
        }
        finally
        {
            IsChecking = false;
            Refresh();
        }
    }

    private bool CanCheck() => !IsChecking;

    [RelayCommand]
    private Task RestartAsync() => _updates.RestartAsync();
}
