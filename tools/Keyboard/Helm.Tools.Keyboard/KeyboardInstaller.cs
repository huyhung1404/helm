using System.Diagnostics;
using System.Security.Cryptography;
using Helm.Sdk;
using Helm.Tools.Keyboard.Windows;
using Helm.Typing;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace Helm.Tools.Keyboard;

/// <summary>
/// Puts the Helm Keyboard input method on this PC and takes it off again. The package carries it (native/shell and
/// native/core, 64- and 32-bit); it is copied under Program Files:
/// <code>
/// Helm Keyboard\shell\&lt;hash&gt;\{x64,x86}\HelmKeyboard.dll      the shell, registered with Windows; changes almost never
/// Helm Keyboard\core\&lt;version-hash&gt;\{x64,x86}\HelmKeyboardIme.dll   one folder per core
/// Helm Keyboard\core.txt                                    the current core's folder
/// </code>
/// A new core needs no registering and no restart of any app: core.txt is pointed at it and every app's shell is told
/// (<see cref="KeyboardIds.CoreChanged"/>), and switches to it at once. Only a new shell is registered again, and apps
/// that were open keep the old shell until they close. Registering needs administrator rights, which Helm runs with.
/// </summary>
internal sealed class KeyboardInstaller(IToolFiles files, IInputMethods inputMethods, ILogger<KeyboardInstaller> logger)
{
    private const string ShellDll = "HelmKeyboard.dll";
    private const string CoreDll = "HelmKeyboardIme.dll";
    private const string CoreFile = "core.txt";

    /// <summary>The plain US keyboard Helm Keyboard replaces under English, and gives back on removal.</summary>
    private const string UsKeyboard = "0409:00000409";

    private static readonly string[] Architectures = ["x64", "x86"];

    public static string InstallRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Helm Keyboard");

    /// <summary>Raised after a new core was put in place (the caller tells every app: <see cref="KeyboardIds.CoreChanged"/>).</summary>
    public event EventHandler? CoreChanged;

    public KeyboardInstallStatus GetStatus()
    {
        var shell = ShellTarget();
        var core = CoreTarget();
        var registered = RegisteredDll(RegistryView.Registry64);
        var current = CurrentCore();
        var state = shell is null || core is null ? (registered is null ? KeyboardInstallState.NotBundled : KeyboardInstallState.Installed)
            : registered is null ? KeyboardInstallState.NotInstalled
            : !SamePath(VersionDirectory(registered), shell) || !string.Equals(current, Path.GetFileName(core), StringComparison.OrdinalIgnoreCase)
                ? KeyboardInstallState.Outdated
            : KeyboardInstallState.Installed;
        return new KeyboardInstallStatus(state, Leftovers().Count());
    }

    /// <summary>
    /// Old versions left in Program Files: this tool's earlier shells and cores, the built-in tool's folders, and a test
    /// install's "Helm Keyboard Next". Never the registered shell or the current core.
    /// </summary>
    public IEnumerable<string> Leftovers()
    {
        var registered = VersionDirectory(RegisteredDll(RegistryView.Registry64));
        var current = CurrentCore() is { } name ? Path.Combine(InstallRoot, "core", name) : null;
        foreach (var folder in OldFolders(registered, current)) yield return folder;
        var test = InstallRoot + " Next";
        if (Directory.Exists(test) && !SamePath(VersionDirectory(VersionDirectory(RegisteredDll(RegistryView.Registry64))), test)) yield return test;
    }

