using System.Collections.Concurrent;
using Helm.Sdk.Data;
using Helm.Typing;

namespace Helm.Tools.Keyboard;

/// <summary>Which Helm Keyboard the Gallery (and the view's tests) show.</summary>
public enum KeyboardDemoStage
{
    /// <summary>Installed, a few apps and sites with their own keyboard.</summary>
    Installed,
    /// <summary>Not installed yet, no app remembered.</summary>
    NotInstalled,
    /// <summary>Installing failed.</summary>
    Problem,
}

/// <summary>The real view and view model over a pretend Helm Keyboard (made-up apps, nothing installed for real).</summary>
public static class KeyboardDemo
{
    public static KeyboardView View(KeyboardDemoStage stage) => new(Model(stage, out _));

    public static KeyboardViewModel Model(KeyboardDemoStage stage, out IKeyboardTool tool)
    {
        var apps = new KeyboardApps(new MemoryToolData());
        var pretend = new PretendKeyboard(apps, stage == KeyboardDemoStage.NotInstalled ? KeyboardInstallState.NotInstalled : KeyboardInstallState.Installed);
        if (stage != KeyboardDemoStage.NotInstalled)
        {
            apps.Remember("Zalo.exe", KeyboardMode.Vietnamese);
            apps.Remember("WeChat.exe", KeyboardMode.Chinese);
            apps.Remember(KeyboardApps.SiteKeyOf("facebook.com"), KeyboardMode.Vietnamese);
            apps.Remember(KeyboardApps.SiteKeyOf("bilibili.com"), KeyboardMode.Chinese);
        }
        if (stage == KeyboardDemoStage.Problem) pretend.Problem = "Could not install Helm Keyboard: access to the input method folder was denied.";
        tool = pretend;
        return new KeyboardViewModel(pretend, action => action());
    }

    /// <summary>Install and Remove only change the state shown.</summary>
    private sealed class PretendKeyboard(KeyboardApps apps, KeyboardInstallState state) : IKeyboardTool
    {
        private KeyboardInstallState _state = state;

        public KeyboardSettings Settings { get; } = new();

        public void UpdateSettings(Action<KeyboardSettings> change) => change(Settings);

        public KeyboardApps Apps => apps;

        public bool HasChinese => true;

        public string? Problem { get; set; }

        public event EventHandler? Changed;

        public event EventHandler? AppsChanged
        {
            add => apps.Changed += value;
            remove => apps.Changed -= value;
        }

        private int _old = 4;

        public KeyboardInstallStatus InstallStatus() => new(_state, _old);

        /// <summary>Like a PC where VS Code and Explorer still have an old version loaded.</summary>
        public async Task<KeyboardCleanUp> CleanUpOldAsync()
        {
            await Task.Delay(900);
            var removed = _old > 2 ? _old - 2 : 0;
            _old -= removed;
            Changed?.Invoke(this, EventArgs.Empty);
            return new KeyboardCleanUp(removed, _old, _old > 0 ? ["Code", "explorer"] : []);
        }

        private readonly List<TypingReportInfo> _reports =
        [
            new("2026-12-22-201512", new DateTimeOffset(2026, 12, 22, 20, 15, 12, TimeSpan.FromHours(7)), "Gõ \"một\" nhanh ra \"mjoot\"", 412, 100),
            new("2026-12-21-093001", new DateTimeOffset(2026, 12, 21, 9, 30, 1, TimeSpan.FromHours(7)), "Zalo: mất chữ \"học\" khi gõ nhanh rồi Enter", 388, 100),
        ];

        public Task<TypingReportInfo?> CreateReportAsync(string note)
        {
            var report = new TypingReportInfo(DateTimeOffset.Now.ToString("yyyy-MM-dd-HHmmss"), DateTimeOffset.Now, note.Trim(), 402, 100);
            _reports.Insert(0, report);
            return Task.FromResult<TypingReportInfo?>(report);
        }

        public IReadOnlyList<TypingReportInfo> Reports() => _reports;

        public string ReportsDirectory => @"C:\Users\you\AppData\Local\Helm\tool-data\keyboard\typing-reports";

        public Task<bool> InstallAsync() => Change(KeyboardInstallState.Installed);

        public Task<bool> UninstallAsync() => Change(KeyboardInstallState.NotInstalled);

        private Task<bool> Change(KeyboardInstallState next)
        {
            _state = next;
            Changed?.Invoke(this, EventArgs.Empty);
            return Task.FromResult(true);
        }
    }
}

/// <summary>Synced data in memory, for the demo and the tests.</summary>
internal sealed class MemoryToolData : IToolData
{
    private readonly ConcurrentDictionary<string, object> _collections = new();

    public IToolCollection<T> Collection<T>(ToolCollectionOptions<T> options) where T : class =>
        (IToolCollection<T>)_collections.GetOrAdd(options.Name, name => new MemoryCollection<T>(name));

    private sealed class MemoryCollection<T>(string name) : IToolCollection<T> where T : class
    {
        private readonly SortedDictionary<string, ToolItem<T>> _items = new(StringComparer.Ordinal);

        public string Name => name;

        public event EventHandler<ToolDataChangedEventArgs>? Changed;

        public T? Get(string id) => _items.TryGetValue(id, out var item) ? item.Value : null;

        public IReadOnlyList<ToolItem<T>> All() => _items.Values.ToList();

        public void Upsert(string id, T value)
        {
            _items[id] = new ToolItem<T>(id, value, DateTimeOffset.UtcNow);
            Changed?.Invoke(this, new ToolDataChangedEventArgs([id], fromOtherDevice: false));
        }

        public string Add(T value)
        {
            var id = Guid.NewGuid().ToString("N");
            Upsert(id, value);
            return id;
        }

        public bool Delete(string id)
        {
            if (!_items.Remove(id)) return false;
            Changed?.Invoke(this, new ToolDataChangedEventArgs([id], fromOtherDevice: false));
            return true;
        }
    }
}
