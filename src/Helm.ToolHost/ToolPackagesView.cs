using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using FluentIcons.Avalonia;
using FluentIcons.Common;
using Helm.ToolHost.Dev;
using Path = System.IO.Path;

namespace Helm.ToolHost;

/// <summary>
/// General → Tools, below the switches: the tool packages on this device, drawn like the tools in General → Updates
/// (the tool's icon in a tile, its name and version, its state as a tag; the actions under them). A row says what went
/// wrong (a version set aside, a package that did not load) and offers "Use x" for the version before. A change of
/// version takes effect at Helm's next start. On a PC a second card turns developer mode on and off. Built from Helm's
/// theme classes (glass, head, secondary, ghost) and General's own (toolrow, state), so it matches the page around it.
/// </summary>
public sealed class ToolPackagesView : UserControl
{
    private readonly IToolPackagesSource _source;
    private readonly ToolDeveloper? _developer;
    private readonly StackPanel _rows = new();
    private readonly StackPanel _develop = new() { Spacing = 12 };

    private ToolPackagesView(IToolPackagesSource source, ToolDeveloper? developer)
    {
        _source = source;
        _developer = developer;
        var packages = new StackPanel
        {
            Spacing = 14,
            Children =
            {
                Header(Symbol.AppsAddIn, "Tool packages", "Installed apart from Helm. Their updates are in General → Updates."),
                _rows,
                new TextBlock
                {
                    Classes = { "secondary" },
                    TextWrapping = TextWrapping.Wrap,
                    Text = "A version that fails to open twice in a row is set aside for the one before it.",
                },
            },
        };
        var cards = new StackPanel { Spacing = 14, Children = { new Border { Classes = { "glass" }, Child = packages } } };
        if (developer is not null) cards.Children.Add(new Border { Classes = { "glass" }, Child = _develop });
        Content = cards;
        Fill();
    }

