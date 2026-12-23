using System.Runtime.InteropServices;

namespace Helm.Typing;

/// <summary>What a <see cref="TypingTrace"/> event is.</summary>
public enum TraceKind : ushort
{
    TestKeyDown = 1,
    KeyDown = 2,
    TestKeyUp = 3,
    KeyUp = 4,
    /// <summary>The app's text around the caret after the input method changed it (<see cref="TraceEvent.App"/>).</summary>
    AppText = 5,
    /// <summary>An edit of the app's text could not run at once and was queued (<see cref="TraceEvent.Result"/>).</summary>
    EditQueued = 6,
    /// <summary>The focus moved to another text box.</summary>
    Focus = 7,
    /// <summary>V/E switched (<see cref="TraceFlags.Vietnamese"/> is the new state).</summary>
    Switch = 8,
    /// <summary>The app ended the word by itself.</summary>
    Terminated = 9,
    /// <summary>A click handed the word over first.</summary>
    Click = 10,
    /// <summary>The word typed into the app as keys (<see cref="TraceEvent.App"/>: "keep k, b back, text").</summary>
    AsKeys = 11,
    /// <summary>The input method started in an app.</summary>
    Activated = 12,
}

[Flags]
public enum TraceFlags : ushort
{
    None = 0,
    Shift = 1 << 0,
    Ctrl = 1 << 1,
    Alt = 1 << 2,
    CapsLock = 1 << 3,
    Vietnamese = 1 << 4,
    /// <summary>The input method kept the key from the app.</summary>
    Eaten = 1 << 5,
    /// <summary>A password box or a page with no text box: the key is not written down.</summary>
    Masked = 1 << 6,
    /// <summary>A key the input method (or another tool) sent itself.</summary>
    Own = 1 << 7,
    /// <summary>The word is a composition in the app.</summary>
    Composing = 1 << 8,
    ComposeOnly = 1 << 9,
    AsKeys = 1 << 10,
    Transitory = 1 << 11,
    /// <summary>The key's lParam says it was already down (auto-repeat).</summary>
    Repeat = 1 << 12,
    Extended = 1 << 13,
}

/// <summary>One thing the input method did, as read back from a <see cref="TypingTrace"/>.</summary>
public sealed record TraceEvent
{
    public long Sequence { get; init; }

    /// <summary>UTC.</summary>
    public DateTime Time { get; init; }

    public int Process { get; init; }

    public int Thread { get; init; }

    public string Exe { get; init; } = "";

    public TraceKind Kind { get; init; }

    public int Key { get; init; }

    public int Scan { get; init; }

    public TraceFlags Flags { get; init; }

    /// <summary>KeyRoute's decision (<see cref="KeyStep"/>), for key events.</summary>
    public KeyStep? Step { get; init; }

    public int Result { get; init; }

    /// <summary>The word before the key.</summary>
    public string Before { get; init; } = "";

    /// <summary>The word after the key.</summary>
    public string After { get; init; } = "";

    /// <summary>The app's text around the caret, the caret or selection in [ ] (<see cref="TraceKind.AppText"/>).</summary>
    public string App { get; init; } = "";
}

/// <summary>
/// The last few thousand things Helm Keyboard's input method did in every app, kept in memory shared by every app of
/// this Windows session (a named file mapping, nothing on disk), so a report of a typing problem can be made after the
/// fact. Off unless Helm turns it on (<see cref="Enabled"/>). Passwords and pages without a text box are written down
/// as masked keys only.
/// </summary>
public sealed unsafe class TypingTrace : IDisposable
{
    public const string Name = @"Local\HelmKeyboardTrace-2";
    /// <summary>About five events a key (test down, down, test up, up, the app's text): over 6000 keys, ~10 MB.</summary>
    public const int Capacity = 32768;

    private const uint Magic = 0x4B544D48; // "HMTK"
    private const int HeaderSize = 64;
    private const int RecordSize = 320;
    private const int ExeChars = 24, WordChars = 28, AppChars = 56;
    private const int Size = HeaderSize + (Capacity * RecordSize);

