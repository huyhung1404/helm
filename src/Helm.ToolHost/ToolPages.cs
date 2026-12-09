using System.Collections.Concurrent;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Helm.Sdk.Shell;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Helm.ToolHost;

/// <summary>
/// The packaged tools once Helm's services exist: each slot's <see cref="ToolPages"/>, made with the platform's shell.
/// </summary>
public sealed class ToolRuntime(ToolCatalog catalog, IServiceProvider host, IToolShell shell, string platform, ILoggerFactory loggers)
    : IToolPackagesSource
{
    private readonly ConcurrentDictionary<string, ToolPages> _pages = new(StringComparer.Ordinal);

    /// <summary>A removed tool is wanted again (its id): the updater checks at once, to install it.</summary>
    public event EventHandler<string>? Restored;

    public IReadOnlyList<ToolCatalogEntry> Entries() => catalog.Entries();

    public Avalonia.Media.IImage? Icon(string id) => catalog.Slots.TryGetValue(id, out var slot) ? ToolLook.Icon(slot.Current.Info) : null;

    public void UseVersion(string id, string version) => catalog.Store.UseVersion(id, version);

    public async Task<string?> RemoveAsync(string id)
    {
        var problem = catalog.Slots.TryGetValue(id, out var slot) ? await Pages(slot).RemoveAsync().ConfigureAwait(true) : null;
        catalog.Store.MarkRemoved(id, slot?.Current.Info.Name);
        loggers.CreateLogger("Helm.ToolHost").LogInformation("Tool {Id} removed by the user: it leaves at the next start", id);
        return problem;
    }

    public void Restore(string id)
    {
        catalog.Store.Restore(id);
        if (catalog.Slots.TryGetValue(id, out var slot)) _ = Pages(slot).RestoredAsync();
        Restored?.Invoke(this, id);
    }

    public ToolCatalog Catalog => catalog;

    public string Platform => platform;

    public ToolPages Pages(ToolSlot slot) =>
        _pages.GetOrAdd(slot.Id, _ => new ToolPages(slot, catalog, host, shell, platform, loggers.CreateLogger("Helm.ToolHost")));

    /// <summary>The developer band, on a PC that has developer mode; null elsewhere.</summary>
    public Dev.ToolDeveloper? Developer => host.GetService<Dev.ToolDeveloper>();
}

/// <summary>
/// Opens a packaged tool's page for a platform's module adapter: starts the tool on first use, records whether the
/// version works (two failed opens in a row set it aside at the next start), and shows a page that says what went
/// wrong, with "Use previous version", instead of failing (a phone's Release build has no readable log).
/// </summary>
public sealed class ToolPages(ToolSlot slot, ToolCatalog catalog, IServiceProvider host, IToolShell shell, string platform, ILogger logger)
{
    private readonly object _gate = new();
    // The page SwapIn opened as its check, handed to the first page host that shows the new version (a page is made
    // once per tab, as in normal use).
    private Control? _checked;
    private int _openHosts;
    private bool _backgroundOn;

    public ToolSlot Slot => slot;

    /// <summary>A page of the tool is in a tab now.</summary>
    public bool HasOpenPage => Volatile.Read(ref _openHosts) > 0;

    /// <summary>A newer installed version waiting for "Reload" on the open page (PC updates); null when none.</summary>
    public ToolCandidate? Pending { get; private set; }

    /// <summary>Raised on the UI thread when <see cref="Pending"/> changed.</summary>
    public event EventHandler? PendingChanged;

    internal void HostAttached() => Interlocked.Increment(ref _openHosts);

    internal void HostDetached() => Interlocked.Decrement(ref _openHosts);

