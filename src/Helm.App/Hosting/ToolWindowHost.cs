using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Helm.Core.Settings;
using Helm.ToolHost;
using Microsoft.Extensions.Logging;

namespace Helm.App.Hosting;

/// <summary>
/// Windows a tool opens (SDK 1.3 <c>IToolWindows</c>): a plain Windows window with Helm's icon and theme, showing one
/// control of the tool. Size and place are remembered per tool and kind of window ("review.item") in
/// settings/tool-windows.json; a window that would open off every screen opens centred instead. UI thread only.
/// </summary>
internal sealed class ToolWindowHost(HelmPaths paths, ILogger<ToolWindowHost> logger) : IToolWindowHost
{
    private const double DefaultWidth = 1000, DefaultHeight = 780;
    private Dictionary<string, Placement>? _placements;

    private string File => paths.SettingsFile("tool-windows");

    public IToolWindowHandle Open(string placementKey, string title, Control content)
    {
        var window = new Window
        {
            Title = title,
            Content = content,
            Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://Helm/Assets/helm.ico"))),
            Width = DefaultWidth,
            Height = DefaultHeight,
            MinWidth = 420,
            MinHeight = 360,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
        };
        if (Placements().TryGetValue(placementKey, out var placement) && placement.Fits(window))
        {
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Position = new PixelPoint(placement.X, placement.Y);
            window.Width = placement.Width;
            window.Height = placement.Height;
            if (placement.Maximized) window.WindowState = WindowState.Maximized;
        }
        var handle = new Handle(window);
        window.Closing += (_, _) => Remember(placementKey, window);
        window.Show();
        Handle.Bring(window);
        return handle;
    }

    private Dictionary<string, Placement> Placements()
    {
        if (_placements is not null) return _placements;
        try
        {
            _placements = System.IO.File.Exists(File)
                ? JsonSerializer.Deserialize<Dictionary<string, Placement>>(System.IO.File.ReadAllText(File)) ?? []
                : [];
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            logger.LogWarning("Tool window places could not be read: {Type}", ex.GetType().Name);
            _placements = [];
        }
        return _placements;
    }

    private void Remember(string key, Window window)
    {
        var maximized = window.WindowState == WindowState.Maximized;
        var places = Placements();
        // A maximized window keeps the size it had before, so it comes back to it when restored.
        var old = places.GetValueOrDefault(key);
        places[key] = maximized && old is not null
            ? old with { Maximized = true }
            : new Placement(window.Position.X, window.Position.Y, window.Width, window.Height, maximized);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(File)!);
            System.IO.File.WriteAllText(File, JsonSerializer.Serialize(places));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning("Tool window places could not be saved: {Type}", ex.GetType().Name);
        }
    }

    private sealed record Placement(int X, int Y, double Width, double Height, bool Maximized)
    {
        /// <summary>Whether its top left corner is on a screen today (screens come and go).</summary>
        public bool Fits(Window window) =>
            window.Screens.All.Any(s => s.WorkingArea.Contains(new PixelPoint(X + 40, Y + 20)));
    }

    private sealed class Handle : IToolWindowHandle
    {
        private readonly Window _window;
        private bool _closed;

        public Handle(Window window)
        {
            _window = window;
            window.Closed += (_, _) =>
            {
                _closed = true;
                // The tool's control leaves the window, so nothing of an unloaded tool is held by it.
                window.Content = null;
                Closed?.Invoke();
            };
        }

        public event Action? Closed;

        public void BringToFront()
        {
            if (!_closed) Bring(_window);
        }

        public void Close()
        {
            if (!_closed) _window.Close();
        }

        internal static void Bring(Window window)
        {
            if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
            window.Activate();
            // In front even when another app has the foreground (as the shell does for its own windows).
            window.Topmost = true;
            window.Topmost = false;
        }
    }
}
