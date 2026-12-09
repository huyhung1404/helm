using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Helm.Keyboard.Shell;

/// <summary>
/// The input method as Windows sees it, one per app thread the user types in. When TSF activates it, it activates the
/// current core's text service in its place, with the same thread manager and client id: the core then hears keys and
/// focus itself, so the shell is never on the typing path. When Helm Keyboard installs a new core it changes
/// <see cref="ShellIds.CoreChanged"/>; the shell then deactivates the old core (which hands over a word being typed,
/// just as switching keyboards does) and activates the new one. If the new one fails, the old one is activated again.
/// </summary>
[GeneratedComClass]
internal sealed unsafe partial class ShellService : ITfTextInputProcessorEx, ITfDisplayAttributeProvider, ITfCompartmentEventSink
{
    private static readonly Guid ProviderIid = typeof(ITfDisplayAttributeProvider).GUID;

    private nint _threadMgr;
    private uint _clientId;
    private uint _flags;
    private nint _core;
    private string? _coreFolder;
    private ITfCompartment? _changed;
    private uint _cookie;
    private bool _active;

    public int Activate(nint threadMgr, uint clientId) => ActivateEx(threadMgr, clientId, 0);

    public int ActivateEx(nint threadMgr, uint clientId, uint flags)
    {
        try
        {
            Marshal.AddRef(threadMgr);
            _threadMgr = threadMgr;
            _clientId = clientId;
            _flags = flags;
            _active = true;
            Watch();
            if (CoreFolderOrNull() is { } folder) Start(folder);
            return ShellIds.S_OK;
        }
        catch (Exception ex)
        {
            Log.Error("activate", ex);
            return ShellIds.S_OK; // English keeps working without a core
        }
    }

    public int Deactivate()
    {
        try
        {
            _active = false;
            if (_changed is not null && _cookie != 0) ((ITfSource)_changed).UnadviseSink(_cookie);
            _changed = null;
            _cookie = 0;
            StopCore();
            if (_threadMgr != 0) Marshal.Release(_threadMgr);
            _threadMgr = 0;
        }
        catch (Exception ex)
        {
            Log.Error("deactivate", ex);
        }
        return ShellIds.S_OK;
    }

    public int OnChange(in Guid guid)
    {
        if (guid != ShellIds.CoreChanged || !_active) return ShellIds.S_OK;
        try
        {
            if (CoreFolderOrNull() is not { } folder || string.Equals(folder, _coreFolder, StringComparison.OrdinalIgnoreCase)) return ShellIds.S_OK;
            Swap(folder);
        }
        catch (Exception ex)
        {
            Log.Error("core change", ex);
        }
        return ShellIds.S_OK;
    }

    public int EnumDisplayAttributeInfo(out nint enumerator)
    {
        enumerator = 0;
        if (!TakeProvider(out var provider, out var owned)) return ShellIds.E_FAIL;
        nint result = 0;
        var hr = Cores.EnumDisplayAttributeInfo(provider, &result);
        LetGo(provider, owned);
        enumerator = result;
        return hr;
    }

    public int GetDisplayAttributeInfo(in Guid guid, out nint info)
    {
        info = 0;
        if (!TakeProvider(out var provider, out var owned)) return ShellIds.E_FAIL;
        nint result = 0;
        var id = guid;
        var hr = Cores.GetDisplayAttributeInfo(provider, &id, &result);
        LetGo(provider, owned);
        info = result;
        return hr;
    }

    private static string? CoreFolderOrNull() => Cores.CurrentFolder();

    private void Start(string folder)
    {
        var service = Cores.Create(folder);
        if (service == 0) return;
        var hr = Cores.ActivateEx(service, _threadMgr, _clientId, _flags);
        if (hr < 0)
        {
            Log.Info($"core {folder} refused to activate: 0x{hr:X8}");
            Marshal.Release(service);
            return;
        }
        _core = service;
        _coreFolder = folder;
    }

    private void StopCore()
    {
        if (_core == 0) return;
        Cores.Deactivate(_core);
        Marshal.Release(_core);
        _core = 0;
        _coreFolder = null;
    }

    private void Swap(string folder)
    {
        var next = Cores.Create(folder);
        if (next == 0) return; // keep typing with the one there is
        var (old, oldFolder) = (_core, _coreFolder);
        if (old != 0) Cores.Deactivate(old);
        var hr = Cores.ActivateEx(next, _threadMgr, _clientId, _flags);
        if (hr >= 0)
        {
            if (old != 0) Marshal.Release(old);
            _core = next;
            _coreFolder = folder;
            Log.Info($"switched to core {folder}");
            return;
        }
        Log.Info($"core {folder} refused to activate (0x{hr:X8}): back to {oldFolder}");
        Marshal.Release(next);
        if (old != 0 && Cores.ActivateEx(old, _threadMgr, _clientId, _flags) < 0)
        {
            Marshal.Release(old);
            _core = 0;
            _coreFolder = null;
        }
    }

    /// <summary>
    /// The core's display attribute provider: the active core's, else one from a core made for this question only
    /// (<paramref name="owned"/>, released with it by <see cref="LetGo"/>).
    /// </summary>
    private bool TakeProvider(out nint provider, out nint owned)
    {
        provider = owned = 0;
        var service = _core;
        if (service == 0)
        {
            if (CoreFolderOrNull() is not { } folder || (service = Cores.Create(folder)) == 0) return false;
            owned = service;
        }
        if (Marshal.QueryInterface(service, ProviderIid, out provider) >= 0) return true;
        if (owned != 0) Marshal.Release(owned);
        owned = 0;
        return false;
    }

    private static void LetGo(nint provider, nint owned)
    {
        Marshal.Release(provider);
        if (owned != 0) Marshal.Release(owned);
    }

    /// <summary>Listens to <see cref="ShellIds.CoreChanged"/> on this thread.</summary>
    private void Watch()
    {
        var threadMgr = (ITfThreadMgr)Exports.Wrappers.GetOrCreateObjectForComInstance(_threadMgr, CreateObjectFlags.None);
        if (threadMgr.GetGlobalCompartment(out var compartments) < 0 || compartments is null) return;
        if (compartments.GetCompartment(ShellIds.CoreChanged, out var changed) < 0 || changed is null) return;
        if (Exports.QueryInterface(this, typeof(ITfCompartmentEventSink).GUID, out var sink) < 0) return;
        try
        {
            if (((ITfSource)changed).AdviseSink(typeof(ITfCompartmentEventSink).GUID, sink, out var cookie) >= 0)
            {
                _changed = changed;
                _cookie = cookie;
            }
        }
        finally
        {
            Marshal.Release(sink);
        }
    }
}
