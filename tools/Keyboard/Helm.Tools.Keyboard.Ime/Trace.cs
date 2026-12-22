using Helm.Typing.Tip.Interop;

namespace Helm.Typing.Tip;

/// <summary>
/// This app's end of the <see cref="TypingTrace"/>: opened on first use (tried again every few seconds when Windows
/// refused), written to only while Helm has it on.
/// </summary>
internal static class Trace
{
    private const long RetryMilliseconds = 5000;
    private static readonly object Gate = new();
    private static TypingTrace? _trace;
    private static long _triedAt = long.MinValue;

    public static readonly string Exe = Path.GetFileName(Environment.ProcessPath ?? "?");

    /// <summary>The trace, when events are being written down; else null.</summary>
    public static TypingTrace? On
    {
        get
        {
            var trace = _trace;
            if (trace is null)
            {
                var now = Environment.TickCount64;
                if (now - _triedAt < RetryMilliseconds) return null;
                lock (Gate)
                {
                    if (_trace is null && now - _triedAt >= RetryMilliseconds)
                    {
                        _triedAt = now;
                        try
                        {
                            _trace = TypingTrace.Open();
                        }
                        catch (Exception ex)
                        {
                            Log.Error("opening the typing trace", ex);
                        }
                    }
                    trace = _trace;
                }
            }
            return trace is { Enabled: true } ? trace : null;
        }
    }

    public static TraceFlags Modifiers()
    {
        var flags = TraceFlags.None;
        if (Native.IsDown(Native.VK_SHIFT)) flags |= TraceFlags.Shift;
        if (Native.IsDown(Native.VK_CONTROL)) flags |= TraceFlags.Ctrl;
        if (Native.IsDown(Native.VK_MENU)) flags |= TraceFlags.Alt;
        if (Native.IsToggled(Native.VK_CAPITAL)) flags |= TraceFlags.CapsLock;
        return flags;
    }

    public static TraceFlags FromLParam(nint lParam)
    {
        var flags = TraceFlags.None;
        if ((lParam & (1 << 30)) != 0) flags |= TraceFlags.Repeat;
        if ((lParam & (1 << 24)) != 0) flags |= TraceFlags.Extended;
        return flags;
    }

    public static int Scan(nint lParam) => (int)((lParam >> 16) & 0xFF);
}
