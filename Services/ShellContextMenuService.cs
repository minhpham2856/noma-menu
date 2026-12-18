using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using Microsoft.CSharp.RuntimeBinder;
using RadialMenu.Models;
using RadialMenu.Native;

namespace RadialMenu.Services;

internal sealed class ShellContextMenuService : IDisposable
{
    private const int FirstCommand = 1, LastCommand = 0x7FFF;
    private static readonly Guid ContextMenuId = typeof(IContextMenu).GUID;
    private static readonly HashSet<string> CoreVerbs = new(StringComparer.OrdinalIgnoreCase)
    {
        "open", "copy", "paste", "cut", "rename", "delete", "runas", "copyaspath",
        "openfilelocation", "properties", "newfolder", "refresh"
    };
    private static readonly HashSet<string> CoreLabels = new(StringComparer.OrdinalIgnoreCase)
    {
        "Open", "Copy", "Paste", "Cut", "Rename", "Delete", "Run as administrator", "Copy as path",
        "Open file location", "Properties", "New Folder", "Refresh"
    };

    private readonly IContextMenu? context;
    private readonly nint menu;
    internal IReadOnlyList<string> Paths { get; }
    internal IReadOnlyList<ShellCommand> Commands { get; }
    internal sealed record ShellCommand(string Label, string Verb, int? Offset, IReadOnlyList<ShellCommand> Children);

    private ShellContextMenuService(string[] paths, IContextMenu? context, nint menu)
    {
        Paths = paths;
        this.context = context;
        this.menu = menu;
        Commands = menu == 0 ? [] : ReadMenu(menu, 0);
    }

    internal static ShellContextMenuService? TryCreate(MenuTarget target, bool desktop)
    {
        string[] paths;
        try
        {
            if (!SelectHitItem(target))
                return null;
            paths = ReadSelectedPaths(target.Window, desktop);
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or RuntimeBinderException or UnauthorizedAccessException)
        {
            return null;
        }

        if (paths.Length == 0)
            return null;

        IContextMenu? context = null;
        nint menu = 0;
        try
        {
            context = BindMenu(paths, target.Window);
            if (context != null)
            {
                menu = CreatePopupMenu();
                if (menu != 0 && context.QueryContextMenu(menu, 0, FirstCommand, LastCommand, 0x4) >= 0)
                    return new(paths, context, menu);
            }
        }
        catch (COMException)
        {
        }

        if (menu != 0)
            DestroyMenu(menu);
        Release(context);
        return new(paths, null, 0);
    }

    private static bool SelectHitItem(MenuTarget target)
    {
        Win32Interop.GetWindowThreadProcessId(target.Window, out uint processId);
        var hit = AutomationElement.FromPoint(new Point(target.Point.X, target.Point.Y));
        for (var item = hit; item != null && item.Current.ProcessId == processId;
            item = TreeWalker.RawViewWalker.GetParent(item))
        {
            if (item.Current.ControlType != ControlType.ListItem && item.Current.ControlType != ControlType.DataItem)
                continue;
            if (!item.TryGetCurrentPattern(SelectionItemPattern.Pattern, out object value))
                return false;
            var selection = (SelectionItemPattern)value;
            if (!selection.Current.IsSelected)
                selection.Select();
            return true;
        }
        return false;
    }

    private static string[] ReadSelectedPaths(nint window, bool desktop)
    {
        dynamic? shell = null, windows = null, view = null, document = null, selected = null;
        try
        {
            shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application", true)!);
            windows = shell!.Windows();
            if (desktop)
            {
                object location = 0, root = 0;
                view = windows.FindWindowSW(ref location, ref root, 8, out int _, 1);
            }
            else
            {
                int count = windows.Count;
                for (int i = 0; i < count; i++)
                {
                    dynamic? candidate = windows.Item(i);
                    if (candidate == null)
                        continue;
                    try
                    {
                        if ((nint)(long)candidate.HWND != window)
                            continue;
                        view = candidate;
                        candidate = null;
                        break;
                    }
                    finally
                    {
                        Release((object?)candidate);
                    }
                }
            }

            if (view == null)
                return [];
            document = view.Document;
            selected = document.SelectedItems();
            var paths = new List<string>();
            int size = selected.Count;
            for (int i = 0; i < size; i++)
            {
                dynamic? item = selected.Item(i);
                try
                {
                    object? value = item?.Path;
                    if (value is not string path || !Path.IsPathFullyQualified(path))
                        return [];
                    paths.Add(path);
                }
                finally
                {
                    Release((object?)item);
                }
            }
            return [.. paths];
        }
        finally
        {
            Release((object?)selected);
            Release((object?)document);
            Release((object?)view);
            Release((object?)windows);
            Release((object?)shell);
        }
    }

    private static IContextMenu? BindMenu(string[] paths, nint window)
    {
        if (paths.Any(path => !string.Equals(Path.GetDirectoryName(path), Path.GetDirectoryName(paths[0]),
            StringComparison.OrdinalIgnoreCase)))
            return null;

        var absolute = new nint[paths.Length];
        var relative = new nint[paths.Length];
        IShellFolder? folder = null;
        try
        {
            for (int i = 0; i < paths.Length; i++)
                Marshal.ThrowExceptionForHR(SHParseDisplayName(paths[i], 0, out absolute[i], 0, out _));
            Guid folderId = typeof(IShellFolder).GUID;
            Marshal.ThrowExceptionForHR(SHBindToParent(absolute[0], in folderId, out folder, out relative[0]));
            for (int i = 1; i < paths.Length; i++)
                relative[i] = ILFindLastID(absolute[i]);
            Guid menuId = ContextMenuId;
            Marshal.ThrowExceptionForHR(folder.GetUIObjectOf(window, (uint)relative.Length, relative, in menuId, 0, out var result));
            return result;
        }
        finally
        {
            Release(folder);
            foreach (nint pidl in absolute)
                Marshal.FreeCoTaskMem(pidl);
        }
    }