    /// <summary>The view, or null when this device has no tool package and no developer mode.</summary>
    public static ToolPackagesView? Create(IToolPackagesSource source, ToolDeveloper? developer = null) =>
        source.Entries().Count == 0 && developer is null ? null : new ToolPackagesView(source, developer);

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_developer is not null) _developer.Changed += OnDeveloperChanged;
        Fill();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_developer is not null) _developer.Changed -= OnDeveloperChanged;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnDeveloperChanged(object? sender, string id) => Dispatcher.UIThread.Post(Fill);

    private void Fill()
    {
        _rows.Children.Clear();
        var entries = _source.Entries();
        foreach (var entry in entries.OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase))
            _rows.Children.Add(Row(entry));
        if (_developer is null) return;
        // Tools turned on this run that are not in the menu yet.
        foreach (var session in _developer.Sessions.Where(s => !entries.Any(e => e.Id == s.Id && e.Loaded)))
            _rows.Children.Add(NewToolRow(session));
        FillDevelop();
    }

    // ---- a tool's row --------------------------------------------------------------------------------------------

    private Control Row(ToolCatalogEntry entry)
    {
        if (entry.Removed) return RemovedRow(entry);
        var session = _developer?.Session(entry.Id);
        var version = session is not null ? Describe(entry.Version)
            : entry.Version is null ? "No usable version"
            : entry.Running is { } running && running != entry.Version ? $"Version {running} · {entry.Version} from the next start"
            : $"Version {entry.Version}";
        var (state, kind) = session is not null ? ("Developer mode", "news")
            : entry.Version is null || entry.Problem is not null && !entry.Loaded ? ("Needs a look", "problem")
            : !entry.Loaded ? ("Not loaded", "problem")
            : ("Running", "ok");

        var body = new StackPanel { Spacing = 10 };
        body.Children.Add(Top(entry.Name, _source.Icon(entry.Id), version, state, kind));
        if (session is not null)
            body.Children.Add(Under(Secondary(ToolDevBand.Describe(session))));
        else if (entry.Problem is { } problem)
            body.Children.Add(Under(Danger(problem)));
        var status = Status();

        // Versions (folded), developer mode, remove: one row of equal buttons.
        var actions = new List<Button>();
        Control? versions = null;
        if (session is null && entry.Versions.Count > 1)
        {
            var (toggle, list) = VersionsFoldout(entry, status);
            actions.Add(toggle);
            versions = list;
        }
        if (_developer is not null)
        {
            if (session is not null)
                actions.Add(TurnOffButton(entry.Name, session, status));
            else if (entry.Loaded)
            {
                var develop = Action("Develop…", $"Develop {entry.Name}");
                develop.Click += (_, _) => _ = PickAndTurnOnAsync(entry.Id, entry.Name, status);
                actions.Add(develop);
            }
        }
        if (session is null) actions.Add(RemoveButton(entry, status));
        body.Children.Add(Under(Buttons(actions)));
        if (versions is not null) body.Children.Add(Under(versions));
        body.Children.Add(Under(status));
        return new Border { Classes = { "toolrow" }, Child = body };
    }

    /// <summary>A removed tool: it leaves at the next start (Keep it), or has left (Install again). Its data stays.</summary>
    private Control RemovedRow(ToolCatalogEntry entry)
    {
        var body = new StackPanel { Spacing = 10 };
        body.Children.Add(Top(entry.Name, _source.Icon(entry.Id), entry.Loaded ? "Leaves Helm when Helm restarts" : "Not installed · its data stays", "Removed", "removed"));
        var status = Status();
        var back = Action(entry.Loaded ? "Keep it" : "Install again", $"{(entry.Loaded ? "Keep" : "Install again")} {entry.Name}");
        back.Click += (_, _) =>
        {
            try
            {
                _source.Restore(entry.Id);
                if (entry.Loaded) Fill();
                else
                {
                    Say(status, "Installing at the next update check (in a moment)…");
                    back.IsEnabled = false;
                }
            }
            catch (Exception ex)
            {
                Say(status, ex.Message);
            }
        };
        body.Children.Add(Under(Buttons([back])));
        body.Children.Add(Under(status));
        return new Border { Classes = { "toolrow" }, Child = body };
    }

    /// <summary>"Versions" and, folded under the row, every installed version: the one in use marked, "Use" on the others.</summary>
    private (Button Toggle, Control List) VersionsFoldout(ToolCatalogEntry entry, TextBlock status)
    {
        var chevron = new Panel
        {
            Classes = { "turn" }, // HelmTheme turns it a quarter when open (Motion.Turn)
            Width = 12,
            Height = 12,
            Children = { new SymbolIcon { Symbol = Symbol.ChevronRight, FontSize = 12 } },
        };
        var toggle = new Button
        {
            Classes = { "ghost" },
            MinHeight = 36,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                Children = { new TextBlock { Text = $"Versions ({entry.Versions.Count})", VerticalAlignment = VerticalAlignment.Center }, chevron },
            },
        };
        AutomationProperties.SetName(toggle, $"Versions of {entry.Name}");
        ToolTip.SetTip(toggle, "Go back to a version kept on this device");

        var list = new StackPanel { Spacing = 6, IsVisible = false };
        Helm.Core.Ui.Motion.SetEnterOnShow(list, true);
        Helm.Core.Ui.Motion.SetFromTop(list, true);
        foreach (var v in entry.Versions)
            list.Children.Add(VersionLine(entry, v, status));
        list.Children.Add(Secondary($"Helm keeps the last {ToolPackageStore.Keep} versions. A change takes effect at its next start."));

        toggle.Click += (_, _) =>
        {
            list.IsVisible = !list.IsVisible;
            Helm.Core.Ui.Motion.SetTurn(chevron, list.IsVisible);
        };
        return (toggle, list);
    }

    private Control VersionLine(ToolCatalogEntry entry, string version, TextBlock status)
    {
        var line = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 12, MinHeight = 36 };
        var inUse = version == entry.Version;
        var running = version == entry.Running && !inUse;
        var name = new TextBlock
        {
            Text = inUse ? $"{version} · in use" : running ? $"{version} · running until the next start" : version,
            FontWeight = inUse ? FontWeight.SemiBold : FontWeight.Normal,
            VerticalAlignment = VerticalAlignment.Center,
        };
        line.Children.Add(name);
        if (!inUse)
        {
            var use = Action("Use", $"Use {entry.Name} {version}");
            use.MinWidth = 88;
            use.HorizontalAlignment = HorizontalAlignment.Right;
            use.Click += (_, _) =>
            {
                try
                {
                    _source.UseVersion(entry.Id, version);
                    Say(status, $"Helm uses {version} from its next start.");
                    use.IsEnabled = false;
                }
                catch (Exception ex)
                {
                    Say(status, ex.Message);
                }
            };
            Grid.SetColumn(use, 1);
            line.Children.Add(use);
        }
        return line;
    }

    /// <summary>"Remove", in red; asks first, then undoes the tool's set-up outside Helm and takes it out at the next start.</summary>
    private Button RemoveButton(ToolCatalogEntry entry, TextBlock status)
    {
        var remove = Action("Remove", $"Remove {entry.Name}");
        var label = new TextBlock { Text = "Remove" };
        label.Bind(TextBlock.ForegroundProperty, label.GetResourceObservable("HelmDanger"));
        remove.Content = label;
        remove.Click += async (_, _) =>
        {
            if (!await ConfirmAsync(status, $"Remove {entry.Name}?",
                    "It stops now and leaves Helm when Helm restarts; what it set up outside Helm is undone. Its data stays, and you can install it again.",
                    "Remove").ConfigureAwait(true)) return;
            remove.IsEnabled = false;
            Say(status, $"Removing {entry.Name}…");
            var problem = await _source.RemoveAsync(entry.Id).ConfigureAwait(true);
            if (problem is null) Fill();
            else Say(status, $"Removed, but not everything was undone: {problem}");
        };
        return remove;
    }

    private Control NewToolRow(ToolDevSession session)
    {
        var name = Path.GetFileName(session.Entry.Source);
        var body = new StackPanel { Spacing = 10 };
        var failed = session.State == ToolDevState.Failed;
        body.Children.Add(Top(name, null, "Not in the menu yet", failed ? "Build failed" : "Developer mode", failed ? "problem" : "news"));
        body.Children.Add(Under(failed && session.Errors.Count > 0 ? Danger(string.Join(Environment.NewLine, session.Errors)) : Secondary(ToolDevBand.Describe(session))));
        var status = Status();
        body.Children.Add(Under(Buttons([TurnOffButton(name, session, status)])));
        body.Children.Add(Under(status));
        return new Border { Classes = { "toolrow" }, Child = body };
    }

    private static string Describe(string? version) => version is null ? "Developer build" : $"Package {version} · developer build runs";

    /// <summary>The icon tile, the name and version, and the state tag (a dot and words: never colour alone).</summary>
    private static Grid Top(string name, IImage? icon, string version, string state, string kind)
    {
        var tile = new Panel { Width = 40, Height = 40, VerticalAlignment = VerticalAlignment.Center };
        var frame = new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1) };
        frame.Bind(Border.BackgroundProperty, frame.GetResourceObservable("HelmGlassHover"));
        frame.Bind(Border.BorderBrushProperty, frame.GetResourceObservable("HelmGlassStroke"));
        tile.Children.Add(frame);
        if (icon is not null)
            tile.Children.Add(new Image { Source = icon, Width = 26, Height = 26 });
        else
        {
            var initial = new TextBlock
            {
                Text = name.Length > 0 ? char.ToUpperInvariant(name[0]).ToString() : "?",
                FontWeight = FontWeight.Bold,
                FontSize = 16,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            initial.Bind(TextBlock.ForegroundProperty, initial.GetResourceObservable("HelmEyebrow"));
            tile.Children.Add(initial);
        }

        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = name, FontSize = 15, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        text.Children.Add(new TextBlock { Classes = { "muted" }, FontSize = 12, Text = version, TextTrimming = TextTrimming.CharacterEllipsis });

        var tag = new Border
        {
            Classes = { "state", kind },
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Children =
                {
                    new Ellipse { Width = 7, Height = 7, VerticalAlignment = VerticalAlignment.Center },
                    new TextBlock { Text = state, TextWrapping = TextWrapping.NoWrap },
                },
            },
        };

        var top = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 12 };
        top.Children.Add(tile);
        Grid.SetColumn(text, 1);
        top.Children.Add(text);
        Grid.SetColumn(tag, 2);
        top.Children.Add(tag);
        return top;
    }

    /// <summary>Under the name, lined up with it (past the 40 px tile and its 12 px gap).</summary>
    private static Control Under(Control child)
    {
        child.Margin = new Thickness(52, 0, 0, 0);
        return child;
    }

    /// <summary>The row's buttons share its width in equal columns.</summary>
    private static Grid Buttons(IReadOnlyList<Button> buttons)
    {
        var grid = new Grid { ColumnSpacing = 8 };
        for (var i = 0; i < buttons.Count; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            Grid.SetColumn(buttons[i], i);
            grid.Children.Add(buttons[i]);
        }
        return grid;
    }

    private static Button Action(string label, string name)
    {
        var button = new Button
        {
            Classes = { "ghost" },
            Content = label,
            MinHeight = 36,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
        };
        AutomationProperties.SetName(button, name);
        return button;
    }

    private static TextBlock Secondary(string text) => new() { Classes = { "secondary" }, TextWrapping = TextWrapping.Wrap, Text = text };

    private static SelectableTextBlock Danger(string text)
    {
        var block = new SelectableTextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, Text = text };
        block.Bind(TextBlock.ForegroundProperty, block.GetResourceObservable("HelmDanger"));
        return block;
    }

    private static TextBlock Status() => new() { Classes = { "secondary" }, TextWrapping = TextWrapping.Wrap, IsVisible = false };

    private static void Say(TextBlock status, string text)
    {
        status.Text = text;
        status.IsVisible = true;
    }

    private Button TurnOffButton(string name, ToolDevSession session, TextBlock status)
    {
        var off = Action("Turn off developer mode", $"Turn off developer mode for {name}");
        off.Click += async (_, _) =>
        {
            off.IsEnabled = false;
            try
            {
                await _developer!.TurnOffAsync(session.Id).ConfigureAwait(true);
            }
            catch (Exception ex)
            {
                Say(status, ex.Message);
                off.IsEnabled = true;
            }
        };
        return off;
    }

    // ---- developer mode --------------------------------------------------------------------------------------------

    private void FillDevelop()
    {
        _develop.Children.Clear();
        var status = Status();
        var add = new Button
        {
            Classes = { "ghost" },
            Content = "Develop a new tool…",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
        };
        AutomationProperties.SetName(add, "Develop a new tool");
        add.Click += (_, _) => _ = PickAndTurnOnAsync(null, "the tool", status);
        _develop.Children.Add(Header(Symbol.Code, "Developer mode",
            "Runs a tool from its source folder: Helm builds it after every change and loads it again in place. It works on a copy of the tool's data; your real data is not touched and nothing of the copy syncs."));
        _develop.Children.Add(add);
        _develop.Children.Add(status);
    }

    /// <summary>A card's head: an icon in the accent colour, the title, one line about it.</summary>
    private static Grid Header(Symbol symbol, string title, string line)
    {
        var icon = new SymbolIcon { Symbol = symbol, IconVariant = IconVariant.Filled, FontSize = 26, VerticalAlignment = VerticalAlignment.Center };
        icon.Bind(SymbolIcon.ForegroundProperty, icon.GetResourceObservable("HelmEyebrow"));
        var text = new StackPanel
        {
            Children =
            {
                new TextBlock { Classes = { "head" }, Text = title },
                new TextBlock { Classes = { "muted" }, TextWrapping = TextWrapping.Wrap, Text = line },
            },
        };
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 12 };
        grid.Children.Add(icon);
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);
        return grid;
    }

    /// <summary>Picks the tool's folder, asks once, then builds and turns developer mode on.</summary>
    private async Task PickAndTurnOnAsync(string? id, string name, TextBlock status)
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { CanPickFolder: true } storage) return;
        var picked = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = $"The source folder of {name}", AllowMultiple = false }).ConfigureAwait(true);
        if (picked.Count == 0 || picked[0].TryGetLocalPath() is not { } folder) return;

        status.IsVisible = true;
        var project = ToolBuilder.FindProject(folder, out var problem);
        if (project is null)
        {
            status.Text = problem;
            return;
        }
        if (!await ConfirmAsync(status, $"Build and run {Path.GetFileName(project)} inside Helm? It is code from your folder, not a signed package.").ConfigureAwait(true)) return;
        status.Text = $"Building {Path.GetFileName(project)}…";
        try
        {
            var session = await _developer!.TurnOnAsync(folder, id).ConfigureAwait(true);
            status.Text = session.NeedsRestart ? "Built. Restart Helm to add the tool to the menu." : "Developer mode is on. The tool's page shows the DEV band.";
        }
        catch (Exception ex)
        {
            status.Text = ex.Message;
        }
    }

    /// <summary>An inline question above the status line: what it is, what happens, "Cancel" and the action side by side.</summary>
    private static Task<bool> ConfirmAsync(TextBlock status, string question, string? detail = null, string action = "Turn on")
    {
        var answer = new TaskCompletionSource<bool>();
        var parent = (Panel)status.Parent!;
        var yes = new Button { Classes = { "pill" }, Content = action, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
        var no = new Button { Classes = { "ghost" }, Content = "Cancel", HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
        var box = new StackPanel { Spacing = 8, Margin = status.Margin };
        box.Children.Add(new TextBlock { TextWrapping = TextWrapping.Wrap, FontWeight = detail is null ? FontWeight.Normal : FontWeight.SemiBold, Text = question });
        if (detail is not null) box.Children.Add(Secondary(detail));
        box.Children.Add(Buttons([no, yes]));
        Helm.Core.Ui.Motion.Enter(box);
        parent.Children.Insert(parent.Children.IndexOf(status), box);
        status.IsVisible = false;
        void End(bool result)
        {
            parent.Children.Remove(box);
            status.IsVisible = true;
            answer.TrySetResult(result);
        }
        yes.Click += (_, _) => End(true);
        no.Click += (_, _) => End(false);
        return answer.Task;
    }
}
