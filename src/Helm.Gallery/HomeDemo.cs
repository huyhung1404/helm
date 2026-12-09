using Avalonia.Controls;
using Helm.General;
using Helm.Home;
using Symbol = FluentIcons.Common.Symbol;

namespace Helm.Gallery;

/// <summary>Which Home a Gallery entry shows.</summary>
internal enum HomeStage
{
    /// <summary>A busy day: something wrong with Helm, and things due in several tools.</summary>
    Busy,
    /// <summary>Nothing due, nothing wrong.</summary>
    AllClear,
}

/// <summary>The real Home and General views with a made-up Helm: today's tools, each with its own icon.</summary>
internal static class HomeDemo
{
    public static IReadOnlyList<HomeTool> AllTools() =>
    [
        Tool("flow", "Flow", "Planning"),
        Tool("habits", "Habits", "Planning"),
        Tool("missions", "Missions", "Planning"),
        Tool("notes", "Notes", "Planning"),
        Tool("quick-capture", "Quick Capture", "Planning"),
        Tool("tracker", "Tracker", "Planning"),
        Tool("novel-reader", "Novel Reader", "Money & Media"),
        Tool("scratch", "Scratch", "Money & Media"),
        Tool("vocab", "Vocabulary", "Money & Media"),
        Tool("wallet", "Wallet", "Money & Media"),
        Tool("ssh", "SSH", "Security & Servers"),
        Tool("vault", "Vault", "Security & Servers"),
        Tool("keyboard", "Helm Keyboard", "Windows & Desktop"),
        Tool("window-zones", "Window Zones", "Windows & Desktop"),
    ];

    // Helm Keyboard is a tool package: its icon is the package's own, as the menu draws it.
    private static HomeTool Tool(string id, string name, string group, bool on = true) =>
        new(id, name, group, Symbol.Apps, FakeToolPackages.Icon(id) ?? Helm.ToolIcons.ToolIcons.Of(id), on);

    public static Control Home(HomeStage stage)
    {
        var vm = new HomeViewModel(new Host(), "v0.88.0") { SyncLine = "synced 2 minutes ago", CaptureIcon = Helm.ToolIcons.ToolIcons.Of("quick-capture") };
        if (stage == HomeStage.AllClear) return new HomeView(vm);

        var tools = AllTools().ToDictionary(t => t.Id);
        static Task Done() => Task.CompletedTask;
        void Ticked(TodayItem item) { }
        vm.SetAlerts(
        [
            new HomeAlert("Ctrl+Alt+N is taken by another app", "Window Zones cannot use it. Pick another shortcut.", "Change", Done),
            new HomeAlert("Helm 0.88.1 is ready", "Restart Helm to install it (about 10 seconds).", "Restart", Done),
            new HomeAlert("The vault has not been backed up for 9 days", "Your backup folder could not be reached.", "Back up", Done),
        ]);
        vm.SetToday(
        [
            new TodayCard(tools["tracker"], "3 open today · 1 overdue",
            [
                new TodayItem("Trả tiền điện tháng 11", "Overdue · was due yesterday", isLate: true, tick: Ticked),
                new TodayItem("Gửi báo cáo tuần", "Today 17:00", tick: Ticked),
                new TodayItem("Ôn Aptis phần Writing", "Today 20:00 · 2 of 3 steps", tick: Ticked),
            ], "Open", Done, urgency: 90),
            new TodayCard(tools["habits"], "2 of 4 done",
            [
                new TodayItem("Đọc sách 20 phút", "12-day streak", tick: Ticked),
                new TodayItem("Tập thể dục", "3-day streak", tick: Ticked),
            ], "Open", Done, urgency: 60),
            new TodayCard(tools["wallet"], "Due soon",
            [
                new TodayItem("Internet FPT · 250.000 ₫", "Due tomorrow"),
                new TodayItem("Anh Minh owes you 2.000.000 ₫", "Said he'd pay back today"),
            ], "Open", Done, urgency: 70),
            new TodayCard(tools["missions"], "Aptis B1 · step 3 of 8",
            [
                new TodayItem("Write 150 words about your hometown", "Next step"),
            ], "Continue", Done, urgency: 40),
            new TodayCard(tools["vocab"], "18 words to review", [], "Review", Done, urgency: 30),
        ]);
        return new HomeView(vm);
    }

