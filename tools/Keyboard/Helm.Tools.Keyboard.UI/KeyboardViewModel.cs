using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Helm.Typing;

namespace Helm.Tools.Keyboard;

/// <summary>A label a list shows (the page binds to this, whatever the value's type).</summary>
public interface IChoice
{
    string Label { get; }
}

public sealed record Choice<T>(T Value, string Label) : IChoice;

/// <summary>An app with a keyboard of its own, in the list on the page.</summary>
public sealed partial class KeyboardAppRow : ObservableObject
{
    private readonly KeyboardApps _apps;

    [ObservableProperty] private KeyboardMode _mode;

    public KeyboardAppRow(KeyboardApps apps, KeyboardAppMode app)
    {
        _apps = apps;
        App = app.App;
        _mode = app.Mode;
    }

    /// <summary>The stored key: a program file name, or "web:site" for a web site.</summary>
    public string App { get; }

    /// <summary>Whether this row is a web site rather than an app.</summary>
    public bool IsSite => App.StartsWith("web:", StringComparison.Ordinal);

    /// <summary>What the row shows: the site on its own ("facebook.com"), or the app's file name.</summary>
    public string Display => IsSite ? App["web:".Length..] : App;

    partial void OnModeChanged(KeyboardMode value) => _apps.Remember(App, value);
}

/// <summary>Helm Keyboard's page: the input method, switching, typing Vietnamese, excluded apps, the keyboard each app keeps.</summary>
public sealed partial class KeyboardViewModel : ObservableObject
{
    private readonly IKeyboardTool _tool;
    private readonly Action<Action> _post;
    private bool _loading;

    [ObservableProperty] private SwitchShortcut _shortcut;
    [ObservableProperty] private bool _includeChinese;
    [ObservableProperty] private bool _showIndicator;
    [ObservableProperty] private bool _playSound;
    [ObservableProperty] private bool _remoteGetsShortcut;
    [ObservableProperty] private bool _modernToneStyle;
    [ObservableProperty] private bool _spellCheck;
    [ObservableProperty] private bool _traceTyping;
    [ObservableProperty] private int _reportKeys;
    [ObservableProperty] private string _excludedApps = string.Empty;

