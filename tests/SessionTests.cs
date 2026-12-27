using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using LocalLeaf;
using LocalLeaf.Core;
using Microsoft.Extensions.DependencyInjection;

internal static class SessionTests
{
    public static async Task RunAsync(DeskSettings settings, string folder)
    {
        var drafts = new LocalDraft(Path.Combine(folder, "prompt-free"));
        var dialogs = new TestDialogs();
        var compiler = new PendingCompiler();
        using var editorServices = App.BuildServices(compiler, drafts, dialogs, settings);
        using var editorScope = editorServices.CreateScope();
        var editor = editorScope.ServiceProvider.GetRequiredService<DocumentViewModel>();
        using var secondScope = editorServices.CreateScope();
        var second = secondScope.ServiceProvider.GetRequiredService<DocumentViewModel>();
        if (editor != editorScope.ServiceProvider.GetRequiredService<DocumentViewModel>()
            || editor.PreviewViewModel != editorScope.ServiceProvider.GetRequiredService<PreviewViewModel>()
            || editor.RedactionViewModel != editorScope.ServiceProvider.GetRequiredService<RedactionViewModel>()
            || editor.DraftViewModel != editorScope.ServiceProvider.GetRequiredService<DraftViewModel>()
            || editor.OperationsViewModel != editorScope.ServiceProvider.GetRequiredService<OperationsViewModel>()
            || editor.OperationsViewModel == second.OperationsViewModel
            || editor.DraftViewModel == second.DraftViewModel
            || editor.PreviewViewModel == second.PreviewViewModel
            || editor.RedactionViewModel == second.RedactionViewModel)
        {
            throw new Exception("Each document scope must own exactly one instance of each view model.");
        }

        editor.Edit(@"\incomplete{");
        editor.PreviewViewModel.Render.Execute();
        if (second.Text.Length != 0 || !second.OperationsViewModel.IsIdle || editor.OperationsViewModel.IsIdle)
        {
            throw new Exception("Document scopes shared text or render state.");
        }

        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        editor.OperationsViewModel.CloseReady += () => closed.TrySetResult();
        if (!editor.TryClose())
        {
            await closed.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }

        if (drafts.Read()?.Text != editor.Text || !compiler.Cancelled || dialogs.Count != 0)
        {
            throw new Exception("Closing during a build must save immediately and silently cancel it.");
        }

        // A file in place of the drafts directory simulates a write failure without changing permissions.
        var blocked = Path.Combine(folder, "blocked");
        File.WriteAllText(blocked, "");
        using var failedServices = App.BuildServices(compiler, new LocalDraft(blocked), dialogs, settings);
        using var failedScope = failedServices.CreateScope();
        var failed = failedScope.ServiceProvider.GetRequiredService<DocumentViewModel>();
        failed.Edit("do not lose this");
        if (failed.TryClose() || !failed.DraftViewModel.DraftFailed || dialogs.Count != 1)
        {
            throw new Exception("Declining to lose an unsaved draft must keep the editor open.");
        }

        File.Delete(blocked);
        if (!failed.TryClose() || new LocalDraft(blocked).Read()?.Text != failed.Text || dialogs.Count != 1)
        {
            throw new Exception("Retrying after the storage problem is resolved must save silently.");
        }

        Console.WriteLine("PASS: prompt-free close, cancellation, write failure and recovery");
    }

    public static async Task CheckWindowAsync(DeskSettings settings, string folder)
    {
        var drafts = Path.Combine(folder, "window");
        var dialogs = new TestDialogs();
        var compiler = new PendingCompiler();

        async Task<MainWindow> OpenAsync()
        {
            var services = App.BuildServices(compiler, new LocalDraft(drafts), dialogs, settings);
            var window = App.CreateWindow(services);
            await Dispatcher.Yield(DispatcherPriority.Background);
            return window;
        }

        var window = await OpenAsync();
        var editor = (TextEditor)window.FindName("Editor");
        var render = (Button)window.FindName("RenderButton");
        var selector = (ComboBox)window.FindName("RenderDelay");
        var packages = (Button)window.FindName("Packages");
        var setup = (Border)window.FindName("Setup");
        await WpfUi.ClickAsync(packages);
        if (setup.Visibility != Visibility.Visible)
        {
            throw new Exception("Packages did not open the settings panel.");
        }

        await WpfUi.ClickAsync(packages);
        if (setup.Visibility != Visibility.Collapsed)
        {
            throw new Exception("Packages did not close the settings panel.");
        }

        var options = selector.Items.Cast<RenderDelay>().Select(option => option.Seconds);
        if (!options.SequenceEqual([0, 1, 2, 3, 4, 5, RenderDelay.None]))
        {
            throw new Exception("Unexpected render delay choices.");
        }

        const int expected = 5;
        await WpfUi.SelectDelayAsync(selector, expected);

        const string text = @"\unfinished{Tiếng Việt";
        editor.TextArea.PerformTextInput(text);
        await WpfUi.ClickAsync(render);
        if (compiler.Input != text || !Equals(render.Content, Messages.Cancel))
        {
            throw new Exception("Render did not use the editor text or switch to Cancel.");
        }

        editor.CaretOffset = 5;
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        window.Closed += (_, _) => closed.TrySetResult();
        window.Close();
        await closed.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var restored = await OpenAsync();
        var recovered = (TextEditor)restored.FindName("Editor");
        if (recovered.Text != text || recovered.CaretOffset != 5 ||
            !Equals(((ComboBox)restored.FindName("RenderDelay")).SelectedValue, expected))
        {
            throw new Exception("Reopening the window lost text, caret or the delay.");
        }

        restored.Close();
        if (dialogs.Count != 0 || !compiler.Cancelled)
        {
            throw new Exception("Closing should cancel the active render without a prompt.");
        }

        Console.WriteLine("PASS: WPF buttons, delay selector, text input and prompt-free close and reopen");
    }

    private sealed class TestDialogs : IEditorDialogs
    {
        public int Count
        {
            get; private set;
        }

        public bool ConfirmLoss(string error)
        {
            Count++;
            return false;
        }

        public ReplaceChoice ConfirmReplace() => throw new Exception("Unexpected save prompt");
        public string? Destination(string? source, bool pdf) => throw new Exception("Unexpected save dialog");
        public string? Open(string? draftFolder) => throw new Exception("Unexpected open dialog");
        public void ShowLog(string log) => throw new Exception("Unexpected log dialog");
    }

    private sealed class PendingCompiler : ICompiler
    {
        public bool Ready => true;
        public string? Input
        {
            get; private set;
        }
        public bool Cancelled
        {
            get; private set;
        }

        public async Task<Preview> CompileAsync(string text, string? project, int page, CancellationToken token)
        {
            Input = text;
            using var registration = token.Register(() => Cancelled = true);
            await Task.Delay(Timeout.Infinite, token);
            throw new InvalidOperationException();
        }

        public Task<Preview> ChangePageAsync(Preview current, int page, CancellationToken token) =>
            throw new NotSupportedException();

        public Task<string> CheckAsync(string extras, IProgress<string> progress, CancellationToken token) =>
            throw new NotSupportedException();
    }
}
