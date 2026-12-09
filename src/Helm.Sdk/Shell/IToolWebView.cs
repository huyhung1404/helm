using Avalonia.Controls;

namespace Helm.Sdk.Shell;

/// <summary>
/// A web page from a folder, shown inside the tool's view (an HTML report, a chart a tool made). A package may not
/// carry a browser of its own, so Helm lends one: WebView2 on Windows, Android's WebView on a phone. The page is
/// served from <see cref="ToolWebPage.Folder"/> at a private address and sees nothing else: no other file, no Helm,
/// no network unless allowed; links that leave it open in the browser. Since SDK 1.3; in services as itself.
/// </summary>
public interface IToolWebView
{
    /// <summary>False when this device cannot show web pages (no WebView2 runtime): show a way to open the file instead.</summary>
    bool IsSupported { get; }

    /// <summary>A control showing the page; it fills the space it is given.</summary>
    Control Create(ToolWebPage page);
}

/// <param name="Folder">The folder the page and its files are in; nothing outside it can be reached.</param>
/// <param name="File">The page, relative to the folder ("index.html", "report/plan.html").</param>
public sealed record ToolWebPage(string Folder, string File = "index.html")
{
    /// <summary>The page may load from the network (a library from a CDN). Off by default.</summary>
    public bool AllowNetwork { get; init; }
}