    private IReadOnlyList<ShellCommand> ReadMenu(nint handle, int depth)
    {
        var result = new List<ShellCommand>();
        nint text = Marshal.AllocHGlobal(1024);
        try
        {
            int count = GetMenuItemCount(handle);
            for (uint i = 0; i < count; i++)
            {
                var info = new MenuItemInfo
                {
                    Size = (uint)Marshal.SizeOf<MenuItemInfo>(), Mask = 0x147,
                    Text = text, TextLength = 512
                };
                if (!GetMenuItemInfo(handle, i, true, ref info) || (info.Type & 0x800) != 0 || (info.State & 3) != 0)
                    continue;
                string label = CleanLabel(Marshal.PtrToStringUni(text, (int)info.TextLength) ?? string.Empty);
                if (label.Length == 0)
                    continue;
                if (info.Submenu != 0)
                {
                    if (depth == 0)
                    {
                        if (context is IContextMenu2 handler)
                            handler.HandleMenuMsg(0x117, info.Submenu, (nint)i);
                        var children = ReadMenu(info.Submenu, depth + 1).Where(command => !IsCore(command)).ToArray();
                        if (children.Length != 0)
                            result.Add(new(label, "", null, children));
                    }
                }
                else if (info.Id is >= FirstCommand and <= LastCommand)
                {
                    int offset = (int)info.Id - FirstCommand;
                    Marshal.WriteInt16(text, 0);
                    Marshal.WriteInt16(text, 1022, 0);
                    string verb = context!.GetCommandString((nuint)offset, 4, 0, text, 512) >= 0
                        ? Marshal.PtrToStringUni(text) ?? "" : "";
                    result.Add(new(label, verb, offset, []));
                }
            }
        }
        finally
        {
            Marshal.FreeHGlobal(text);
        }
        return result;
    }

    internal static bool IsCore(ShellCommand command) =>
        CoreVerbs.Contains(command.Verb) || CoreLabels.Contains(command.Label);

    private static string CleanLabel(string text) =>
        Regex.Replace(text.Split('\t')[0], "&&|&", match => match.Length == 2 ? "&" : "")
            .Trim().TrimEnd('.', '…').TrimEnd();

    internal void Invoke(int offset, nint owner)
    {
        if (context == null)
            throw new InvalidOperationException("The Windows Shell menu is unavailable.");
        var info = new InvokeInfo { Size = (uint)Marshal.SizeOf<InvokeInfo>(), Owner = owner, Verb = offset, Show = 1 };
        Marshal.ThrowExceptionForHR(context.InvokeCommand(in info));
    }

    public void Dispose()
    {
        if (menu != 0)
            DestroyMenu(menu);
        Release(context);
    }

    private static void Release(object? value)
    {
        if (value != null && Marshal.IsComObject(value))
            Marshal.ReleaseComObject(value);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MenuItemInfo
    {
        public uint Size, Mask, Type, State, Id;
        public nint Submenu, Checked, Unchecked, Data, Text;
        public uint TextLength;
        public nint Bitmap;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct InvokeInfo
    {
        public uint Size, Mask;
        public nint Owner, Verb, Parameters, Directory;
        public int Show;
        public uint Hotkey;
        public nint Icon;
    }

    [ComImport, Guid("000214E6-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellFolder
    {
        void ParseDisplayName();
        void EnumObjects();
        void BindToObject();
        void BindToStorage();
        void CompareIDs();
        void CreateViewObject();
        void GetAttributesOf();
        [PreserveSig]
        int GetUIObjectOf(nint owner, uint count, [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] nint[] children,
            in Guid id, nint reserved, [MarshalAs(UnmanagedType.Interface)] out IContextMenu context);
    }

    [ComImport, Guid("000214E4-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IContextMenu
    {
        [PreserveSig] int QueryContextMenu(nint menu, uint index, uint first, uint last, uint flags);
        [PreserveSig] int InvokeCommand(in InvokeInfo info);
        [PreserveSig] int GetCommandString(nuint offset, uint flags, nint reserved, nint text, uint length);
    }

    [ComImport, Guid("000214F4-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IContextMenu2
    {
        void QueryContextMenu();
        void InvokeCommand();
        void GetCommandString();
        [PreserveSig] int HandleMenuMsg(uint message, nint wParam, nint lParam);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int SHParseDisplayName(string name, nint binding, out nint pidl, uint attributes, out uint result);
    [DllImport("shell32.dll")]
    private static extern nint ILFindLastID(nint pidl);
    [DllImport("shell32.dll")]
    private static extern int SHBindToParent(nint pidl, in Guid id, [MarshalAs(UnmanagedType.Interface)] out IShellFolder folder,
        out nint child);
    [DllImport("user32.dll")]
    private static extern nint CreatePopupMenu();
    [DllImport("user32.dll")]
    private static extern bool DestroyMenu(nint menu);
    [DllImport("user32.dll")]
    private static extern int GetMenuItemCount(nint menu);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMenuItemInfo(nint menu, uint item, bool byPosition, ref MenuItemInfo info);
}
