using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using FluentIcons.Common;
using Helm.Core.Hotkeys;
using Helm.Core.Modules;
using Helm.Core.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Helm.App.Hosting;

/// <summary>
/// SPIKE (spike/tool-packages): tools Helm was not built with.
/// <list type="bullet">
/// <item>Installed: &lt;data&gt;/tool-packages/&lt;Name&gt;/&lt;Name&gt;.dll, loaded once at start.</item>
/// <item>Development: <c>--dev-tool &lt;path to the tool's dll&gt;</c>. Helm watches that file; each build swaps the tool in
/// place while Helm runs (new collectible load context, the old one unloaded), and its open tab shows the new page.</item>
/// </list>
/// No signature check and no data fork yet: the spike answers "can a tool be reloaded while Helm runs".
/// </summary>
internal static class ToolPackages
{
    public static void Register(IServiceCollection services, HelmPaths paths, string[] args)
    {
        var root = Path.Combine(paths.Root, "tool-packages");
        if (Directory.Exists(root))
        {
            foreach (var dir in Directory.GetDirectories(root))
            {
                var main = Path.Combine(dir, Path.GetFileName(dir) + ".dll");
                if (File.Exists(main)) services.AddSingleton<IHelmModule>(sp => new PackagedTool(sp, main, watch: false));
            }
        }

        var dev = Array.FindIndex(args, a => a.Equals("--dev-tool", StringComparison.OrdinalIgnoreCase));
        if (dev >= 0 && dev + 1 < args.Length && File.Exists(args[dev + 1]))
        {
            var path = Path.GetFullPath(args[dev + 1]);
            services.AddSingleton<IHelmModule>(sp => new PackagedTool(sp, path, watch: true));
        }
    }
}

/// <summary>
/// Helm's side of a packaged tool: a module that stays registered while the tool behind it is loaded and, in development,
/// replaced. Its page is a frame that keeps its place in the tab; only what is inside it changes on a reload.
/// </summary>
internal sealed class PackagedTool : HelmModuleBase, IDisposable
{
    private readonly IServiceProvider _services;
    private readonly string _path;
    private readonly bool _dev;
    private readonly ILogger _logger;
    private readonly ContentControl _frame = new();
    private readonly TextBlock _banner = new() { Foreground = Brushes.White, Margin = new Avalonia.Thickness(12, 6), TextWrapping = TextWrapping.Wrap };
    private readonly FileSystemWatcher? _watcher;
    private readonly DispatcherTimer _debounce;
    private readonly List<WeakReference> _oldContexts = [];
    private IHelmModule _tool;
    private AssemblyLoadContext _context;
    private int _version;

