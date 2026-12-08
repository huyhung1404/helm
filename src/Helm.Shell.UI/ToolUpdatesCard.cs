using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Helm.General;

/// <summary>
/// General → Updates' "Tools" card, under Helm's own update: each packaged tool's version, what waits for a restart,
/// when the last check was, "Check now", and "Restart Helm" when a new tool or version is waiting (a PC).
/// </summary>
public sealed partial class ToolUpdatesCard : ObservableObject
{
    private readonly IToolUpdates _updates;

    public ToolUpdatesCard(IToolUpdates updates)
    {
        _updates = updates;
        _updates.Changed += (_, _) => Dispatcher.UIThread.Post(Refresh);
        Refresh();
    }

    public ObservableCollection<ToolUpdateLine> Lines { get; } = [];

    public bool HasLines => Lines.Count > 0;

    [ObservableProperty] private string _summary = "";

    [ObservableProperty] private bool _summaryIsProblem;

    [ObservableProperty] private string _checkedLine = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CheckCommand))]
    private bool _isChecking;

    /// <summary>Something waits for a restart and Helm can restart from here.</summary>
    [ObservableProperty] private bool _canRestartNow;

    /// <summary>Something waits, and this platform starts it when Helm next opens.</summary>
    [ObservableProperty] private bool _startsNextTime;

    public void Refresh()
    {
        Lines.Clear();
        foreach (var line in _updates.Lines) Lines.Add(line);
        var waiting = Lines.Count(l => l.WaitsForRestart);
        var problems = Lines.Count(l => l.IsProblem);
        SummaryIsProblem = _updates.LastError is not null || problems > 0;
        Summary = IsChecking ? "Checking…"
            : _updates.LastError is { } error ? $"Could not check: {error}"
            : waiting > 0 ? (waiting == 1 ? "1 tool waits for a restart" : $"{waiting} tools wait for a restart")
            : problems > 0 ? (problems == 1 ? "1 tool needs a look" : $"{problems} tools need a look")
            : _updates.LastChecked is null ? "Not checked yet"
            : "Up to date";
        var channel = _updates.Channel == "preview" ? "Preview" : "Stable";
        CheckedLine = _updates.LastChecked is { } at
            ? $"Checked at {at.ToLocalTime():HH:mm} · {channel} channel, the same as Helm's"
            : $"Checked soon after Helm starts, then every 6 hours · {channel} channel, the same as Helm's";
        CanRestartNow = waiting > 0 && _updates.CanRestart;
        StartsNextTime = waiting > 0 && !_updates.CanRestart;
        OnPropertyChanged(nameof(HasLines));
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
