using System.IO;
using System.Windows.Threading;
using LocalLeaf;
using LocalLeaf.Core;
using Microsoft.Extensions.DependencyInjection;

internal static class RenderDelayTests
{
    public static async Task RunAsync(DeskSettings settings, string folder)
    {
        var drafts = new LocalDraft(Path.Combine(folder, "delay"));
        var compiler = new RecordingCompiler();
        using var modelServices = App.BuildServices(compiler, drafts, new DesktopDialogs(), settings with
        {
            AutosaveDelayMs = 100
        });
        using var modelScope = modelServices.CreateScope();
        var model = modelScope.ServiceProvider.GetRequiredService<DocumentViewModel>();

        model.RenderDelaySeconds = 1;
        model.Edit("first");
        await Task.Delay(600);
        model.Edit("second");
        await Task.Delay(600);
        Require(compiler.Calls.Count == 0, "Rendering did not wait for the last edit.");
        Require(drafts.Read()?.Text == "second", "Autosave waited for the renderer.");

        await compiler.FirstCall.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Require(compiler.Calls.SequenceEqual(["second"]), "Timed render used the wrong text.");
        model.RenderDelaySeconds = 5;
        model.Edit("immediate");
        model.RenderDelaySeconds = 0;
        await Dispatcher.Yield(DispatcherPriority.Background);
        Require(compiler.Calls.SequenceEqual(["second", "immediate"]), "Immediate did not replace the pending delay.");

        model.RenderDelaySeconds = 1;
        model.Edit("manual");
        model.RenderDelaySeconds = RenderDelay.None;
        model.Edit("manual only");
        await Task.Delay(1100);
        Require(compiler.Calls.Count == 2 && drafts.Read()?.Text == "manual only", "None must only disable rendering.");
        model.PreviewViewModel.Render.Execute();
        Require(compiler.Calls.Last() == "manual only", "Manual render did not run.");
        model.TryClose();

        var source = Path.Combine(drafts.Folder, "explicit.tex");
        File.WriteAllText(source, "test");
        using var reopenedServices = App.BuildServices(compiler, new LocalDraft(drafts.Folder), new DesktopDialogs(), settings);
        using var reopenedScope = reopenedServices.CreateScope();
        var reopened = reopenedScope.ServiceProvider.GetRequiredService<DocumentViewModel>();
        reopened.Initialize(source);
        Require(reopened.RenderDelaySeconds == RenderDelay.None && compiler.Calls.Count == 3,
            "Opening a file bypassed manual mode.");
        reopened.TryClose();

        foreach (var automatic in new[] { true, false })
        {
            var legacy = new
            {
                Text = "legacy",
                AutoRender = automatic,
                Modified = true,
                Caret = 2
            };
            File.WriteAllBytes(drafts.FileName, System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(legacy));
            using var restoredServices = App.BuildServices(compiler, new LocalDraft(drafts.Folder), new DesktopDialogs(), settings);
            using var restoredScope = restoredServices.CreateScope();
            var restored = restoredScope.ServiceProvider.GetRequiredService<DocumentViewModel>();
            restored.Initialize(null);
            Require(restored.Text == "legacy" && restored.RenderDelaySeconds == (automatic ? settings.RenderDelaySeconds : RenderDelay.None),
                "Old toggle preference was not restored.");
            restored.TryClose();
        }

        Console.WriteLine("PASS: timed, immediate and manual rendering, independent autosave and old session preferences");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new Exception(message);
        }
    }

    private sealed class RecordingCompiler : ICompiler
    {
        public bool Ready => true;
        public List<string> Calls { get; } = [];
        public TaskCompletionSource FirstCall { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<Preview> CompileAsync(string text, string? project, int page, CancellationToken token)
        {
            Calls.Add(text);
            FirstCall.TrySetResult();
            return Task.FromResult(new Preview([], "", 1, 1, [], 100));
        }

        public Task<Preview> ChangePageAsync(Preview current, int page, CancellationToken token) =>
            throw new NotSupportedException();

        public Task<string> CheckAsync(string extras, IProgress<string> progress, CancellationToken token) =>
            throw new NotSupportedException();
    }
}