    // Header: magic, version, capacity, record size, enabled, (pad), next sequence.
    private const int EnabledAt = 16, NextAt = 24;

    // Record: sequence (written last: 0 while it is being written), time, process, thread, kind, key, scan, flags,
    // step (+1, 0 = none), result, exe, word before, word after, app text.
    private const int TimeAt = 8, ProcessAt = 16, ThreadAt = 20, KindAt = 24, KeyAt = 26, ScanAt = 28, FlagsAt = 30, StepAt = 32,
        ResultAt = 36, ExeAt = 40, BeforeAt = ExeAt + (ExeChars * 2), AfterAt = BeforeAt + (WordChars * 2), AppAt = AfterAt + (WordChars * 2);

    // Everyone in this session (interactive users), the system and administrators; low-integrity apps may write too.
    private const string Security = "D:(A;;GA;;;IU)(A;;GA;;;SY)(A;;GA;;;BA)S:(ML;;NW;;;LW)";

    private nint _mapping;
    private byte* _view;

    private TypingTrace(nint mapping, byte* view)
    {
        _mapping = mapping;
        _view = view;
    }

    /// <summary>Opens the shared trace, making it when no one has; null when Windows refuses (an app in a sandbox).</summary>
    public static TypingTrace? Open() => Open(Name);

    /// <summary>Another trace than the one every app writes to (tests).</summary>
    public static TypingTrace? Open(string name)
    {
        if (!OperatingSystem.IsWindows()) return null;
        nint descriptor = 0;
        try
        {
            fixed (char* sddl = Security)
                ConvertStringSecurityDescriptorToSecurityDescriptorW(sddl, 1, &descriptor, null);
            var attributes = new SecurityAttributes { Length = sizeof(SecurityAttributes), Descriptor = descriptor };
            nint mapping;
            fixed (char* chars = name)
                mapping = CreateFileMappingW(-1, descriptor == 0 ? null : &attributes, PAGE_READWRITE, 0, Size, chars);
            if (mapping == 0) return null;
            var view = (byte*)MapViewOfFile(mapping, FILE_MAP_ALL_ACCESS, 0, 0, Size);
            if (view is null)
            {
                CloseHandle(mapping);
                return null;
            }
            // A new mapping is zeroes: the first to open it writes the header.
            if (Interlocked.CompareExchange(ref *(int*)view, unchecked((int)Magic), 0) == 0)
            {
                ((int*)view)[1] = 1;
                ((int*)view)[2] = Capacity;
                ((int*)view)[3] = RecordSize;
            }
            else if (*(uint*)view != Magic || ((int*)view)[2] != Capacity || ((int*)view)[3] != RecordSize)
            {
                UnmapViewOfFile(view);
                CloseHandle(mapping);
                return null;
            }
            return new TypingTrace(mapping, view);
        }
        finally
        {
            if (descriptor != 0) LocalFree(descriptor);
        }
    }

    /// <summary>Whether the input method writes events down (Helm's setting).</summary>
    public bool Enabled
    {
        get => _view is not null && Volatile.Read(ref *(int*)(_view + EnabledAt)) != 0;
        set
        {
            if (_view is not null) Volatile.Write(ref *(int*)(_view + EnabledAt), value ? 1 : 0);
        }
    }

    public void Write(TraceKind kind, string exe, int key = 0, int scan = 0, TraceFlags flags = TraceFlags.None, KeyStep? step = null,
        int result = 0, string? before = null, string? after = null, string? app = null)
    {
        if (_view is null) return;
        var sequence = Interlocked.Increment(ref *(long*)(_view + NextAt));
        var record = _view + HeaderSize + ((sequence - 1) % Capacity * RecordSize);
        Volatile.Write(ref *(long*)record, 0);
        new Span<byte>(record + 8, RecordSize - 8).Clear();
        *(long*)(record + TimeAt) = DateTime.UtcNow.Ticks;
        *(int*)(record + ProcessAt) = Environment.ProcessId;
        *(int*)(record + ThreadAt) = Environment.CurrentManagedThreadId;
        *(ushort*)(record + KindAt) = (ushort)kind;
        *(ushort*)(record + KeyAt) = (ushort)key;
        *(ushort*)(record + ScanAt) = (ushort)scan;
        *(ushort*)(record + FlagsAt) = (ushort)flags;
        *(record + StepAt) = step is { } s ? (byte)((int)s + 1) : (byte)0;
        *(int*)(record + ResultAt) = result;
        Put(record + ExeAt, ExeChars, exe);
        Put(record + BeforeAt, WordChars, before);
        Put(record + AfterAt, WordChars, after);
        Put(record + AppAt, AppChars, app);
        Volatile.Write(ref *(long*)record, sequence);
    }

