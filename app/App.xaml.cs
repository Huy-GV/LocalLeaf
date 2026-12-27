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
        var viewModel = CreateDocument(new Compiler(home, settings), new LocalDraft(folder), dialogs, settings,
            new RedactionStore(userFolder));
        var window = new MainWindow(viewModel, settings, new ThemePreferences(userFolder));
        dialogs.Owner = window;
        viewModel.Initialize(startupFile);
        return window;
    }

    internal static DocumentViewModel CreateDocument(ICompiler compiler, ISessionStore drafts, IEditorDialogs dialogs,
        DeskSettings settings, IRedactionStore? rules = null, IDocumentFiles? files = null)
    {
        files ??= new DocumentFiles();
        rules ??= new RedactionStore(drafts.Folder);
        var document = new DocumentState(settings);
        var operations = new DocumentOperations();
        var preview = new PreviewViewModel(document, operations, compiler, dialogs);
        var redaction = new RedactionViewModel(document, operations, compiler, dialogs, files, rules);
        return new DocumentViewModel(document, operations, dialogs, files, new DraftViewModel(drafts, settings),
            preview, redaction);
    }
}
