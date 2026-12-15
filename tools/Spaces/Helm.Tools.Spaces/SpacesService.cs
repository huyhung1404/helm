using Avalonia.Media;
using Avalonia.Media.Imaging;
using Helm.Sdk.Data;
using Helm.Sdk.Shell;
using Microsoft.Extensions.Logging;

namespace Helm.Tools.Spaces;

/// <summary>
/// The real <see cref="ISpacesBackend"/>: the synced spaces (<see cref="SpacesStore"/>) and the engine's snapshot made
/// into cards for the page and the overlay; commands go to the engine thread. <see cref="Changed"/> on the UI thread.
/// </summary>
internal sealed class SpacesService : ISpacesBackend, IDisposable
{
    private readonly SpacesStore _store;
    private readonly IToolBlobs _blobs;
    private readonly IToolShell _shell;
    private readonly IToolSettingsStore<SpacesSettings> _settings;
    private readonly ILogger _logger;
    private readonly Dictionary<string, IImage> _avatars = [];
    private readonly HashSet<string> _loading = [];
    private EngineSnapshot _snapshot = EngineSnapshot.Empty;
    private SpacesEngine? _engine;

    private LocalServer? _server;

    public SpacesService(SpacesStore store, IToolBlobs blobs, IToolShell shell, IToolSettingsStore<SpacesSettings> settings, ILogger logger,
        string? dataFolder = null)
    {
        ExtensionFolder = dataFolder is null ? null : Path.Combine(dataFolder, "browser-extension");
        _store = store;
        _blobs = blobs;
        _shell = shell;
        _settings = settings;
        _logger = logger;
        _store.Changed += OnStoreChanged;
    }

    /// <summary>Stopped (the tool turned off, updated or reloaded): nothing is raised any more.</summary>
    private bool _stopped;

    private void OnStoreChanged()
    {
        if (_stopped) return;
        _engine?.Refresh();
        _shell.Post(Raise);
    }

    public event Action? Changed;

    /// <summary>A window started being dragged (title) or stopped (null); UI thread.</summary>
    public event Action<nint, string?>? WindowDrag;

    public int HiddenCount => _snapshot.Hidden;

    /// <summary>Something the page should say (hotkeys another app holds), or null.</summary>
    public string? Problem { get; private set; }

    public async Task StartAsync()
    {
        if (_engine is not null) return;
        var engine = new SpacesEngine(_store, () => _settings.Current.State, state => _settings.Update(s => s.State = state), _logger);
        engine.SnapshotChanged += s => _shell.Post(() =>
        {
            if (_stopped) return;
            _snapshot = s;
            Raise();
        });
        engine.WindowDrag += (h, title) => _shell.Post(() =>
        {
            if (!_stopped) WindowDrag?.Invoke(h, title);
        });
        _engine = engine;
        SpaceText.KeyPrefix = HotkeyStyles.Prefix(_settings.Current.HotkeyStyle);
        await engine.StartAsync();
        engine.Post(c => c.MuteHidden = _settings.Current.MuteHidden);
        SetProblem(engine.RefusedHotkeys);
        StartServer();
        CopyExtension();
        if (_settings.Current.HotkeyStyle != HotkeyStyles.Default)
            engine.SetModifiers(HotkeyStyles.Modifiers(_settings.Current.HotkeyStyle), refused => _shell.Post(() => SetProblem(refused)));
        _shell.Post(Raise);
    }

    public void Dispose()
    {
        _stopped = true;
        _ = _server?.DisposeAsync().AsTask();
        _server = null;
        _store.Changed -= OnStoreChanged;
        _engine?.Dispose();
        _engine = null;
    }

