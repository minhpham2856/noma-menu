using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security;
using System.Threading;
using System.Windows;
using RadialMenu.Hooks;
using RadialMenu.Models;
using RadialMenu.Native;
using RadialMenu.Services;
using RadialMenu.UI;
using Forms = System.Windows.Forms;

namespace RadialMenu;

public partial class App : Application
{
    private Mutex? instance;
    private bool ownsInstance;
    private AppSettings settings = new();
    private MouseHookService? hook;
    private ActionExecutor? executor;
    private RadialOverlayWindow? overlay;
    private SettingsWindow? settingsWindow;
    private MenuTarget? currentTarget;
    private Forms.NotifyIcon? tray;
    private Forms.ContextMenuStrip? trayMenu;
    private Forms.ToolStripMenuItem? enableItem, darkItem, nebulaItem;
    private Icon? trayIcon;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        instance = new Mutex(true, @"Local\RadialMenu.SingleInstance", out ownsInstance);
        if (!ownsInstance)
        {
            Shutdown();
            return;
        }

        settings = AppSettings.Load();
        try
        {
            hook = new MouseHookService(Dispatcher, () => settings);
        }
        catch (Win32Exception ex)
        {
            MessageBox.Show(ex.Message, "Could not start Radial Menu", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        executor = new ActionExecutor(hook, OpenSettings);
        overlay = new RadialOverlayWindow();
        overlay.ActionSelected += ExecuteAction;
        overlay.NativeRequested += () =>
            ExecuteAction(new RadialMenuItem("native", "Native Menu", string.Empty, ActionType.NativeMenu));
        overlay.DismissRequested += CloseOverlay;
        hook.ContainsPoint = overlay.ContainsScreenPoint;
        hook.MenuRequested += OpenOverlay;
        hook.DismissRequested += CloseOverlay;
        CreateTray();

        if (e.Args.Contains("--show", StringComparer.OrdinalIgnoreCase) && Win32Interop.GetCursorPos(out var point))
            hook.RequestAt(point);
    }

    private void OpenOverlay(MenuTarget target)
    {
        if (!settings.Enabled || settings.Excludes(target.Process) || hook is not { MenuOpen: false } || overlay == null)
            return;
        currentTarget = target;
        hook.MenuOpen = true;
        overlay.Open(ContextMenuProvider.GetMenu(target), settings, target.Point);
    }

    private void CloseOverlay()
    {
        if (hook != null)
            hook.MenuOpen = false;
        currentTarget = null;
        overlay?.Hide();
    }

    private void ExecuteAction(RadialMenuItem item)
    {
        var target = currentTarget;
        CloseOverlay();
        if (target == null)
            return;
        try
        {
            executor?.Execute(item, target);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or ArgumentException)
        {
            tray?.ShowBalloonTip(3500, "Radial Menu", ex.Message, Forms.ToolTipIcon.Warning);
        }
    }

    private void OpenSettings()
    {
        CloseOverlay();
        if (settingsWindow != null)
        {
            settingsWindow.Activate();
            return;
        }
        settingsWindow = new SettingsWindow(settings);
        settingsWindow.SettingsSaved += ApplySettings;
        settingsWindow.Closed += (_, _) => settingsWindow = null;
        settingsWindow.Show();
        settingsWindow.Activate();
    }

    private void ApplySettings(AppSettings value)
    {
        settings = value;
        CloseOverlay();
        RefreshTray();
    }

    private void ChangeTraySettings(bool? enabled = null, AppTheme? theme = null)
    {
        var updated = new AppSettings
        {
            Enabled = enabled ?? settings.Enabled, Theme = theme ?? settings.Theme,
            StartWithWindows = settings.StartWithWindows, ExcludedProcesses = settings.ExcludedProcesses,
            Colors = theme is { } preset ? MenuColors.For(preset) : settings.Colors,
            MenuOpacity = settings.MenuOpacity
        };
        try
        {
            updated.Save();
            ApplySettings(updated);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            MessageBox.Show(ex.Message, "Could not save settings", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void CreateTray()
    {
        enableItem = new Forms.ToolStripMenuItem(string.Empty, null, (_, _) => ChangeTraySettings(enabled: !settings.Enabled));
        darkItem = new Forms.ToolStripMenuItem("Dark Slate", null, (_, _) => ChangeTraySettings(theme: AppTheme.DarkSlate));
        nebulaItem = new Forms.ToolStripMenuItem("Nebula Blue", null, (_, _) => ChangeTraySettings(theme: AppTheme.NebulaBlue));
        var themeMenu = new Forms.ToolStripMenuItem("Theme");
        themeMenu.DropDownItems.AddRange([darkItem, nebulaItem]);

        trayMenu = new Forms.ContextMenuStrip();
        trayMenu.Items.AddRange([enableItem, themeMenu, new Forms.ToolStripMenuItem("Settings", null, (_, _) => OpenSettings()),
            new Forms.ToolStripSeparator(), new Forms.ToolStripMenuItem("Exit", null, (_, _) => Shutdown())]);
        trayIcon = MakeTrayIcon();
        tray = new Forms.NotifyIcon { Icon = trayIcon, ContextMenuStrip = trayMenu, Visible = true };
        tray.DoubleClick += (_, _) => OpenSettings();
        RefreshTray();
    }

    private void RefreshTray()
    {
        if (tray == null || enableItem == null || darkItem == null || nebulaItem == null)
            return;
        tray.Text = settings.Enabled ? "Radial Menu (enabled)" : "Radial Menu (disabled)";
        enableItem.Text = settings.Enabled ? "Disable" : "Enable";
        darkItem.Checked = settings.Theme == AppTheme.DarkSlate;
        nebulaItem.Checked = settings.Theme == AppTheme.NebulaBlue;
    }

    private static Icon MakeTrayIcon()
    {
        using var bitmap = new Bitmap(32, 32);
        using var graphics = Graphics.FromImage(bitmap);
        using var background = new SolidBrush(Color.FromArgb(31, 35, 50));
        using var ring = new Pen(Color.FromArgb(197, 180, 255), 5);
        using var accent = new Pen(Color.FromArgb(246, 164, 85), 5);
        using var center = new SolidBrush(Color.FromArgb(245, 246, 255));
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.FillEllipse(background, 0, 0, 32, 32);
        for (int i = 0; i < 8; i++)
            graphics.DrawArc(i == 0 ? accent : ring, 5, 5, 22, 22, -110 + i * 45, 35);
        graphics.FillEllipse(center, 13, 13, 6, 6);
        nint handle = bitmap.GetHicon();
        try
        {
            using var source = Icon.FromHandle(handle);
            return (Icon)source.Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(nint handle);

    protected override void OnExit(ExitEventArgs e)
    {
        hook?.Dispose();
        tray?.Dispose();
        trayMenu?.Dispose();
        trayIcon?.Dispose();
        if (ownsInstance)
            instance?.ReleaseMutex();
        instance?.Dispose();
        base.OnExit(e);
    }
}