    public PackagedTool(IServiceProvider services, string path, bool watch)
    {
        _services = services;
        _path = path;
        _dev = watch;
        _logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("Helm.App.ToolPackages");
        (_tool, _context) = Load();
        _tool.PropertyChanged += OnToolChanged;
        _debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        _debounce.Tick += (_, _) =>
        {
            _debounce.Stop();
            _ = ReloadAsync();
        };
        if (watch)
        {
            _watcher = new FileSystemWatcher(Path.GetDirectoryName(path)!, Path.GetFileName(path))
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
                EnableRaisingEvents = true,
            };
            _watcher.Changed += (_, _) => Dispatcher.UIThread.Post(Restart);
            _watcher.Created += (_, _) => Dispatcher.UIThread.Post(Restart);
            _watcher.Renamed += (_, _) => Dispatcher.UIThread.Post(Restart);
        }
    }

    private void Restart()
    {
        _debounce.Stop();
        _debounce.Start();
    }

    public override string Id => _tool.Id;
    public override string DisplayName => _tool.DisplayName;
    public override string Description => _tool.Description;
    public override ModuleGroup Group => _tool.Group;
    public override Symbol Icon => _tool.Icon;
    public override IImage? IconImage => _tool.IconImage;
    public override IReadOnlyList<HotkeyDefinition> Hotkeys => _tool.Hotkeys;

    public override Task EnableAsync(CancellationToken ct) => _tool.EnableAsync(ct);

    public override Task DisableAsync() => _tool.DisableAsync();

    public override Control CreatePage()
    {
        if (!_dev)
        {
            _frame.Content = _tool.CreatePage();
            return _frame;
        }
        _frame.Content = _tool.CreatePage();
        _version = 1;
        ShowBanner($"DEV · bản {_version} · {DateTime.Now:HH:mm:ss}");
        var banner = new Border { Background = new SolidColorBrush(Color.Parse("#B45309")), Child = _banner };
        var page = new DockPanel();
        DockPanel.SetDock(banner, Dock.Top);
        page.Children.Add(banner);
        page.Children.Add(_frame);
        return page;
    }

    private (IHelmModule Tool, AssemblyLoadContext Context) Load()
    {
        var context = new ToolContext(Path.GetDirectoryName(_path)!, collectible: _dev);
        // Development: read the bytes, so the file is never locked and the next build can overwrite it.
        var assembly = _dev
            ? context.LoadFromStream(new MemoryStream(File.ReadAllBytes(_path)))
            : context.LoadFromAssemblyPath(_path);
        var type = assembly.GetTypes().Single(t => t is { IsClass: true, IsAbstract: false } && typeof(IHelmModule).IsAssignableFrom(t));
        var tool = (IHelmModule)ActivatorUtilities.CreateInstance(_services, type);
        _logger.LogInformation("Tool package {Tool} loaded from {Path} ({Context})", tool.Id, _path, context.Name);
        return (tool, context);
    }

    private async Task ReloadAsync()
    {
        var clock = Stopwatch.StartNew();
        IHelmModule next;
        AssemblyLoadContext context;
        try
        {
            (next, context) = Load();
        }
        catch (Exception ex)
        {
            // A build still writing the file, or a tool that does not load: keep the running version, say why.
            _logger.LogWarning(ex, "Tool package reload failed; keeping version {Version}", _version);
            ShowBanner($"DEV · bản {_version} vẫn chạy · bản mới lỗi: {ex.GetBaseException().Message}");
            return;
        }

        var old = _tool;
        var oldContext = _context;
        old.PropertyChanged -= OnToolChanged;
        if (IsEnabled) await old.DisableAsync().ConfigureAwait(true);
        _tool = next;
        _context = context;
        _tool.PropertyChanged += OnToolChanged;
        if (IsEnabled) await _tool.EnableAsync(CancellationToken.None).ConfigureAwait(true);
        _frame.Content = _tool.CreatePage();
        _version++;
        var took = clock.ElapsedMilliseconds;

        (old as IDisposable)?.Dispose();
        oldContext.Unload();
        _oldContexts.Add(new WeakReference(oldContext));
        ShowBanner($"DEV · bản {_version} · nạp lại {took} ms · {DateTime.Now:HH:mm:ss}");
        _logger.LogInformation("Tool package {Tool} reloaded as version {Version} in {Ms} ms", Id, _version, took);

        // Did the old versions really leave memory? (A tool kept alive by a static cache would leak each reload.)
        await Task.Delay(1500).ConfigureAwait(true);
        for (var i = 0; i < 5 && _oldContexts.Any(w => w.IsAlive); i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            await Task.Delay(200).ConfigureAwait(true);
        }
        var alive = _oldContexts.Count(w => w.IsAlive);
        ShowBanner($"DEV · bản {_version} · nạp lại {took} ms · {DateTime.Now:HH:mm:ss} · bản cũ còn trong bộ nhớ: {alive}/{_oldContexts.Count}");
        _logger.LogInformation("Tool package {Tool}: {Alive}/{Total} old versions still in memory", Id, alive, _oldContexts.Count);
    }

    private void ShowBanner(string text) => _banner.Text = text;

    private void OnToolChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => OnPropertyChanged(e.PropertyName);

    public void Dispose() => _watcher?.Dispose();

    /// <summary>A tool's own load context: what Helm already has is shared, anything else comes from the tool's folder.</summary>
    private sealed class ToolContext(string dir, bool collectible) : AssemblyLoadContext("tool:" + Path.GetFileName(dir) + (collectible ? ":dev" : ""), collectible)
    {
        protected override Assembly? Load(AssemblyName name)
        {
            try
            {
                Default.LoadFromAssemblyName(name);
                return null;
            }
            catch (FileNotFoundException)
            {
                var own = Path.Combine(dir, name.Name + ".dll");
                return File.Exists(own) ? LoadFromStream(new MemoryStream(File.ReadAllBytes(own))) : null;
            }
        }
    }
}
