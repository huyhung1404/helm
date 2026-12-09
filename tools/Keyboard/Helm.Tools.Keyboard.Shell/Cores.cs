using System.Runtime.InteropServices;

namespace Helm.Keyboard.Shell;

/// <summary>
/// Finds and loads the current core. The install looks like this (the shell finds the root by walking up from its own
/// file to the folder with core.txt):
/// <code>
/// Helm Keyboard\core.txt                       "0.2.0-1a2b3c4d": the current core's folder
/// Helm Keyboard\shell\1\x64\HelmKeyboard.dll   this DLL (x86 for 32-bit apps)
/// Helm Keyboard\core\0.2.0-1a2b3c4d\x64\HelmKeyboardIme.dll
/// </code>
/// A core once loaded stays loaded in the process (native code cannot be unloaded), so each version loads once.
/// </summary>
internal static unsafe class Cores
{
    private static readonly Guid TextInputProcessorEx = typeof(ITfTextInputProcessorEx).GUID;
    private static readonly Dictionary<string, nint> Loaded = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object Gate = new();
    private static string? _root;

    private static string Arch => RuntimeInformation.ProcessArchitecture switch
    {
        Architecture.X86 => "x86",
        Architecture.Arm64 => "arm64",
        _ => "x64",
    };

    /// <summary>The folder name core.txt holds now, or null when there is none.</summary>
    public static string? CurrentFolder()
    {
        try
        {
            if (Root() is not { } root) return null;
            var folder = File.ReadAllText(Path.Combine(root, ShellIds.CoreFile)).Trim();
            // A folder name, never a path: core.txt is written by Helm Keyboard, but check anyway.
            return folder.Length == 0 || folder.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || folder.Contains("..") ? null : folder;
        }
        catch (Exception ex)
        {
            Log.Error("reading core.txt", ex);
            return null;
        }
    }

    /// <summary>
    /// A new text service from the core in <paramref name="folder"/> (an ITfTextInputProcessorEx pointer the caller
    /// releases), or 0 when that core cannot be loaded.
    /// </summary>
    public static nint Create(string folder)
    {
        try
        {
            var create = EntryOf(folder);
            if (create == 0) return 0;
            nint service = 0;
            var iid = TextInputProcessorEx;
            var hr = ((delegate* unmanaged<Guid*, nint*, int>)create)(&iid, &service);
            if (hr < 0 || service == 0)
            {
                Log.Info($"core {folder} made no text service: 0x{hr:X8}");
                return 0;
            }
            return service;
        }
        catch (Exception ex)
        {
            Log.Error($"creating core {folder}", ex);
            return 0;
        }
    }

    private static nint EntryOf(string folder)
    {
        lock (Gate)
        {
            if (Loaded.TryGetValue(folder, out var known)) return known;
            if (Root() is not { } root) return 0;
            var path = Path.Combine(root, "core", folder, Arch, ShellIds.CoreDll);
            var module = Native.LoadLibraryEx(path, 0, Native.LOAD_WITH_ALTERED_SEARCH_PATH);
            if (module == 0)
            {
                Log.Info($"could not load {path}: error {Marshal.GetLastPInvokeError()}");
                return 0;
            }
            var entry = Native.GetProcAddress(module, ShellIds.CoreEntry);
            if (entry == 0) Log.Info($"{path} has no {ShellIds.CoreEntry}");
            else Log.Info($"loaded core {path}");
            Loaded[folder] = entry;
            return entry;
        }
    }

    private static string? Root()
    {
        if (_root is not null) return _root;
        var directory = Path.GetDirectoryName(Exports.ModulePath());
        for (var i = 0; i < 5 && directory is not null; i++, directory = Path.GetDirectoryName(directory))
        {
            if (File.Exists(Path.Combine(directory, ShellIds.CoreFile))) return _root = directory;
        }
        Log.Info($"no {ShellIds.CoreFile} above {Exports.ModulePath()}");
        return null;
    }

    // The core's text service, called through its function table: IUnknown (0-2), Activate (3), Deactivate (4),
    // ActivateEx (5); its ITfDisplayAttributeProvider: EnumDisplayAttributeInfo (3), GetDisplayAttributeInfo (4).

    public static int ActivateEx(nint service, nint threadMgr, uint clientId, uint flags) =>
        ((delegate* unmanaged[Stdcall]<nint, nint, uint, uint, int>)Slot(service, 5))(service, threadMgr, clientId, flags);

    public static int Deactivate(nint service) => ((delegate* unmanaged[Stdcall]<nint, int>)Slot(service, 4))(service);

    public static int EnumDisplayAttributeInfo(nint provider, nint* enumerator) =>
        ((delegate* unmanaged[Stdcall]<nint, nint*, int>)Slot(provider, 3))(provider, enumerator);

    public static int GetDisplayAttributeInfo(nint provider, Guid* guid, nint* info) =>
        ((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)Slot(provider, 4))(provider, guid, info);

    private static nint Slot(nint instance, int index) => (*(nint**)instance)[index];
}
