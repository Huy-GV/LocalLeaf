using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Folding;
using LocalLeaf;
using LocalLeaf.Core;

internal static class TestRunner
{
    [STAThread]
    static int Main(string[] args)
    {
        // The production App.OnStartup opens the real editor and restores the user session.
        // Host the controls in a plain WPF application with no production startup handler.
        var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        application.Activated += (_, _) => throw new InvalidOperationException("A test window was activated.");
        var context = new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher);
        SynchronizationContext.SetSynchronizationContext(context);
        var frame = new DispatcherFrame();
        Exception? error = null;
        async void Check()
        {
            try
            {
                await Dispatcher.Yield(DispatcherPriority.Background);
                Assert(application.Windows.Count == 0, "Test startup created a window.");
                await Run(args);
                Assert(!application.Windows.Cast<Window>().Any(window => window.IsVisible), "A test window is visible.");
            }
            catch (Exception ex)
            {
                error = ex;
            }
            finally
            {
                frame.Continue = false;
            }
        }

        Dispatcher.CurrentDispatcher.BeginInvoke(new Action(Check));
        Dispatcher.PushFrame(frame);
        application.Shutdown();
        if (error != null)
        {
            Console.WriteLine(error);
            if (error is BuildException b)
            {
                Console.WriteLine(b.Log);
            }

            return 1;
        }

