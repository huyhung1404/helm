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
        AutomationProperties.SetName(rebuild, "Rebuild the tool");
        AutomationProperties.SetName(_reset, "Reset the tool's test data");
        AutomationProperties.SetName(off, "Turn off developer mode");

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { _showErrors, rebuild, _reset, off } };
        var line = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 10 };
        line.Children.Add(pill);
        Grid.SetColumn(_state, 1);
        line.Children.Add(_state);
        Grid.SetColumn(buttons, 2);
        line.Children.Add(buttons);
        Child = new StackPanel { Children = { line, _errors } };
        Show();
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
    }

    internal static string Describe(ToolDevSession session)
    {
        var data = session.TestDataCopiedAt is { } copied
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
