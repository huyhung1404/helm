using Helm.Typing;

namespace Helm.Tools.Keyboard.Tests;

public sealed class TypingReportTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "helm-typing-reports-" + Guid.NewGuid().ToString("N"));
    private readonly string _name = @"Local\HelmKeyboardTraceTest-" + Guid.NewGuid().ToString("N");

    [Fact]
    public void The_trace_keeps_what_every_opener_writes_and_only_while_it_is_on()
    {
        using var helm = TypingTrace.Open(_name)!;
        using var app = TypingTrace.Open(_name)!;
        Assert.False(app.Enabled);
        helm.Enabled = true;
        Assert.True(app.Enabled);
        app.Write(TraceKind.KeyDown, "Zalo.exe", key: 'J', scan: 0x24, flags: TraceFlags.Vietnamese | TraceFlags.Eaten, step: KeyStep.Type,
            before: "m", after: "mj");
        app.Write(TraceKind.AppText, "Zalo.exe", app: "xin chào mọ[]");

        var events = helm.Read();
        Assert.Equal(2, events.Count);
        Assert.Equal(TraceKind.KeyDown, events[0].Kind);
        Assert.Equal('J', events[0].Key);
        Assert.Equal(KeyStep.Type, events[0].Step);
        Assert.Equal("mj", events[0].After);
        Assert.Equal("Zalo.exe", events[0].Exe);
        Assert.Null(events[1].Step);
        Assert.Equal("xin chào mọ[]", events[1].App);
    }

    [Fact]
    public void The_trace_goes_round_keeping_the_last_events()
    {
        using var trace = TypingTrace.Open(_name)!;
        for (var i = 0; i < TypingTrace.Capacity + 10; i++) trace.Write(TraceKind.KeyDown, "a.exe", key: 'A', before: i.ToString());
        var events = trace.Read();
        Assert.Equal(TypingTrace.Capacity, events.Count);
        Assert.Equal("10", events[0].Before);
        Assert.Equal((TypingTrace.Capacity + 9).ToString(), events[^1].Before);
    }

    [Fact]
    public void Long_text_keeps_its_end()
    {
        using var trace = TypingTrace.Open(_name)!;
        trace.Write(TraceKind.AppText, "a.exe", app: new string('x', 100) + "end[]");
        Assert.EndsWith("end[]", trace.Read()[0].App);
    }

    [Fact]
    public void A_report_goes_back_a_hundred_typed_keys()
    {
        var now = DateTime.UtcNow;
        var events = new List<TraceEvent>();
        for (var i = 0; i < 150; i++)
        {
            events.Add(new TraceEvent { Kind = TraceKind.KeyDown, Key = 'A', Time = now.AddSeconds(i - 150) });
            events.Add(new TraceEvent { Kind = TraceKind.KeyUp, Key = 'A', Time = now.AddSeconds(i - 150) });
        }
        var kept = TypingReports.LastTyped(events, 100);
        Assert.Equal(100, kept.Count(TypingReports.IsTypedKey));
        Assert.Equal(TraceKind.KeyDown, kept[0].Kind);
        Assert.Equal(150, TypingReports.LastTyped(events, 1000).Count(TypingReports.IsTypedKey));
    }

    [Fact]
    public void Masked_and_own_keys_and_shortcuts_are_not_typed_keys()
    {
        Assert.False(TypingReports.IsTypedKey(new TraceEvent { Kind = TraceKind.KeyDown, Key = 'A', Flags = TraceFlags.Ctrl }));
        Assert.False(TypingReports.IsTypedKey(new TraceEvent { Kind = TraceKind.KeyDown, Key = 0, Flags = TraceFlags.Masked }));
        Assert.False(TypingReports.IsTypedKey(new TraceEvent { Kind = TraceKind.KeyDown, Key = 0x08, Flags = TraceFlags.Own }));
        Assert.True(TypingReports.IsTypedKey(new TraceEvent { Kind = TraceKind.KeyDown, Key = 0x08 }));
        Assert.True(TypingReports.IsTypedKey(new TraceEvent { Kind = TraceKind.KeyDown, Key = 0x20 }));
    }

    [Fact]
    public void A_report_is_written_listed_and_read_back()
    {
        var reports = new TypingReports(_directory, "0.2.0") { TraceName = _name };
        try
        {
            Assert.Null(reports.Create("nothing yet", new KeyboardSettings()));
            reports.SetTracing(true);
            using (var app = TypingTrace.Open(_name)!)
            {
                foreach (var (key, before, after) in new[] { ('M', "", "m"), ('J', "m", "mj"), ('O', "mj", "mọ") })
                {
                    app.Write(TraceKind.KeyDown, "Zalo.exe", key: key, flags: TraceFlags.Vietnamese | TraceFlags.Eaten, step: KeyStep.Type, before: before, after: after);
                    app.Write(TraceKind.KeyUp, "Zalo.exe", key: key, flags: TraceFlags.Vietnamese | TraceFlags.Eaten);
                }
                app.Write(TraceKind.AppText, "Zalo.exe", app: "mọ[]");
            }
            var made = reports.Create("gõ một ra mọ", new KeyboardSettings())!;
            Assert.Equal(3, made.TypedKeys);
            Assert.Equal(7, made.Events);

            var listed = Assert.Single(reports.List());
            Assert.Equal("gõ một ra mọ", listed.Note);
            var timeline = reports.ReadTimeline(listed.Id)!;
            Assert.Contains("Note: gõ một ra mọ", timeline);
            Assert.Contains("'mj' → 'mọ'", timeline);
            Assert.Contains("app: \"mọ[]\"", timeline);
            Assert.Null(reports.ReadTimeline("..\\x"));
        }
        finally
        {
            reports.Dispose();
        }
    }

    [Theory]
    [InlineData(0x4A, TraceFlags.None, "j")]
    [InlineData(0x4A, TraceFlags.Shift, "J")]
    [InlineData(0x20, TraceFlags.None, "Space")]
    [InlineData(0x08, TraceFlags.None, "Backspace")]
    public void Keys_get_readable_names(int key, TraceFlags flags, string name) => Assert.Equal(name, TypingReports.KeyName(key, flags));

    public void Dispose()
    {
        if (Directory.Exists(_directory)) Directory.Delete(_directory, recursive: true);
    }
}