    public static Control General(bool desktop, string? section = null)
    {
        var vm = new GeneralViewModel(new Host(), "v0.88.0", desktop)
        {
            AccountName = "hung",
            SyncStatus = "Synced 2 minutes ago",
            SyncServer = "sync.huyhung1404.com",
            Usage = "38 MB of 1 GB used",
            UpdateTitle = "Update ready",
            UpdateSubtitle = "0.88.1 downloaded · restart to install",
            UpdateAction = "Restart to update",
            SettingsFolder = @"C:\Users\you\AppData\Roaming\Helm",
        };
        var tools = AllTools();
        vm.SetTools(desktop ? tools : tools.Where(t => t.Group != "Windows & Desktop"));
        foreach (var name in new[] { "Notes", "Tracker", "Habits", "Missions", "Wallet", "Vocabulary", "Novel Reader", "Scratch" })
            vm.SyncTargets.Add(new SyncTarget(name, true));
        vm.SyncTargets.Add(new SyncTarget("Vault", desktop));
        static Task NoOp(object _) => Task.CompletedTask;
        vm.Devices.Add(new SyncDevice("Work PC", "Seen just now · Windows 11", isThis: desktop, NoOp));
        vm.Devices.Add(new SyncDevice("Home PC", "Seen 3 days ago · Windows 11", isThis: false, NoOp));
        vm.Devices.Add(new SyncDevice("Pixel 8", "Seen 20 minutes ago · Android 15", isThis: !desktop, NoOp));
        vm.Jobs.Add(new BackgroundJob("Tracker", "Due-date reminders, every 10 minutes", "Since 08:12", NoOp));
        if (desktop) vm.Jobs.Add(new BackgroundJob("Window Zones", "Listens for Ctrl+Alt+N", "Since 08:12", NoOp));
        vm.Section("updates").NeedsAttention = true;
        vm.AttachToolUpdates(new FakeToolUpdates(desktop));
        vm.AttachPackageActions(new FakeToolPackages(desktop));
        if (section is not null) vm.Selected = vm.Section(section);
        return new GeneralView(vm);
    }

    /// <summary>Packaged tools in every state: offered, waiting for a restart, up to date, failed, in developer mode.</summary>
    private sealed class FakeToolUpdates(bool desktop) : IToolUpdates
    {
        public IReadOnlyList<ToolUpdateLine> Lines { get; } =
        [
            new("flow", "Flow", "0.2.0", ToolUpdateKind.Available, "0.3.0", null, AutoUpdate: false),
            new("tracker", "Tracker", "0.4.1", ToolUpdateKind.WaitsForRestart, "0.5.0",
                desktop ? "Reload it on its page, or restart Helm." : "It starts the next time Helm opens.", AutoUpdate: true),
            new("habits", "Habits", "1.2.0", ToolUpdateKind.UpToDate, null, null, AutoUpdate: true),
            new("budget", "Budget", "0.1.0", ToolUpdateKind.Problem, null, "0.2.0 needs a newer Helm (SDK 1.1).", AutoUpdate: true),
        ];

        public DateTimeOffset? LastChecked { get; } = DateTimeOffset.Now.AddMinutes(-12);

        public string? LastError => null;

        public string Channel => "preview";

        public bool CanRestart => desktop;

        public Task CheckAsync() => Task.Delay(600);

        public Task RestartAsync() => Task.CompletedTask;

        public Task UpdateNowAsync(string id) => Task.Delay(800);

        public void SetAutoUpdate(string id, bool on) { }

        public event EventHandler? Changed { add { } remove { } }
    }

