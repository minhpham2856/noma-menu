using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using RadialMenu.Hooks;
using RadialMenu.Models;
using RadialMenu.Native;

namespace RadialMenu.Services;

internal sealed class ActionExecutor(MouseHookService hook, Action openSettings)
{
    internal void Execute(RadialMenuItem item, MenuTarget target)
    {
        switch (item.ActionType)
        {
            case ActionType.Shortcut:
                SendShortcut(item.ActionPayload!, target);
                break;
            case ActionType.Folder:
                Start("explorer.exe", $"shell:{item.ActionPayload}");
                break;
            case ActionType.Launch when item.ActionPayload == "terminal":
                try
                {
                    Start("wt.exe");
                }
                catch (Win32Exception ex) when (ex.NativeErrorCode is 2 or 3)
                {
                    Start("powershell.exe");
                }
                break;
            case ActionType.NativeMenu:
                if (!hook.SendNativeRightClick(target.Point.X, target.Point.Y))
                    throw new InvalidOperationException("Windows did not deliver the native right-click.");
                break;
            case ActionType.Settings:
                openSettings();
                break;
        }
    }

    private static void SendShortcut(string shortcut, MenuTarget target)
    {
        var keys = shortcut.Split('+').Select(VirtualKey).ToArray();
        if (keys[0] != 0x5B || keys[^1] is 0x25 or 0x26 or 0x27 or 0x28)
        {
            if (Win32Interop.GetForegroundWindow() != target.Window)
                Win32Interop.SetForegroundWindow(target.Window);
            if (Win32Interop.GetForegroundWindow() != target.Window)
                throw new InvalidOperationException("Windows did not activate the target window. Activate it and try again.");
        }

        if (!Win32Interop.SendKeys(keys))
            throw new InvalidOperationException("Windows did not deliver the shortcut.");
    }

    private static ushort VirtualKey(string token) => token switch
    {
        "Alt" => 0x12,
        "Ctrl" => 0x11,
        "Shift" => 0x10,
        "Win" => 0x5B,
        "Enter" => 0x0D,
        "Left" => 0x25,
        "Up" => 0x26,
        "Right" => 0x27,
        "Down" => 0x28,
        "Delete" => 0x2E,
        [>= 'A' and <= 'Z'] => token[0],
        ['F', ..] when ushort.TryParse(token.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var number) &&
            number is >= 1 and <= 24 => (ushort)(0x6F + number),
        _ => throw new ArgumentException($"Unknown shortcut key: {token}", nameof(token))
    };

    private static void Start(string file, string arguments = "") =>
        Process.Start(new ProcessStartInfo(file, arguments) { UseShellExecute = true });
}
