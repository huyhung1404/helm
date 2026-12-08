using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Helm.ToolHost.Dev;

namespace Helm.ToolHost;

/// <summary>
/// General → Tools, below the switches: the tool packages on this device. Each shows its version, what went wrong
/// (a version set aside, a package that did not load), and "Use version x" for the one before it. A change of version
/// takes effect at Helm's next start. On a PC, developer mode is turned on and off here too. Built from Helm's theme
/// classes (glass, head, muted, chip), so it looks like the rest of General on every platform.
/// </summary>
public sealed class ToolPackagesView : UserControl
{
    private readonly ToolCatalog _catalog;
    private readonly Updates.ToolUpdater? _updater;
    private readonly ToolDeveloper? _developer;
    private readonly StackPanel _rows = new() { Spacing = 8 };
    private readonly StackPanel _develop = new() { Spacing = 8 };
    private readonly TextBlock _checked = new() { Classes = { "muted" }, FontSize = 12, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _checkNow = new() { Classes = { "chip" }, Content = "Check now" };

    private ToolPackagesView(ToolCatalog catalog, Updates.ToolUpdater? updater, ToolDeveloper? developer)
    {
        _catalog = catalog;
        _updater = updater;
        _developer = developer;
        var header = new StackPanel { Spacing = 2 };
        header.Children.Add(new TextBlock { Classes = { "head" }, Text = "Tool packages" });
        header.Children.Add(new TextBlock
        {
            Classes = { "secondary" },
            TextWrapping = TextWrapping.Wrap,
            Text = "These tools update on their own, without a Helm update. A version that fails to open twice in a row is set aside for the one before it.",
        });
        var body = new StackPanel { Spacing = 12, Children = { header, _rows } };
        if (updater is not null)
        {
            AutomationProperties.SetName(_checkNow, "Check for tool updates");
            _checkNow.Click += async (_, _) =>
            {
                _checkNow.IsEnabled = false;
                _checked.Text = "Checking…";
                await updater.CheckAsync(CancellationToken.None).ConfigureAwait(true);
                _checkNow.IsEnabled = true;
                Fill();
            };
            var line = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 12, Children = { _checked } };
            Grid.SetColumn(_checkNow, 1);
            line.Children.Add(_checkNow);
            body.Children.Add(line);
        }
        if (developer is not null) body.Children.Add(_develop);
        Content = new Border { Classes = { "glass" }, Child = body };
        Fill();
    }

