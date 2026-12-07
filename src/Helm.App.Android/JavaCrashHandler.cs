namespace Helm.App.Android;

/// <summary>
/// Keeps the black box of a crash that happens in Java (an exception in the framework or in Java code Helm calls), which
/// the .NET handlers never see, then lets Android end the process as it would have. The next start offers to report it
/// with its stack, like a .NET crash.
/// </summary>
internal sealed class JavaCrashHandler : Java.Lang.Object, Java.Lang.Thread.IUncaughtExceptionHandler
{
    private static int s_written;
    private readonly string _file;
    private readonly Java.Lang.Thread.IUncaughtExceptionHandler? _previous;

    private JavaCrashHandler(string file, Java.Lang.Thread.IUncaughtExceptionHandler? previous)
    {
        _file = file;
        _previous = previous;
    }

    public static void Install(string file) =>
        Java.Lang.Thread.DefaultUncaughtExceptionHandler = new JavaCrashHandler(file, Java.Lang.Thread.DefaultUncaughtExceptionHandler);

    /// <summary>Writes the crash's black box once: a .NET exception that crosses into Java comes through both handlers.</summary>
    public static void Write(string file, Exception? exception)
    {
        if (Interlocked.Exchange(ref s_written, 1) != 0) return;
        Helm.Core.Diagnostics.BlackBox.Shared.WriteCrash(file, exception);
    }

    public void UncaughtException(Java.Lang.Thread t, Java.Lang.Throwable e)
    {
        try
        {
            Serilog.Log.Fatal(e, "Unhandled Java exception on {Thread}", t.Name);
            Write(_file, e);
        }
        catch (Exception)
        {
            // Going down anyway.
        }
        _previous?.UncaughtException(t, e);
    }
}
