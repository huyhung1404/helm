using Helm.Sdk;
using Helm.Sdk.Data;
using Helm.Sdk.Shell;
using Helm.Tools.Keyboard.Windows;
using Helm.Typing;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace Helm.Tools.Keyboard;

/// <summary>
/// Helm Keyboard while the tool is on: brings the input method up to this version (a new core goes to every open app at
/// once), keeps the typing options where the input method reads them, and runs the engine (the shortcut, the keyboard
/// each app and site keeps). Also what the page uses to install, remove and show what went wrong.
/// </summary>
internal sealed class KeyboardBackground : IToolBackground, IKeyboardTool
{
    private readonly KeyboardInstaller _installer;
    private readonly KeyboardApps _apps;
    private readonly Desktop _desktop;
    private readonly IInputMethods _inputMethods;
    private readonly IBrowserSites _sites;
    private readonly LowLevelKeyboardHook _keyboard;
    private readonly KeyboardIndicator _indicator;
    private readonly IToolShell _shell;
    private readonly ILogger<KeyboardBackground> _logger;
    private readonly TypingReports _reports;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private KeyboardEngine? _engine;
    private bool _on;
    private string? _problem;

    public KeyboardBackground(IToolSettings settings, KeyboardApps apps, KeyboardInstaller installer, Desktop desktop, IInputMethods inputMethods,
        IBrowserSites sites, LowLevelKeyboardHook keyboard, KeyboardIndicator indicator, IToolShell shell, ILogger<KeyboardBackground> logger, TypingReports reports, ReportsHolder holder)
    {
        _reports = reports;
        holder.Tool = this;
        Store = settings.Get<KeyboardSettings>("settings");
        _apps = apps;
        _installer = installer;
        _desktop = desktop;
        _inputMethods = inputMethods;
        _sites = sites;
        _keyboard = keyboard;
        _indicator = indicator;
        _shell = shell;
        _logger = logger;
        installer.CoreChanged += (_, _) => TellAppsCoreChanged();
        Store.Changed += (_, _) => _ = ApplySettingsAsync();
    }

    private IToolSettingsStore<KeyboardSettings> Store { get; }

    public KeyboardSettings Settings => Store.Current;

    public void UpdateSettings(Action<KeyboardSettings> change) => Store.Update(change);

    public KeyboardApps Apps => _apps;

    public event EventHandler? AppsChanged
    {
        add => _apps.Changed += value;
        remove => _apps.Changed -= value;
    }

    /// <summary>What went wrong last (an install that failed, the engine that did not start), or null.</summary>
    public string? Problem
    {
        get => _problem;
        private set
        {
            _problem = value;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Raised (on any thread) after the input method was installed, updated or removed, or <see cref="Problem"/> changed.</summary>
    public event EventHandler? Changed;

    /// <summary>A Chinese keyboard (Sogou, Microsoft Pinyin) is in Windows' keyboard list.</summary>
    public bool HasChinese => _inputMethods.HasLanguage(KeyboardModes.ChineseSimplified);

    public KeyboardInstallStatus InstallStatus() => _installer.GetStatus();

    public async Task StartAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            _on = true;
            WriteTypingOptions();
            ApplyTracing();
            await StartEngineAsync().ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task StopAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            _on = false;
            ApplyTracing();
            await StopEngineAsync().ConfigureAwait(false);
            _shell.Post(_indicator.Close);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Installs (or updates) the input method; false with the reason in <see cref="Problem"/>.</summary>
    public Task<bool> InstallAsync() => ChangeInstallAsync(_installer.Install, "install");

    public Task<bool> UninstallAsync() => ChangeInstallAsync(_installer.Uninstall, "remove");

    /// <summary>Deletes the old versions no open app uses; the typing goes on (nothing in use is touched).</summary>
    public async Task<KeyboardCleanUp> CleanUpOldAsync()
    {
        var result = await Task.Run(_installer.CleanUpLeftovers).ConfigureAwait(false);
        Changed?.Invoke(this, EventArgs.Empty);
        return result;
    }

    private async Task<bool> ChangeInstallAsync(Action change, string what)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            await StopEngineAsync().ConfigureAwait(false);
            try
            {
                await Task.Run(change).ConfigureAwait(false);
                Problem = null;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Could not {What} Helm Keyboard", what);
                Problem = $"Could not {what} Helm Keyboard: {ex.Message}";
                return false;
            }
            if (_on) await StartEngineAsync().ConfigureAwait(false);
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    // Under the gate.
    private async Task StartEngineAsync()
    {
        if (_engine is not null) return;
        try
        {
            _installer.CleanUp();
            // A new version of the tool (or the built-in Helm Keyboard before it): its input method takes over.
            if (_installer.GetStatus().State == KeyboardInstallState.Outdated)
            {
                await Task.Run(_installer.Install).ConfigureAwait(false);
                Changed?.Invoke(this, EventArgs.Empty);
            }
            if (_installer.GetStatus().State != KeyboardInstallState.Installed) return;
            _engine = await KeyboardEngine.StartAsync(_desktop, _inputMethods, _sites, _apps, _keyboard, _indicator.Show, _logger,
                KeyboardEngine.Options.From(Settings)).ConfigureAwait(false);
            Problem = null;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Helm Keyboard could not start");
            Problem = $"Helm Keyboard could not start: {ex.Message}";
        }
    }

    // Under the gate.
    private async Task StopEngineAsync()
    {
        if (_engine is not { } engine) return;
        _engine = null;
        await engine.DisposeAsync().ConfigureAwait(false);
    }

    private async Task ApplySettingsAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            WriteTypingOptions();
            ApplyTracing();
            _engine?.UpdateOptions(KeyboardEngine.Options.From(Settings));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to apply Helm Keyboard settings");
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>The input method writes keys down (TypingTrace) while the tool is on and the setting says so.</summary>
    private void ApplyTracing()
    {
        try
        {
            _reports.SetTracing(_on && Settings.TraceTyping);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not turn the typing trace {State}", _on && Settings.TraceTyping ? "on" : "off");
        }
    }

    public Task<TypingReportInfo?> CreateReportAsync(string note) => Task.Run(() => _reports.Create(note, Settings));

    public IReadOnlyList<TypingReportInfo> Reports() => _reports.List();

    public string ReportsDirectory => _reports.Directory;

    /// <summary>The typing options, where the input method reads them each time an app starts typing with it.</summary>
    private void WriteTypingOptions()
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(KeyboardIds.SettingsKey);
            key.SetValue(KeyboardIds.ModernToneStyleValue, Settings.ModernToneStyle ? 1 : 0, RegistryValueKind.DWord);
            key.SetValue(KeyboardIds.SpellCheckValue, Settings.SpellCheck ? 1 : 0, RegistryValueKind.DWord);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not save the typing options for Helm Keyboard");
        }
    }

    /// <summary>Every app's input method switches to the core just installed (a TSF global compartment, from an STA thread).</summary>
    private void TellAppsCoreChanged()
    {
        var thread = new Thread(() =>
        {
            try
            {
                using var changed = _inputMethods.OpenGlobalCompartment(KeyboardIds.CoreChanged);
                changed.Write(Environment.TickCount & int.MaxValue);
                _logger.LogInformation("Told every app to switch to the new Helm Keyboard core");
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not tell the apps about the new Helm Keyboard core");
            }
        }) { IsBackground = true, Name = "Helm.Keyboard.CoreChanged" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join(TimeSpan.FromSeconds(5));
    }
}