    /// <summary>
    /// Tool packages in every state, in the same list as the built-in tools: Helm Keyboard with older versions kept, Flow
    /// with a newer version from the next start, Budget that did not load, Hello removed. The ⋯ menus work on this data.
    /// </summary>
    private sealed class FakeToolPackages(bool desktop) : IToolPackages
    {
        private static readonly Helm.Sdk.ToolInfo Keyboard = new("keyboard", "Helm Keyboard", "", Helm.Sdk.ToolGroup.WindowsAndDesktop,
            Icon: "M0 3.84 h3.84 v3.84 h-3.84 Z M6.72 3.84 h3.84 v3.84 h-3.84 Z M13.44 3.84 h3.84 v3.84 h-3.84 Z M20.16 3.84 h3.84 v3.84 h-3.84 Z "
                + "M3.36 10.08 h3.84 v3.84 h-3.84 Z M10.08 10.08 h3.84 v3.84 h-3.84 Z M16.8 10.08 h3.84 v3.84 h-3.84 Z M3.36 16.32 h17.28 v3.84 h-17.28 Z",
            Color: "#F97316");

        /// <summary>A package's own icon, as the menu draws it (a tool without one: the box).</summary>
        public static Avalonia.Media.IImage? Icon(string id) => id switch
        {
            "keyboard" => Helm.ToolHost.ToolLook.Icon(Keyboard),
            "flow" => Helm.ToolHost.ToolLook.Icon(new Helm.Sdk.ToolInfo("flow", "Flow", "", Helm.Sdk.ToolGroup.Planning)),
            _ => null,
        };

        private readonly List<ToolPackageInfo> _packages =
        [
            new("keyboard", "Helm Keyboard", "0.1.3", "0.1.3", ["0.1.3", "0.1.2", "0.1.1"], null, Loaded: true, Removed: false, Development: null),
            new("flow", "Flow", "0.3.0", "0.2.0", ["0.3.0", "0.2.0", "0.1.0"], null, Loaded: true, Removed: false, Development: null),
            new("budget", "Budget", "0.1.0", null, ["0.1.0"], "0.2.0 failed to open twice and was set aside", Loaded: false, Removed: false, Development: null),
            new("hello", "Hello", null, null, [], null, Loaded: false, Removed: true, Development: null),
        ];

        public IReadOnlyList<ToolPackageInfo> Packages() => _packages.Where(p => desktop || p.Id != "keyboard").ToList();

        private void Change(string id, Func<ToolPackageInfo, ToolPackageInfo> change)
        {
            var i = _packages.FindIndex(p => p.Id == id);
            if (i >= 0) _packages[i] = change(_packages[i]);
            Changed?.Invoke(this, EventArgs.Empty);
        }

        public void UseVersion(string id, string version) => Change(id, p => p with { Version = version });

        public async Task<string?> RemoveAsync(string id)
        {
            await Task.Delay(700);
            Change(id, p => p with { Removed = true });
            return null;
        }

        public void Restore(string id) => Change(id, p => p with { Removed = false });

        public bool CanDevelop => desktop;

        public Task<string?> DevelopAsync(string id, string name, Avalonia.Controls.TopLevel top, Func<string, Task<bool>> confirm) =>
            Task.FromResult<string?>("Developer mode is not in the Gallery");

        public Task TurnOffDevelopmentAsync(string id) => Task.CompletedTask;

        public event EventHandler? Changed;
    }

    private sealed class Host : IHomeHost, IGeneralHost
    {
        public Task<string> CaptureAsync(string text) => Task.FromResult(text.StartsWith("/n", StringComparison.Ordinal) ? "Added to Notes" : "Added to Tracker · Hôm nay");

        public void OpenWhatsNew() { }

        public Task SyncNowAsync() => Task.CompletedTask;

        public Task PairDeviceAsync(string code) => Task.CompletedTask;

        public Task ChangePassphraseAsync() => Task.CompletedTask;

        public Task TurnOffSyncAsync() => Task.CompletedTask;

        public Task UpdateAsync() => Task.CompletedTask;
        public void OpenSettingsFolder() { }

        public void OpenLogs() { }

        public Task ResetAllAsync() => Task.CompletedTask;
    }
}
