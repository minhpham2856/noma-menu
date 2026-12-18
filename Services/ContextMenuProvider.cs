using System;
using RadialMenu.Models;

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

    private static class Icon
    {
        internal const string Left = "M19,12 H5 M11,6 L5,12 L11,18";
        internal const string Right = "M5,12 H19 M13,6 L19,12 L13,18";
        internal const string Reload = "M20,10 A8,8 0 1 0 19,16 M20,4 V10 H14";
        internal const string Plus = "M12,5 V19 M5,12 H19";
        internal const string Copy = "M8,8 H20 V21 H8 Z M4,16 V3 H16";
        internal const string Clipboard = "M9,5 H5 V21 H19 V5 H15 M9,3 H15 V7 H9 Z M8,12 H16 M8,16 H16";
        internal const string Search = "M15,15 L21,21 M17,10 A7,7 0 1 1 3,10 A7,7 0 1 1 17,10";
        internal const string More = "M5,12 H5.5 M12,12 H12.5 M19,12 H19.5";
        internal const string Close = "M5,5 L19,19 M19,5 L5,19";
        internal const string Undo = "M4,11 H14 A5,5 0 0 1 14,21 H10 M9,6 L4,11 L9,16";
        internal const string Terminal = "M3,4 H21 V20 H3 Z M6,8 L10,12 L6,16 M13,16 H18";
        internal const string Menu = "M4,5 H20 V19 H4 Z M8,9 H16 M8,13 H16 M8,16 H12";
        internal const string Window = "M4,5 H20 V19 H4 Z M4,9 H20";
        internal const string Minus = "M6,15 H18";
        internal const string Edit = "M4,19 L5,14 L16,3 L21,8 L10,19 Z M13,6 L18,11";
        internal const string Trash = "M4,6 H20 M9,6 V3 H15 V6 M6,6 L7,21 H17 L18,6 M10,10 V17 M14,10 V17";
        internal const string Folder = "M3,6 H10 L12,9 H21 V19 H3 Z";
        internal const string Gear = "M9,3 H15 L16,7 L20,8 L22,13 L19,16 L19,20 L14,22 L11,19 L7,20 L3,16 L5,12 L3,9 L8,7 Z M15,12 A3,3 0 1 1 9,12 A3,3 0 1 1 15,12";
        internal const string Info = "M21,12 A9,9 0 1 1 3,12 A9,9 0 1 1 21,12 M12,11 V17 M12,7 H12.4";
        internal const string Camera = "M3,7 H8 L10,4 H15 L17,7 H21 V20 H3 Z M16,13 A4,4 0 1 1 8,13 A4,4 0 1 1 16,13";
        internal const string Cut = "M6,7 L20,18 M6,17 L20,6 M7,6 A3,3 0 1 1 1,6 A3,3 0 1 1 7,6 M7,18 A3,3 0 1 1 1,18 A3,3 0 1 1 7,18";
        internal const string Select = "M4,9 V4 H9 M15,4 H20 V9 M20,15 V20 H15 M9,20 H4 V15 M8,8 H16 V16 H8 Z";
    }
}