    public IReadOnlyList<SpaceCard> Cards()
    {
        var cards = new List<SpaceCard>();
        foreach (var space in _store.Spaces)
        {
            var open = _snapshot.BySpace.GetValueOrDefault(space.Id) ?? [];
            var windows = new List<WindowNow>();
            var claimed = new HashSet<nint>();
            foreach (var rule in space.Windows)
            {
                var match = open.FirstOrDefault(w => !claimed.Contains(w.Handle) && WindowRules.Matches(rule, w.Info));
                if (match is not null) claimed.Add(match.Handle);
                windows.Add(new WindowNow(rule, match?.Info.Title, match?.News ?? 0, match?.Source ?? NotificationSource.None, Handle: match?.Handle ?? 0));
            }
            foreach (var w in open.Where(w => !claimed.Contains(w.Handle)))
            {
                var rule = new WindowRule("h" + (long)w.Handle, WindowRules.KindOf(w.Info.Exe), WindowRules.AppName(w.Info.Exe), w.Info.Title, null);
                windows.Add(new WindowNow(rule, w.Info.Title, w.News, w.Source, Handle: w.Handle));
            }
            var state = _snapshot.Focused == space.Id ? SpaceState.Focused : open.Count > 0 ? SpaceState.Running : SpaceState.Closed;
            var (layout, reopenable) = _snapshot.Extras.GetValueOrDefault(space.Id);
            IReadOnlyList<ScreenLayout> layouts = layout is { } saved
                ? [new ScreenLayout("Máy này", ScreenSet.Describe(_snapshot.Screens), saved, IsThisPc: true, IsCurrent: true)] : [];
            cards.Add(new SpaceCard(space, state, windows, AvatarOf(space.Id), layouts, now: DateTimeOffset.Now, reopenable: reopenable));
        }
        return cards;
    }

    public SpaceCard WindowsCard()
    {
        var open = _snapshot.BySpace.GetValueOrDefault(SpacesController.WindowsSpace) ?? [];
        var windows = open.Select(w => new WindowNow(new WindowRule("h" + (long)w.Handle, WindowRules.KindOf(w.Info.Exe), WindowRules.AppName(w.Info.Exe), w.Info.Title, null),
            w.Info.Title, w.News, w.Source, Handle: w.Handle)).ToList();
        return SpaceText.WindowsCard(_snapshot.Focused == SpacesController.WindowsSpace, windows);
    }

    public IReadOnlyList<SharedApp> SharedCandidates() =>
        _snapshot.BySpace.Values.SelectMany(w => w).Select(w => w.Info).Concat(_snapshot.Loose)
            .Where(w => w.Exe.Length > 0 && w.ProcessId != Environment.ProcessId && !_store.IsShared(w.Exe))
            .GroupBy(w => w.Exe, StringComparer.OrdinalIgnoreCase)
            .Select(g => new SharedApp(WindowRules.KindOf(g.Key), WindowRules.AppName(g.Key), g.Key, g.First().Title))
            .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

    public IReadOnlyList<SharedApp> Shared() =>
        _store.Shared.Select(exe => new SharedApp(WindowRules.KindOf(exe), WindowRules.AppName(exe), exe)).ToList();

    public IReadOnlyList<LooseWindow> Loose() =>
        _snapshot.Loose.Select(w => new LooseWindow(WindowRules.KindOf(w.Exe), WindowRules.AppName(w.Exe), w.Title, w.Handle, w.Exe)).ToList();

    /// <summary>Hotkeys Windows refused (another app holds them), said on the page.</summary>
    private void SetProblem(IReadOnlyList<int> refused)
    {
        var prefix = SpaceText.KeyPrefix;
        Problem = refused.Count == 0 ? null
            : $"Phím {prefix}{string.Join(", " + prefix, refused)} đang bị app khác giữ: các space dùng phím đó chỉ mở được từ trang này hoặc overlay. Đổi tổ hợp phím trong cài đặt.";
        Raise();
    }

    public string HotkeyStyle
    {
        get => _settings.Current.HotkeyStyle;
        set
        {
            if (!HotkeyStyles.All.Contains(value) || value == HotkeyStyle) return;
            _settings.Update(s => s.HotkeyStyle = value);
            SpaceText.KeyPrefix = HotkeyStyles.Prefix(value);
            _engine?.SetModifiers(HotkeyStyles.Modifiers(value), refused => _shell.Post(() => SetProblem(refused)));
            Raise();
        }
    }

    public bool ShowOverlay
    {
        get => _settings.Current.ShowOverlay;
        set
        {
            _settings.Update(s => s.ShowOverlay = value);
            Raise();
        }
    }

