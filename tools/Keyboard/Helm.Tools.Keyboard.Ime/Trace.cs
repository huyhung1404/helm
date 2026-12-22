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
    private static bool _tried;
    private static long _triedAt;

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
                if (_tried && now - _triedAt < RetryMilliseconds) return null;
                lock (Gate)
                {
                    if (_trace is null && (!_tried || now - _triedAt >= RetryMilliseconds))
                    {
                        _tried = true;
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

    /// <summary>Auto-repeat (only for a key going down: a key going up always says it was down) and the extended bit.</summary>
    public static TraceFlags FromLParam(nint lParam, bool down)
    {
        var flags = TraceFlags.None;
        if (down && (lParam & (1 << 30)) != 0) flags |= TraceFlags.Repeat;
        if ((lParam & (1 << 24)) != 0) flags |= TraceFlags.Extended;
        return flags;
    }

    public static int Scan(nint lParam) => (int)((lParam >> 16) & 0xFF);
}