    /// <summary>The events still kept, oldest first.</summary>
    public List<TraceEvent> Read()
    {
        var events = new List<TraceEvent>();
        if (_view is null) return events;
        var next = Volatile.Read(ref *(long*)(_view + NextAt));
        for (var sequence = Math.Max(1, next - Capacity + 1); sequence <= next; sequence++)
        {
            var record = _view + HeaderSize + ((sequence - 1) % Capacity * RecordSize);
            if (Volatile.Read(ref *(long*)record) != sequence) continue;
            var step = *(record + StepAt);
            var item = new TraceEvent
            {
                Sequence = sequence,
                Time = new DateTime(*(long*)(record + TimeAt), DateTimeKind.Utc),
                Process = *(int*)(record + ProcessAt),
                Thread = *(int*)(record + ThreadAt),
                Kind = (TraceKind)(*(ushort*)(record + KindAt)),
                Key = *(ushort*)(record + KeyAt),
                Scan = *(ushort*)(record + ScanAt),
                Flags = (TraceFlags)(*(ushort*)(record + FlagsAt)),
                Step = step == 0 ? null : (KeyStep)(step - 1),
                Result = *(int*)(record + ResultAt),
                Exe = Get(record + ExeAt, ExeChars),
                Before = Get(record + BeforeAt, WordChars),
                After = Get(record + AfterAt, WordChars),
                App = Get(record + AppAt, AppChars),
            };
            // Overwritten while it was being read: too old to keep.
            if (Volatile.Read(ref *(long*)record) == sequence) events.Add(item);
        }
        return events;
    }

    public void Dispose()
    {
        if (_view is not null) UnmapViewOfFile(_view);
        if (_mapping != 0) CloseHandle(_mapping);
        _view = null;
        _mapping = 0;
    }

    private static void Put(byte* at, int chars, string? text)
    {
        if (string.IsNullOrEmpty(text)) return;
        // The end of the text matters most (the word, the caret): keep that when it is too long.
        var span = text.AsSpan();
        if (span.Length > chars) span = span[^chars..];
        span.CopyTo(new Span<char>(at, chars));
    }

    private static string Get(byte* at, int chars)
    {
        var span = new ReadOnlySpan<char>(at, chars);
        var end = span.IndexOf('\0');
        return (end < 0 ? span : span[..end]).ToString();
    }

    private const uint PAGE_READWRITE = 0x04, FILE_MAP_ALL_ACCESS = 0xF001F;

    [StructLayout(LayoutKind.Sequential)]
    private struct SecurityAttributes
    {
        public int Length;
        public nint Descriptor;
        public int InheritHandle;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nint CreateFileMappingW(nint file, SecurityAttributes* attributes, uint protect, uint sizeHigh, uint sizeLow, char* name);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern void* MapViewOfFile(nint mapping, uint access, uint offsetHigh, uint offsetLow, nuint bytes);

    [DllImport("kernel32.dll")]
    private static extern int UnmapViewOfFile(void* view);

    [DllImport("kernel32.dll")]
    private static extern int CloseHandle(nint handle);

    [DllImport("kernel32.dll")]
    private static extern nint LocalFree(nint memory);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern int ConvertStringSecurityDescriptorToSecurityDescriptorW(char* sddl, uint revision, nint* descriptor, uint* size);
}
