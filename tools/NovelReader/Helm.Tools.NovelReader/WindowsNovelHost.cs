using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using Helm.Core.Ui;
using Helm.Sdk.Shell;
using Helm.Tools.NovelReader.Host;

namespace Helm.Tools.NovelReader;

// What the shared core asks the app for (Host/NovelHost.cs), on Windows: the SDK's shell and Avalonia's own services.

internal sealed class WindowsUi(IToolShell shell) : IUiDispatcher
{
    public bool CheckAccess() => Dispatcher.UIThread.CheckAccess();

    public void Post(Action action) => shell.Post(action);

    public Task InvokeAsync(Action action) => Dispatcher.UIThread.InvokeAsync(action).GetTask();
}

/// <summary>Helm's main window: the clipboard's and the questions' owner when no page of the tool is given.</summary>
internal static class HelmWindow
{
    public static Window? Main =>
        (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
}

internal sealed class WindowsClipboard : IClipboardService
{
    public void SetText(string text) => Dispatcher.UIThread.Post(() => _ = HelmWindow.Main?.Clipboard?.SetTextAsync(text));
}

/// <summary>Until the page gives its own (the view calls UseDialogs), questions show in Helm's window.</summary>
internal sealed class WindowsDialogs : IDialogService
{
    public Task<bool> ConfirmAsync(string title, string message, string confirmText) =>
        HelmWindow.Main is { } window
            ? new GlassDialogs(() => window.Content as Control ?? window).ConfirmAsync(title, message, confirmText)
            : Task.FromResult(false);
}

internal sealed class WindowsLauncher : IProcessLauncher
{
    public void OpenFolder(string path) => Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });

    public void OpenUrl(string url) => Start(new ProcessStartInfo(url) { UseShellExecute = true });

    private static void Start(ProcessStartInfo info)
    {
        try
        {
            Process.Start(info)?.Dispose();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // Nothing to open it with: nothing happens, as a click on a dead link.
        }
    }
}
