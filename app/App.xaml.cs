using System.IO;
using System.Windows;
using LocalLeaf.Core;

namespace LocalLeaf;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args is ["--verify"])
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            try
            {
                Shutdown(await ReleaseCheck.RunAsync());
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                Shutdown(1);
            }

            return;
        }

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
        var userFolder = draftFolder == null
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LocalLeaf")
            : Path.Combine(draftFolder, "preferences");
        var viewModel = new EditorViewModel(new Compiler(home, settings), new LocalDraft(folder), dialogs, settings,
            new RedactionStore(userFolder));
        var window = new MainWindow(viewModel, settings, new ThemePreferences(userFolder));
        dialogs.Owner = window;
        viewModel.Initialize(startupFile);
        return window;
    }
}