    [ObservableProperty] private string _installDescription = string.Empty;
    [ObservableProperty] private string _installButton = "Install";
    [ObservableProperty] private bool _canInstall;
    [ObservableProperty] private bool _isInstalled;
    [ObservableProperty] private string? _problem;
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(InstallCommand), nameof(UninstallCommand), nameof(CleanUpCommand))]
    private bool _isBusy;

    public KeyboardViewModel(IKeyboardTool tool, Action<Action> post)
    {
        _tool = tool;
        _post = post;
        Load(tool.Settings);
        tool.Changed += (_, _) => _post(RefreshInstall);
        tool.AppsChanged += (_, _) => _post(RefreshApps);
        RefreshInstall();
        RefreshApps();
        RefreshReports();
    }

    public IReadOnlyList<Choice<SwitchShortcut>> Shortcuts { get; } =
    [
        new(SwitchShortcut.LeftCtrlShift, "Left Ctrl+Shift (press and let go)"),
        new(SwitchShortcut.RightCtrl, "Right Ctrl (press and let go)"),
    ];

    public IReadOnlyList<Choice<KeyboardMode>> Modes { get; } =
    [
        new(KeyboardMode.English, "English"),
        new(KeyboardMode.Vietnamese, "Vietnamese"),
        new(KeyboardMode.Chinese, "Chinese"),
    ];

    /// <summary>A Chinese keyboard (Sogou, Microsoft Pinyin) is in Windows' keyboard list.</summary>
    public bool HasChinese => _tool.HasChinese;

    public bool HasProblem => !string.IsNullOrWhiteSpace(Problem);

    public ObservableCollection<KeyboardAppRow> Apps { get; } = [];

    public bool HasApps => Apps.Count > 0;

    [RelayCommand(CanExecute = nameof(CanChangeInstall))]
    private async Task InstallAsync()
    {
        IsBusy = true;
        try { await _tool.InstallAsync(); }
        finally { IsBusy = false; RefreshInstall(); }
    }

    [RelayCommand(CanExecute = nameof(CanChangeInstall))]
    private async Task UninstallAsync()
    {
        IsBusy = true;
        try { await _tool.UninstallAsync(); }
        finally { IsBusy = false; RefreshInstall(); }
    }

    private bool CanChangeInstall() => !IsBusy;

    /// <summary>Old versions are left in Program Files: the line and "Clean up" show.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AllCleanedUp))]
    private bool _hasOldVersions;

    [ObservableProperty] private string _oldVersionsText = string.Empty;

    /// <summary>What the last clean-up did; empty before one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCleanUpResult), nameof(AllCleanedUp))]
    private string _cleanUpResult = string.Empty;

    public bool HasCleanUpResult => CleanUpResult.Length > 0;

    /// <summary>A clean-up removed the last old version: its result shows in place of the warning.</summary>
    public bool AllCleanedUp => !HasOldVersions && HasCleanUpResult;

    [RelayCommand(CanExecute = nameof(CanChangeInstall))]
    private async Task CleanUpAsync()
    {
        IsBusy = true;
        CleanUpResult = "Cleaning up…";
        try
        {
            CleanUpResult = Describe(await _tool.CleanUpOldAsync());
        }
        catch (Exception ex)
        {
            CleanUpResult = ex.Message;
        }
        finally
        {
            IsBusy = false;
            RefreshInstall();
        }
    }

    /// <summary>"Removed 2 old versions. 1 is still used by Code and explorer: close them, or restart Windows, then clean up again."</summary>
    internal static string Describe(KeyboardCleanUp done)
    {
        var removed = done.Removed switch { 0 => null, 1 => "Removed 1 old version.", var n => $"Removed {n} old versions." };
        if (done.Kept == 0) return removed ?? "Nothing to clean up.";
        var who = done.KeptBy.Count > 0 ? $"used by {string.Join(", ", done.KeptBy)}" : "in use";
        var kept = done.Kept == 1 ? $"1 is still {who}" : $"{done.Kept} are still {who}";
        return $"{(removed is null ? "" : removed + " ")}{kept}: close them, or restart Windows, then clean up again.";
    }

    [RelayCommand]
    private void Forget(KeyboardAppRow? row)
    {
        if (row is not null) _tool.Apps.Forget(row.App);
    }

    partial void OnProblemChanged(string? value) => OnPropertyChanged(nameof(HasProblem));
    partial void OnShortcutChanged(SwitchShortcut value) => Save(s => s.Shortcut = value);
    partial void OnIncludeChineseChanged(bool value) => Save(s => s.IncludeChinese = value);
    partial void OnShowIndicatorChanged(bool value) => Save(s => s.ShowIndicator = value);
    partial void OnPlaySoundChanged(bool value) => Save(s => s.PlaySound = value);
    partial void OnRemoteGetsShortcutChanged(bool value) => Save(s => s.RemoteGetsShortcut = value);
    partial void OnModernToneStyleChanged(bool value) => Save(s => s.ModernToneStyle = value);
    partial void OnSpellCheckChanged(bool value) => Save(s => s.SpellCheck = value);
    partial void OnTraceTypingChanged(bool value) => Save(s => s.TraceTyping = value);
    partial void OnReportKeysChanged(int value) => Save(s => s.ReportKeys = value);
    partial void OnExcludedAppsChanged(string value) => Save(s => s.ExcludedApps = ProcessExclusions.ParseLines(value));

    private void Load(KeyboardSettings s)
    {
        _loading = true;
        Shortcut = s.Shortcut;
        IncludeChinese = s.IncludeChinese;
        ShowIndicator = s.ShowIndicator;
        PlaySound = s.PlaySound;
        RemoteGetsShortcut = s.RemoteGetsShortcut;
        ModernToneStyle = s.ModernToneStyle;
        SpellCheck = s.SpellCheck;
        TraceTyping = s.TraceTyping;
        ReportKeys = KeyboardSettings.ReportKeyChoices.Contains(s.ReportKeys) ? s.ReportKeys : KeyboardSettings.ReportKeyChoices[0];
        ExcludedApps = string.Join(Environment.NewLine, s.ExcludedApps);
        _loading = false;
    }

    private void Save(Action<KeyboardSettings> apply)
    {
        if (!_loading) _tool.UpdateSettings(apply);
    }

    private void RefreshInstall()
    {
        var status = _tool.InstallStatus();
        IsInstalled = status.State is KeyboardInstallState.Installed or KeyboardInstallState.Outdated;
        CanInstall = status.State is KeyboardInstallState.NotInstalled or KeyboardInstallState.Outdated;
        InstallButton = status.State == KeyboardInstallState.Outdated ? "Update" : "Install";
        InstallDescription = status.State switch
        {
            KeyboardInstallState.NotBundled => "This build of the tool does not carry the input method, so it cannot be installed from here.",
            KeyboardInstallState.NotInstalled => "Not installed. Installing makes Helm Keyboard the English keyboard (in place of US) and turns off Windows' own Ctrl+Shift and Alt+Shift.",
            KeyboardInstallState.Outdated => "Installed. A newer version came with this update of the tool.",
            _ => "Installed as the English keyboard. Removing it gives English its US keyboard back.",
        };
        HasOldVersions = status.OldVersionsInUse > 0;
        OldVersionsText = status.OldVersionsInUse == 1 ? "1 old version of Helm Keyboard is still on this PC" : $"{status.OldVersionsInUse} old versions of Helm Keyboard are still on this PC";
        Problem = _tool.Problem;
        OnPropertyChanged(nameof(HasChinese));
    }

    // Typing reports

    /// <summary>What went wrong, typed by the user before making a report.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreateReportCommand))]
    private string _reportNote = string.Empty;

    /// <summary>What the last "Make report" did; empty before one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasReportResult))]
    private string _reportResult = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreateReportCommand))]
    private bool _isMakingReport;

    public bool HasReportResult => ReportResult.Length > 0;

    public IReadOnlyList<Choice<int>> ReportKeyChoices { get; } = KeyboardSettings.ReportKeyChoices.Select(n => new Choice<int>(n, $"{n:N0} keys")).ToList();

    /// <summary>The last few reports, newest first.</summary>
    public ObservableCollection<TypingReportRow> Reports { get; } = [];

    public bool HasReports => Reports.Count > 0;

    private const int ReportsShown = 5;

    [RelayCommand(CanExecute = nameof(CanCreateReport))]
    private async Task CreateReportAsync()
    {
        IsMakingReport = true;
        try
        {
            var report = await _tool.CreateReportAsync(ReportNote);
            if (report is null)
            {
                ReportResult = TraceTyping
                    ? "Nothing typed was written down yet. Type in an app, then make the report."
                    : "Turn on \"Write down what I type\" first, then type in an app.";
                return;
            }
            ReportNote = string.Empty;
            ReportResult = $"Saved: {report.TypedKeys} typed keys. Ask Claude to check the typing report.";
            RefreshReports();
        }
        catch (Exception ex)
        {
            ReportResult = $"Could not make the report: {ex.Message}";
        }
        finally
        {
            IsMakingReport = false;
        }
    }

    private bool CanCreateReport() => !IsMakingReport && ReportNote.Trim().Length > 0;

    private void RefreshReports()
    {
        Reports.Clear();
        foreach (var report in _tool.Reports().Take(ReportsShown)) Reports.Add(new TypingReportRow(report));
        OnPropertyChanged(nameof(HasReports));
    }

    private void RefreshApps()
    {
        Apps.Clear();
        foreach (var app in _tool.Apps.All()) Apps.Add(new KeyboardAppRow(_tool.Apps, app));
        OnPropertyChanged(nameof(HasApps));
    }
}

