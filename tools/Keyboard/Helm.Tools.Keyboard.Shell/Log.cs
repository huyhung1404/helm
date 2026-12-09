namespace Helm.Keyboard.Shell;

/// <summary>Messages for DebugView; HELM_KEYBOARD_LOG=&lt;file&gt; in an app's environment also appends them there.</summary>
internal static class Log
{
    private static readonly string? File = Environment.GetEnvironmentVariable("HELM_KEYBOARD_LOG");

    public static void Info(string message) => Write($"[HelmKeyboard shell] {message}");

    public static void Error(string where, Exception ex) => Write($"[HelmKeyboard shell] {where} failed: {ex}");

    private static void Write(string line)
    {
        Native.OutputDebugString(line);
        if (File is null) return;
        try
        {
            System.IO.File.AppendAllText(File, $"{DateTime.Now:HH:mm:ss.fff} {line}{Environment.NewLine}");
        }
        catch
        {
            // Only a development aid.
        }
    }
}
