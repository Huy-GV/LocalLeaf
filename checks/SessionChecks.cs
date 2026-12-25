using System.IO;
using TexDesk.Core;

internal static class SessionChecks
{
    public static async Task RunAsync(DeskSettings settings, string folder)
    {
        var drafts = new LocalDraft(Path.Combine(folder, "prompt-free"));
        var dialogs = new TestDialogs();
        var compiler = new PendingCompiler();
        var editor = new EditorViewModel(compiler, drafts, dialogs, settings);
        editor.Edit(@"\incomplete{");
        editor.Render.Execute();
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        editor.CloseReady += () => closed.TrySetResult();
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
        var failed = new EditorViewModel(compiler, new LocalDraft(blocked), dialogs, settings);
        failed.Edit("do not lose this");
        if (failed.TryClose() || !failed.DraftFailed || dialogs.Count != 1)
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
        public bool Cancelled
        {
            get; private set;
        }

        public async Task<Preview> CompileAsync(string text, string? project, int page, CancellationToken token)
        {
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
