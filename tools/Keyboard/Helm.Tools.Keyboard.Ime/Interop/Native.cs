using System.Runtime.InteropServices;

namespace Helm.Typing.Tip.Interop;

internal static partial class Native
{
    public const int VK_BACK = 0x08;
    public const int VK_SHIFT = 0x10;
    public const int VK_CONTROL = 0x11;
    public const int VK_MENU = 0x12;
    public const int VK_CAPITAL = 0x14;
    public const int VK_LWIN = 0x5B;
    public const int VK_RWIN = 0x5C;
    public const int VK_LSHIFT = 0xA0;
    public const int VK_RSHIFT = 0xA1;
    public const int VK_LCONTROL = 0xA2;
    public const int VK_RCONTROL = 0xA3;
    public const int VK_RMENU = 0xA5;

    public const uint CLSCTX_INPROC_SERVER = 0x1;
    public const uint GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS = 0x4;
    public const uint GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT = 0x2;

    public const uint SYNCHRONIZE = 0x00100000;
    public const int ERROR_ACCESS_DENIED = 5;
    public const uint WAIT_TIMEOUT = 0x102;

    [LibraryImport("user32.dll")]
    public static partial short GetKeyState(int virtualKey);

    private const uint INPUT_KEYBOARD = 1;
    private const uint KEYEVENTF_EXTENDEDKEY = 0x1;
    private const uint KEYEVENTF_KEYUP = 0x2;

