using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Helm.Typing.Tip.Interop;

namespace Helm.Typing.Tip;

/// <summary>
/// The core's one entry point. Windows never loads this DLL itself: the shell (HelmKeyboard.dll, the registered input
/// method) loads it from the version folder core.txt names and asks it for a <see cref="TextService"/>, which it
/// activates in its place. A new core is loaded next to the old one when Helm Keyboard updates, so apps that are already
/// open switch to it without a restart (the old one stays loaded but idle: native code cannot be unloaded).
/// </summary>
internal static unsafe class Exports
{
    /// <summary>The registered input method's class (the shell's): the language bar button names it.</summary>
    public static readonly Guid Clsid = KeyboardIds.Clsid;

    private static readonly StrategyBasedComWrappers Wrappers = new();

    public static int QueryInterface(object instance, in Guid iid, out nint ppv)
    {
        var unknown = Wrappers.GetOrCreateComInterfaceForObject(instance, CreateComInterfaceFlags.None);
        try
        {
            return Marshal.QueryInterface(unknown, iid, out ppv);
        }
        finally
        {
            Marshal.Release(unknown);
        }
    }

    /// <summary>A new text service, as <paramref name="iid"/> (the shell asks for ITfTextInputProcessorEx).</summary>
    [UnmanagedCallersOnly(EntryPoint = "HelmKeyboardIme_Create")]
    private static int Create(Guid* iid, nint* ppv)
    {
        *ppv = 0;
        try
        {
            var hr = QueryInterface(new TextService(), *iid, out var service);
            *ppv = service;
            return hr;
        }
        catch (Exception ex)
        {
            Log.Error("create", ex);
            return TsfIds.E_FAIL;
        }
    }

    public static T Create<T>(Guid clsid)
    {
        Check(Native.CoCreateInstance(clsid, 0, Native.CLSCTX_INPROC_SERVER, typeof(T).GUID, out var instance), $"CoCreateInstance {typeof(T).Name}");
        try
        {
            return (T)Wrappers.GetOrCreateObjectForComInstance(instance, CreateObjectFlags.None);
        }
        finally
        {
            Marshal.Release(instance);
        }
    }

    private static void Check(int hr, string what)
    {
        if (hr < 0) throw new COMException(what, hr);
    }

    public static string ModulePath()
    {
        delegate* unmanaged<Guid*, nint*, int> inThisModule = &Create;
        if (!Native.GetModuleHandleEx(Native.GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | Native.GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT,
                (nint)inThisModule, out var module))
            throw new COMException("GetModuleHandleEx", Marshal.GetHRForLastWin32Error());
        var buffer = stackalloc char[1024];
        var length = Native.GetModuleFileName(module, buffer, 1024);
        return new string(buffer, 0, (int)length);
    }
}