    /// <summary>
    /// A newer version was installed (UI thread): it runs at once when no page of the tool is open, otherwise the open
    /// page offers "Reload" (the user may be in the middle of something).
    /// </summary>
    public void Offer(ToolCandidate candidate)
    {
        if (slot.Current.IsDevelopment) return;
        if (!HasOpenPage)
        {
            Apply(candidate);
            return;
        }
        Pending = candidate;
        PendingChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Runs the version waiting in <see cref="Pending"/> (UI thread).</summary>
    public void ApplyPending()
    {
        if (Pending is not { } candidate) return;
        Pending = null;
        Apply(candidate);
        PendingChanged?.Invoke(this, EventArgs.Empty);
    }

    private void Apply(ToolCandidate candidate)
    {
        try
        {
            SwapIn(ToolInstance.Load(candidate, collectible: true));
            logger.LogInformation("Tool {Id} {Version} runs now", candidate.Manifest.Id, candidate.Manifest.Version);
        }
        catch (Exception ex)
        {
            // The version in use keeps running; this one counts as a failed open (two set it aside at the next start).
            logger.LogError(ex, "Tool {Id} {Version} did not start", candidate.Manifest.Id, candidate.Manifest.Version);
            catalog.Store.RecordFailure(candidate.Manifest.Id, ex.GetBaseException().Message);
        }
    }

    /// <summary>Starts the tool in use once (its services, data, MCP tools); safe from any thread.</summary>
    public void EnsureStarted()
    {
        lock (_gate) slot.Current.Start(host, shell, platform);
    }

    /// <summary>Why the tool's background work did not start, or null.</summary>
    public string? BackgroundProblem { get; private set; }

    /// <summary>
    /// Runs or stops the tool's background work (<see cref="Sdk.IToolBackground"/>): on while the tool is turned on. A new
    /// version that takes the tool's place (<see cref="SwapIn"/>) takes over the work.
    /// </summary>
    public async Task SetBackgroundAsync(bool on)
    {
        ToolInstance tool;
        lock (_gate)
        {
            // A tool removed this run stays still until Helm restarts (it already undid its set-up outside Helm).
            if (on && _removed) return;
            _backgroundOn = on;
            tool = slot.Current;
        }
        if (!on)
        {
            await tool.StopBackgroundAsync(logger).ConfigureAwait(false);
            return;
        }
        try
        {
            EnsureStarted();
            BackgroundProblem = await tool.StartBackgroundAsync(logger).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Tool {Id} {Version}: background work did not start", tool.Info.Id, tool.Version);
            BackgroundProblem = ex.GetBaseException().Message;
        }
    }

    private bool _removed;
    private bool _onBeforeRemoval;

    /// <summary>
    /// The user removes the tool: its background work stops and it undoes what it set up outside Helm
    /// (<see cref="Sdk.IToolRemoval"/>; a tool that is off is started for this). Returns the first failure, or null.
    /// </summary>
    public async Task<string?> RemoveAsync()
    {
        lock (_gate)
        {
            _removed = true;
            _onBeforeRemoval = _backgroundOn;
            _backgroundOn = false;
        }
        try
        {
            EnsureStarted();
            return await slot.Current.RemoveAsync(logger).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Tool {Id}: removing it did not finish", slot.Id);
            return ex.GetBaseException().Message;
        }
    }

    /// <summary>A removal undone in the same run: work that ran before starts again (and sets up again what it undid).</summary>
    internal Task RestoredAsync()
    {
        bool wasOn;
        lock (_gate)
        {
            _removed = false;
            wasOn = _onBeforeRemoval;
        }
        return wasOn ? SetBackgroundAsync(true) : Task.CompletedTask;
    }

    /// <summary>The tool's page in a host that follows the version in use (and shows the developer band).</summary>
    public Control Open(Dev.ToolDeveloper? developer = null) => new ToolPageHost(this, developer);

    /// <summary>A page of the version in use, or the problem page.</summary>
    internal Control OpenPage()
    {
        var tool = slot.Current;
        try
        {
            EnsureStarted();
            var page = Interlocked.Exchange(ref _checked, null) ?? tool.CreatePage();
            if (!tool.IsDevelopment) catalog.Store.RecordOpened(tool.Info.Id);
            return page;
        }
        catch (Exception ex)
        {
            var problem = ex.GetBaseException().Message;
            logger.LogError(ex, "Tool {Id} {Version}: the page did not open", tool.Info.Id, tool.Version);
            if (tool.IsDevelopment) return Problem(tool, problem, previous: null);
            catalog.Store.RecordFailure(tool.Info.Id, problem);
            return Problem(tool, problem, catalog.Store.PreviousVersion(tool.Info.Id));
        }
    }

    /// <summary>
    /// Starts <paramref name="next"/>, opens one page of it as a check, then puts it in place of the version in use and
    /// lets the old one go. Call on the UI thread. When <paramref name="next"/> fails, it is let go and the version in
    /// use stays.
    /// </summary>
    /// <returns>How long starting and the first page took.</returns>
    public TimeSpan SwapIn(ToolInstance next)
    {
        var watch = Stopwatch.StartNew();
        Control page;
        try
        {
            next.Start(host, shell, platform);
            page = next.CreatePage();
        }
        catch
        {
            next.Dispose();
            throw;
        }
        watch.Stop();
        ToolInstance old;
        bool background;
        lock (_gate)
        {
            _checked = page;
            old = slot.Replace(next);
            background = _backgroundOn;
        }
        if (background) _ = HandOverAsync(old, next);
        else old.Dispose();
        return watch.Elapsed;
    }

    /// <summary>The old version's background work stops (letting go of its hooks), then the new version's starts.</summary>
    private async Task HandOverAsync(ToolInstance old, ToolInstance next)
    {
        await old.StopBackgroundAsync(logger).ConfigureAwait(false);
        shell.Post(old.Dispose);
        try
        {
            BackgroundProblem = await next.StartBackgroundAsync(logger).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Tool {Id} {Version}: background work did not start", next.Info.Id, next.Version);
            BackgroundProblem = ex.GetBaseException().Message;
        }
    }

    private Control Problem(ToolInstance tool, string problem, string? previous)
    {
        var text = new StackPanel { Spacing = 12, Margin = new Thickness(24), MaxWidth = 640, HorizontalAlignment = HorizontalAlignment.Left };
        text.Children.Add(new TextBlock { Text = $"{tool.Info.Name} {tool.Version} could not open.", FontSize = 18, FontWeight = Avalonia.Media.FontWeight.SemiBold, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        text.Children.Add(new SelectableTextBlock { Text = problem, TextWrapping = Avalonia.Media.TextWrapping.Wrap, Opacity = 0.8 });
        if (previous is not null)
        {
            var status = new TextBlock { TextWrapping = Avalonia.Media.TextWrapping.Wrap, Opacity = 0.8 };
            var button = new Button { Content = $"Use version {previous}" };
            button.Click += (_, _) =>
            {
                try
                {
                    catalog.Store.UseVersion(tool.Info.Id, previous);
                    button.IsEnabled = false;
                    status.Text = $"Helm uses {tool.Info.Name} {previous} from its next start.";
                }
                catch (Exception ex)
                {
                    status.Text = ex.Message;
                }
            };
            text.Children.Add(button);
            text.Children.Add(status);
        }
        return new ScrollViewer { Content = text };
    }
}

/// <summary>
/// A packaged tool's page in a tab: shows the version in use and follows it when it changes (developer mode reloads,
/// turning developer mode on or off), with the developer band on top while the tool is in developer mode.
/// </summary>
internal sealed class ToolPageHost : DockPanel
{
    private readonly ToolPages _pages;
    private readonly Dev.ToolDeveloper? _developer;
    private readonly ContentControl _band = new();
    private readonly ContentControl _page = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
    private ToolInstance _shown;

    public ToolPageHost(ToolPages pages, Dev.ToolDeveloper? developer)
    {
        _pages = pages;
        _developer = developer;
        SetDock(_band, Dock.Top);
        Children.Add(_band);
        Children.Add(_page);
        _shown = pages.Slot.Current;
        _page.Content = pages.OpenPage();
        ShowBand();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _pages.HostAttached();
        _pages.Slot.Swapped += OnSwapped;
        _pages.PendingChanged += OnPendingChanged;
        if (_developer is not null) _developer.Changed += OnDeveloperChanged;
        // Swapped while this page was out of the tree (a tab kept aside).
        if (_shown != _pages.Slot.Current) OnSwapped(this, EventArgs.Empty);
        else ShowBand();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _pages.HostDetached();
        _pages.Slot.Swapped -= OnSwapped;
        _pages.PendingChanged -= OnPendingChanged;
        if (_developer is not null) _developer.Changed -= OnDeveloperChanged;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnSwapped(object? sender, EventArgs e)
    {
        _shown = _pages.Slot.Current;
        _page.Content = _pages.OpenPage();
        ShowBand();
    }

    private void OnPendingChanged(object? sender, EventArgs e) => ShowBand();

    private void OnDeveloperChanged(object? sender, string id)
    {
        if (id == _pages.Slot.Id) Avalonia.Threading.Dispatcher.UIThread.Post(ShowBand);
    }

    private void ShowBand()
    {
        var session = _developer?.Session(_pages.Slot.Id);
        if (session is null)
        {
            _band.Content = _pages.Pending is { } pending ? UpdateBand(pending) : null;
            return;
        }
        if (_band.Content is Dev.ToolDevBand band && band.Session == session) return;
        _band.Content = new Dev.ToolDevBand(session, _developer!);
    }

    /// <summary>"Version x is ready" with Reload, above the page of a tool updated while its page was open.</summary>
    private Control UpdateBand(ToolCandidate pending)
    {
        var reload = new Button { Classes = { "chip" }, Content = "Reload", VerticalAlignment = VerticalAlignment.Center };
        Avalonia.Automation.AutomationProperties.SetName(reload, $"Reload {_pages.Slot.Current.Info.Name} {pending.Manifest.Version}");
        reload.Click += (_, _) => _pages.ApplyPending();
        var line = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 10 };
        line.Children.Add(new TextBlock
        {
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis,
            Text = $"{_pages.Slot.Current.Info.Name} {pending.Manifest.Version} is ready. Reload to use it.",
        });
        Grid.SetColumn(reload, 1);
        line.Children.Add(reload);
        return new Border
        {
            Padding = new Thickness(14, 8),
            Background = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#4FC3F7"), 0.14),
            BorderBrush = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#4FC3F7")),
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = line,
        };
    }
}
