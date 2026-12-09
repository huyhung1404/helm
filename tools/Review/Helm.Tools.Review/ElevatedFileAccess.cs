using System.Runtime.InteropServices;

namespace Helm.Tools.Review;

/// <summary>
/// Pictures a report names, when Helm runs elevated (Windows, UAC): Helm reads or deletes one only when the user's own
/// non-elevated token (the session's linked token) would be allowed to, checked with AccessCheck against the file's
/// security descriptor. So a path an agent wrote never reaches a file the user could not open. Not elevated (or not
/// Windows): <see cref="PlainFileAccess"/>.
/// </summary>
internal sealed class ElevatedFileAccess : IReviewFileAccess, IDisposable
{
    private const uint FileGenericRead = 0x00120089;
    private const uint Delete = 0x00010000;
    private const uint FileDeleteChild = 0x00000040;
    private const int TokenQuery = 0x0008;
    private const int TokenElevationTypeClass = 18;
    private const int TokenLinkedTokenClass = 19;
    private const int TokenElevationTypeFull = 2;
    private const uint OwnerGroupDacl = 0x00000001 | 0x00000002 | 0x00000004;

    private IntPtr _linked;

    private ElevatedFileAccess(IntPtr linked) => _linked = linked;

    /// <summary>The checker for this process: elevated → checks with the user's token; otherwise the file system decides.</summary>
    public static IReviewFileAccess Create()
    {
        if (!OperatingSystem.IsWindows()) return new PlainFileAccess();
        try
        {
            return LinkedToken() is { } linked ? new ElevatedFileAccess(linked) : new PlainFileAccess();
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return new PlainFileAccess();
        }
    }

    public bool CanRead(string path) => File.Exists(path) && Allowed(path, FileGenericRead);

    public bool CanDelete(string path) =>
        File.Exists(path) && (Allowed(path, Delete) || Path.GetDirectoryName(path) is { } parent && Allowed(parent, FileDeleteChild));

    public void Dispose()
    {
        if (_linked == IntPtr.Zero) return;
        CloseHandle(_linked);
        _linked = IntPtr.Zero;
    }

    /// <summary>The linked (filtered) token when this process is fully elevated; null when it is not.</summary>
    private static IntPtr? LinkedToken()
    {
        if (!OpenProcessToken(GetCurrentProcess(), TokenQuery, out var token)) return null;
        try
        {
            if (!GetTokenInformation(token, TokenElevationTypeClass, out int type, sizeof(int), out _) || type != TokenElevationTypeFull) return null;
            return GetTokenInformation(token, TokenLinkedTokenClass, out IntPtr linked, IntPtr.Size, out _) ? linked : null;
        }
        finally
        {
            CloseHandle(token);
        }
    }

    private bool Allowed(string path, uint desired)
    {
        if (_linked == IntPtr.Zero) return false;
        GetFileSecurity(path, OwnerGroupDacl, IntPtr.Zero, 0, out var needed);
        if (needed <= 0) return false;
        var descriptor = Marshal.AllocHGlobal(needed);
        var privileges = Marshal.AllocHGlobal(256);
        try
        {
            if (!GetFileSecurity(path, OwnerGroupDacl, descriptor, needed, out _)) return false;
            var mapping = new GenericMapping { Read = 0x00120089, Write = 0x00120116, Execute = 0x001200A0, All = 0x001F01FF };
            var length = 256;
            return AccessCheck(descriptor, _linked, desired, ref mapping, privileges, ref length, out var granted, out var status)
                && status && (granted & desired) == desired;
        }
        finally
        {
            Marshal.FreeHGlobal(descriptor);
            Marshal.FreeHGlobal(privileges);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GenericMapping
    {
        public uint Read;
        public uint Write;
        public uint Execute;
        public uint All;
    }

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(IntPtr process, int access, out IntPtr token);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool GetTokenInformation(IntPtr token, int infoClass, out int value, int length, out int returned);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool GetTokenInformation(IntPtr token, int infoClass, out IntPtr value, int length, out int returned);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool GetFileSecurity(string path, uint information, IntPtr descriptor, int length, out int needed);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool AccessCheck(IntPtr descriptor, IntPtr token, uint desired, ref GenericMapping mapping, IntPtr privileges,
        ref int privilegesLength, out uint granted, out bool status);
}
