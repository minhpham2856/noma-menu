using System;
using System.IO;
using System.Security;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using RadialMenu.Models;

namespace RadialMenu.UI;

public partial class SettingsWindow : Window
{
    private readonly (TextBox Input, Border Swatch)[] colorFields;
    private bool loadingPreset;

    internal event Action<AppSettings>? SettingsSaved;

    internal SettingsWindow(AppSettings settings)
    {
        InitializeComponent();
        if (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0)
        {
            Resources["Paper"] = Brushes.Black;
            Resources["Ink"] = Brushes.White;
        }
        colorFields = [(AccentBox, AccentSwatch), (BackgroundBox, BackgroundSwatch), (BorderBox, BorderSwatch), (TextBoxColor, TextSwatch)];
        EnabledBox.IsChecked = settings.Enabled;
        StartupBox.IsChecked = settings.StartWithWindows;
        ThemeBox.SelectedIndex = (int)settings.Theme;
        OpacitySlider.Value = settings.MenuOpacity;
        SetColors(settings.Colors);
        ThemeBox.SelectionChanged += OnPresetChanged;
        foreach (var (input, _) in colorFields)
            input.TextChanged += OnColorChanged;
        ExcludedBox.Text = string.Join(Environment.NewLine, settings.ExcludedProcesses);
    }

    private void OnPresetChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ThemeBox.SelectedIndex is >= 0 and < (int)AppTheme.Custom)
            SetColors(MenuColors.For((AppTheme)ThemeBox.SelectedIndex));
    }

    private void SetColors(MenuColors colors)
    {
        string[] values = [colors.Accent, colors.Background, colors.Border, colors.Text];
        loadingPreset = true;
        for (int i = 0; i < values.Length; i++)
        {
            colorFields[i].Input.Text = values[i];
            PaintSwatch(colorFields[i].Swatch, values[i]);
        }
        loadingPreset = false;
    }

    private void OnColorChanged(object sender, TextChangedEventArgs e)
    {
        if (loadingPreset)
            return;
        ThemeBox.SelectedIndex = (int)AppTheme.Custom;
        foreach (var (input, swatch) in colorFields)
            if (ReferenceEquals(sender, input))
                PaintSwatch(swatch, MenuColors.NormalizeHex(input.Text));
    }

    private static void PaintSwatch(Border swatch, string? hex) =>
        swatch.Background = hex == null ? Brushes.Transparent : new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));

    private void OnSave(object sender, RoutedEventArgs e)
    {
        foreach (var (input, _) in colorFields)
        {
            if (MenuColors.NormalizeHex(input.Text) != null)
                continue;
            MessageBox.Show(this, "Enter a six-digit hex color in each field, for example #D9822B.",
                "Invalid color", MessageBoxButton.OK, MessageBoxImage.Warning);
            input.Focus();
            return;
        }

        var settings = new AppSettings
        {
            Enabled = EnabledBox.IsChecked == true,
            StartWithWindows = StartupBox.IsChecked == true,
            Theme = (AppTheme)ThemeBox.SelectedIndex,
            Colors = new(AccentBox.Text, BackgroundBox.Text, BorderBox.Text, TextBoxColor.Text),
            MenuOpacity = OpacitySlider.Value,
            ExcludedProcesses = AppSettings.ParseExcluded(ExcludedBox.Text.Split(['\r', '\n', ','], StringSplitOptions.RemoveEmptyEntries))
        };
        try
        {
            settings.Save();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            MessageBox.Show(this, ex.Message, "Could not save settings", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        SettingsSaved?.Invoke(settings);
        Close();
    }

    private void OnCancel(object sender, RoutedEventArgs e) => Close();

    private void OnHeaderDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
            DragMove();
    }
}
