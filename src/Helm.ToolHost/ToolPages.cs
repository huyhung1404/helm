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
{
    private readonly ConcurrentDictionary<string, ToolPages> _pages = new(StringComparer.Ordinal);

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

    public ToolSlot Slot => slot;

    /// <summary>Starts the tool in use once (its services, data, MCP tools); safe from any thread.</summary>
    public void EnsureStarted()
    {
        lock (_gate) slot.Current.Start(host, shell, platform);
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
        lock (_gate)
        {
            _checked = page;
            old = slot.Replace(next);
        }
        old.Dispose();
        return watch.Elapsed;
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

    public ToolPageHost(ToolPages pages, Dev.ToolDeveloper? developer)
    {
        _pages = pages;
        _developer = developer;
        SetDock(_band, Dock.Top);
        Children.Add(_band);
        Children.Add(_page);
        _page.Content = pages.OpenPage();
        ShowBand();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _pages.Slot.Swapped += OnSwapped;
        if (_developer is not null) _developer.Changed += OnDeveloperChanged;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _pages.Slot.Swapped -= OnSwapped;
        if (_developer is not null) _developer.Changed -= OnDeveloperChanged;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnSwapped(object? sender, EventArgs e)
    {
        _page.Content = _pages.OpenPage();
        ShowBand();
    }

    private void OnDeveloperChanged(object? sender, string id)
    {
        if (id == _pages.Slot.Id) Avalonia.Threading.Dispatcher.UIThread.Post(ShowBand);
    }

    private void ShowBand()
    {
        var session = _developer?.Session(_pages.Slot.Id);
        if (session is null)
        {
            _band.Content = null;
            return;
        }
        if (_band.Content is Dev.ToolDevBand band && band.Session == session) return;
        _band.Content = new Dev.ToolDevBand(session, _developer!);
    }
}
