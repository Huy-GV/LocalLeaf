using System.IO;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using LocalLeaf;
using LocalLeaf.Core;

internal static class ThemeTests
{
    public static async Task RunAsync(DeskSettings settings, string folder)
    {
        var dark = false;
        var store = Path.Combine(folder, "appearance");
        MainWindow Open()
        {
            var services = App.BuildServices(new Compiler(folder, settings), new LocalDraft(store),
                new DesktopDialogs(), settings, preferences: new ThemePreferences(store), systemIsDark: () => dark);
            return App.CreateWindow(services);
        }

        static void Verify(MainWindow window, Appearance selected, bool expectedDark)
        {
            var editor = (TextEditor)window.FindName("Editor");
            var background = ((SolidColorBrush)editor.Background).Color;
            var foreground = ((SolidColorBrush)editor.Foreground).Color;
            if (((RadioButton)window.FindName(selected + "Theme")).IsChecked != true ||
                (background.R < 128) != expectedDark || (foreground.R >= 128) != expectedDark)
            {
                throw new Exception($"Wrong appearance for {selected}, dark = {expectedDark}");
            }
        }

        var window = Open();
        new WindowInteropHelper(window).EnsureHandle();
        await Dispatcher.Yield(DispatcherPriority.Background);
        Verify(window, Appearance.System, false);
        dark = true;
        window.RefreshSystemTheme();
        Verify(window, Appearance.System, true);
        await WpfUi.SelectAsync(window, Appearance.Light);
        window.RefreshSystemTheme();
        Verify(window, Appearance.Light, false);
        window.Close();

        var restored = Open();
        Verify(restored, Appearance.Light, false);
        dark = false;
        await WpfUi.SelectAsync(restored, Appearance.Dark);
        restored.RefreshSystemTheme();
        Verify(restored, Appearance.Dark, true);
        restored.Close();

        var reopened = Open();
        Verify(reopened, Appearance.Dark, true);
        await WpfUi.SelectAsync(reopened, Appearance.System);
        Verify(reopened, Appearance.System, false);
        reopened.Close();
        if (new ThemePreferences(store).Read() != Appearance.System)
        {
            throw new Exception("System preference did not persist.");
        }

        Console.WriteLine("PASS: light and dark overrides persist, system appearance follows device changes");
    }
}
