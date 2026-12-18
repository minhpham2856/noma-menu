using System;
using RadialMenu.Models;
using Icon = RadialMenu.Services.FluentIcons;

namespace RadialMenu.Services;

internal static class ContextMenuProvider
{
    private static readonly RadialMenuItem NativeMenu = new("native", "Native Menu", Icon.Menu, ActionType.NativeMenu);
    private static readonly RadialMenuItem Settings = new("settings", "Settings", Icon.Gear, ActionType.Settings);
    private static readonly RadialMenuItem Copy = Key("copy", "Copy", Icon.Copy, "Ctrl+C");
    private static readonly RadialMenuItem Paste = Key("paste", "Paste", Icon.Clipboard, "Ctrl+V");
    private static readonly RadialMenuItem Screenshot = Key("screenshot", "Screenshot", Icon.Camera, "Win+Shift+S");
    private static readonly RadialMenuItem Search = Key("search", "Search", Icon.Search, "Win+S");
    private static readonly RadialMenuItem Terminal = new("terminal", "Terminal", Icon.Terminal, ActionType.Launch, "terminal");
    private static readonly RadialMenuItem DesktopFolder = Folder("desktop", "Desktop", "Desktop");
    private static readonly RadialMenuItem Downloads = Folder("downloads", "Downloads", "Downloads");
    private static readonly RadialMenuItem Documents = Folder("documents", "Documents", "Documents");
    private static readonly RadialMenuItem Pictures = Folder("pictures", "Pictures", "Pictures");
    private static readonly RadialMenuItem Explorer = Folder("explorer", "Explorer", "Explorer");

    private static readonly RadialMenuItem[] WindowActions =
    [
        Key("snap-left", "Snap Left", Icon.Left, "Win+Left"),
        Key("snap-right", "Snap Right", Icon.Right, "Win+Right"),
        Key("maximize", "Maximize", Icon.Window, "Win+Up"),
        Key("minimize", "Minimize", Icon.Minus, "Win+Down")
    ];

    private static readonly RadialMenuItem[] BrowserItems =
    [
        Key("back", "Back", Icon.Left, "Alt+Left"),
        Key("forward", "Forward", Icon.Right, "Alt+Right"),
        Key("reload", "Reload", Icon.Reload, "Ctrl+R"),
        Key("new-tab", "New Tab", Icon.Plus, "Ctrl+T"),
        Copy,
        Paste,
        Key("find", "Find", Icon.Search, "Ctrl+F"),
        Submenu("more", "More", Icon.More,
            Key("close-tab", "Close Tab", Icon.Close, "Ctrl+W"),
            Key("reopen-tab", "Reopen Tab", Icon.Undo, "Ctrl+Shift+T"),
            Key("devtools", "DevTools", Icon.Terminal, "F12"),
            NativeMenu,
            Submenu("window", "Window", Icon.Window, WindowActions))
    ];

    private static readonly RadialMenuItem[] ShellItems =
    [
        Copy,
        Paste,
        Key("rename", "Rename", Icon.Edit, "F2"),
        Key("delete", "Delete", Icon.Trash, "Delete"),
        Key("new-folder", "New Folder", Icon.Folder, "Ctrl+Shift+N"),
        Key("refresh", "Refresh", Icon.Reload, "F5"),
        Submenu("folders", "Folders", Icon.Folder, DesktopFolder, Downloads, Documents, Pictures, Terminal),
        Submenu("tools", "Tools", Icon.Gear, NativeMenu,
            Key("properties", "Properties", Icon.Info, "Alt+Enter"), Screenshot, Search, Settings)
    ];

    private static readonly RadialMenuItem[] UniversalItems =
    [
        Copy,
        Paste,
        Key("cut", "Cut", Icon.Cut, "Ctrl+X"),
        Key("undo", "Undo", Icon.Undo, "Ctrl+Z"),
        Key("select-all", "Select All", Icon.Select, "Ctrl+A"),
        Submenu("window", "Window", Icon.Window,
            [..WindowActions, Key("close", "Close", Icon.Close, "Alt+F4")]),
        Submenu("folders", "Folders", Icon.Folder, DesktopFolder, Downloads, Documents, Explorer, Terminal),
        Submenu("tools", "Tools", Icon.Gear, NativeMenu, Screenshot,
            Key("clipboard", "Clipboard", Icon.Clipboard, "Win+V"), Search, Settings)
    ];

    internal static RadialContextMenu GetMenu(MenuTarget target)
    {
        string process = target.Process.ToLowerInvariant();
        string? browser = process switch
        {
            "chrome" => "Chrome",
            "msedge" => "Edge",
            "brave" => "Brave",
            "firefox" => "Firefox",
            "opera" => "Opera",
            "vivaldi" => "Vivaldi",
            _ => null
        };

        if (browser != null)
            return new(AppContextKind.Browser, browser, BrowserItems);
        if (process == "explorer")
        {
            if (string.Equals(target.WindowClass, "CabinetWClass", StringComparison.OrdinalIgnoreCase))
                return new(AppContextKind.Explorer, "Explorer", ShellItems);
            if (IsDesktopClass(target.WindowClass) || IsDesktopClass(target.HitClass))
                return new(AppContextKind.Desktop, "Desktop", ShellItems);
        }
        return new(AppContextKind.Universal, "System", UniversalItems);
    }

    private static bool IsDesktopClass(string windowClass) =>
        windowClass is "Progman" or "WorkerW" or "SysListView32";

    private static RadialMenuItem Key(string id, string label, string icon, string keys) =>
        new(id, label, icon, ActionType.Shortcut, keys);

    private static RadialMenuItem Folder(string id, string label, string folder) =>
        new(id, label, Icon.Folder, ActionType.Folder, folder);

    private static RadialMenuItem Submenu(string id, string label, string icon, params RadialMenuItem[] children) =>
        new(id, label, icon, ActionType.Submenu, Children: children);

}
