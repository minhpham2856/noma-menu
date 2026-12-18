using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32;
using RadialMenu.Native;

namespace RadialMenu.Models;

internal enum AppContextKind { Desktop, Explorer, Browser, Universal }
internal enum AppTheme { DarkSlate, NebulaBlue, EmeraldSlate, CrimsonCarbon, OceanBlue, Custom }
internal enum ActionType
{
    Shortcut, Folder, Launch, NativeMenu, Settings, Submenu, ShellCommand,
    Open, RunAs, CopyAsPath, OpenFileLocation
}

internal sealed record RadialMenuItem(
    string Id, string Label, string IconPath, ActionType ActionType, string? ActionPayload = null,
    IReadOnlyList<RadialMenuItem>? Children = null);

internal sealed record MenuTarget(
    Win32Interop.ScreenPoint Point, nint Window, string Process, string WindowClass, string HitClass);

internal sealed record RadialContextMenu(AppContextKind Kind, string Label, IReadOnlyList<RadialMenuItem> Items);

internal sealed record MenuColors(string Accent, string Background, string Border, string Text)
{
    internal static MenuColors For(AppTheme theme) => theme switch
    {
        AppTheme.NebulaBlue => new("#A78BFA", "#1E2B6B", "#4F62B0", "#F3F4F6"),
        AppTheme.EmeraldSlate => new("#45D5A2", "#1B332F", "#42675C", "#E8FFF5"),
        AppTheme.CrimsonCarbon => new("#F36A79", "#302329", "#68434E", "#FFF1F3"),
        AppTheme.OceanBlue => new("#56C7F2", "#1A3343", "#416378", "#EDF9FF"),
        _ => new("#D9822B", "#2B2E36", "#464C5A", "#F3F4F6")
    };

    internal static string? NormalizeHex(string? value)
    {
        string? hex = value?.Trim().TrimStart('#');
        return hex is { Length: 6 } && hex.All(Uri.IsHexDigit) ? "#" + hex.ToUpperInvariant() : null;
    }
}

internal sealed class AppSettings
{
    private const string RunKey = @"HKCU\Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunSubkey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppName = "RadialMenu";
    private static readonly string SettingsPath =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppName, "settings.json");
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public bool Enabled { get; set; } = true;
    public AppTheme Theme { get; set; } = AppTheme.DarkSlate;
    public bool StartWithWindows { get; set; }
    public string[] ExcludedProcesses { get; set; } = [];
    private string? accentColor, backgroundColor, borderColor, textColor;
    private double menuOpacity = 0.96;

    public string AccentColor { get => accentColor ?? MenuColors.For(Theme).Accent; set => accentColor = MenuColors.NormalizeHex(value); }
    public string BackgroundColor { get => backgroundColor ?? MenuColors.For(Theme).Background; set => backgroundColor = MenuColors.NormalizeHex(value); }
    public string BorderColor { get => borderColor ?? MenuColors.For(Theme).Border; set => borderColor = MenuColors.NormalizeHex(value); }
    public string TextColor { get => textColor ?? MenuColors.For(Theme).Text; set => textColor = MenuColors.NormalizeHex(value); }
    public double MenuOpacity { get => menuOpacity; set => menuOpacity = double.IsFinite(value) ? Math.Clamp(value, 0.70, 1) : 0.96; }

    internal MenuColors Colors
    {
        get => new(AccentColor, BackgroundColor, BorderColor, TextColor);
        set => (AccentColor, BackgroundColor, BorderColor, TextColor) = (value.Accent, value.Background, value.Border, value.Text);
    }

    internal static AppSettings Load()
    {
        AppSettings settings;
        try
        {
            settings = File.Exists(SettingsPath)
                ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath), JsonOptions) ?? new()
                : new();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            settings = new();
        }

        settings.ExcludedProcesses = ParseExcluded(settings.ExcludedProcesses ?? []);
        if (!Enum.IsDefined(settings.Theme))
            settings.Theme = AppTheme.DarkSlate;
        try
        {
            using var run = Registry.CurrentUser.OpenSubKey(RunSubkey);
            settings.StartWithWindows = string.Equals(run?.GetValue(AppName) as string, StartupCommand,
                StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException)
        {
        }
        return settings;
    }

    internal void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        string pending = SettingsPath + ".tmp";
        File.WriteAllText(pending, JsonSerializer.Serialize(this, JsonOptions));
        File.Move(pending, SettingsPath, true);
        using var run = Registry.CurrentUser.CreateSubKey(RunSubkey)
            ?? throw new IOException($"Could not open {RunKey}.");
        if (StartWithWindows)
            run.SetValue(AppName, StartupCommand);
        else
            run.DeleteValue(AppName, false);
    }

    internal bool Excludes(string process) =>
        ExcludedProcesses.Contains(process, StringComparer.OrdinalIgnoreCase);

    private static string StartupCommand => $"\"{Environment.ProcessPath}\"";

    internal static string[] ParseExcluded(IEnumerable<string> entries) =>
        entries.Select(entry => entry.Trim())
            .Where(entry => entry.Length != 0)
            .Select(entry => entry.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? entry[..^4] : entry)
            .Where(entry => entry.Length != 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
}
