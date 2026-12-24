using System.Diagnostics;
using Helm.Core.Settings;
using Helm.Core.Sync;

namespace Helm.Tests;

/// <summary>When a requested sync runs: changes close together go in one run, a steady stream never holds it back for ever.</summary>
public sealed class SyncScheduleTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "helm-tests", Guid.NewGuid().ToString("N"));
    private readonly FakeSyncServer _server = new();
    private readonly byte[] _syncKey = SyncKeyring.CreateMasterKey();
    private readonly List<IDisposable> _owned = [];

    /// <summary>Long: a busy CI runner starts timers late. A run held back never comes, however long the wait.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    private SyncEngine Engine(TimeSpan debounce, TimeProvider? time = null)
    {
        var paths = new HelmPaths(_dir);
        var db = new SyncDatabase(paths.SyncDatabaseFile, TestKeys.Local);
        _owned.Add(db);
        var engine = new SyncEngine(db, _server.Connect(), new InMemoryMasterKeyStore(_syncKey), [], time: time, debounce: debounce);
        _owned.Add(engine);
        return engine;
    }

    private static Task<TimeSpan> NextRunAsync(SyncEngine engine, Stopwatch clock)
    {
        var done = new TaskCompletionSource<TimeSpan>(TaskCreationOptions.RunContinuationsAsynchronously);
        engine.StatusChanged += (_, s) =>
        {
            if (s.State != SyncState.Syncing) done.TrySetResult(clock.Elapsed);
        };
        return done.Task;
    }

    [Fact]
    public async Task A_steady_stream_of_requests_still_syncs_after_the_pause()
    {
        var engine = Engine(TimeSpan.FromMilliseconds(400));
        var clock = Stopwatch.StartNew();
        var ran = NextRunAsync(engine, clock);
        // A session publishing every 100 ms used to push the run back each time: it never went out while Claude worked.
        while (!ran.IsCompleted && clock.Elapsed < Patience)
        {
            engine.RequestSync();
            await Task.Delay(100);
        }
        Assert.True(ran.IsCompleted, "no sync ran while requests kept coming");
    }

    [Fact]
    public async Task A_request_made_when_a_run_is_due_does_not_push_it_back()
    {
        var time = new HeldTime();
        var engine = Engine(TimeSpan.FromMilliseconds(400), time);
        engine.RequestSync();
        // The run's time comes, but the timer is late (a busy PC), and requests go on.
        foreach (var at in (int[])[100, 399, 400, 450, 900])
        {
            time.Now = TimeSpan.FromMilliseconds(at);
            engine.RequestSync();
        }
        Assert.Equal([TimeSpan.FromMilliseconds(400)], time.Set);

        // Once it ran, the next request sets the timer again.
        var ran = NextRunAsync(engine, Stopwatch.StartNew());
        time.Fire();
        await ran.WaitAsync(Patience);
        engine.RequestSync();
        Assert.Equal(2, time.Set.Count);
    }

    [Fact]
    public void An_urgent_request_brings_a_run_forward()
    {
        var time = new HeldTime();
        var engine = Engine(TimeSpan.FromSeconds(30), time);
        engine.RequestSync();
        engine.RequestSyncSoon();
        engine.RequestSync();
        Assert.Equal([TimeSpan.FromSeconds(30), SyncEngine.SoonDelay], time.Set);
    }

    [Fact]
    public async Task A_command_goes_out_at_once()
    {
        var engine = Engine(TimeSpan.FromSeconds(30));
        var clock = Stopwatch.StartNew();
        var ran = NextRunAsync(engine, clock);
        engine.RequestSync();
        engine.RequestSyncSoon();
        Assert.True(await ran.WaitAsync(TimeSpan.FromSeconds(5)) < TimeSpan.FromSeconds(3));
    }

    public void Dispose()
    {
        for (var i = _owned.Count - 1; i >= 0; i--) _owned[i].Dispose();
        try
        {
            if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    /// <summary>A clock and a timer that move only when the test says so.</summary>
    private sealed class HeldTime : TimeProvider
    {
        private TimerCallback? _callback;

        public TimeSpan Now { get; set; }

        /// <summary>Every time the timer was set, with how long it was to wait.</summary>
        public List<TimeSpan> Set { get; } = [];

        public void Fire() => _callback!(null);

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => Now.Ticks;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            _callback = callback;
            return new HeldTimer(Set);
        }

        private sealed class HeldTimer(List<TimeSpan> set) : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                set.Add(dueTime);
                return true;
            }

            public void Dispose() { }

            public ValueTask DisposeAsync() => default;
        }
    }
}
