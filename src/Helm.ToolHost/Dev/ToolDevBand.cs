using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace Helm.ToolHost.Dev;

/// <summary>
/// The DEV band above a tool's page in developer mode: that it runs a build of its source on test data, the state of
/// the last build (its errors, click for all), and Rebuild, Reset test data and Turn off.
/// </summary>
internal sealed class ToolDevBand : Border
{
    private static readonly IBrush Amber = new SolidColorBrush(Color.Parse("#F5A524"));
    private static readonly IBrush AmberBack = new SolidColorBrush(Color.Parse("#F5A524"), 0.14);
    private static readonly IBrush Red = new SolidColorBrush(Color.Parse("#E5484D"));
    private static readonly IBrush RedBack = new SolidColorBrush(Color.Parse("#E5484D"), 0.16);

    private readonly ToolDeveloper _developer;
    private readonly TextBlock _state = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly SelectableTextBlock _errors = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, IsVisible = false, Margin = new Thickness(0, 6, 0, 0) };
    private readonly Button _showErrors = new() { Classes = { "chip" }, Content = "All errors", IsVisible = false };
    private readonly Button _reset = new() { Classes = { "chip" }, Content = "Reset test data" };
    private readonly Button _release = new() { Classes = { "chip" }, Content = "Release…" };
    private readonly StackPanel _releaseAsk = new() { Spacing = 6, Margin = new Thickness(0, 8, 0, 0), IsVisible = false };
    private readonly TextBox _version = new() { Width = 120, VerticalAlignment = VerticalAlignment.Center };
    private readonly Grid _releaseLine = new() { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 10, Margin = new Thickness(0, 6, 0, 0), IsVisible = false };
    private readonly SelectableTextBlock _releaseText = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel _releaseButtons = new() { Orientation = Orientation.Horizontal, Spacing = 6 };
    private DispatcherTimer? _confirmReset;

    public ToolDevBand(ToolDevSession session, ToolDeveloper developer)
    {
        Session = session;
        _developer = developer;
        Padding = new Thickness(14, 8);
        var pill = new Border
        {
            Background = Amber,
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(6, 1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = "DEV", FontSize = 11, FontWeight = FontWeight.Bold, Foreground = Brushes.Black },
        };
        var rebuild = new Button { Classes = { "chip" }, Content = "Rebuild" };
        rebuild.Click += (_, _) => _ = session.RebuildAsync();
        _reset.Click += (_, _) => OnReset();
        var off = new Button { Classes = { "chip" }, Content = "Turn off developer mode" };
        off.Click += async (_, _) =>
        {
            off.IsEnabled = false;
            await developer.TurnOffAsync(session.Id).ConfigureAwait(true);
        };
        _showErrors.Click += (_, _) =>
        {
            _errors.IsVisible = !_errors.IsVisible;
            _showErrors.Content = _errors.IsVisible ? "Hide errors" : "All errors";
        };
        _release.Click += (_, _) => AskRelease();
        AutomationProperties.SetName(_release, "Release the tool");
        AutomationProperties.SetName(_version, "Version to release");
        AutomationProperties.SetName(rebuild, "Rebuild the tool");
        AutomationProperties.SetName(_reset, "Reset the tool's test data");
        AutomationProperties.SetName(off, "Turn off developer mode");

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { _showErrors, rebuild, _reset, _release, off } };
        var line = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 10 };
        line.Children.Add(pill);
        Grid.SetColumn(_state, 1);
        line.Children.Add(_state);
        Grid.SetColumn(buttons, 2);
        line.Children.Add(buttons);
        BuildReleaseAsk();
        _releaseLine.Children.Add(_releaseText);
        Grid.SetColumn(_releaseButtons, 1);
        _releaseLine.Children.Add(_releaseButtons);
        Child = new StackPanel { Children = { line, _errors, _releaseAsk, _releaseLine } };
        Show();
    }

    /// <summary>The question before a release: which version, and what Helm will do (a push is the user's own act).</summary>
    private void BuildReleaseAsk()
    {
        var go = new Button { Classes = { "chip" }, Content = "Release" };
        var cancel = new Button { Classes = { "chip" }, Content = "Cancel" };
        AutomationProperties.SetName(go, "Release now");
        go.Click += async (_, _) =>
        {
            _releaseAsk.IsVisible = false;
            _release.IsEnabled = false;
            await _developer.Releaser.ReleaseAsync(Session, _version.Text?.Trim() ?? "", CancellationToken.None).ConfigureAwait(true);
            Show();
        };
        cancel.Click += (_, _) => _releaseAsk.IsVisible = false;
        _releaseAsk.Children.Add(new TextBlock
        {
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            Text = $"Helm checks that the tool's folder is committed, builds it in Release, runs its tests and the SDK check, then sets this version in {ToolSource.FileName}, commits it, tags tool/{Session.Id}/v<version> and pushes the tag. CI publishes it after you approve the run in Actions; then it runs here and developer mode ends.",
        });
        _releaseAsk.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { _version, go, cancel } });
    }

    private void AskRelease()
    {
        _version.Text = _developer.Releaser.SuggestedVersion(Session) ?? "";
        _releaseAsk.IsVisible = true;
    }

    private void ShowRelease()
    {
        var state = _developer.Releaser.State(Session.Id);
        _release.IsEnabled = state is null or { Step: ToolReleaseStep.Failed or ToolReleaseStep.Done } && !Session.NeedsRestart;
        _releaseLine.IsVisible = state is not null;
        if (state is null) return;
        _releaseText.Text = (state.Version.Length > 0 ? $"Release {state.Version}: " : "Release: ") + state.Message;
        if (state.Step == ToolReleaseStep.Failed) _releaseText.Foreground = Red;
        else _releaseText.ClearValue(TextBlock.ForegroundProperty);
        _releaseButtons.Children.Clear();
        if (state.Url is { } url)
        {
            var open = new Button { Classes = { "chip" }, Content = "Open in Actions" };
            open.Click += async (_, _) =>
            {
                if (TopLevel.GetTopLevel(this)?.Launcher is { } launcher) await launcher.LaunchUriAsync(new Uri(url)).ConfigureAwait(true);
            };
            _releaseButtons.Children.Add(open);
        }
        if (state.Step is ToolReleaseStep.Failed or ToolReleaseStep.Done)
        {
            var dismiss = new Button { Classes = { "chip" }, Content = "Dismiss" };
            dismiss.Click += (_, _) => _developer.Releaser.Forget(Session.Id);
            _releaseButtons.Children.Add(dismiss);
        }
    }

    public ToolDevSession Session { get; }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _developer.Changed += OnChanged;
        Show();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _developer.Changed -= OnChanged;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnChanged(object? sender, string id)
    {
        if (id == Session.Id) Dispatcher.UIThread.Post(Show);
    }

    private void Show()
    {
        var failed = Session.State == ToolDevState.Failed;
        Background = failed ? RedBack : AmberBack;
        BorderBrush = failed ? Red : Amber;
        BorderThickness = new Thickness(0, 0, 0, 1);
        _state.Text = Describe(Session);
        ToolTip.SetTip(_state, Session.Entry.Source);
        _errors.Text = string.Join(Environment.NewLine, Session.Errors);
        _showErrors.IsVisible = failed && Session.Errors.Count > 1;
        if (!failed) _errors.IsVisible = false;
        _reset.IsEnabled = !Session.NeedsRestart;
        // On the real data there is no test copy to reset.
        _reset.IsVisible = !Session.Entry.RealData;
        ShowRelease();
    }

    public static string Describe(ToolDevSession session)
    {
        var data = session.Entry.RealData ? "REAL data" : session.TestDataCopiedAt is { } copied
            ? $"test data copied {copied.ToLocalTime().ToString("dd/MM HH:mm", CultureInfo.CurrentCulture)}"
            : "test data";
        return session.State switch
        {
            ToolDevState.Building => $"Building {Path.GetFileName(session.Entry.Source)}…",
            ToolDevState.Failed => session.Errors.FirstOrDefault() ?? "The build failed.",
            _ when session.NeedsRestart => "Built. Restart Helm to add the tool to the menu.",
            _ when session.LoadedAt is { } at =>
                $"Loaded {at.ToLocalTime().ToString("HH:mm:ss", CultureInfo.CurrentCulture)} · build {Seconds(session.BuildTook)} · load {(int)(session.LoadTook?.TotalMilliseconds ?? 0)} ms · {data}",
            _ => $"Runs {Path.GetFileName(session.Entry.Source)} · {data}",
        };
    }

    private static string Seconds(TimeSpan? took) => took is { } t ? t.TotalSeconds.ToString("0.0", CultureInfo.CurrentCulture) + " s" : "–";

    private void OnReset()
    {
        if (_confirmReset is null)
        {
            _reset.Content = "Lose its changes? Click again";
            _confirmReset = new DispatcherTimer(TimeSpan.FromSeconds(4), DispatcherPriority.Normal, (_, _) => EndConfirm());
            _confirmReset.Start();
            return;
        }
        EndConfirm();
        _reset.IsEnabled = false;
        _ = ResetAsync();
    }

    private async Task ResetAsync()
    {
        try
        {
            var copied = await Session.ResetTestDataAsync().ConfigureAwait(true);
            _state.Text = $"Test data copied again ({copied} records).";
        }
        catch (Exception ex)
        {
            _state.Text = ex.Message;
        }
        finally
        {
            _reset.IsEnabled = true;
        }
    }

    private void EndConfirm()
    {
        _confirmReset?.Stop();
        _confirmReset = null;
        _reset.Content = "Reset test data";
    }
}
