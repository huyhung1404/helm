using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using FluentIcons.Avalonia;
using FluentIcons.Common;
using Helm.Core.Ui;
using Path = System.IO.Path;

namespace Helm.ToolHost.Dev;

/// <summary>Turning developer mode on for a tool: pick its source folder, ask once, build and run it.</summary>
public static class ToolDevelopFlow
{
    /// <summary>What a tool in developer mode is doing (building, loaded at…, failed).</summary>
    public static string Describe(ToolDevSession session) => ToolDevBand.Describe(session);

    /// <summary>A line saying how it went; null when the user cancelled.</summary>
    /// <param name="id">The tool's id, or null for a new tool.</param>
    /// <param name="confirm">Asks the question given; true to go on.</param>
    /// <param name="progress">Told while it builds.</param>
    public static async Task<string?> PickAndTurnOnAsync(TopLevel top, ToolDeveloper developer, string? id, string name,
        Func<string, Task<bool>> confirm, Action<string>? progress = null)
    {
        if (top.StorageProvider is not { CanPickFolder: true } storage) return null;
        var picked = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = $"The source folder of {name}", AllowMultiple = false }).ConfigureAwait(true);
        if (picked.Count == 0 || picked[0].TryGetLocalPath() is not { } folder) return null;
        var project = ToolBuilder.FindProject(folder, out var problem);
        if (project is null) return problem;
        if (!await confirm($"Build and run {Path.GetFileName(project)} inside Helm? It is code from your folder, not a signed package.").ConfigureAwait(true)) return null;
        // A copy of the data unless asked otherwise (a tool whose data is too big to copy, as Novel Reader's library).
        var realData = await confirm("Run it on the tool's real data instead of a copy? Its changes then sync to your other devices. "
            + "No keeps a test copy that never syncs.").ConfigureAwait(true);
        progress?.Invoke($"Building {Path.GetFileName(project)}…");
        try
        {
            var session = await developer.TurnOnAsync(folder, id, realData: realData).ConfigureAwait(true);
            return session.NeedsRestart ? "Built. Restart Helm to add the tool to the menu." : "Developer mode is on: the tool's page shows the DEV band.";
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }
}

/// <summary>
/// General → Tools, under the list (a PC): developer mode as one row like the tools above it, "New tool…", and a line
/// for each tool being developed that is not in the menu yet. Tools already in the menu are developed from their ⋯ menu.
/// </summary>
public sealed class ToolDevelopView : UserControl
{
    private readonly IToolPackagesSource _source;
    private readonly ToolDeveloper _developer;
    private readonly StackPanel _sessions = new() { Spacing = 8 };
    private readonly TextBlock _status = new() { Classes = { "muted" }, FontSize = 12, TextWrapping = TextWrapping.Wrap, IsVisible = false };

    private ToolDevelopView(IToolPackagesSource source, ToolDeveloper developer)
    {
        _source = source;
        _developer = developer;

        var icon = new SymbolIcon { Symbol = Symbol.Code, FontSize = 24, Width = 28, VerticalAlignment = VerticalAlignment.Center };
        icon.Bind(SymbolIcon.ForegroundProperty, icon.GetResourceObservable("HelmEyebrow"));
        var text = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock { Text = "Developer mode", FontWeight = FontWeight.SemiBold },
                new TextBlock { Classes = { "muted" }, FontSize = 12, TextWrapping = TextWrapping.Wrap, Text = "Runs a tool from its source folder, on a copy of its data" },
                _status,
            },
        };
        var add = new Button { Classes = { "chip" }, Content = "New tool…", VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(add, "Develop a new tool");
        ToolTip.SetTip(add, "Build a tool from its source folder and add it to Helm");
        add.Click += async (_, _) =>
        {
            if (TopLevel.GetTopLevel(this) is not { } top) return;
            var dialogs = new GlassDialogs(() => this);
            var said = await ToolDevelopFlow.PickAndTurnOnAsync(top, _developer, null, "the tool",
                q => dialogs.ConfirmAsync("Turn on developer mode?", q, "Turn on"), Say).ConfigureAwait(true);
            if (said is not null) Say(said);
        };

        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 12 };
        row.Children.Add(icon);
        Grid.SetColumn(text, 1);
        row.Children.Add(text);
        Grid.SetColumn(add, 2);
        row.Children.Add(add);

        Content = new Border
        {
            Classes = { "glass" },
            Padding = new Thickness(14, 8, 8, 8),
            Child = new StackPanel { Spacing = 8, Children = { row, _sessions } },
        };
        Fill();
    }

    /// <summary>The view, or null on a device without developer mode.</summary>
    public static ToolDevelopView? Create(IToolPackagesSource source, ToolDeveloper? developer) =>
        developer is null ? null : new ToolDevelopView(source, developer);

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _developer.Changed += OnChanged;
        Fill();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _developer.Changed -= OnChanged;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnChanged(object? sender, string id) => Dispatcher.UIThread.Post(Fill);

    private void Say(string text)
    {
        _status.Text = text;
        _status.IsVisible = true;
    }

    /// <summary>Tools turned on this run that are not in the menu yet: their name, what the build does, "Turn off".</summary>
    private void Fill()
    {
        _sessions.Children.Clear();
        var loaded = _source.Entries().Where(e => e.Loaded).Select(e => e.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var session in _developer.Sessions.Where(s => !loaded.Contains(s.Id)))
        {
            var name = Path.GetFileName(session.Entry.Source);
            var line = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 12, Margin = new Thickness(40, 0, 0, 0) };
            var failed = session.State == ToolDevState.Failed && session.Errors.Count > 0;
            var detail = new SelectableTextBlock
            {
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Text = failed ? string.Join(Environment.NewLine, session.Errors) : ToolDevelopFlow.Describe(session),
            };
            detail.Bind(TextBlock.ForegroundProperty, detail.GetResourceObservable(failed ? "HelmDanger" : "HelmSecondaryText"));
            line.Children.Add(new StackPanel
            {
                Children = { new TextBlock { Text = name, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis }, detail },
            });
            var off = new Button { Classes = { "chip" }, Content = "Turn off", VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(off, $"Turn off developer mode for {name}");
            off.Click += async (_, _) =>
            {
                off.IsEnabled = false;
                try
                {
                    await _developer.TurnOffAsync(session.Id).ConfigureAwait(true);
                }
                catch (Exception ex)
                {
                    Say(ex.Message);
                    off.IsEnabled = true;
                }
            };
            Grid.SetColumn(off, 1);
            line.Children.Add(off);
            _sessions.Children.Add(line);
        }
        _sessions.IsVisible = _sessions.Children.Count > 0;
    }
}
