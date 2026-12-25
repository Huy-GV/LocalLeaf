using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using LocalLeaf.Core;
using Microsoft.Win32;

namespace LocalLeaf;

internal sealed class WindowTheme
{
    private readonly Window window;
    private readonly LatexEditor editor;
    private readonly ThemePreferences? preferences;
    private readonly Func<bool> systemIsDark;
    private ResourceDictionary? palette;
    private Appearance preference;
    private bool? dark;

    public WindowTheme(Window window, LatexEditor editor, ThemePreferences? preferences, Func<bool>? systemIsDark)
    {
        this.window = window;
        this.editor = editor;
        this.preferences = preferences;
        this.systemIsDark = systemIsDark ?? WindowsIsDark;
        preference = preferences?.Read() ?? Appearance.System;
        foreach (var value in Enum.GetValues<Appearance>())
        {
            var button = (RadioButton)window.FindName(value + "Theme");
            button.IsChecked = value == preference;
            button.Checked += (_, _) => Select(value);
        }

        window.SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(window).Handle;
            HwndSource.FromHwnd(handle).AddHook(WindowMessage);
        };
        Refresh();
    }

    private static bool WindowsIsDark() =>
        Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
            "AppsUseLightTheme", 1) is 0;

    private IntPtr WindowMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int SettingsChanged = 0x001A;
        const int ThemeChanged = 0x031A;
        if (preference == Appearance.System && message is SettingsChanged or ThemeChanged)
        {
            window.Dispatcher.InvokeAsync(Refresh);
        }

        return IntPtr.Zero;
    }

    private void Select(Appearance selected)
    {
        preference = selected;
        Refresh();
        try
        {
            preferences?.Save(selected);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(window, string.Format(Messages.ThemeError, ex.Message), Messages.AppTitle,
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    internal void Refresh()
    {
        var next = preference == Appearance.Dark || (preference == Appearance.System && systemIsDark());
        if (next == dark)
        {
            return;
        }

        dark = next;
        var name = next ? "Dark" : "Light";
        var resources = new ResourceDictionary
        {
            Source = new Uri($"/LocalLeaf;component/Themes/{name}.xaml", UriKind.Relative)
        };
        var dictionaries = window.Resources.MergedDictionaries;
        dictionaries.Add(resources);
        if (palette != null)
        {
            dictionaries.Remove(palette);
        }

        palette = resources;
        editor.ApplyPalette(resources);
        // WPF uses Fluent resources for the native frame, scrollbars and standard controls.
#pragma warning disable WPF0001
        window.ThemeMode = next ? ThemeMode.Dark : ThemeMode.Light;
#pragma warning restore WPF0001
    }
}
