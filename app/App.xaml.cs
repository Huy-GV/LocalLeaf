using System.IO;
using System.Windows;
using LocalLeaf.Core;
using Microsoft.Extensions.DependencyInjection;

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
        var services = BuildServices(new Compiler(home, settings), new LocalDraft(folder), dialogs, settings,
            new RedactionStore(userFolder), new ThemePreferences(userFolder));
        return CreateWindow(services, startupFile);
    }

    // The window owns the provider and its current document scope.
    internal static ServiceProvider BuildServices(ICompiler compiler, ISessionStore drafts, IEditorDialogs dialogs,
        DeskSettings settings, IRedactionStore? rules = null, ThemePreferences? preferences = null,
        Func<bool>? systemIsDark = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton(settings);
        services.AddSingleton(compiler);
        services.AddSingleton(drafts);
        services.AddSingleton(dialogs);
        services.AddSingleton<IRedactionStore>(rules ?? new RedactionStore(drafts.Folder));
        services.AddSingleton<IDocumentFiles, DocumentFiles>();
        if (preferences != null)
        {
            services.AddSingleton(preferences);
        }

        if (systemIsDark != null)
        {
            services.AddSingleton(systemIsDark);
        }

        services.AddScoped<DocumentState>();
        services.AddScoped<DocumentViewModel>();
        services.AddScoped<DraftViewModel>();
        services.AddScoped<OperationsViewModel>();
        services.AddScoped<PreviewViewModel>();
        services.AddScoped<RedactionViewModel>();
        services.AddScoped<MainWindow>();

        return services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true
        });
    }

    internal static MainWindow CreateWindow(ServiceProvider services, string? startupFile = null)
    {
        var scope = services.CreateScope();
        try
        {
            var window = scope.ServiceProvider.GetRequiredService<MainWindow>();
            if (scope.ServiceProvider.GetRequiredService<IEditorDialogs>() is DesktopDialogs dialogs)
            {
                dialogs.Owner = window;
            }

            window.ViewModel.Initialize(startupFile);
            window.Closed += (_, _) => DisposeServices();
            return window;
        }
        catch
        {
            DisposeServices();
            throw;
        }

        void DisposeServices()
        {
            scope.Dispose();
            services.Dispose();
        }
    }
}
