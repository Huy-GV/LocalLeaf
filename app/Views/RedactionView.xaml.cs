using System.Windows;
using System.Windows.Controls;
using LocalLeaf.Core;

namespace LocalLeaf;

public partial class RedactionView : UserControl
{
    private RedactionViewModel ViewModel => (RedactionViewModel)DataContext;

    public RedactionView()
    {
        InitializeComponent();
    }

    private void ToggleRedact(object sender, RoutedEventArgs e) => ViewModel.ToggleRedaction();

    internal void FocusRule(RuleRow? row)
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
    private async void ExportCopy(object sender, RoutedEventArgs e) => await ViewModel.ExportCopyAsync(sender == ExportPdfCopy);
}