        Console.WriteLine("PASS");
        return 0;
    }

    private static async Task Run(string[] args)
    {
        var home = Path.GetFullPath(args[0]);
        var sample = Path.GetFullPath(args[1]);
        var root = Directory.CreateDirectory(Path.Combine(".scratch", "tests")).FullName;
        var folder = Directory.CreateDirectory(Path.Combine(root, Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            var settings = DeskSettings.Load(AppContext.BaseDirectory);
            await SessionTests.RunAsync(settings, folder);
            if (args.Contains("--core-only"))
            {
                return;
            }

            await SessionTests.CheckWindowAsync(settings, folder);
            await ThemeTests.RunAsync(settings, folder);
            await RenderDelayTests.RunAsync(settings, folder);
            await RedactionTests.RunAsync(settings, folder, args.Contains("--ui-only") ? null : new Compiler(home, settings));
            if (args.Contains("--ui-only"))
            {
                return;
            }

            var compiler = new Compiler(home, settings);
            Assert(compiler.Ready, "Run package setup first");
            var draftFolder = Path.Combine(folder, "drafts");
            await CheckEditorAsync(home, sample, folder, draftFolder, settings);
            await CheckRecoveryAsync(home, folder);
            if (!args.Contains("--session-only"))
            {
                await CheckCompilerAsync(compiler, folder, File.ReadAllText(sample));
            }
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    private static async Task CheckEditorAsync(string home, string sample, string folder, string draftFolder, DeskSettings settings)
    {
        var draft = Path.Combine(draftFolder, "latest.json");
        string SessionText()
        {
            using var json = JsonDocument.Parse(File.ReadAllBytes(draft));
            return json.RootElement.GetProperty("Text").GetString()!;
        }

        var w = App.CreateWindow(home, draftFolder, sample);
        var ui = (Grid)w.Content;
        T Find<T>(string name) => (T)(w.FindName(name) ?? w.PreviewPane.FindName(name));
        Button Btn(string name) => Find<Button>(name);

        var editor = Find<TextEditor>("Editor");
        Assert(editor.SyntaxHighlighting?.Name == "LaTeX" && editor.ShowLineNumbers, "Missing LaTeX highlighting");
        Assert(!editor.Options.EnableHyperlinks && !editor.Options.EnableEmailHyperlinks, "Link actions enabled");
        var empty = new Compiler(folder, settings);
        try
        {
            await empty.CompileAsync("test", null, 1, default);
            throw new Exception("Unexpected network fallback");
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("local TeX bundle"))
        {
        }

        var status = Find<TextBlock>("Status");
        var img = Find<Image>("PageImage");
        void Layout(int width, int height)
        {
            ui.Measure(new Size(width, height));
            ui.Arrange(new Rect(0, 0, width, height));
            ui.UpdateLayout();
        }

        void Snap(string name, int width = 1180, int height = 760)
        {
            Layout(width, height);
            Assert(editor.ActualWidth > 0 && editor.ActualHeight > 0, $"Editor hidden at {width}x{height}");
            Assert(img.Source != null && img.ActualWidth > 0 && img.ActualHeight > 0, $"Preview hidden at {width}x{height}");
            var bmp = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(ui);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bmp));
            var screenshots = Directory.CreateDirectory(Path.Combine(".scratch", "screenshots"));
            using var stream = File.Create(Path.Combine(screenshots.FullName, name + ".png"));
            png.Save(stream);
        }

        async Task Wait(Func<bool> ready)
        {
            var start = DateTime.UtcNow;
            while (!ready())
            {
                if ((DateTime.UtcNow - start).TotalSeconds > 55)
                {
                    throw new Exception("Timeout: " + status.Text);
                }

                await Task.Delay(80);
            }

            await Task.Delay(100);
            Console.WriteLine(status.Text);
        }

        bool Busy() => Equals(Btn("RenderButton").Content, Messages.Cancel);
        Layout(1180, 760);
        await Dispatcher.Yield(DispatcherPriority.Background);
        await Wait(() => !Busy() && status.Text != Messages.Waiting);
        Assert(Btn("Export").IsEnabled && img.Source != null, "Preview failed: " + status.Text);
        await WpfUi.SelectAsync(w, Appearance.Light);
        Snap("preview");
        var originalPreview = w.ViewModel.PreviewViewModel.Preview;
        await WpfUi.ClickAsync(Btn("Redact"));
        w.ViewModel.RedactionViewModel.AddRule("Included text");
        Layout(1180, 760);
        Assert(w.ViewModel.RedactionViewModel.HasMatches, "Live document did not match");
        await WpfUi.ClickAsync(Btn("Redact"));
        Layout(1180, 760);
        Assert(ReferenceEquals(originalPreview, w.ViewModel.PreviewViewModel.Preview) && img.Source != null, "Preview was replaced");

        await WpfUi.SelectAsync(w, Appearance.Dark);
        Snap("dark");
        await WpfUi.SelectAsync(w, Appearance.System);
        Assert(editor.Text == File.ReadAllText(sample), "Theme switch modified the document");
        var zoom = img.Width;
        var tools = Find<StackPanel>("ZoomTools");
        await WpfUi.ClickAsync((Button)tools.Children[2]);
        Assert(img.Width > zoom, "Zoom in");
        Layout(1180, 760);
        var viewer = Find<ScrollViewer>("Viewer");
        viewer.ScrollToVerticalOffset(45);
        Layout(1180, 760);
        var offset = viewer.VerticalOffset;
        var width = img.Width;
        await WpfUi.ClickAsync(Btn("Redact"));
        Layout(1180, 760);
        Assert(!ui.IsAncestorOf(img) && ui.IsAncestorOf(w.RedactionPane), "Redaction did not replace the preview");
        await WpfUi.ClickAsync(Btn("Redact"));
        Layout(1180, 760);
        Assert(ui.IsAncestorOf(img) && img.Width == width && offset > 0 && viewer.VerticalOffset == offset,
            "Panel switch lost preview zoom or scroll position");
        await WpfUi.ClickAsync((Button)tools.Children[4]);
        Assert(img.Height < 680, "Fit page");
        Snap("fit");
        await WpfUi.ClickAsync(Btn("Packages"));
        Snap("narrow", 830, 485);
        Assert(Btn("SaveTex").ActualWidth > 0 && Btn("Export").ActualWidth > 0, "Toolbar clipped");
        await WpfUi.ClickAsync(Btn("Packages"));
        var good = editor.Text;
        var manager = editor.TextArea.GetService(typeof(FoldingManager)) as FoldingManager;
        Assert(manager != null && manager.AllFoldings.Any(), "Missing environment folding");
        var block = manager!.AllFoldings.First();
        block.IsFolded = true;
        Assert(editor.Text == good, "Folding changed LaTeX source");
        block.IsFolded = false;
        Console.WriteLine("PASS: embedded syntax, line numbers, folding, disabled links and no-bundle handling");
        var before = img.Source;
        var sampleBytes = File.ReadAllBytes(sample);
        editor.CaretOffset = editor.Text.Length;
        editor.TextArea.PerformTextInput("% change");
        Assert(!Btn("Export").IsEnabled, "Stale preview");
        Assert(editor.Undo() && editor.Text == good, "Editor undo did not restore the source");
        Assert(Btn("Export").IsEnabled, "Undo should restore current preview");
        await Task.Delay(Math.Max(settings.AutosaveDelayMs, settings.RenderDelaySeconds * 1000) + 400);
        Assert(!Busy() && ReferenceEquals(img.Source, before), "Unnecessary re-render on undo");
        Assert(SessionText() == good, "Undo did not preserve the current text");
        Console.WriteLine("PASS: undo skipped redundant rendering");
        editor.Text = good + "% first";
        await Task.Delay(settings.RenderDelaySeconds * 600);
        editor.Text = good + "% last";
        await Task.Delay(settings.RenderDelaySeconds * 600);
        Assert(!Busy() && ReferenceEquals(img.Source, before) && SessionText() == good, "Debounce did not restart");
        await Wait(() => SessionText() == editor.Text);
        await Wait(() => !Busy() && Btn("Export").IsEnabled);
        Assert(!ReferenceEquals(img.Source, before), "Missing automatic render");
        Console.WriteLine("PASS: latest edit rendered and autosaved");
        await WpfUi.SelectDelayAsync(Find<ComboBox>("RenderDelay"), RenderDelay.None);
        editor.Text = @"\documentclass[12pt]{article}\badcommand";
        Assert(!Btn("Export").IsEnabled, "Stale preview export enabled");
        await WpfUi.ClickAsync(Btn("RenderButton"));
        await Wait(() => !Busy());
        Assert(img.Source != null && !Btn("Export").IsEnabled && Find<Border>("Stale").Visibility == Visibility.Visible, "Failed build hid last preview");
        await Wait(() => SessionText() == editor.Text);
        Assert(Directory.GetFiles(draftFolder).Length == 1, "More than one rolling draft");
        Assert(File.ReadAllBytes(sample).SequenceEqual(sampleBytes), "Original source overwritten");
        var recovery = App.CreateWindow(home, draftFolder);
        await Dispatcher.Yield(DispatcherPriority.Background);
        Assert(((TextEditor)recovery.FindName("Editor")).Text == editor.Text, "Failed compilation not recovered");
        Assert(Equals(((ComboBox)recovery.FindName("RenderDelay")).SelectedValue, RenderDelay.None), "Manual setting lost");
        Assert(((TextBlock)recovery.FindName("FileLabel")).ToolTip?.ToString() == sample, "Project association lost");
        recovery.Close();
        Console.WriteLine("PASS: draft saved after failed manual render, original intact");
        var doc = good.Replace(@"\end{document}", @"\newpage Second page\end{document}");
        editor.Text = doc;
        await WpfUi.ClickAsync(Btn("RenderButton"));
        await Wait(() => !Busy());
        await WpfUi.ClickAsync(Btn("Next"));
        await Wait(() => !Busy());
        Assert(Find<TextBlock>("PageLabel").Text == "2 / 2", "Page count");
        editor.Text = good;
        w.Close();
        Assert(SessionText() == good, "Final edit not saved");
        var reopen = App.CreateWindow(home, draftFolder);
        Assert(((TextEditor)reopen.FindName("Editor")).Text == good, "Final edit not restored");
        reopen.Close();
    }

    private static async Task CheckRecoveryAsync(string home, string folder)
    {
        var pastedFolder = Path.Combine(folder, "pasted");
        var scratch = App.CreateWindow(home, pastedFolder);
        await Dispatcher.Yield(DispatcherPriority.Background);
        await WpfUi.SelectDelayAsync((ComboBox)scratch.FindName("RenderDelay"), RenderDelay.None);
        var pasted = (TextEditor)scratch.FindName("Editor");
        pasted.Text = "Pasted text · Tiếng Việt";
        var latest = pasted.Text + "\r\n" + @"\invalidcommand{unsaved";
        pasted.Text = latest;
        pasted.CaretOffset = 5;
        scratch.Close();
        var restored = App.CreateWindow(home, pastedFolder);
        var restoredEditor = (TextEditor)restored.FindName("Editor");
        Assert(restoredEditor.Text == latest && restoredEditor.CaretOffset == 5, "Immediate close lost text or caret");
        restoredEditor.Text = "";
        restored.Close();
        var cleared = App.CreateWindow(home, pastedFolder);
        Assert(((TextEditor)cleared.FindName("Editor")).Text == "", "Cleared session resurrected old text");
        cleared.Close();
        Assert(Directory.GetFiles(pastedFolder).Length == 1, "Multiple sessions retained");
        Console.WriteLine("PASS: untitled Unicode, immediate close, caret and intentional clear");
        var tempSource = Path.Combine(folder, "moving.tex");
        File.WriteAllText(tempSource, "opening a file explicitly wins");
        var opened = App.CreateWindow(home, Path.Combine(folder, "explicit"), tempSource);
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        opened.Closed += (_, _) => closed.TrySetResult();
        var active = (TextEditor)opened.FindName("Editor");
        Assert(active.Text == File.ReadAllText(tempSource), "Explicit launch did not override session");
        await Dispatcher.Yield(DispatcherPriority.Background);
        await WpfUi.SelectDelayAsync((ComboBox)opened.FindName("RenderDelay"), RenderDelay.None);
        active.Text = latest;
        opened.Close();
        await closed.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert(opened.ViewModel.OperationsViewModel.IsIdle, "Process still running after close");
        Assert(File.ReadAllText(tempSource) == "opening a file explicitly wins", "Source overwritten");
        File.Delete(tempSource);
        var missing = App.CreateWindow(home, Path.Combine(folder, "explicit"));
        Assert(((TextEditor)missing.FindName("Editor")).Text == latest, "Deleted file prevented recovery");
        missing.Close();
        Console.WriteLine("PASS: command-line file, close during render, deleted source, single snapshot");
        var oldFolder = Directory.CreateDirectory(Path.Combine(folder, "legacy")).FullName;
        var legacy = Path.Combine(oldFolder, "Untitled - 2026-12-01 10-00-00 - abcde123.tex");
        File.WriteAllText(legacy, "previous draft");
        var migrated = App.CreateWindow(home, oldFolder);
        Assert(((TextEditor)migrated.FindName("Editor")).Text == "previous draft", "Upgrade did not find the old draft");
        migrated.Close();
        Assert(File.ReadAllText(legacy) == "previous draft", "Legacy draft changed");
        Console.WriteLine("PASS: previous draft recovered without modifying the original");
    }

    private static async Task CheckCompilerAsync(ICompiler compiler, string folder, string good)
    {
        await compiler.CheckAsync("", new Progress<string>(Console.WriteLine), default);
        try
        {
            await compiler.CompileAsync(Compiler.Sample("localleaf-missing-test"), null, 1, default);
            throw new Exception("Missing package test did not fail");
        }
        catch (BuildException ex) when (ex.Log.Contains("localleaf-missing-test.sty") && !ex.Log.Contains("downloading", StringComparison.OrdinalIgnoreCase))
        {
            Console.WriteLine("PASS: missing dependency fails locally");
        }

        File.WriteAllText(Path.Combine(folder, "part.tex"), "Local PDF");
        var input = good.Replace("Included text", @"\input{part.tex}");
        var preview = await compiler.CompileAsync(input, folder, 1, default);
        Assert(Directory.GetFiles(folder).Length == 1, "Temporary output in project directory");
        var output = Path.Combine(folder, "résumé copy.pdf");
        AtomicFile.Save(output, preview.Pdf, ".pdf");
        Assert(File.ReadAllBytes(output).SequenceEqual(preview.Pdf), "Wrong saved bytes");
        using (var locked = File.Open(output, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            try
            {
                AtomicFile.Save(output, [0], ".pdf");
                throw new Exception("Locked file replaced");
            }
            catch (IOException)
            {
            }
        }

        Assert(File.ReadAllBytes(output).SequenceEqual(preview.Pdf), "Old PDF changed");
        try
        {
            await compiler.CompileAsync(good, null, 1, new CancellationToken(true));
            throw new Exception("Cancel failed");
        }
        catch (OperationCanceledException)
        {
        }

        foreach (var size in new[] { 10, 11, 12 })
        {
            var test = Compiler.Sample("", size);
            Assert(test.Contains(size + "pt"), "Size missing");
            await compiler.CompileAsync(test, null, 1, default);
            Console.WriteLine(size + "pt available");
        }
    }

    private static void Assert(bool ok, string details)
    {
        if (!ok)
        {
            throw new Exception(details);
        }
    }
}
