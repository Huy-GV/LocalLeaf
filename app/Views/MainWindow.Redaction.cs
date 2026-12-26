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
        view.LineTransformers.Add(new MatchPainter(ViewModel, this));
        ViewModel.HighlightsChanged += match =>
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
        menu.Opened += (_, _) => add.IsEnabled = ViewModel.CanEdit && !string.IsNullOrWhiteSpace(Editor.SelectedText)
            && !Editor.SelectedText.Contains('\n');
        add.Click += (_, _) => FocusRule(ViewModel.AddRule(Editor.SelectedText));
        menu.Items.Add(add);
        Editor.ContextMenu = menu;
    }

    private void ToggleRedact(object sender, RoutedEventArgs e) => ViewModel.ToggleRedaction();

    private void FocusRule(RuleRow? row)
    {
        if (row == null)
        {
            return;
        }

        RuleList.UpdateLayout();
        if (RuleList.ItemContainerGenerator.ContainerFromItem(row) is ContentPresenter container)
        {
            container.ApplyTemplate();
            container.BringIntoView();
            if (container.ContentTemplate.FindName("FindTerm", container) is TextBox box)
            {
                box.Focus();
                box.SelectAll();
            }
        }
    }

    private void AddRuleClick(object sender, RoutedEventArgs e) => FocusRule(ViewModel.AddRule());
    private void DeleteRule(object sender, RoutedEventArgs e) => ViewModel.RemoveRule((RuleRow)((Button)sender).DataContext);
    private void GoToRule(object sender, RoutedEventArgs e) => ViewModel.NavigateMatch(1, (RuleRow)((Button)sender).DataContext);
    private void GoBack(object sender, RoutedEventArgs e) => ViewModel.NavigateMatch(-1);
    private void GoForward(object sender, RoutedEventArgs e) => ViewModel.NavigateMatch(1);
    private async void ExportCopy(object sender, RoutedEventArgs e) => await ViewModel.ExportCopyAsync(sender == ExportPdfCopy);

    private sealed class MatchPainter(EditorViewModel model, Window window) : DocumentColorizingTransformer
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