    public int OverlayScreen
    {
        get => _settings.Current.OverlayScreen;
        set
        {
            _settings.Update(s =>
            {
                s.OverlayScreen = Math.Max(0, value);
                s.OverlayY = null; // a new screen: the overlay starts near its top
            });
            Raise();
        }
    }

    public string? ExtensionFolder { get; }

    public DateTimeOffset? ExtensionSeen { get; private set; }

    public void OpenFolder(string folder)
    {
        if (!Directory.Exists(folder) && folder == ExtensionFolder) CopyExtension();
        if (Directory.Exists(folder)) _engine?.Post(_ => Native.StartAsShellUser($"explorer.exe \"{folder}\"", null));
    }

    private const string ExtensionPrefix = "BrowserExtension/";

    /// <summary>
    /// Writes the browser extension carried in this DLL where it stays (the package folder changes with each version, and
    /// a package carries only assemblies, so it is not a folder there).
    /// </summary>
    private void CopyExtension()
    {
        if (ExtensionFolder is null) return;
        try
        {
            Directory.CreateDirectory(ExtensionFolder);
            var assembly = typeof(SpacesService).Assembly;
            foreach (var name in assembly.GetManifestResourceNames().Where(n => n.StartsWith(ExtensionPrefix, StringComparison.Ordinal)))
            {
                using var source = assembly.GetManifestResourceStream(name)!;
                using var target = File.Create(Path.Combine(ExtensionFolder, name[ExtensionPrefix.Length..]));
                source.CopyTo(target);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(e, "Spaces: the browser extension could not be copied");
        }
    }

    /// <summary>The local server for Claude's hooks and the browser extension; hooks installed when they are on.</summary>
    private void StartServer()
    {
        if (_settings.Current.HookToken.Length == 0)
            _settings.Update(s => s.HookToken = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(24)));
        _server = LocalServer.Start(_settings.Current.HookToken, OnHook, OnBrowser, _logger);
        if (_server is null)
        {
            _logger.LogWarning("Spaces: no free local port for Claude's hooks and the browser extension");
            return;
        }
        if (_settings.Current.ClaudeHooks) InstallHooks();
    }

    private void OnHook(System.Text.Json.JsonElement hook)
    {
        if (_stopped || ClaudeHooks_NoteOf(hook) is not { } e) return;
        _engine?.Post(c => c.ClaudeEvent(e.Cwd, e.Note));
    }

    private static (string Cwd, string? Note)? ClaudeHooks_NoteOf(System.Text.Json.JsonElement hook) => Helm.Tools.Spaces.ClaudeHooks.NoteOf(hook);

    private void OnBrowser(System.Text.Json.JsonElement body)
    {
        if (_stopped || !body.TryGetProperty("windows", out var list) || list.ValueKind != System.Text.Json.JsonValueKind.Array) return;
        var exe = BrowserExe(body.TryGetProperty("userAgent", out var ua) ? ua.GetString() : null);
        var windows = list.EnumerateArray().Select(w => new BrowserWindow(
            w.TryGetProperty("activeTitle", out var t) ? t.GetString() ?? "" : "",
            w.TryGetProperty("urls", out var u) && u.ValueKind == System.Text.Json.JsonValueKind.Array
                ? u.EnumerateArray().Select(x => x.GetString()).OfType<string>().ToList() : [],
            exe)).ToList();
        _engine?.Post(c => c.BrowserReport(windows));
        _shell.Post(() =>
        {
            var first = ExtensionSeen is null;
            ExtensionSeen = DateTimeOffset.Now;
            if (!first) return;
            _logger.LogInformation("Spaces: the browser extension reports ({Browser}, {Windows} windows)", exe ?? "unknown browser", windows.Count);
            Raise();
        });
    }

    /// <summary>The browser a report came from, by its user agent (null: unknown, any browser window may match).</summary>
    internal static string? BrowserExe(string? userAgent) => userAgent switch
    {
        null => null,
        _ when userAgent.Contains("coc_coc_browser", StringComparison.OrdinalIgnoreCase) => "browser.exe",
        _ when userAgent.Contains(" Edg/", StringComparison.Ordinal) => "msedge.exe",
        _ when userAgent.Contains(" Chrome/", StringComparison.Ordinal) => "chrome.exe",
        _ => null,
    };

