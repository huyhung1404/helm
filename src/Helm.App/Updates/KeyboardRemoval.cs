using System.Diagnostics;
using Helm.Core.Desktop;
using Microsoft.Win32;

namespace Helm.App.Updates;

/// <summary>
/// When Helm is uninstalled, the Helm Keyboard input method goes too: the tool (a package now) cannot run then. Takes it
/// off the keyboard list, gives English its US keyboard back, and unregisters it (which asks Windows for elevation
/// once, as Helm's uninstaller may run without administrator rights). Program Files\Helm Keyboard is left for Windows to
/// clean: its files may be loaded by apps still open.
/// </summary>
internal static class KeyboardRemoval
{
    private static readonly Guid Clsid = new("6710956b-fb8a-44c4-bedf-ed7b2bc5961e");
    private const string InputMethod = "0409:{6710956B-FB8A-44C4-BEDF-ED7B2BC5961E}{9294B09C-ED79-41B8-98B6-A3DDB5151A74}";
    private const string UsKeyboard = "0409:00000409";

    public static void Run(Action<string> log)
    {
        var x64 = RegisteredDll(RegistryView.Registry64);
        var x86 = RegisteredDll(RegistryView.Registry32);
        if (x64 is null && x86 is null) return;
        var inputMethods = new InputMethods();
        inputMethods.AddInputMethod(UsKeyboard, makeDefault: true);
        if (string.Equals(inputMethods.DefaultInputMethod, InputMethod, StringComparison.OrdinalIgnoreCase))
            inputMethods.SetDefaultInputMethod(UsKeyboard);
        inputMethods.RemoveInputMethod(InputMethod);
        inputMethods.SetWindowsSwitchShortcuts(true);
        log("Helm Keyboard taken off the keyboard list.");
        var commands = new List<string>();
        if (x64 is not null) commands.Add($"\"{Regsvr32(wow64: false)}\" /s /u \"{x64}\"");
        if (x86 is not null) commands.Add($"\"{Regsvr32(wow64: true)}\" /s /u \"{x86}\"");
        try
        {
            Process.Start(new ProcessStartInfo("cmd.exe", $"/c {string.Join(" & ", commands)}")
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
            });
            log("Helm Keyboard unregistering (elevated).");
        }
        catch (Exception ex)
        {
            log($"Could not unregister Helm Keyboard: {ex.Message}");
        }
    }

    private static string? RegisteredDll(RegistryView view)
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
        using var key = root.OpenSubKey($@"SOFTWARE\Classes\CLSID\{{{Clsid}}}\InprocServer32");
        return key?.GetValue(null) is string path && File.Exists(path) ? path : null;
    }

    private static string Regsvr32(bool wow64) =>
        Path.Combine(Environment.GetFolderPath(wow64 ? Environment.SpecialFolder.SystemX86 : Environment.SpecialFolder.System), "regsvr32.exe");
}
