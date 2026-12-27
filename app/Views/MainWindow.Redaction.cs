using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using LocalLeaf.Core;

namespace LocalLeaf;

public partial class MainWindow
{
    private void SetupRedaction()
    {
        var view = Editor.TextArea.TextView;
        view.LineTransformers.Add(new MatchPainter(ViewModel.Redaction, this));
        ViewModel.Redaction.HighlightsChanged += match =>
        {
            view.Redraw();
            if (match != null)
            {
                latex.Reveal(match);
            }
        };

        var menu = new ContextMenu();
        var copy = new MenuItem { Header = ApplicationCommands.Copy.Text };
        copy.Click += (_, _) => Editor.Copy();
        menu.Items.Add(copy);
        var add = new MenuItem { Header = Messages.SelectionRule };
        menu.Opened += (_, _) => copy.IsEnabled = Editor.SelectionLength > 0;
        menu.Opened += (_, _) => add.IsEnabled = ViewModel.Redaction.CanEdit && !string.IsNullOrWhiteSpace(Editor.SelectedText)
            && !Editor.SelectedText.Contains('\n');
        add.Click += (_, _) =>
        {
            var rule = ViewModel.Redaction.AddRule(Editor.SelectedText);
            PanelHost.UpdateLayout();
            RedactionPane.FocusRule(rule);
        };
        menu.Items.Add(add);
        Editor.ContextMenu = menu;
    }

    private void ToggleRedact(object sender, RoutedEventArgs e) => ViewModel.Redaction.ToggleRedaction();

    private void GoBack(object sender, RoutedEventArgs e) => ViewModel.Redaction.NavigateMatch(-1);
    private void GoForward(object sender, RoutedEventArgs e) => ViewModel.Redaction.NavigateMatch(1);

    private sealed class MatchPainter(RedactionViewModel model, Window window) : DocumentColorizingTransformer
    {
        protected override void ColorizeLine(DocumentLine line)
        {
            foreach (var hit in model.Matches)
            {
                if (hit.Offset >= line.EndOffset)
                {
                    break;
                }

                var start = Math.Max(line.Offset, hit.Offset);
                var end = Math.Min(line.EndOffset, hit.Offset + hit.Length);
                if (start < end)
                {
                    var active = hit == model.ActiveMatch;
                    ChangeLinePart(start, end, element =>
                    {
                        element.TextRunProperties.SetBackgroundBrush((Brush)window.FindResource(active ? "Accent" : "Warning"));
                        element.TextRunProperties.SetForegroundBrush((Brush)window.FindResource(active ? "OnAccent" : "WarningInk"));
                    });
                }
            }
        }
    }
}
