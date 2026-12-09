using Android.Content;
using Android.Webkit;
using Avalonia.Android;
using Avalonia.Controls;
using Avalonia.Platform;
using Helm.Core.Platform;
using Helm.Sdk.Shell;
using Helm.ToolHost;

namespace Helm.App.Android.Hosting;

/// <summary>
/// A tool's web page on Android (SDK 1.3 <c>IToolWebView</c>): Android's WebView, as the SSH terminal uses it. The
/// page's folder is served at the private origin by Helm (<see cref="ToolWebFiles"/>: nothing outside it, no links);
/// other addresses are refused unless the page allows the network; navigation away opens the browser. No file or
/// content access, no pop-ups, no JavaScript interface.
/// </summary>
internal sealed class ToolWebPageHost(ToolWebPage page) : NativeControlHost
{
    private WebView? _web;

    protected override IPlatformHandle CreateNativeControlCore(IPlatformHandle parent)
    {
        var context = (Context?)ActivityHost.Latest ?? global::Android.App.Application.Context;
        var web = new WebView(context);
        var settings = web.Settings;
        settings.JavaScriptEnabled = true;
        settings.AllowFileAccess = false;
        settings.AllowContentAccess = false;
        settings.DomStorageEnabled = true;
        settings.JavaScriptCanOpenWindowsAutomatically = false;
        settings.SetSupportMultipleWindows(false);
        settings.SetGeolocationEnabled(false);
        settings.CacheMode = CacheModes.NoCache;
        settings.MediaPlaybackRequiresUserGesture = true;
        settings.BuiltInZoomControls = true;
        settings.DisplayZoomControls = false;
        web.SetWebViewClient(new Client(page));
        web.LoadUrl(ToolWebFiles.UrlOf(page.File));
        _web = web;
        return new AndroidViewControlHandle(web);
    }

    protected override void DestroyNativeControlCore(IPlatformHandle control)
    {
        var web = _web;
        _web = null;
        try
        {
            if (web is not null && web.Handle != IntPtr.Zero)
            {
                web.StopLoading();
                web.Destroy();
            }
        }
        catch (Java.Lang.Exception)
        {
            // The view is going anyway.
        }
        base.DestroyNativeControlCore(control);
    }

    private sealed class Client(ToolWebPage page) : WebViewClient
    {
        private static readonly Dictionary<string, string> NoHeaders = new();

        public override WebResourceResponse? ShouldInterceptRequest(WebView? view, IWebResourceRequest? request)
        {
            var url = request?.Url?.ToString() ?? "";
            if (url.StartsWith(ToolWebFiles.Origin, StringComparison.OrdinalIgnoreCase))
            {
                if (ToolWebFiles.FileFor(page.Folder, url) is { } file)
                {
                    var type = ToolWebFiles.ContentType(file).Split(';')[0];
                    return new WebResourceResponse(type, "utf-8", 200, "OK", new Dictionary<string, string> { ["Cache-Control"] = "no-store" }, File.OpenRead(file));
                }
                return Forbidden();
            }
            if (url.StartsWith("data:", StringComparison.OrdinalIgnoreCase) || url.StartsWith("blob:", StringComparison.OrdinalIgnoreCase)) return null;
            return page.AllowNetwork ? null : Forbidden();
        }

        /// <summary>The page stays at its origin; a web link opens in the browser.</summary>
        public override bool ShouldOverrideUrlLoading(WebView? view, IWebResourceRequest? request)
        {
            var url = request?.Url?.ToString() ?? "";
            if (url.StartsWith(ToolWebFiles.Origin, StringComparison.OrdinalIgnoreCase)) return false;
            if (request?.Url is { Scheme: "https" or "http" } target && view?.Context is { } context)
            {
                try
                {
                    context.StartActivity(new Intent(Intent.ActionView, target).AddFlags(ActivityFlags.NewTask));
                }
                catch (ActivityNotFoundException)
                {
                    // No browser: the link goes nowhere.
                }
            }
            return true;
        }

        public override bool OnRenderProcessGone(WebView? view, RenderProcessGoneDetail? detail) => true;

        private static WebResourceResponse Forbidden() =>
            new("text/plain", "utf-8", 403, "Forbidden", NoHeaders, new MemoryStream());
    }
}