    /// <summary>The view, or null when this device has no tool package, no updates and no developer mode.</summary>
    public static ToolPackagesView? Create(ToolCatalog catalog, Updates.ToolUpdater? updater = null, ToolDeveloper? developer = null) =>
        catalog.Entries().Count == 0 && updater is null && developer is null ? null : new ToolPackagesView(catalog, updater, developer);

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_developer is not null) _developer.Changed += OnDeveloperChanged;
        if (_updater is not null) _updater.Changed += OnUpdaterChanged;
        Fill();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_developer is not null) _developer.Changed -= OnDeveloperChanged;
        if (_updater is not null) _updater.Changed -= OnUpdaterChanged;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnDeveloperChanged(object? sender, string id) => Dispatcher.UIThread.Post(Fill);

    private void OnUpdaterChanged(object? sender, EventArgs e) => Dispatcher.UIThread.Post(Fill);

    private void Fill()
    {
        if (_updater is not null)
        {
            _checked.Text = _updater.LastError is { } error ? $"Updates: {error}"
                : _updater.LastChecked is { } at ? $"Checked for updates at {at.ToLocalTime():HH:mm}."
                : "Checks for updates soon after Helm starts, then every 6 hours.";
        }
        _rows.Children.Clear();
        foreach (var entry in _catalog.Entries().OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase))
            _rows.Children.Add(Row(entry));
        if (_developer is null) return;
        // Tools turned on this run that are not in the menu yet.
        foreach (var session in _developer.Sessions.Where(s => !_catalog.Slots.ContainsKey(s.Id)))
            _rows.Children.Add(NewToolRow(session));
        FillDevelop();
    }

    private Control Row(ToolCatalogEntry entry)
    {
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = entry.Name, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        var session = _developer?.Session(entry.Id);
        var state = session is not null ? "Developer mode · " + ToolDevBand.Describe(session)
            : entry.Version is null ? "No usable version"
            : entry.Loaded ? $"Version {entry.Version}"
            : $"Version {entry.Version} · not loaded";
        text.Children.Add(new TextBlock { Classes = { "muted" }, FontSize = 12, TextWrapping = TextWrapping.Wrap, Text = state });
        if (_updater?.Note(entry.Id) is { } note && session is null)
            text.Children.Add(new TextBlock { Classes = { "muted" }, FontSize = 12, TextWrapping = TextWrapping.Wrap, Text = note });
        if (entry.Problem is { } problem && session is null)
            text.Children.Add(new SelectableTextBlock { Classes = { "muted" }, FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.IndianRed, Text = problem });
        var status = new TextBlock { Classes = { "muted" }, FontSize = 12, TextWrapping = TextWrapping.Wrap, IsVisible = false };
        text.Children.Add(status);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        if (entry.PreviousVersion is { } previous && session is null)
        {
            var use = new Button { Classes = { "chip" }, Content = $"Use {previous}" };
            AutomationProperties.SetName(use, $"Use {entry.Name} {previous}");
            use.Click += (_, _) =>
            {
                try
                {
                    _catalog.Store.UseVersion(entry.Id, previous);
                    status.Text = $"Helm uses {previous} from its next start.";
                    use.IsEnabled = false;
                }
                catch (Exception ex)
                {
                    status.Text = ex.Message;
                }
                status.IsVisible = true;
            };
            buttons.Children.Add(use);
        }
        if (_developer is not null)
        {
            if (session is not null)
                buttons.Children.Add(TurnOffButton(entry.Name, session, status));
            else if (entry.Loaded)
            {
                var develop = new Button { Classes = { "chip" }, Content = "Develop…" };
                AutomationProperties.SetName(develop, $"Develop {entry.Name}");
                develop.Click += (_, _) => _ = PickAndTurnOnAsync(entry.Id, entry.Name, status);
                buttons.Children.Add(develop);
            }
        }

        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 12 };
        row.Children.Add(text);
        Grid.SetColumn(buttons, 1);
        row.Children.Add(buttons);
        return new Border { Padding = new Thickness(0, 4), Child = row };
    }

    private Control NewToolRow(ToolDevSession session)
    {
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = Path.GetFileName(session.Entry.Source), FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        text.Children.Add(new TextBlock { Classes = { "muted" }, FontSize = 12, TextWrapping = TextWrapping.Wrap, Text = "Developer mode · " + ToolDevBand.Describe(session) });
        if (session.State == ToolDevState.Failed && session.Errors.Count > 0)
            text.Children.Add(new SelectableTextBlock { Classes = { "muted" }, FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.IndianRed, Text = string.Join(Environment.NewLine, session.Errors) });
        var status = new TextBlock { Classes = { "muted" }, FontSize = 12, TextWrapping = TextWrapping.Wrap, IsVisible = false };
        text.Children.Add(status);
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 12 };
        row.Children.Add(text);
        var off = TurnOffButton(Path.GetFileName(session.Entry.Source), session, status);
        Grid.SetColumn(off, 1);
        row.Children.Add(off);
        return new Border { Padding = new Thickness(0, 4), Child = row };
    }

    private Button TurnOffButton(string name, ToolDevSession session, TextBlock status)
    {
        var off = new Button { Classes = { "chip" }, Content = "Turn off", VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(off, $"Turn off developer mode for {name}");
        off.Click += async (_, _) =>
        {
            off.IsEnabled = false;
            try
            {
                await _developer!.TurnOffAsync(session.Id).ConfigureAwait(true);
            }
            catch (Exception ex)
            {
                status.Text = ex.Message;
                status.IsVisible = true;
                off.IsEnabled = true;
            }
        };
        return off;
    }

    private void FillDevelop()
    {
        _develop.Children.Clear();
        var status = new TextBlock { Classes = { "muted" }, FontSize = 12, TextWrapping = TextWrapping.Wrap, IsVisible = false };
        var add = new Button { Classes = { "chip" }, Content = "Develop a new tool…", HorizontalAlignment = HorizontalAlignment.Left };
        AutomationProperties.SetName(add, "Develop a new tool");
        add.Click += (_, _) => _ = PickAndTurnOnAsync(null, "the tool", status);
        _develop.Children.Add(new TextBlock
        {
            Classes = { "muted" },
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            Text = "Developer mode runs a tool from its source folder: Helm builds it after every change and loads it again in place. It works on a copy of the tool's data; your real data is not touched and nothing of the copy syncs.",
        });
        _develop.Children.Add(add);
        _develop.Children.Add(status);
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

    /// <summary>An inline question under the row: "Turn on" or "Cancel".</summary>
    private static Task<bool> ConfirmAsync(TextBlock status, string question)
    {
        var answer = new TaskCompletionSource<bool>();
        var parent = (Panel)status.Parent!;
        var yes = new Button { Classes = { "chip" }, Content = "Turn on" };
        var no = new Button { Classes = { "chip" }, Content = "Cancel" };
        var box = new StackPanel
        {
            Spacing = 6,
            Margin = new Thickness(0, 4, 0, 0),
            Children =
            {
                new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12, Text = question },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { yes, no } },
            },
        };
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
