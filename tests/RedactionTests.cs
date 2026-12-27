using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ICSharpCode.AvalonEdit;
using LocalLeaf;
using LocalLeaf.Core;

internal static class RedactionTests
{
    private static void Require(bool ok, string message)
    {
        if (!ok)
        {
            throw new Exception(message);
        }
    }

    public static async Task RunAsync(DeskSettings settings, string folder, ICompiler? compiler = null)
    {
        var dir = Directory.CreateDirectory(Path.Combine(folder, compiler == null ? "rules" : "real-copy")).FullName;
        var store = new RedactionStore(dir);
        var dialogs = new CopyDialogs(dir);
        var drafts = new LocalDraft(dir);
        var source = Path.Combine(dir, "source.tex");
        const string text = @"\documentclass[11pt]{article}
\usepackage[sfdefault]{roboto}
\begin{document}
Orchard Labs and Orchard. Orchard Labs.
% test@example.invalid
\end{document}";
        File.WriteAllText(source, text);
        var services = App.BuildServices(compiler ?? new Compiler(dir, settings), drafts, dialogs,
            settings with
            {
                RenderDelaySeconds = -1
            }, store);
        var window = App.CreateWindow(services, source);
        var model = window.ViewModel;
        var grid = (Grid)window.Content;
        Button Button(string id) => (Button)(window.FindName(id) ?? window.RedactionPane.FindName(id));
        void Layout(int width, int height)
        {
            grid.Measure(new Size(width, height));
            grid.Arrange(new Rect(0, 0, width, height));
            grid.UpdateLayout();
        }

        Layout(1180, 720);
        Point Position(FrameworkElement control) => control.TranslatePoint(new Point(), grid);
        var redact = Button("Redact");
        var save = Button("SaveTex");
        var origin = Position(redact);
        var saveOrigin = Position(save);
        await WpfUi.ClickAsync(redact);
        Layout(1180, 720);
        Require(model.RedactionViewModel.Redacting && model.RedactionViewModel.Rules.Count == 1, "Redaction panel did not open");
        Require(window.PanelHost.Content == model.RedactionViewModel && window.RedactionPane.DataContext == model.RedactionViewModel,
            "The active panel did not switch to the document's redaction model");
        var list = (ItemsControl)window.RedactionPane.FindName("RuleList");
        Require(Position(redact) == origin && Position(save) == saveOrigin && save.Visibility == Visibility.Visible
            && !save.IsEnabled && Equals(redact.Content, Messages.RedactActive), "Unstable redaction toolbar");
        var item = (ContentPresenter)list.ItemContainerGenerator.ContainerFromIndex(0);
        var box = (TextBox)item.ContentTemplate.FindName("FindTerm", item);
        box.SetCurrentValue(TextBox.TextProperty, "Orchard");
        model.RedactionViewModel.Rules[0].Replace = "Grove";
        await WpfUi.ClickAsync(Button("AddRule"));
        model.RedactionViewModel.Rules[1].Find = "Orchard Labs";
        model.RedactionViewModel.Rules[1].Replace = "Orchard";
        var third = model.RedactionViewModel.AddRule("test@example.invalid")!;
        Require(model.RedactionViewModel.Rules[0].Count == 1 && model.RedactionViewModel.Rules[1].Count == 2 && third.Count == 1, "Incorrect match count");
        third.Enabled = false;
        Require(model.RedactionViewModel.Matches.Count == 3, "Disabled rule applied");
        third.Enabled = true;
        third.Find = "Orchard";
        Require(!model.RedactionViewModel.CanExportCopy, "Duplicate accepted");
        third.Find = "test@example.invalid";
        await WpfUi.ClickAsync(Button("NextMatch"));
        Require(model.RedactionViewModel.ActiveMatch?.Rule == model.RedactionViewModel.Rules[1], "Match navigation failed");
        await WpfUi.ClickAsync(Button("PreviousMatch"));
        Require(model.RedactionViewModel.ActiveMatch?.Rule == third, "Reverse navigation failed");
        var editor = (TextEditor)window.FindName("Editor");
        editor.Text = text + " % Orchard";
        Require(model.RedactionViewModel.Matches.Count == 5, "Missing live update");
        editor.Text = text;
        Require(model.RedactionViewModel.Matches.Count == 4, "Stale highlights");
        await WpfUi.SelectAsync(window, Appearance.Dark);
        Layout(830, 450);
        Require(Button("ExportTexCopy").ActualWidth > 0 && list.ActualWidth > 0, "Narrow panel clipped");
        Layout(1180, 720);
        var add = Button("AddRule");
        var panel = (FrameworkElement)window.RedactionPane.FindName("RedactionPanel");
        var export = Button("ExportPdfCopy");
        var spacing = Position(add).Y - Position(list).Y - list.ActualHeight;
        Require(spacing is >= 4 and <= 12 && Position(add).X > Position(list).X + list.ActualWidth / 2,
            "Add rule must follow the rows on the right");
        Require(Position(panel).Y + panel.ActualHeight - Position(export).Y - export.ActualHeight >= 16,
            "Export actions too close to bottom");
        var bitmap = new RenderTargetBitmap(1180, 720, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(grid);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bitmap));
        Directory.CreateDirectory(".scratch/screenshots");
        using (var file = File.Create(".scratch/screenshots/redaction.png"))
        {
            png.Save(file);
        }

        await WpfUi.ClickAsync(Button("ExportTexCopy"));
        var copy = File.ReadAllText(Path.Combine(dir, "redacted.tex"));
        Require(copy.Contains("Orchard and Grove. Orchard.") && copy.Contains("% REDACTED"), "Cascading or missing replacement");
        dialogs.Override = source;
        await model.RedactionViewModel.ExportCopyAsync(false);
        Require(model.RedactionViewModel.CopyStatus == Messages.KeepOriginal, "Allowed overwrite");
        dialogs.Override = null;
        if (compiler != null)
        {
            await model.RedactionViewModel.ExportCopyAsync(true);
            Require(File.ReadAllBytes(Path.Combine(dir, "redacted.pdf")).AsSpan().StartsWith("%PDF-"u8), "PDF export failed");
        }

        await WpfUi.ClickAsync(Button("Redact"));
        Layout(1180, 720);
        Require(window.PanelHost.Content == model.PreviewViewModel && window.PreviewPane.DataContext == model.PreviewViewModel,
            "The preview model was not restored");
        Require(save.IsEnabled && Position(redact) == origin && Equals(redact.Content, Messages.Redact),
            "Toolbar did not reset on exit");
        Require(!model.RedactionViewModel.Redacting && !model.RedactionViewModel.HasMatches && store.Read().Length == 3, "Rule persistence failed");
        Require(model.PreviewViewModel.Preview == null && drafts.Read()?.Text == text && File.ReadAllText(source) == text
            && ((TextEditor)window.FindName("Editor")).Text == text, "Export changed original");
        window.Close();
        Console.WriteLine("PASS: redaction UI, literal overlap, navigation, persistence and isolated export");
    }

    private sealed class CopyDialogs(string folder) : IEditorDialogs
    {
        public string? Override;
        public string? Destination(string? source, bool pdf) => Override ?? Path.Combine(folder, pdf ? "redacted.pdf" : "redacted.tex");
        public bool ConfirmLoss(string error) => throw new InvalidOperationException();
        public ReplaceChoice ConfirmReplace() => throw new InvalidOperationException();
        public string? Open(string? draftFolder) => throw new InvalidOperationException();
        public void ShowLog(string log) => throw new InvalidOperationException();
    }
}