    /// <summary>Adds Spaces' hooks to Claude's settings (only when they are missing or changed).</summary>
    private void InstallHooks()
    {
        if (_server is not { } server) return;
        var path = Helm.Tools.Spaces.ClaudeHooks.SettingsPath();
        try
        {
            var json = File.Exists(path) ? File.ReadAllText(path) : null;
            if (Helm.Tools.Spaces.ClaudeHooks.IsInstalled(json, server.Port, _settings.Current.HookToken)) return;
            WriteClaudeSettings(path, Helm.Tools.Spaces.ClaudeHooks.Install(json, server.Port, _settings.Current.HookToken));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            _logger.LogWarning(e, "Spaces: Claude's settings could not take the hooks");
        }
    }

    /// <summary>Takes Spaces' hooks out of Claude's settings (turned off, or the tool removed).</summary>
    public static void UninstallHooks(ILogger logger)
    {
        var path = Helm.Tools.Spaces.ClaudeHooks.SettingsPath();
        try
        {
            if (!File.Exists(path)) return;
            if (Helm.Tools.Spaces.ClaudeHooks.Uninstall(File.ReadAllText(path)) is { } json) WriteClaudeSettings(path, json);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            logger.LogWarning(e, "Spaces: Claude's settings could not drop the hooks");
        }
    }

