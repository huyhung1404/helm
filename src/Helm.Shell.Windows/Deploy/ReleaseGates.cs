using Helm.Core.Deploy;
using Helm.Core.Desktop;
using Helm.Core.Hooks;
using Helm.Core.Settings;
using Helm.Core.Sync;
using Helm.Core.Ui;
using Helm.Ui.Windows;

namespace Helm.Shell.Windows.Deploy;

/// <summary>
/// This PC's release gates: Helm's repository, and a test repository for the Deploy tool in developer mode (set in
/// General → Phát hành; none until set). Their files are under settings/deploy (DPAPI, not synced).
/// </summary>
public sealed class ReleaseGates
{
    /// <summary>Where Helm and its tools are released.</summary>
    public const string HelmRepository = "huyhung1404/helm";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };
    private readonly string _dir;
    private readonly ISecretProtector _protector;
    private readonly IReleasePrompt _prompt;
    private ReleaseGate? _sandbox;

    public ReleaseGates(HelmPaths paths, ISecretProtector protector, LowLevelMouseHook mouse, IWindowService windows, IMonitorService monitors)
    {
        _dir = Path.Combine(paths.SettingsDirectory, "deploy");
        _protector = protector;
        Guard = new InjectedMouseGuard(mouse);
        _prompt = new WindowsReleasePrompt(Guard, windows, monitors);
        Real = Make(HelmRepository, "token.bin", "workflows.json", false);
        var sandboxFile = Path.Combine(_dir, "sandbox-repository.txt");
        if (File.Exists(sandboxFile) && File.ReadAllText(sandboxFile).Trim() is { Length: > 0 } repo) _sandbox = MakeSandbox(repo);
    }

    public IHandInputGuard Guard { get; }

    public ReleaseGate Real { get; }

    /// <summary>The test repository's gate; null until one is set.</summary>
    public ReleaseGate? Sandbox => _sandbox;

    /// <summary>The test repository changed (a new gate, its token to set up again).</summary>
    public event EventHandler? SandboxChanged;

    /// <summary>Uses <paramref name="repository"/> ("owner/name") as the test repository; never Helm's own.</summary>
    public string? SetSandbox(string repository)
    {
        repository = repository.Trim().Trim('/');
        var parts = repository.Split('/');
        if (parts.Length != 2 || parts.Any(p => p.Length == 0 || p.Any(c => !(char.IsLetterOrDigit(c) || c is '-' or '_' or '.'))))
            return "Ghi repo dạng owner/tên.";
        if (string.Equals(repository, HelmRepository, StringComparison.OrdinalIgnoreCase)) return "Repo thử phải khác repo thật của Helm.";
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "sandbox-repository.txt"), repository);
        _sandbox?.Forget();
        _sandbox = MakeSandbox(repository);
        SandboxChanged?.Invoke(this, EventArgs.Empty);
        return null;
    }

    private ReleaseGate MakeSandbox(string repository) => Make(repository, "sandbox-token.bin", "sandbox-workflows.json", true);

    private ReleaseGate Make(string repository, string tokenFile, string approvalsFile, bool sandbox) =>
        new(new ReleaseTokenStore(Path.Combine(_dir, tokenFile), _protector), new WorkflowApprovals(Path.Combine(_dir, approvalsFile)),
            () => Http, repository, _prompt, sandbox);
}
