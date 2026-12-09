using Helm.Typing.Tip.Interop;

namespace Helm.Typing.Tip;

/// <summary>
/// Messages for DebugView (OutputDebugString): the input method runs inside other apps, some of which may not write
/// files at all. While developing, HELM_KEYBOARD_LOG=&lt;file&gt; in an app's environment also appends them to that file.
/// </summary>
internal static class Log
{
    /// <summary>
    /// HELM_KEYBOARD_LOG in the app's environment, else the LogFile value under HKCU\Software\Helm\Keyboard (to log
    /// in apps that were not started with the variable, such as VS Code); read once, when the core loads.
    /// </summary>
    private static readonly string? File = Environment.GetEnvironmentVariable("HELM_KEYBOARD_LOG") ?? FromRegistry();

    private static string? FromRegistry()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(KeyboardIds.SettingsKey);
            return key?.GetValue("LogFile") as string is { Length: > 0 } file ? file : null;
        }
        catch
        {
            return null;
        }
    }

    public static bool IsVerbose => File is not null;

    public static void Info(string message) => Write($"[HelmKeyboard] {message}");

    public static void Error(string where, Exception ex) => Write($"[HelmKeyboard] {where} failed: {ex}");

    private static void Write(string line)
    {
        Native.OutputDebugString(line);
        if (File is null) return;
        try
        {
            System.IO.File.AppendAllText(File, $"{DateTime.Now:HH:mm:ss.fff} [{Environment.ProcessId}] {line}{Environment.NewLine}");
        }
        catch
        {
            // Only a development aid.
        }
    }
}
