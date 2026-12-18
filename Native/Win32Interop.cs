using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Interop;

namespace RadialMenu.Native;

internal static class Win32Interop
{
    internal const int WH_MOUSE_LL = 14, WH_KEYBOARD_LL = 13;
    internal const int WM_LBUTTONDOWN = 0x0201, WM_RBUTTONDOWN = 0x0204, WM_RBUTTONUP = 0x0205;
    internal const int WM_KEYDOWN = 0x0100, WM_KEYUP = 0x0101, WM_SYSKEYDOWN = 0x0104, WM_SYSKEYUP = 0x0105;
    internal const int VK_SHIFT = 0x10, VK_CONTROL = 0x11, VK_MENU = 0x12, VK_ESCAPE = 0x1B;
    internal const uint GA_ROOT = 2;
    internal static readonly nuint InputTag = 0x5241444D;

    private const int GWL_EXSTYLE = -20, WS_EX_NOACTIVATE = 0x08000000, WS_EX_TOOLWINDOW = 0x80;
    private const uint INPUT_MOUSE = 0, INPUT_KEYBOARD = 1, KEYEVENTF_KEYUP = 2, KEYEVENTF_EXTENDEDKEY = 1;
    private const uint MOVE = 1, RIGHTDOWN = 8, RIGHTUP = 16, VIRTUALDESK = 0x4000, ABSOLUTE = 0x8000;
    private const uint SWP_NOACTIVATE = 0x10, MONITOR_DEFAULTTONEAREST = 2;

    [StructLayout(LayoutKind.Sequential)]
    internal readonly record struct ScreenPoint(int X, int Y);

    [StructLayout(LayoutKind.Sequential)]
    internal struct MouseData
    {
        internal ScreenPoint Point;
        internal uint Data, Flags, Time;
        internal nuint ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct KeyboardData
    {
        internal uint Key, Scan, Flags, Time;
        internal nuint ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        internal uint Type;
        internal InputData Data;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputData
    {
        [FieldOffset(0)] internal KeyInput Keyboard;
        [FieldOffset(0)] internal MouseInput Mouse;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyInput
    {
        internal ushort Key, Scan;
        internal uint Flags, Time;
        internal nuint ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        internal int X, Y;
        internal uint Data, Flags, Time;
        internal nuint ExtraInfo;
    }

    internal delegate nint HookProc(int code, nint message, nint data);

    [DllImport("user32.dll", EntryPoint = "SetWindowsHookExW", SetLastError = true)]
    internal static extern nint SetWindowsHookEx(int id, HookProc callback, nint module, uint thread);
    [DllImport("user32.dll")]
    internal static extern nint CallNextHookEx(nint handle, int code, nint message, nint data);
    [DllImport("user32.dll")]
    internal static extern bool UnhookWindowsHookEx(nint handle);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    internal static extern nint GetModuleHandle(string? name);
    [DllImport("user32.dll")]
    internal static extern nint WindowFromPoint(ScreenPoint point);
    [DllImport("user32.dll")]
    internal static extern nint GetAncestor(nint window, uint flags);
    [DllImport("user32.dll")]
    internal static extern uint GetWindowThreadProcessId(nint window, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(nint window, StringBuilder name, int capacity);
    [DllImport("user32.dll")]
    internal static extern nint GetForegroundWindow();
    [DllImport("user32.dll")]
    internal static extern bool SetForegroundWindow(nint window);
    [DllImport("user32.dll")]
    internal static extern bool GetCursorPos(out ScreenPoint point);
    [DllImport("user32.dll")]
    internal static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, Input[] inputs, int size);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(nint window, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern int SetWindowLong(nint window, int index, int value);
    [DllImport("user32.dll")]
    private static extern nint MonitorFromPoint(ScreenPoint point, uint flags);
    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(nint monitor, int kind, out uint x, out uint y);
    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint window, nint insertAfter, int x, int y, int width, int height, uint flags);

    internal static bool KeyDown(int key) => (GetAsyncKeyState(key) & 0x8000) != 0;

    internal static string WindowClass(nint window)
    {
        var name = new StringBuilder(256);
        GetClassName(window, name, name.Capacity);
        return name.ToString();
    }

    internal static void MakeNonActivating(nint window) =>
        SetWindowLong(window, GWL_EXSTYLE, GetWindowLong(window, GWL_EXSTYLE) | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW);

    internal static void PlaceOverlay(Window overlay, ScreenPoint cursor, double size)
    {
        var area = Screen.FromPoint(new System.Drawing.Point(cursor.X, cursor.Y)).WorkingArea;
        double scale = GetDpiForMonitor(MonitorFromPoint(cursor, MONITOR_DEFAULTTONEAREST), 0, out var dpi, out _) == 0
            ? dpi / 96d : 1d;
        int pixels = Math.Min((int)Math.Round(size * scale), Math.Min(area.Width, area.Height));
        int left = Math.Clamp(cursor.X - pixels / 2, area.Left, area.Right - pixels);
        int top = Math.Clamp(cursor.Y - pixels / 2, area.Top, area.Bottom - pixels);
        var window = new WindowInteropHelper(overlay).EnsureHandle();
        SetWindowPos(window, new nint(-1), left, top, pixels, pixels, SWP_NOACTIVATE);
        overlay.Width = pixels / scale;
        overlay.Height = pixels / scale;
        SetWindowPos(window, new nint(-1), left, top, pixels, pixels, SWP_NOACTIVATE);
    }

    internal static bool SendKeys(ushort[] keys)
    {
        var inputs = new Input[2 * keys.Length];
        for (int i = 0; i < keys.Length; i++)
        {
            inputs[i] = Key(keys[i], false);
            inputs[inputs.Length - 1 - i] = Key(keys[i], true);
        }
        return SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>()) == inputs.Length;
    }

    private static Input Key(ushort key, bool up) => new()
    {
        Type = INPUT_KEYBOARD,
        Data = new InputData
        {
            Keyboard = new KeyInput
            {
                Key = key,
                ExtraInfo = InputTag,
                Flags = (up ? KEYEVENTF_KEYUP : 0) |
                    (key is >= 0x21 and <= 0x2E or 0x5B ? KEYEVENTF_EXTENDEDKEY : 0)
            }
        }
    };

    internal static bool SendRightClick(int x, int y)
    {
        var screen = SystemInformation.VirtualScreen;
        int Normalize(int value, int origin, int length) =>
            (int)(((long)Math.Clamp(value - origin, 0, length - 1) * 65536 + length - 1) / length);
        Input[] inputs =
        [
            Mouse(MOVE | ABSOLUTE | VIRTUALDESK, Normalize(x, screen.X, screen.Width), Normalize(y, screen.Y, screen.Height)),
            Mouse(RIGHTDOWN),
            Mouse(RIGHTUP)
        ];
        return SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>()) == inputs.Length;
    }

    private static Input Mouse(uint flags, int x = 0, int y = 0) => new()
    {
        Type = INPUT_MOUSE,
        Data = new InputData { Mouse = new MouseInput { X = x, Y = y, Flags = flags, ExtraInfo = InputTag } }
    };

    internal static nint InstallHook(int id, HookProc callback)
    {
        nint hook = SetWindowsHookEx(id, callback, GetModuleHandle(null), 0);
        return hook != 0 ? hook : throw new Win32Exception(Marshal.GetLastWin32Error());
    }
}
