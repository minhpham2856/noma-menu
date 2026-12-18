using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using RadialMenu.Models;
using RadialMenu.Native;
using static RadialMenu.Native.Win32Interop;

namespace RadialMenu.Hooks;

internal sealed class MouseHookService : IDisposable
{
    private readonly Dispatcher dispatcher;
    private readonly Func<AppSettings> settings;
    private readonly HookProc mouseCallback, keyboardCallback;
    private nint mouseHandle, keyboardHandle;
    private MenuTarget? pendingRightClick;
    private bool suppressRightUp, suppressEscapeUp, suppressHotkeyUp;

    internal Func<ScreenPoint, bool>? ContainsPoint { get; set; }
    internal bool MenuOpen { get; set; }
    internal event Action<MenuTarget>? MenuRequested;
    internal event Action? DismissRequested;

    internal MouseHookService(Dispatcher dispatcher, Func<AppSettings> settings)
    {
        this.dispatcher = dispatcher;
        this.settings = settings;
        mouseCallback = OnMouse;
        keyboardCallback = OnKeyboard;
        try
        {
            mouseHandle = InstallHook(WH_MOUSE_LL, mouseCallback);
            keyboardHandle = InstallHook(WH_KEYBOARD_LL, keyboardCallback);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private nint OnMouse(int code, nint message, nint data)
    {
        if (code < 0 || (int)message is not (WM_RBUTTONDOWN or WM_RBUTTONUP or WM_LBUTTONDOWN))
            return CallNextHookEx(mouseHandle, code, message, data);

        var input = Marshal.PtrToStructure<MouseData>(data);
        if (input.ExtraInfo == InputTag)
            return CallNextHookEx(mouseHandle, code, message, data);

        switch ((int)message)
        {
            case WM_RBUTTONDOWN:
                if (!settings().Enabled || KeyDown(VK_SHIFT))
                {
                    if (MenuOpen)
                        PostDismiss();
                    break;
                }

                if (MenuOpen)
                {
                    suppressRightUp = true;
                    PostDismiss();
                    return 1;
                }

                var target = CaptureTarget(input.Point);
                if (target.Window != 0 && !settings().Excludes(target.Process))
                {
                    pendingRightClick = target;
                    return 1;
                }
                break;
            case WM_RBUTTONUP when pendingRightClick is { } captured:
                pendingRightClick = null;
                if (settings().Enabled)
                    PostMenu(captured);
                return 1;
            case WM_RBUTTONUP when suppressRightUp:
                suppressRightUp = false;
                return 1;
            case WM_LBUTTONDOWN when MenuOpen && ContainsPoint?.Invoke(input.Point) != true:
                PostDismiss();
                break;
        }

        return CallNextHookEx(mouseHandle, code, message, data);
    }

    private nint OnKeyboard(int code, nint message, nint data)
    {
        if (code < 0)
            return CallNextHookEx(keyboardHandle, code, message, data);

        var input = Marshal.PtrToStructure<KeyboardData>(data);
        if (input.ExtraInfo == InputTag)
            return CallNextHookEx(keyboardHandle, code, message, data);

        bool down = (int)message is WM_KEYDOWN or WM_SYSKEYDOWN;
        bool up = (int)message is WM_KEYUP or WM_SYSKEYUP;
        if (input.Key == VK_ESCAPE && (suppressEscapeUp || (down && MenuOpen)))
        {
            if (down && !suppressEscapeUp)
                PostDismiss();
            suppressEscapeUp = !up;
            return 1;
        }

        if (input.Key == 'R' && (suppressHotkeyUp ||
            (down && settings().Enabled && KeyDown(VK_CONTROL) && KeyDown(VK_MENU))))
        {
            if (down && !suppressHotkeyUp && GetCursorPos(out var point))
                dispatcher.InvokeAsync(() => RequestAt(point), DispatcherPriority.Input);
            suppressHotkeyUp = !up;
            return 1;
        }

        return CallNextHookEx(keyboardHandle, code, message, data);
    }

    internal void RequestAt(ScreenPoint point)
    {
        if (!settings().Enabled || MenuOpen)
            return;
        var target = CaptureTarget(point);
        if (target.Window != 0 && !settings().Excludes(target.Process))
            MenuRequested?.Invoke(target);
    }

    private void PostMenu(MenuTarget target) =>
        dispatcher.InvokeAsync(() => MenuRequested?.Invoke(target), DispatcherPriority.Input);

    private void PostDismiss() =>
        dispatcher.InvokeAsync(() => DismissRequested?.Invoke(), DispatcherPriority.Input);

    private static MenuTarget CaptureTarget(ScreenPoint point)
    {
        nint hit = WindowFromPoint(point);
        nint root = GetAncestor(hit, GA_ROOT);
        if (root == 0)
            root = hit;

        GetWindowThreadProcessId(root, out uint processId);
        string name = string.Empty;
        if (processId != 0)
        {
            try
            {
                using var process = Process.GetProcessById((int)processId);
                name = process.ProcessName;
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception)
            {
            }
        }

        return new(point, root, name, WindowClass(root), WindowClass(hit));
    }

    internal bool SendNativeRightClick(int x, int y) => SendRightClick(x, y);

    public void Dispose()
    {
        if (mouseHandle != 0)
        {
            UnhookWindowsHookEx(mouseHandle);
            mouseHandle = 0;
        }
        if (keyboardHandle != 0)
        {
            UnhookWindowsHookEx(keyboardHandle);
            keyboardHandle = 0;
        }
    }
}
