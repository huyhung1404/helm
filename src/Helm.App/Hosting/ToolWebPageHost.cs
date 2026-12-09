using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using Helm.Sdk.Shell;
using Microsoft.Extensions.Logging;
using Helm.ToolHost;
using Microsoft.Web.WebView2.Core;

namespace Helm.App.Hosting;

/// <summary>
/// A tool's web page on Windows (SDK 1.3 <c>IToolWebView</c>): WebView2 in a <see cref="NativeControlHost"/>, as the
/// SSH terminal does. The page's folder is served at a private origin (https://tool-page.helm/) by Helm itself: a path
/// that leaves the folder, or passes through a link (junction, symbolic link), gets a 403. Other addresses: refused
/// unless the page allows the network; navigation away opens the browser instead. No dev tools, downloads, pop-ups,
/// permissions or host objects. Being a native window it is drawn over Avalonia: a sheet over the page hides behind it.
/// </summary>
internal sealed class ToolWebPageHost : NativeControlHost
{
    private const string Origin = ToolWebFiles.Origin;

    private static Task<CoreWebView2Environment>? s_environment;

    private readonly ToolWebPage _page;
    private readonly string _dataFolder;
    private readonly ILogger _logger;
    private IPlatformHandle? _window;
    private CoreWebView2Environment? _environment;
    private CoreWebView2Controller? _controller;

    private ToolWebPageHost(ToolWebPage page, string dataFolder, ILogger logger)
    {
        _page = page;
        _dataFolder = dataFolder;
        _logger = logger;
    }

    /// <summary>Whether the WebView2 runtime is installed (else tools are told web pages are not supported).</summary>
    public static bool IsAvailable()
    {
        try
        {
            return !string.IsNullOrEmpty(CoreWebView2Environment.GetAvailableBrowserVersionString());
        }
        catch (Exception ex) when (ex is WebView2RuntimeNotFoundException or COMException or DllNotFoundException)
        {
            return false;
        }
    }

    /// <summary>The page, with a message in its place when WebView2 fails to start.</summary>
    public static Control Create(ToolWebPage page, string dataFolder, ILogger logger) => new ToolWebPageHost(page, dataFolder, logger);

    protected override IPlatformHandle CreateNativeControlCore(IPlatformHandle parent)
    {
        var window = base.CreateNativeControlCore(parent);
        _window = window;
        SizeChanged += OnSizeChanged;
        LayoutUpdated += OnLayoutUpdated;
        _ = InitializeAsync(window);
        return window;
    }

    protected override void DestroyNativeControlCore(IPlatformHandle control)
    {
        SizeChanged -= OnSizeChanged;
        LayoutUpdated -= OnLayoutUpdated;
        _window = null;
        var controller = _controller;
        _controller = null;
        try
        {
            controller?.Close();
        }
        catch (Exception ex) when (ex is InvalidOperationException or COMException)
        {
            _logger.LogDebug("Closing a tool's web page failed: {Type}", ex.GetType().Name);
        }
        base.DestroyNativeControlCore(control);
    }

    private void OnSizeChanged(object? sender, SizeChangedEventArgs e) => Dispatcher.UIThread.Post(Fit, DispatcherPriority.Loaded);

    private void OnLayoutUpdated(object? sender, EventArgs e) => Fit();

    private void Fit()
    {
        if (_controller is not { } controller) return;
        var scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        var width = (int)Math.Round(Bounds.Width * scale);
        var height = (int)Math.Round(Bounds.Height * scale);
        if (width <= 0 || height <= 0) return;
        try
        {
            if (controller.Bounds.Width != width || controller.Bounds.Height != height)
                controller.Bounds = new System.Drawing.Rectangle(0, 0, width, height);
        }
        catch (Exception ex) when (ex is InvalidOperationException or COMException)
        {
            _logger.LogDebug("Sizing a tool's web page failed: {Type}", ex.GetType().Name);
        }
    }

    private async Task InitializeAsync(IPlatformHandle window)
    {
        try
        {
            s_environment ??= CoreWebView2Environment.CreateAsync(null, _dataFolder);
            _environment = await s_environment.ConfigureAwait(true);
            var controller = await _environment.CreateCoreWebView2ControllerAsync(window.Handle).ConfigureAwait(true);
            if (_window?.Handle != window.Handle)
            {
                controller.Close();
                return;
            }
            _controller = controller;
            controller.IsVisible = true;
            Fit();
            Dispatcher.UIThread.Post(Fit, DispatcherPriority.Loaded);
            var core = controller.CoreWebView2;
            var settings = core.Settings;
            settings.AreDevToolsEnabled = false;
            settings.IsStatusBarEnabled = false;
            settings.IsPasswordAutosaveEnabled = false;
            settings.IsGeneralAutofillEnabled = false;
            settings.AreHostObjectsAllowed = false;
            settings.IsWebMessageEnabled = false;
            settings.IsSwipeNavigationEnabled = false;
            core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += OnResourceRequested;
            core.NavigationStarting += OnNavigationStarting;
            core.NewWindowRequested += (_, e) =>
            {
                e.Handled = true;
                OpenOutside(e.Uri);
            };
            core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
            core.DownloadStarting += (_, e) => e.Cancel = true;
            core.Navigate(ToolWebFiles.UrlOf(_page.File));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _logger.LogWarning(ex, "A tool's web page could not start WebView2");
        }
    }

    private void OnResourceRequested(object? sender, CoreWebView2WebResourceRequestedEventArgs e)
    {
        if (_environment is null) return;
        var uri = e.Request.Uri;
        if (uri.StartsWith(Origin, StringComparison.OrdinalIgnoreCase))
        {
            if (ToolWebFiles.FileFor(_page.Folder, uri) is { } file)
            {
                var type = ToolWebFiles.ContentType(file);
                e.Response = _environment.CreateWebResourceResponse(File.OpenRead(file), 200, "OK", $"Content-Type: {type}\r\nCache-Control: no-store");
            }
            else e.Response = _environment.CreateWebResourceResponse(null, 403, "Forbidden", "");
            return;
        }
        // data: and blob: URLs the page makes itself are its own; anything else is the network.
        if (uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase) || uri.StartsWith("blob:", StringComparison.OrdinalIgnoreCase)) return;
        if (!_page.AllowNetwork) e.Response = _environment.CreateWebResourceResponse(null, 403, "Forbidden", "");
    }

    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (e.Uri.StartsWith(Origin, StringComparison.OrdinalIgnoreCase)) return;
        e.Cancel = true;
        OpenOutside(e.Uri);
    }

    /// <summary>A link that leaves the page: the browser (only web addresses; never a file or a program).</summary>
    private void OpenOutside(string uri)
    {
        if (!Uri.TryCreate(uri, UriKind.Absolute, out var target) || target.Scheme is not ("https" or "http")) return;
        if (TopLevel.GetTopLevel(this)?.Launcher is { } launcher) _ = launcher.LaunchUriAsync(target);
    }
}
