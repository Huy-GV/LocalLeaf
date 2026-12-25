using System.IO;
using System.Windows;
using TexDesk.Core;

namespace TexDesk;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try
        {
            var window = CreateWindow(AppContext.BaseDirectory, startupFile: e.Args.FirstOrDefault());
            window.Show();
        }
        catch (Exception ex)
        {
            MessageBox.Show(string.Format(Messages.FailedStart, ex.Message), Messages.AppTitle,
                MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    public static MainWindow CreateWindow(string home, string? draftFolder = null, string? startupFile = null)
    {
        var settings = DeskSettings.Load(AppContext.BaseDirectory);
        var folder = draftFolder ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TexDesk", "Drafts");
        var dialogs = new DesktopDialogs();
        var viewModel = new EditorViewModel(new Compiler(home, settings), new LocalDraft(folder), dialogs, settings);
        var window = new MainWindow(viewModel, settings);
        dialogs.Owner = window;
        viewModel.Initialize(startupFile);
        return window;
    }
}
