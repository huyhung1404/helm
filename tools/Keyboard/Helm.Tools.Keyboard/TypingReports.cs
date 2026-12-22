using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Helm.Typing;

namespace Helm.Tools.Keyboard;

/// <summary>
/// Reports of typing problems: the user says what went wrong, and the report keeps what Helm Keyboard's input method did
/// for the last typed keys (KeyboardSettings.ReportKeys) (<see cref="TypingTrace"/>, read from memory at that moment), with the time of each key,
/// for an agent to read (keyboard_reports, keyboard_report) and turn into a test. Kept in the tool's own folder, never
/// synced.
/// </summary>
public sealed class TypingReports : IDisposable
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly string _directory;
    private readonly string _toolVersion;
    private readonly object _gate = new();
    private TypingTrace? _trace;

    public TypingReports(string directory, string toolVersion)
    {
        _directory = directory;
        _toolVersion = toolVersion;
    }

    public string Directory => _directory;

    /// <summary>The shared trace's name (tests use their own).</summary>
    internal string TraceName { get; init; } = TypingTrace.Name;

    /// <summary>Raised after a report was made.</summary>
    public event EventHandler? Changed;

    /// <summary>Turns the input method's trace on or off (opening the shared memory the first time).</summary>
    public void SetTracing(bool on)
    {
        lock (_gate)
        {
            if (_trace is null && on) _trace = TypingTrace.Open(TraceName);
            if (_trace is not null) _trace.Enabled = on;
        }
    }

    public bool IsTracing
    {
        get
        {
            lock (_gate) return _trace is { Enabled: true };
        }
    }

    /// <summary>Makes a report of the keys typed last; null when the trace is off or holds nothing.</summary>
    public TypingReportInfo? Create(string note, KeyboardSettings settings)
    {
        List<TraceEvent> events;
        lock (_gate)
        {
            if (_trace is null) return null;
            events = _trace.Read();
        }
        var kept = LastTyped(events, Math.Clamp(settings.ReportKeys, 1, KeyboardSettings.ReportKeyChoices[^1]));
        if (kept.Count == 0) return null;
        var created = DateTimeOffset.Now;
        var id = created.ToString("yyyy-MM-dd-HHmmss", CultureInfo.InvariantCulture);
        var typed = kept.Count(IsTypedKey);
        var report = new Report
        {
            Id = id,
            Created = created,
            Note = note.Trim(),
            ToolVersion = _toolVersion,
            SpellCheck = settings.SpellCheck,
            ModernToneStyle = settings.ModernToneStyle,
            TypedKeys = typed,
            Events = ToRows(kept),
        };
        System.IO.Directory.CreateDirectory(_directory);
        File.WriteAllText(Path.Combine(_directory, id + ".json"), JsonSerializer.Serialize(report, Json));
        File.WriteAllText(Path.Combine(_directory, id + ".txt"), Timeline(report));
        Changed?.Invoke(this, EventArgs.Empty);
        return new TypingReportInfo(id, created, report.Note, report.Events.Count, typed);
    }

    /// <summary>The reports, newest first.</summary>
    public IReadOnlyList<TypingReportInfo> List()
    {
        if (!System.IO.Directory.Exists(_directory)) return [];
        var list = new List<TypingReportInfo>();
        foreach (var file in System.IO.Directory.EnumerateFiles(_directory, "*.json"))
        {
            if (Load(Path.GetFileNameWithoutExtension(file)) is { } report)
                list.Add(new TypingReportInfo(report.Id, report.Created, report.Note, report.Events.Count, report.TypedKeys));
        }
        return list.OrderByDescending(r => r.Created).ToList();
    }

    /// <summary>A report's timeline as text (what an agent reads), or null when there is no such report.</summary>
    public string? ReadTimeline(string id)
    {
        if (!IsId(id)) return null;
        var path = Path.Combine(_directory, id + ".txt");
        return File.Exists(path) ? File.ReadAllText(path) : null;
    }

    public string PathOf(string id) => Path.Combine(_directory, id + ".json");

    public void Dispose()
    {
        lock (_gate)
        {
            _trace?.Dispose();
            _trace = null;
        }
    }

    /// <summary>Every event since the <paramref name="keys"/>-th last typed key (or all the trace holds).</summary>
    internal static List<TraceEvent> LastTyped(IReadOnlyList<TraceEvent> events, int keys)
    {
        var start = events.Count;
        var typed = 0;
        while (start > 0 && typed < keys)
        {
            start--;
            if (IsTypedKey(events[start])) typed++;
        }
        return events.Skip(start).ToList();
    }

    /// <summary>A key going down that types or deletes something: a letter, a digit, a space, a mark, Backspace.</summary>
    internal static bool IsTypedKey(TraceEvent e) =>
        e.Kind == TraceKind.KeyDown && (e.Flags & (TraceFlags.Own | TraceFlags.Masked)) == 0 && (e.Flags & (TraceFlags.Ctrl | TraceFlags.Alt)) == 0
        && e.Key is 0x08 or 0x20 or >= 0x30 and <= 0x39 or >= 0x41 and <= 0x5A or >= 0xBA and <= 0xC0 or >= 0xDB and <= 0xDE;

    private static List<Row> ToRows(List<TraceEvent> events)
    {
        var rows = new List<Row>(events.Count);
        var first = events[0].Time;
        DateTime? lastKey = null;
        foreach (var e in events)
        {
            var isKey = e.Kind is TraceKind.KeyDown or TraceKind.KeyUp;
            rows.Add(new Row
            {
                Ms = Math.Round((e.Time - first).TotalMilliseconds, 1),
                GapMs = isKey && lastKey is { } before ? Math.Round((e.Time - before).TotalMilliseconds, 1) : null,
                App = e.Exe,
                Process = e.Process,
                Kind = e.Kind.ToString(),
                Key = e.Key == 0 && (e.Flags & TraceFlags.Masked) != 0 ? "•" : KeyName(e.Key, e.Flags),
                VirtualKey = e.Key,
                Scan = e.Scan,
                Flags = e.Flags == TraceFlags.None ? null : e.Flags.ToString(),
                Step = e.Step?.ToString(),
                Result = e.Result == 0 ? null : $"0x{e.Result:X8}",
                Before = NullIfEmpty(e.Before),
                After = NullIfEmpty(e.After),
                AppText = NullIfEmpty(e.App),
            });
            if (isKey) lastKey = e.Time;
        }
        return rows;
    }

    private static string? NullIfEmpty(string text) => text.Length == 0 ? null : text;

    internal static string KeyName(int key, TraceFlags flags)
    {
        var shift = (flags & TraceFlags.Shift) != 0;
        return key switch
        {
            0 => "",
            >= 0x41 and <= 0x5A => ((char)(shift ^ ((flags & TraceFlags.CapsLock) != 0) ? key : key + 32)).ToString(),
            >= 0x30 and <= 0x39 => ((char)key).ToString(),
            0x08 => "Backspace",
            0x09 => "Tab",
            0x0D => "Enter",
            0x10 or 0xA0 or 0xA1 => key == 0xA1 ? "RShift" : "Shift",
            0x11 or 0xA2 or 0xA3 => key == 0xA3 ? "RCtrl" : "Ctrl",
            0x12 or 0xA4 or 0xA5 => "Alt",
            0x14 => "CapsLock",
            0x1B => "Esc",
            0x20 => "Space",
            0x25 => "Left",
            0x26 => "Up",
            0x27 => "Right",
            0x28 => "Down",
            0x2E => "Delete",
            0x5B or 0x5C => "Win",
            0xBA => ";",
            0xBB => "=",
            0xBC => ",",
            0xBD => "-",
            0xBE => ".",
            0xBF => "/",
            0xC0 => "`",
            0xDB => "[",
            0xDC => "\\",
            0xDD => "]",
            0xDE => "'",
            0xE7 => "Unicode",
            _ => $"0x{key:X2}",
        };
    }

    /// <summary>The report as lines a person or an agent reads top to bottom.</summary>
    private static string Timeline(Report report)
    {
        var text = new StringBuilder();
        text.AppendLine($"Helm Keyboard typing report {report.Id} (tool {report.ToolVersion})");
        text.AppendLine($"Made {report.Created:yyyy-MM-dd HH:mm:ss zzz}; spell check {(report.SpellCheck ? "on" : "off")}, modern tone style {(report.ModernToneStyle ? "on" : "off")}");
        text.AppendLine($"Note: {(report.Note.Length == 0 ? "(none)" : report.Note)}");
        text.AppendLine($"{report.Events.Count} events, {report.TypedKeys} typed keys. Columns: ms since the first event, gap since the previous key event, app, what, key, step, word before → after, flags.");
        text.AppendLine();
        foreach (var row in report.Events)
        {
            var line = new StringBuilder();
            line.Append(CultureInfo.InvariantCulture, $"{row.Ms,9:0.0}");
            line.Append(row.GapMs is { } gap ? string.Create(CultureInfo.InvariantCulture, $" +{gap,6:0.0}") : "        ");
            line.Append(CultureInfo.InvariantCulture, $"  {row.App,-14} {row.Kind,-11}");
            if (row.Key.Length > 0) line.Append(CultureInfo.InvariantCulture, $" {row.Key,-9}");
            if (row.Step is { } step) line.Append(CultureInfo.InvariantCulture, $" {step}");
            var isKey = row.Kind is nameof(TraceKind.TestKeyDown) or nameof(TraceKind.KeyDown) or nameof(TraceKind.TestKeyUp) or nameof(TraceKind.KeyUp);
            if (isKey && row.Kind.EndsWith("Down", StringComparison.Ordinal) && (row.Before is not null || row.After is not null))
                line.Append(CultureInfo.InvariantCulture, $"  '{row.Before}' → '{row.After}'");
            else if (!isKey && row.Before is not null)
                line.Append(CultureInfo.InvariantCulture, $"  word '{row.Before}'");
            if (row.AppText is { } app) line.Append(CultureInfo.InvariantCulture, $"  app: \"{app}\"");
            if (row.Result is { } result) line.Append(CultureInfo.InvariantCulture, $"  {result}");
            if (row.Flags is { } flags) line.Append(CultureInfo.InvariantCulture, $"  [{flags}]");
            text.AppendLine(line.ToString());
        }
        return text.ToString();
    }

    private Report? Load(string id)
    {
        try
        {
            return JsonSerializer.Deserialize<Report>(File.ReadAllText(PathOf(id)), Json);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool IsId(string id) => id.Length > 0 && id.All(c => char.IsAsciiDigit(c) || c == '-');

    private sealed class Report
    {
        public string Id { get; set; } = "";
        public DateTimeOffset Created { get; set; }
        public string Note { get; set; } = "";
        public string ToolVersion { get; set; } = "";
        public bool SpellCheck { get; set; }
        public bool ModernToneStyle { get; set; }
        public int TypedKeys { get; set; }
        public List<Row> Events { get; set; } = [];
    }

    private sealed class Row
    {
        public double Ms { get; set; }
        public double? GapMs { get; set; }
        public string App { get; set; } = "";
        public int Process { get; set; }
        public string Kind { get; set; } = "";
        public string Key { get; set; } = "";
        public int VirtualKey { get; set; }
        public int Scan { get; set; }
        public string? Flags { get; set; }
        public string? Step { get; set; }
        public string? Result { get; set; }
        public string? Before { get; set; }
        public string? After { get; set; }
        public string? AppText { get; set; }
    }
}