/// <summary>Helm Keyboard as its page sees it (KeyboardBackground in Helm; a pretend one in the Gallery).</summary>
public interface IKeyboardTool
{
    KeyboardSettings Settings { get; }

    void UpdateSettings(Action<KeyboardSettings> change);

    KeyboardApps Apps { get; }

    bool HasChinese { get; }

    string? Problem { get; }

    KeyboardInstallStatus InstallStatus();

    Task<bool> InstallAsync();

    Task<bool> UninstallAsync();

    /// <summary>Deletes the old versions in Program Files that no open app uses, each folder whole or not at all.</summary>
    Task<KeyboardCleanUp> CleanUpOldAsync();

    /// <summary>Installed, updated, removed, or <see cref="Problem"/> changed (any thread).</summary>
    event EventHandler? Changed;

    /// <summary>The keyboard of an app or site changed, here or on another PC (any thread).</summary>
    event EventHandler? AppsChanged;

    /// <summary>
    /// Writes down what the input method did for the last typed keys (as many as the settings say), with the user's note; null when the trace is
    /// off or empty.
    /// </summary>
    Task<TypingReportInfo?> CreateReportAsync(string note);

    /// <summary>The typing reports, newest first.</summary>
    IReadOnlyList<TypingReportInfo> Reports();

    /// <summary>The folder the reports are in.</summary>
    string ReportsDirectory { get; }
}

/// <summary>A report in the list on the page: when, and the note.</summary>
public sealed record TypingReportRow(TypingReportInfo Report)
{
    public string When => Report.Created.ToLocalTime().ToString("dd/MM HH:mm");

    public string Note => Report.Note.Length == 0 ? "(no note)" : Report.Note;
}

/// <summary>A report of a typing problem: its id (the file name), when, the user's note, how much it holds.</summary>
public sealed record TypingReportInfo(string Id, DateTimeOffset Created, string Note, int Events, int TypedKeys);