    /// <summary>
    /// Deletes every old version no running app uses, each folder whole or not at all (an app that uses a folder may read
    /// any file in it, e.g. a test install's core.txt). Reads every process's modules: takes a second or two.
    /// </summary>
    public KeyboardCleanUp CleanUpLeftovers()
    {
        var folders = Leftovers().ToList();
        if (folders.Count == 0) return new KeyboardCleanUp(0, 0, []);
        var loaded = LoadedModules();
        int removed = 0, kept = 0;
        var keptBy = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var folder in folders)
        {
            var prefix = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var users = loaded.Where(m => m.File.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).Select(m => m.App).ToList();
            if (users.Count == 0 && TryDeleteWhole(folder)) removed++;
            else
            {
                kept++;
                keptBy.UnionWith(users);
            }
        }
        logger.LogInformation("Helm Keyboard clean-up: {Removed} old versions removed, {Kept} still in use by {Apps}", removed, kept, string.Join(", ", keptBy));
        return new KeyboardCleanUp(removed, kept, keptBy.ToList());
    }

    /// <summary>Every module of every process this one can read, to name the apps that keep a folder (a 32-bit app's modules are not all seen: <see cref="InUse"/> catches those).</summary>
    private static List<(string App, string File)> LoadedModules()
    {
        var list = new List<(string, string)>();
        foreach (var process in Process.GetProcesses())
        {
            try
            {
                foreach (ProcessModule module in process.Modules)
                    if (module.FileName is { } file) list.Add((process.ProcessName, file));
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException)
            {
                // A protected or exited process.
            }
            finally
            {
                process.Dispose();
            }
        }
        return list;
    }

    /// <summary>
    /// Deletes the folder when no app uses it, else leaves it exactly as it is (an app that loaded a DLL from it may read
    /// any other file in it, such as a test install's core.txt). False when it is in use or could not all go.
    /// </summary>
    private bool TryDeleteWhole(string directory)
    {
        if (InUse(directory))
        {
            logger.LogDebug("Helm Keyboard {Directory} is still in use", directory);
            return false;
        }
        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogDebug(ex, "Helm Keyboard {Directory}: not all of it could go", directory);
        }
        if (Directory.Exists(directory)) return false;
        logger.LogInformation("Deleted old Helm Keyboard {Directory}", directory);
        return true;
    }

    /// <summary>
    /// Whether any file in the folder is open in some app: each is opened for writing with no sharing, which Windows
    /// refuses for a DLL an app (64- or 32-bit) has loaded. Renaming is no test: Windows lets a loaded DLL's folder be
    /// renamed (found on 2026-12-09, when old folders in use were "removed" by renaming).
    /// </summary>
    internal static bool InUse(string directory)
    {
        try
        {
            foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
            {
                try
                {
                    using var _ = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                }
                catch (IOException)
                {
                    return true;
                }
            }
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return true; // cannot tell: keep it
        }
    }

    /// <summary>
    /// Installs this version, or brings an installed one up to it: the shell only when it changed (registered again),
    /// the core always (no restart), and makes Helm Keyboard the English keyboard.
    /// </summary>
    public void Install()
    {
        var shell = ShellTarget() ?? throw new InvalidOperationException("This build of Helm Keyboard does not carry its input method.");
        var core = CoreTarget()!;
        var registered = RegisteredDll(RegistryView.Registry64);
        Copy("shell", ShellDll, shell);
        Copy("core", CoreDll, core);

        // The core first: a shell registered just now must find it.
        var folder = Path.GetFileName(core);
        if (!string.Equals(CurrentCore(), folder, StringComparison.OrdinalIgnoreCase))
        {
            var temp = Path.Combine(InstallRoot, CoreFile + ".tmp");
            File.WriteAllText(temp, folder);
            File.Move(temp, Path.Combine(InstallRoot, CoreFile), overwrite: true);
            logger.LogInformation("Helm Keyboard core {Folder} is the current one", folder);
            CoreChanged?.Invoke(this, EventArgs.Empty);
        }

        if (!SamePath(VersionDirectory(registered), shell) || RegisteredDll(RegistryView.Registry32) is null)
        {
            RunRegsvr32(Path.Combine(shell, "x64", ShellDll), unregister: false, wow64: false);
            RunRegsvr32(Path.Combine(shell, "x86", ShellDll), unregister: false, wow64: true);
            logger.LogInformation("Helm Keyboard shell registered from {Directory}", shell);
        }

        if (!inputMethods.AddInputMethod(KeyboardIds.InputMethod, makeDefault: true))
            throw new InvalidOperationException("Windows did not add Helm Keyboard to the keyboard list.");
        inputMethods.RemoveInputMethod(UsKeyboard);
        // New windows start with Helm Keyboard, not with another input method set as Windows' default (Sogou).
        inputMethods.SetDefaultInputMethod(KeyboardIds.InputMethod);
        // Helm switches keyboards from now on: Windows' own Ctrl+Shift, Alt+Shift, Ctrl+Space would fight it.
        inputMethods.SetWindowsSwitchShortcuts(false);
        CleanUp();
    }

    /// <summary>Takes Helm Keyboard off and gives English its US keyboard back.</summary>
    public void Uninstall()
    {
        inputMethods.AddInputMethod(UsKeyboard, makeDefault: true);
        if (string.Equals(inputMethods.DefaultInputMethod, KeyboardIds.InputMethod, StringComparison.OrdinalIgnoreCase))
            inputMethods.SetDefaultInputMethod(UsKeyboard);
        inputMethods.RemoveInputMethod(KeyboardIds.InputMethod);
        inputMethods.SetWindowsSwitchShortcuts(true);
        if (RegisteredDll(RegistryView.Registry64) is { } x64) RunRegsvr32(x64, unregister: true, wow64: false);
        if (RegisteredDll(RegistryView.Registry32) is { } x86) RunRegsvr32(x86, unregister: true, wow64: true);
        try { File.Delete(Path.Combine(InstallRoot, CoreFile)); } catch (IOException) { }
        logger.LogInformation("Helm Keyboard removed");
        foreach (var folder in OldFolders(keepShell: null, keepCore: null)) Delete(folder);
    }

    /// <summary>Deletes the folders of other versions (and of the built-in tool's layout); one still loaded stays until next time.</summary>
    public void CleanUp()
    {
        var registered = VersionDirectory(RegisteredDll(RegistryView.Registry64));
        var current = CurrentCore() is { } name ? Path.Combine(InstallRoot, "core", name) : null;
        foreach (var folder in OldFolders(registered, current)) Delete(folder);
    }

    /// <summary>Folders under Program Files\Helm Keyboard that are not <paramref name="keepShell"/> or <paramref name="keepCore"/>.</summary>
    private static IEnumerable<string> OldFolders(string? keepShell, string? keepCore)
    {
        if (!Directory.Exists(InstallRoot)) yield break;
        foreach (var directory in Directory.GetDirectories(InstallRoot))
        {
            var name = Path.GetFileName(directory);
            if (name is "shell" or "core")
            {
                foreach (var version in Directory.GetDirectories(directory))
                    if (!SamePath(version, keepShell) && !SamePath(version, keepCore)) yield return version;
            }
            else
            {
                // The built-in tool's folders (Helm Keyboard\<version>\x64\HelmKeyboard.dll), unless still the registered one.
                if (!SamePath(directory, keepShell)) yield return directory;
            }
        }
    }

    private void Delete(string directory) => TryDeleteWhole(directory);

    /// <summary>Copies the package's native/&lt;part&gt;/{x64,x86}/&lt;dll&gt; to <paramref name="target"/>.</summary>
    private void Copy(string part, string dll, string target)
    {
        foreach (var arch in Architectures)
        {
            var source = new FileInfo(files.PathOf($"native/{part}/{arch}/{dll}"));
            var destination = new FileInfo(Path.Combine(target, arch, dll));
            Directory.CreateDirectory(destination.DirectoryName!);
            // The folder is named by content: a file already there is this one, unless a copy broke off.
            if (!destination.Exists || destination.Length != source.Length) source.CopyTo(destination.FullName, overwrite: true);
        }
    }

    /// <summary>shell\&lt;hash of the 64-bit shell&gt; (null when the package carries no input method).</summary>
    private string? ShellTarget() => Target("shell", ShellDll, withVersion: false);

    /// <summary>core\&lt;version&gt;-&lt;hash&gt;.</summary>
    private string? CoreTarget() => Target("core", CoreDll, withVersion: true);

    private string? Target(string part, string dll, bool withVersion)
    {
        var x64 = files.PathOf($"native/{part}/x64/{dll}");
        if (!File.Exists(x64) || !File.Exists(files.PathOf($"native/{part}/x86/{dll}"))) return null;
        string hash;
        using (var stream = File.OpenRead(x64)) hash = Convert.ToHexString(SHA256.HashData(stream))[..8].ToLowerInvariant();
        var version = FileVersionInfo.GetVersionInfo(x64).FileVersion ?? "0";
        return Path.Combine(InstallRoot, part, withVersion ? $"{version}-{hash}" : hash);
    }

    private static string? CurrentCore()
    {
        try
        {
            var file = Path.Combine(InstallRoot, CoreFile);
            return File.Exists(file) ? File.ReadAllText(file).Trim() : null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    private static string? RegisteredDll(RegistryView view)
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
        using var key = root.OpenSubKey($@"SOFTWARE\Classes\CLSID\{{{KeyboardIds.Clsid}}}\InprocServer32");
        return key?.GetValue(null) is string path && File.Exists(path) ? path : null;
    }

    /// <summary>"…\shell\&lt;hash&gt;" from "…\shell\&lt;hash&gt;\x64\HelmKeyboard.dll".</summary>
    private static string? VersionDirectory(string? dll) => dll is null ? null : Path.GetDirectoryName(Path.GetDirectoryName(dll));

    private static bool SamePath(string? a, string? b) =>
        a is not null && b is not null && string.Equals(Path.GetFullPath(a).TrimEnd('\\'), Path.GetFullPath(b).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

    private static string Regsvr32(bool wow64) =>
        Path.Combine(Environment.GetFolderPath(wow64 ? Environment.SpecialFolder.SystemX86 : Environment.SpecialFolder.System), "regsvr32.exe");

    private void RunRegsvr32(string dll, bool unregister, bool wow64)
    {
        var arguments = unregister ? $"/s /u \"{dll}\"" : $"/s \"{dll}\"";
        using var process = Process.Start(new ProcessStartInfo(Regsvr32(wow64), arguments) { UseShellExecute = false, CreateNoWindow = true })
                            ?? throw new InvalidOperationException("regsvr32 did not start.");
        if (!process.WaitForExit(TimeSpan.FromSeconds(30))) throw new TimeoutException("regsvr32 did not finish.");
        if (process.ExitCode != 0)
        {
            logger.LogWarning("regsvr32 {Arguments} exited with {Code}", arguments, process.ExitCode);
            if (!unregister) throw new InvalidOperationException($"Registering Helm Keyboard failed (regsvr32 exit code {process.ExitCode}). Helm needs to run as administrator.");
        }
    }
}