    /// <summary>Writes beside the file, then swaps it in: Claude never reads half a file.</summary>
    private static void WriteClaudeSettings(string path, string json)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".helm-spaces.tmp";
        File.WriteAllText(temp, json);
        File.Move(temp, path, overwrite: true);
    }

    public bool ClaudeHooks
    {
        get => _settings.Current.ClaudeHooks;
        set
        {
            _settings.Update(s => s.ClaudeHooks = value);
            if (value) InstallHooks();
            else UninstallHooks(_logger);
            Raise();
        }
    }

    public bool MuteHidden
    {
        get => _settings.Current.MuteHidden;
        set
        {
            _settings.Update(s => s.MuteHidden = value);
            _engine?.Post(c => c.MuteHidden = value);
        }
    }

    public void Focus(string spaceId) => _engine?.Post(c => c.Focus(spaceId));

    public void Leave() => _engine?.Post(c => c.Leave());

    public string Create(SpaceDraft draft) => _store.Create(draft);

    public void Update(string spaceId, SpaceDraft draft) => _store.Update(spaceId, draft);

    public void Delete(string spaceId) => _store.Delete(spaceId);

    public void Reopen(string spaceId) => _engine?.Post(c =>
    {
        c.Reopen(spaceId);
    });

    public void CloseAll(string spaceId) => _engine?.Post(c => c.CloseAll(spaceId));

    public void AddWindow(string spaceId, nint handle) => _engine?.Post(c => c.AddWindow(spaceId, handle));

    /// <summary>A window dropped on a space in the overlay: it goes back where it was dragged from and joins the space.</summary>
    public void Drop(nint handle, string spaceId) => _engine?.Drop(handle, spaceId);

    public void RemoveWindow(string spaceId, string ruleId, nint handle)
    {
        var rule = _store.Record(spaceId)?.Windows.FirstOrDefault(r => r.Id == ruleId);
        if (rule is not null) _store.RemoveRule(spaceId, ruleId);
        // Every open window that rule found leaves the space too.
        var handles = (_snapshot.BySpace.GetValueOrDefault(spaceId) ?? [])
            .Where(w => w.Handle == handle || (rule is not null && WindowRules.Matches(rule, w.Info))).Select(w => w.Handle).ToList();
        if (handles.Count > 0) _engine?.Post(c => handles.ForEach(c.RemoveWindow));
    }

    public async Task SetAvatarAsync(string spaceId, byte[] png)
    {
        using var source = new MemoryStream(png);
        var blob = await _blobs.PutAsync(source);
        using var image = new MemoryStream(png);
        _avatars[blob.Id] = new Bitmap(image);
        _store.SetAvatar(spaceId, blob);
    }

    public void ClearAvatar(string spaceId) => _store.SetAvatar(spaceId, null);

    public void AddShared(string exe) => _store.AddShared(exe);

    public void RemoveShared(string exe) => _store.RemoveShared(exe);

    public async Task<string> ExportAsync(Stream destination)
    {
        var export = new SpacesExport { Shared = [.. _store.Shared], Members = [.. _settings.Current.State.Members] };
        foreach (var (id, record) in _store.Records())
        {
            byte[]? png = null;
            if (record.Avatar is { } blob)
            {
                using var bytes = new MemoryStream();
                await _blobs.ReadAsync(blob, bytes);
                png = bytes.ToArray();
            }
            export.Spaces.Add(new ExportedSpace
            {
                Id = id, Name = record.Name, Color = record.Color, Icon = record.Icon, Hotkey = record.Hotkey,
                Windows = [.. record.Windows], AvatarPng = png,
            });
        }
        await System.Text.Json.JsonSerializer.SerializeAsync(destination, export, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
        return $"Đã xuất {export.Spaces.Count} space, {export.Shared.Count} app luôn hiện.";
    }

    public async Task<string> ImportAsync(Stream source)
    {
        var import = await System.Text.Json.JsonSerializer.DeserializeAsync<SpacesExport>(source)
            ?? throw new System.Text.Json.JsonException("empty");
        if (import.Version != 1) return "Tệp này của một Helm mới hơn: cập nhật Spaces rồi nhập lại.";
        var here = _store.Records().ToDictionary(r => r.Record.Name, r => r.Id, StringComparer.CurrentCultureIgnoreCase);
        var ids = new Dictionary<string, string>();
        var added = 0;
        foreach (var space in import.Spaces)
        {
            if (here.TryGetValue(space.Name, out var existing))
            {
                ids[space.Id] = existing;
                continue;
            }
            var id = _store.Create(new SpaceDraft(space.Name, space.Color, space.Icon, space.Hotkey));
            foreach (var rule in space.Windows) _store.AddRule(id, rule);
            if (space.AvatarPng is { Length: > 0 } png)
            {
                using var bytes = new MemoryStream(png);
                var blob = await _blobs.PutAsync(bytes);
                using var image = new MemoryStream(png);
                _avatars[blob.Id] = new Bitmap(image);
                _store.SetAvatar(id, blob);
            }
            ids[space.Id] = id;
            added++;
        }
        foreach (var exe in import.Shared) _store.AddShared(exe);

        // Windows still open (same window, same process) go back to their space.
        var open = _snapshot.BySpace.Values.SelectMany(w => w).Select(w => w.Info).Concat(_snapshot.Loose)
            .GroupBy(w => (long)w.Handle).ToDictionary(g => g.Key, g => g.First().ProcessId);
        var members = import.Members.Where(m => ids.ContainsKey(m.Space) && open.TryGetValue(m.Handle, out var pid) && pid == m.ProcessId).ToList();
        if (members.Count > 0) _engine?.Post(c => members.ForEach(m => c.AddWindow(ids[m.Space], (nint)m.Handle)));

        var kept = import.Spaces.Count - added;
        return $"Đã nhập {added} space" + (kept > 0 ? $" ({kept} space trùng tên đã có, giữ nguyên)" : "")
            + (members.Count > 0 ? $", {members.Count} cửa sổ đang mở về lại space của nó." : ".");
    }

    public IImage? AvatarOf(string spaceId)
    {
        if (_store.Record(spaceId)?.Avatar is not { } blob) return null;
        if (_avatars.TryGetValue(blob.Id, out var image)) return image;
        if (_loading.Add(blob.Id)) _ = LoadAsync(blob);
        return null;
    }

    /// <summary>Reads a picture (from another PC: downloads it first), then shows it.</summary>
    private async Task LoadAsync(ToolBlob blob)
    {
        try
        {
            var bytes = new MemoryStream();
            await _blobs.ReadAsync(blob, bytes);
            bytes.Position = 0;
            _shell.Post(() =>
            {
                _avatars[blob.Id] = new Bitmap(bytes);
                Raise();
            });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Spaces: a space's picture could not be read");
        }
        finally
        {
            _shell.Post(() => _loading.Remove(blob.Id));
        }
    }

    private void Raise()
    {
        if (!_stopped) Changed?.Invoke();
    }
}