    // INPUT: the type, then a union whose largest member is MOUSEINPUT; sequential layout gives the right offsets and
    // size for both the 64-bit and the 32-bit build.
    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int X, Y;
        public uint Data, Flags, Time;
        public nint ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput
    {
        public ushort VirtualKey, ScanCode;
        public uint Flags, Time;
        public nint ExtraInfo;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MouseInput Mouse;
        [FieldOffset(0)] public KeyboardInput Keyboard;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyInput
    {
        public uint Type;
        public InputUnion Input;
    }

    [LibraryImport("user32.dll")]
    private static unsafe partial uint SendInput(uint count, KeyInput* inputs, int size);

    /// <summary>
    /// Sends a key down and up again, as the keystroke it came in (its scan code and extended bit from the key
    /// message's lParam). Modifiers still held (Shift, Ctrl) go with it.
    /// </summary>
    public static unsafe void Replay(int virtualKey, nint lParam)
    {
        var scan = (ushort)((lParam >> 16) & 0xFF);
        var extended = ((lParam >> 24) & 1) != 0 ? KEYEVENTF_EXTENDEDKEY : 0;
        var inputs = stackalloc KeyInput[2];
        inputs[0] = Key(virtualKey, scan, extended);
        inputs[1] = Key(virtualKey, scan, extended | KEYEVENTF_KEYUP);
        SendInput(2, inputs, sizeof(KeyInput));
    }

    private static KeyInput Key(int virtualKey, ushort scan, uint flags, nint extraInfo = 0) => new()
    {
        Type = INPUT_KEYBOARD,
        Input = new InputUnion { Keyboard = new KeyboardInput { VirtualKey = (ushort)virtualKey, ScanCode = scan, Flags = flags, ExtraInfo = extraInfo } },
    };

    public const int VK_PACKET = 0xE7;
    public const int VK_LEFT = 0x25;
    public const int VK_RIGHT = 0x27;
    private const uint KEYEVENTF_UNICODE = 0x4;

    /// <summary>
    /// Replaces part of a word in the app with keys, in one go (they reach the app in order, after the keys before
    /// them): ← <paramref name="keep"/> times, <paramref name="backspaces"/> Backspaces, <paramref name="text"/> as
    /// Unicode keys, → <paramref name="keep"/> times. Arrows and Backspaces go with scan code 0, which a keyboard never
    /// sends, so the input method knows them as its own (TextService.IsOwnKey).
    /// </summary>
    public static unsafe void SendEdit(int keep, int backspaces, string text)
    {
        var count = (keep * 2 + backspaces + text.Length) * 2;
        if (count == 0) return;
        var inputs = new KeyInput[count];
        var i = 0;
        void Tap(int virtualKey, uint flags)
        {
            inputs[i++] = Key(virtualKey, 0, flags);
            inputs[i++] = Key(virtualKey, 0, flags | KEYEVENTF_KEYUP);
        }
        for (var k = 0; k < keep; k++) Tap(VK_LEFT, KEYEVENTF_EXTENDEDKEY);
        for (var b = 0; b < backspaces; b++) Tap(VK_BACK, 0);
        foreach (var c in text)
        {
            inputs[i++] = Key(0, c, KEYEVENTF_UNICODE);
            inputs[i++] = Key(0, c, KEYEVENTF_UNICODE | KEYEVENTF_KEYUP);
        }
        for (var k = 0; k < keep; k++) Tap(VK_RIGHT, KEYEVENTF_EXTENDEDKEY);
        fixed (KeyInput* first = inputs) SendInput((uint)count, first, sizeof(KeyInput));
    }

    [LibraryImport("user32.dll")]
    private static partial nint GetFocus();

    [LibraryImport("user32.dll", EntryPoint = "GetClassNameW")]
    private static unsafe partial int GetClassName(nint window, char* name, int max);

    /// <summary>The focused window (of this app thread) is Chromium's: VS Code, Slack and other Electron apps, Chrome, Edge.</summary>
    public static unsafe bool FocusIsChromium()
    {
        var focus = GetFocus();
        if (focus == 0) return false;
        var name = stackalloc char[64];
        var length = GetClassName(focus, name, 64);
        return new ReadOnlySpan<char>(name, length).StartsWith("Chrome_", StringComparison.Ordinal);
    }

    public const int WH_MOUSE = 7;

    [LibraryImport("user32.dll", EntryPoint = "SetWindowsHookExW", SetLastError = true)]
    public static unsafe partial nint SetWindowsHookEx(int hook, delegate* unmanaged<int, nint, nint, nint> proc, nint module, uint threadId);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool UnhookWindowsHookEx(nint hook);

    [LibraryImport("user32.dll")]
    public static partial nint CallNextHookEx(nint hook, int code, nint wParam, nint lParam);

    [LibraryImport("kernel32.dll")]
    public static partial uint GetCurrentThreadId();

    [StructLayout(LayoutKind.Sequential)]
    public struct MouseHookInfo
    {
        public int X, Y;            // screen coordinates
        public nint Window;
        public uint HitTest;
        public nuint ExtraInfo;
    }

    [LibraryImport("user32.dll", EntryPoint = "PostMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostMessage(nint window, int message, nint wParam, nint lParam);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ScreenToClient(nint window, ref MousePoint point);

    [StructLayout(LayoutKind.Sequential)]
    private struct MousePoint
    {
        public int X, Y;
    }

    /// <summary>
    /// Posts a mouse button message again, as the window would have got it: client coordinates and the button and key
    /// state for a click in the window, screen coordinates and the hit-test code for one on its frame.
    /// </summary>
    public static unsafe void PostAgain(int message, MouseHookInfo* info)
    {
        var frame = message < 0x0200;
        if (frame)
        {
            PostMessage(info->Window, message, (nint)info->HitTest, Pack(info->X, info->Y));
            return;
        }
        var point = new MousePoint { X = info->X, Y = info->Y };
        ScreenToClient(info->Window, ref point);
        var keys = 0;
        if (IsDown(0x01)) keys |= 0x0001; // MK_LBUTTON
        if (IsDown(0x02)) keys |= 0x0002; // MK_RBUTTON
        if (IsDown(VK_SHIFT)) keys |= 0x0004;
        if (IsDown(VK_CONTROL)) keys |= 0x0008;
        if (IsDown(0x04)) keys |= 0x0010; // MK_MBUTTON
        PostMessage(info->Window, message, keys, Pack(point.X, point.Y));
    }

    private static nint Pack(int x, int y) => (nint)(((y & 0xFFFF) << 16) | (x & 0xFFFF));

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static unsafe partial bool GetKeyboardState(byte* state);

    [LibraryImport("user32.dll")]
    public static partial uint MapVirtualKeyW(uint code, uint mapType);

    /// <summary>flags 0x4: do not change the keyboard state (dead keys stay as they are).</summary>
    [LibraryImport("user32.dll")]
    public static unsafe partial int ToUnicode(uint virtualKey, uint scanCode, byte* keyState, char* buffer, int bufferSize, uint flags);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    public static partial nint OpenProcess(uint access, int inherit, uint processId);

    [LibraryImport("kernel32.dll")]
    public static partial uint WaitForSingleObject(nint handle, uint milliseconds);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool CloseHandle(nint handle);

    [LibraryImport("ole32.dll")]
    public static partial int CoCreateInstance(in Guid clsid, nint outer, uint context, in Guid iid, out nint instance);

    [LibraryImport("kernel32.dll", EntryPoint = "GetModuleHandleExW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetModuleHandleEx(uint flags, nint address, out nint module);

    [LibraryImport("kernel32.dll", EntryPoint = "GetModuleFileNameW")]
    public static unsafe partial uint GetModuleFileName(nint module, char* fileName, uint size);

    [LibraryImport("kernel32.dll", EntryPoint = "OutputDebugStringW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial void OutputDebugString(string message);

    [StructLayout(LayoutKind.Sequential)]
    public struct BitmapInfoHeader
    {
        public uint Size;
        public int Width;
        public int Height;
        public ushort Planes;
        public ushort BitCount;
        public uint Compression;
        public uint SizeImage;
        public int XPelsPerMeter;
        public int YPelsPerMeter;
        public uint ClrUsed;
        public uint ClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct IconInfo
    {
        public int IsIcon;
        public uint HotspotX;
        public uint HotspotY;
        public nint Mask;
        public nint Color;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    public const int TRANSPARENT = 1;
    public const uint DT_CENTER = 0x1;
    public const uint DT_VCENTER = 0x4;
    public const uint DT_SINGLELINE = 0x20;
    public const uint ANTIALIASED_QUALITY = 4;

    [LibraryImport("gdi32.dll")]
    public static partial nint CreateCompatibleDC(nint dc);

    [LibraryImport("gdi32.dll")]
    public static unsafe partial nint CreateDIBSection(nint dc, BitmapInfoHeader* info, uint usage, out nint bits, nint section, uint offset);

    [LibraryImport("gdi32.dll")]
    public static unsafe partial nint CreateBitmap(int width, int height, uint planes, uint bitCount, void* bits);

    [LibraryImport("gdi32.dll", EntryPoint = "CreateFontW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint CreateFont(int height, int width, int escapement, int orientation, int weight, uint italic, uint underline,
        uint strikeOut, uint charSet, uint outPrecision, uint clipPrecision, uint quality, uint pitchAndFamily, string face);

    [LibraryImport("gdi32.dll")]
    public static partial nint SelectObject(nint dc, nint gdiObject);

    [LibraryImport("gdi32.dll")]
    public static partial uint SetTextColor(nint dc, uint color);

    [LibraryImport("gdi32.dll")]
    public static partial int SetBkMode(nint dc, int mode);

    [LibraryImport("user32.dll", EntryPoint = "DrawTextW")]
    public static unsafe partial int DrawText(nint dc, char* text, int length, Rect* rect, uint format);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GdiFlush();

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool DeleteObject(nint gdiObject);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool DeleteDC(nint dc);

    [LibraryImport("user32.dll")]
    public static unsafe partial nint CreateIconIndirect(IconInfo* info);

    public static bool IsDown(int virtualKey) => GetKeyState(virtualKey) < 0;

    public static bool IsToggled(int virtualKey) => (GetKeyState(virtualKey) & 1) != 0;
}
