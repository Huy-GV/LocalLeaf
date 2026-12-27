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
        view.LineTransformers.Add(new MatchPainter(ViewModel.RedactionViewModel, this));
        ViewModel.RedactionViewModel.HighlightsChanged += match =>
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
        menu.Opened += (_, _) => add.IsEnabled = ViewModel.RedactionViewModel.CanEdit && !string.IsNullOrWhiteSpace(Editor.SelectedText)
            && !Editor.SelectedText.Contains('\n');
        add.Click += (_, _) =>
        {
            var rule = ViewModel.RedactionViewModel.AddRule(Editor.SelectedText);
            PanelHost.UpdateLayout();
            RedactionPane.FocusRule(rule);
        };
        menu.Items.Add(add);
        Editor.ContextMenu = menu;
    }

    private void ToggleRedact(object sender, RoutedEventArgs e) => ViewModel.RedactionViewModel.ToggleRedaction();

    private void GoBack(object sender, RoutedEventArgs e) => ViewModel.RedactionViewModel.NavigateMatch(-1);
    private void GoForward(object sender, RoutedEventArgs e) => ViewModel.RedactionViewModel.NavigateMatch(1);

    private sealed class MatchPainter(RedactionViewModel redactionViewModel, Window window) : DocumentColorizingTransformer
    {
        protected override void ColorizeLine(DocumentLine line)
        {
            foreach (var hit in redactionViewModel.Matches)
            {
                if (hit.Offset >= line.EndOffset)
                {
                    break;
                }

                var start = Math.Max(line.Offset, hit.Offset);
                var end = Math.Min(line.EndOffset, hit.Offset + hit.Length);
                if (start < end)
                {
                    var active = hit == redactionViewModel.ActiveMatch;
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
