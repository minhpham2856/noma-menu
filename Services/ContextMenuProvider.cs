using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using RadialMenu.Models;
using Icon = RadialMenu.Services.FluentIcons;

namespace RadialMenu.Services;

internal static class ContextMenuProvider
{
    private static readonly RadialMenuItem NativeMenu = new("native", "Native Menu", Icon.Menu, ActionType.NativeMenu);
    private static readonly RadialMenuItem Settings = new("settings", "Settings", Icon.Gear, ActionType.Settings);
    private static readonly RadialMenuItem Copy = Key("copy", "Copy", Icon.Copy, "Ctrl+C");
    private static readonly RadialMenuItem Paste = Key("paste", "Paste", Icon.Clipboard, "Ctrl+V");
    private static readonly RadialMenuItem Cut = Key("cut", "Cut", Icon.Cut, "Ctrl+X");
    private static readonly RadialMenuItem Rename = Key("rename", "Rename", Icon.Edit, "F2");
    private static readonly RadialMenuItem Delete = Key("delete", "Delete", Icon.Trash, "Delete");
    private static readonly RadialMenuItem Properties = Key("properties", "Properties", Icon.Info, "Alt+Enter");
    private static readonly RadialMenuItem NewFolder = Key("new-folder", "New Folder", Icon.Folder, "Ctrl+Shift+N");
    private static readonly RadialMenuItem Refresh = Key("refresh", "Refresh", Icon.Reload, "F5");
    private static readonly RadialMenuItem Screenshot = Key("screenshot", "Screenshot", Icon.Camera, "Win+Shift+S");
    private static readonly RadialMenuItem Search = Key("search", "Search", Icon.Search, "Win+S");
    private static readonly RadialMenuItem Terminal = new("terminal", "Terminal", Icon.Terminal, ActionType.Launch, "terminal");
    private static readonly RadialMenuItem DesktopFolder = Folder("desktop", "Desktop", "Desktop");
    private static readonly RadialMenuItem Downloads = Folder("downloads", "Downloads", "Downloads");
    private static readonly RadialMenuItem Documents = Folder("documents", "Documents", "Documents");
    private static readonly RadialMenuItem Pictures = Folder("pictures", "Pictures", "Pictures");
    private static readonly RadialMenuItem Explorer = Folder("explorer", "Explorer", "Explorer");
    private static readonly RadialMenuItem ShellFolders =
        Submenu("folders", "Folders", Icon.Folder, DesktopFolder, Downloads, Documents, Pictures, Terminal);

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
        Rename,
        Delete,
        NewFolder,
        Refresh,
        ShellFolders,
        Submenu("other", "Other", Icon.More, NativeMenu, Properties, Screenshot, Search, Settings)
    ];

    private static readonly RadialMenuItem[] UniversalItems =
    [
        Copy,
        Paste,
        Cut,
        Key("undo", "Undo", Icon.Undo, "Ctrl+Z"),
        Key("select-all", "Select All", Icon.Select, "Ctrl+A"),
        Submenu("window", "Window", Icon.Window,
            [..WindowActions, Key("close", "Close", Icon.Close, "Alt+F4")]),
        Submenu("folders", "Folders", Icon.Folder, DesktopFolder, Downloads, Documents, Explorer, Terminal),
        Submenu("tools", "Tools", Icon.Gear, NativeMenu, Screenshot,
            Key("clipboard", "Clipboard", Icon.Clipboard, "Win+V"), Search, Settings)
    ];

    internal static RadialContextMenu GetMenu(MenuTarget target, out ShellContextMenuService? shell)
    {
        shell = null;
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
            bool explorer = string.Equals(target.WindowClass, "CabinetWClass", StringComparison.OrdinalIgnoreCase);
            bool desktop = IsDesktopClass(target.WindowClass) || IsDesktopClass(target.HitClass);
            if (explorer || desktop)
            {
                shell = ShellContextMenuService.TryCreate(target, !explorer);
                return new(explorer ? AppContextKind.Explorer : AppContextKind.Desktop,
                    explorer ? "Explorer" : "Desktop", shell == null ? ShellItems : FileItems(shell));
            }
        }
        return new(AppContextKind.Universal, "System", UniversalItems);
    }

    private static RadialMenuItem[] FileItems(ShellContextMenuService shell)
    {
        var more = new List<RadialMenuItem>();
        if (shell.Paths.Count == 1)
        {
            string path = shell.Paths[0];
            if (shell.Commands.Any(command => command.Verb.Equals("runas", StringComparison.OrdinalIgnoreCase)
                || command.Label.Equals("Run as administrator", StringComparison.OrdinalIgnoreCase))
                || Path.GetExtension(path).Equals(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(path))
                more.Add(ShellItem(shell, "runas", new("runas", "Run as administrator", Icon.Window, ActionType.RunAs)));
        }
        more.Add(new("copy-as-path", "Copy as path", Icon.Copy, ActionType.CopyAsPath));
        if (shell.Paths.Count == 1)
            more.Add(new("open-file-location", "Open file location", Icon.Folder, ActionType.OpenFileLocation));
        more.AddRange([ShellItem(shell, "properties", Properties), NewFolder, Refresh, ShellFolders, Settings]);

        return
        [
            ShellItem(shell, "open", new("open", "Open", Icon.Folder, ActionType.Open)),
            ShellItem(shell, "copy", Copy),
            Paste,
            ShellItem(shell, "cut", Cut),
            ShellItem(shell, "rename", Rename),
            ShellItem(shell, "delete", Delete),
            Submenu("more", "More", Icon.More, [.. more]),
            Submenu("other", "Other", Icon.More,
                [.. shell.Commands.Where(command => !ShellContextMenuService.IsCore(command)).Take(7).Select(OtherItem), NativeMenu])
        ];
    }

    private static RadialMenuItem ShellItem(ShellContextMenuService shell, string verb, RadialMenuItem fallback)
    {
        var command = shell.Commands.FirstOrDefault(command => command.Offset.HasValue &&
            (command.Verb.Equals(verb, StringComparison.OrdinalIgnoreCase) ||
             command.Label.Equals(fallback.Label, StringComparison.OrdinalIgnoreCase)));
        return command?.Offset is int offset ? Command(offset, fallback.Label, fallback.IconPath) : fallback;
    }

    private static RadialMenuItem OtherItem(ShellContextMenuService.ShellCommand command) =>
        command.Offset is int offset ? Command(offset, command.Label, Icon.Menu)
            : Submenu("shell-submenu", command.Label, Icon.Folder,
                command.Children.Count <= 8 ? command.Children.Select(OtherItem).ToArray()
                    : [.. command.Children.Take(7).Select(OtherItem), NativeMenu]);

    private static RadialMenuItem Command(int offset, string label, string icon)
    {
        string id = offset.ToString(CultureInfo.InvariantCulture);
        return new($"shell-{id}", label, icon, ActionType.ShellCommand, id);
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
