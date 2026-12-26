using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using System.Xml;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Folding;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Highlighting.Xshd;
using ICSharpCode.AvalonEdit.Rendering;
using LocalLeaf.Core;

namespace LocalLeaf;

// All highlighting rules are compiled into the app. Documents cannot specify other rules.
internal sealed class LatexEditor
{
    private readonly TextEditor editor;
    private readonly FoldingManager folds;
    private readonly ErrorLine errors = new();
    private readonly DispatcherTimer update = new();

    public LatexEditor(TextEditor editor, DeskSettings settings)
    {
        this.editor = editor;
        update.Interval = TimeSpan.FromMilliseconds(settings.FoldingDelayMs);
        editor.FontSize = settings.EditorFontSize;
        editor.Options.EnableHyperlinks = false;
        editor.Options.EnableEmailHyperlinks = false;
        editor.Options.HighlightCurrentLine = true;
        editor.Options.IndentationSize = settings.IndentationSize;
        editor.Options.ConvertTabsToSpaces = true;
        using var xml = XmlReader.Create(typeof(LatexEditor).Assembly.GetManifestResourceStream("LaTeX.xshd")!,
            new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        editor.SyntaxHighlighting = HighlightingLoader.Load(xml, null);
        editor.TextArea.TextView.LineTransformers.Add(errors);
        folds = FoldingManager.Install(editor.TextArea);
        update.Tick += (_, _) =>
        {
            update.Stop();
            folds.UpdateFoldings(Regions(editor.Document), -1);
        };
        editor.TextChanged += (_, _) =>
        {
            update.Stop();
            update.Start();
        };
    }

    public void ApplyPalette(ResourceDictionary palette)
    {
        SolidColorBrush Brush(string key) => (SolidColorBrush)palette[key];
        foreach (var color in editor.SyntaxHighlighting.NamedHighlightingColors)
        {
            color.Foreground = new SimpleHighlightingBrush(Brush(color.Name).Color);
        }

        var area = editor.TextArea;
        area.Caret.CaretBrush = Brush("Ink");
        area.SelectionBrush = Brush("Selection");
        area.SelectionBorder = null;
        area.TextView.CurrentLineBackground = Brush("CurrentLine");
        area.TextView.CurrentLineBorder = new Pen(Brushes.Transparent, 0);
        FoldingMargin.SetFoldingMarkerBrush(editor, Brush("Muted"));
        FoldingMargin.SetFoldingMarkerBackgroundBrush(editor, Brush("Panel"));
        errors.Background = Brush("ErrorLine");
        area.TextView.Redraw();
    }

    public void Reveal(TextMatch match)
    {
        foreach (var fold in folds.GetFoldingsContaining(match.Offset))
        {
            fold.IsFolded = false;
        }

        var location = editor.Document.GetLocation(match.Offset);
        editor.ScrollTo(location.Line, location.Column);
    }

    public void ClearError()
    {
        if (errors.Number == 0)
        {
            return;
        }

        errors.Number = 0;
        editor.TextArea.TextView.Redraw();
    }

    public void ShowError(string log)
    {
        ClearError();
        var match = Regex.Match(log, @"(?m)^error: (?:texput\.tex|<stdin>):(\d+):");
        if (!int.TryParse(match.Groups[1].Value, out var number) || number < 1 || number > editor.LineCount)
        {
            return;
        }

        errors.Number = number;
        editor.TextArea.TextView.Redraw();
    }

    private sealed class ErrorLine : DocumentColorizingTransformer
    {
        internal int Number;
        internal Brush Background = Brushes.Transparent;
        protected override void ColorizeLine(DocumentLine line)
        {
            if (Number == line.LineNumber && line.Length > 0)
            {
                ChangeLinePart(line.Offset, line.EndOffset, e => e.TextRunProperties.SetBackgroundBrush(Background));
            }
        }
    }

    // Skip escaped %, double backslashes and comments when locating nested environments.
    private static readonly Regex Token = new(@"\\(?:begin|end)\{([a-zA-Z*@0-9_-]+)\}|\\.|%",
        RegexOptions.NonBacktracking | RegexOptions.CultureInvariant);
    private static List<NewFolding> Regions(TextDocument document)
    {
        var stack = new Stack<(string name, int offset, int line)>();
        var items = new List<NewFolding>();
        foreach (var line in document.Lines)
        {
            foreach (Match m in Token.Matches(document.GetText(line)))
            {
                if (m.Value == "%")
                {
                    break;
                }

                if (!m.Groups[1].Success)
                {
                    continue;
                }

                var name = m.Groups[1].Value;
                if (stack.TryPeek(out var parent) && parent.name is "verbatim" or "verbatim*" && m.Value != @"\end{" + parent.name + "}")
                {
                    continue;
                }

                if (m.Value.StartsWith(@"\begin", StringComparison.Ordinal))
                {
                    stack.Push((name, line.Offset + m.Index + m.Length, line.LineNumber));
                }
                else if (stack.TryPeek(out var start) && start.name == name)
                {
                    stack.Pop();
                    if (start.line != line.LineNumber)
                    {
                        items.Add(new NewFolding(start.offset, line.Offset + m.Index) { Name = " … " });
                    }
                }
            }
        }

        items.Sort((a, b) => a.StartOffset.CompareTo(b.StartOffset));
        return items;
    }
}
