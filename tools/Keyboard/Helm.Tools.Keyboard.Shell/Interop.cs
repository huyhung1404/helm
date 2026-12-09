using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Helm.Keyboard.Shell;

// Only what the shell needs from msctf.h. Objects the shell hands on without using are plain pointers (nint), so the
// core's interfaces can grow without the shell knowing. Slots never called are placeholders (_n) that keep the order.

[GeneratedComInterface]
[Guid("00000001-0000-0000-c000-000000000046")]
internal partial interface IClassFactory
{
    [PreserveSig] int CreateInstance(nint outer, in Guid riid, out nint ppv);
    [PreserveSig] int LockServer(int fLock);
}

[GeneratedComInterface]
[Guid("aa80e7f7-2021-11d2-93e0-0060b067b86e")]
internal partial interface ITfTextInputProcessor
{
    [PreserveSig] int Activate(nint threadMgr, uint clientId);
    [PreserveSig] int Deactivate();
}

[GeneratedComInterface]
[Guid("6e4e2102-f9cd-433d-b496-303ce03a6507")]
internal partial interface ITfTextInputProcessorEx : ITfTextInputProcessor
{
    [PreserveSig] int ActivateEx(nint threadMgr, uint clientId, uint flags);
}

[GeneratedComInterface]
[Guid("fee47777-163c-4769-996a-6e9c50ad8f54")]
internal partial interface ITfDisplayAttributeProvider
{
    [PreserveSig] int EnumDisplayAttributeInfo(out nint enumerator);
    [PreserveSig] int GetDisplayAttributeInfo(in Guid guid, out nint info);
}

[GeneratedComInterface]
[Guid("743abd5f-f26d-48df-8cc5-238492419b64")]
internal partial interface ITfCompartmentEventSink
{
    [PreserveSig] int OnChange(in Guid guid);
}

[GeneratedComInterface]
[Guid("aa80e801-2021-11d2-93e0-0060b067b86e")]
internal partial interface ITfThreadMgr
{
    [PreserveSig] int _1();
    [PreserveSig] int _2();
    [PreserveSig] int _3();
    [PreserveSig] int _4();
    [PreserveSig] int _5();
    [PreserveSig] int _6();
    [PreserveSig] int _7();
    [PreserveSig] int _8();
    [PreserveSig] int _9();
    [PreserveSig] int _10();
    [PreserveSig] int GetGlobalCompartment(out ITfCompartmentMgr? compartments);
}

[GeneratedComInterface]
[Guid("7dcf57ac-18ad-438b-824d-979bffb74b7c")]
internal partial interface ITfCompartmentMgr
{
    [PreserveSig] int GetCompartment(in Guid guid, out ITfCompartment? compartment);
}

[GeneratedComInterface]
[Guid("bb08f7a9-607a-4384-8623-056892b64371")]
internal unsafe partial interface ITfCompartment
{
    [PreserveSig] int SetValue(uint clientId, ComVariant* value);
    [PreserveSig] int GetValue(ComVariant* value);
}

[GeneratedComInterface]
[Guid("4ea48a35-60ae-446f-8fd6-e6a8d82459f7")]
internal partial interface ITfSource
{
    [PreserveSig] int AdviseSink(in Guid riid, nint sink, out uint cookie);
    [PreserveSig] int UnadviseSink(uint cookie);
}

[GeneratedComInterface]
[Guid("71c6e74c-0f28-11d8-a82a-00065b84435c")]
internal partial interface ITfInputProcessorProfileMgr
{
    [PreserveSig] int _1();
    [PreserveSig] int _2();
    [PreserveSig] int _3();
    [PreserveSig] int _4();
    [PreserveSig] int _5();
    [PreserveSig] unsafe int RegisterProfile(in Guid clsid, ushort langId, in Guid profile, char* description, uint descriptionLength,
        char* iconFile, uint iconFileLength, uint iconIndex, nint hklSubstitute, uint preferredLayout, int enabledByDefault, uint flags);
    [PreserveSig] int UnregisterProfile(in Guid clsid, ushort langId, in Guid profile, uint flags);
}

[GeneratedComInterface]
[Guid("c3acefb5-f69d-4905-938f-fcadcf4be830")]
internal partial interface ITfCategoryMgr
{
    [PreserveSig] int RegisterCategory(in Guid clsid, in Guid category, in Guid item);
    [PreserveSig] int UnregisterCategory(in Guid clsid, in Guid category, in Guid item);
}

internal static partial class Native
{
    public const uint CLSCTX_INPROC_SERVER = 0x1;
    public const uint GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS = 0x4;
    public const uint GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT = 0x2;
    public const uint LOAD_WITH_ALTERED_SEARCH_PATH = 0x8;

    [LibraryImport("ole32.dll")]
    public static partial int CoCreateInstance(in Guid clsid, nint outer, uint context, in Guid iid, out nint instance);

    [LibraryImport("kernel32.dll", EntryPoint = "GetModuleHandleExW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetModuleHandleEx(uint flags, nint address, out nint module);

    [LibraryImport("kernel32.dll", EntryPoint = "GetModuleFileNameW")]
    public static unsafe partial uint GetModuleFileName(nint module, char* fileName, uint size);

    [LibraryImport("kernel32.dll", EntryPoint = "LoadLibraryExW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    public static partial nint LoadLibraryEx(string path, nint file, uint flags);

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf8)]
    public static partial nint GetProcAddress(nint module, string name);

    [LibraryImport("kernel32.dll", EntryPoint = "OutputDebugStringW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial void OutputDebugString(string message);
}
