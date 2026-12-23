namespace Helm.Tools.NovelReader.Host;

// What Novel Reader needs from the app around it, small enough that each place it runs gives it in a few lines: the
// package's entry (Helm.Sdk + Avalonia), the Android app (Helm's own services), the Gallery and tests (fakes). The
// names and members are those of Helm's services the code used before it became a package (2026-12).

/// <summary>The UI thread.</summary>
public interface IUiDispatcher
{
    bool CheckAccess();

    void Post(Action action);

    Task InvokeAsync(Action action);
}

public interface IClipboardService
{
    void SetText(string text);
}

public interface IDialogService
{
    Task<bool> ConfirmAsync(string title, string message, string confirmText);
}

public interface IDeviceInfo
{
    /// <summary>"PC-14395": where a novel was read last.</summary>
    string DeviceName { get; }
}

public interface IProcessLauncher
{
    void OpenFolder(string path);

    void OpenUrl(string url);
}

/// <summary>The tool's own folder on this device (never synced): dictionaries, the voice's model, the scraper's cache.</summary>
public interface INovelFolders
{
    string Root { get; }
}
