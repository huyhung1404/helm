using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Microsoft.Win32;

namespace Helm.Keyboard.Shell;

/// <summary>
/// The DLL's entry points: COM gets the class factory here, and regsvr32 registers the input method (the COM class,
/// the English (US) "Helm Keyboard" profile and its categories) or removes it. Registering needs administrator rights.
/// </summary>
internal static unsafe class Exports
{
    public static readonly StrategyBasedComWrappers Wrappers = new();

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

    [UnmanagedCallersOnly(EntryPoint = "DllGetClassObject")]
    private static int DllGetClassObject(Guid* clsid, Guid* iid, nint* ppv)
    {
        *ppv = 0;
        if (*clsid != ShellIds.Clsid) return ShellIds.CLASS_E_CLASSNOTAVAILABLE;
        try
        {
            var hr = QueryInterface(new ClassFactory(), *iid, out var factory);
            *ppv = factory;
            return hr;
        }
        catch (Exception ex)
        {
            Log.Error("DllGetClassObject", ex);
            return ShellIds.E_FAIL;
        }
    }

    // The native runtime cannot be unloaded from a process.
    [UnmanagedCallersOnly(EntryPoint = "DllCanUnloadNow")]
    private static int DllCanUnloadNow() => ShellIds.S_FALSE;

    [UnmanagedCallersOnly(EntryPoint = "DllRegisterServer")]
    private static int DllRegisterServer()
    {
        try
        {
            var path = ModulePath();
            using (var key = Registry.LocalMachine.CreateSubKey($@"Software\Classes\CLSID\{{{ShellIds.Clsid}}}"))
            {
                key.SetValue(null, ShellIds.Name);
                using var server = key.CreateSubKey("InprocServer32");
                server.SetValue(null, path);
                server.SetValue("ThreadingModel", "Apartment");
            }
            var profiles = Create<ITfInputProcessorProfileMgr>(ShellIds.InputProcessorProfiles);
            fixed (char* name = ShellIds.Name)
            fixed (char* icon = path)
            {
                Check(profiles.RegisterProfile(ShellIds.Clsid, ShellIds.EnglishUs, ShellIds.Profile, name, (uint)ShellIds.Name.Length, icon,
                    (uint)path.Length, 0, 0, ShellIds.EnglishUs, 1, 0), "RegisterProfile");
            }
            var categories = Create<ITfCategoryMgr>(ShellIds.CategoryMgr);
            foreach (var category in ShellIds.Categories) Check(categories.RegisterCategory(ShellIds.Clsid, category, ShellIds.Clsid), "RegisterCategory");
            return ShellIds.S_OK;
        }
        catch (Exception ex)
        {
            Log.Error("DllRegisterServer", ex);
            return ex.HResult < 0 ? ex.HResult : ShellIds.E_FAIL;
        }
    }

    [UnmanagedCallersOnly(EntryPoint = "DllUnregisterServer")]
    private static int DllUnregisterServer()
    {
        try
        {
            var categories = Create<ITfCategoryMgr>(ShellIds.CategoryMgr);
            foreach (var category in ShellIds.Categories) categories.UnregisterCategory(ShellIds.Clsid, category, ShellIds.Clsid);
            Create<ITfInputProcessorProfileMgr>(ShellIds.InputProcessorProfiles).UnregisterProfile(ShellIds.Clsid, ShellIds.EnglishUs, ShellIds.Profile, 0);
            Registry.LocalMachine.DeleteSubKeyTree($@"Software\Classes\CLSID\{{{ShellIds.Clsid}}}", throwOnMissingSubKey: false);
            return ShellIds.S_OK;
        }
        catch (Exception ex)
        {
            Log.Error("DllUnregisterServer", ex);
            return ex.HResult < 0 ? ex.HResult : ShellIds.E_FAIL;
        }
    }

    private static T Create<T>(Guid clsid)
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
        delegate* unmanaged<int> inThisModule = &DllCanUnloadNow;
        if (!Native.GetModuleHandleEx(Native.GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | Native.GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT,
                (nint)inThisModule, out var module))
            throw new COMException("GetModuleHandleEx", Marshal.GetHRForLastWin32Error());
        var buffer = stackalloc char[1024];
        var length = Native.GetModuleFileName(module, buffer, 1024);
        return new string(buffer, 0, (int)length);
    }
}

/// <summary>What COM asks for the input method's class: makes a <see cref="ShellService"/>.</summary>
[GeneratedComClass]
internal sealed partial class ClassFactory : IClassFactory
{
    public int CreateInstance(nint outer, in Guid riid, out nint ppv)
    {
        ppv = 0;
        if (outer != 0) return ShellIds.CLASS_E_NOAGGREGATION;
        try
        {
            return Exports.QueryInterface(new ShellService(), riid, out ppv);
        }
        catch (Exception ex)
        {
            Log.Error("create instance", ex);
            return ShellIds.E_FAIL;
        }
    }

    public int LockServer(int fLock) => ShellIds.S_OK;
}
