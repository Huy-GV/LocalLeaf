using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using LocalLeaf.Core;

namespace LocalLeaf;

internal sealed class DesktopDialogs : IEditorDialogs
{
    public Window? Owner
    {
        get; set;
    }

    public string? Open(string? draftFolder)
    {
        var dialog = new OpenFileDialog { Filter = Messages.TexFilter };
        if (draftFolder != null)
        {
            Directory.CreateDirectory(draftFolder);
            dialog.Title = Messages.DraftTitle;
            dialog.InitialDirectory = draftFolder;
            dialog.Filter = Messages.DraftFilter;
            dialog.RestoreDirectory = true;
        }

        return dialog.ShowDialog(Owner) == true ? dialog.FileName : null;
    }

    public string? Destination(string? source, bool pdf)
    {
        var extension = pdf ? ".pdf" : ".tex";
        var dialog = new SaveFileDialog
        {
            Filter = pdf ? Messages.PdfFilter : Messages.TexFilter,
            DefaultExt = extension,
            AddExtension = true,
            OverwritePrompt = true,
            FileName = Path.ChangeExtension(Path.GetFileName(source ?? Messages.Untitled), extension),
            InitialDirectory = Path.GetDirectoryName(source) ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
        };
        return dialog.ShowDialog(Owner) == true ? dialog.FileName : null;
    }

    public ReplaceChoice ConfirmReplace() =>
        MessageBox.Show(Owner, Messages.ConfirmReplace, Messages.AppTitle, MessageBoxButton.YesNoCancel,
            MessageBoxImage.Question, MessageBoxResult.Cancel) switch
        {
            MessageBoxResult.Yes => ReplaceChoice.Save,
            MessageBoxResult.No => ReplaceChoice.Discard,
            _ => ReplaceChoice.Cancel
        };

    public bool ConfirmLoss(string error) =>
        MessageBox.Show(Owner, string.Format(Messages.ConfirmLoss, error), Messages.AppTitle,
            MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;

    public void ShowLog(string log)
    {
        var window = new Window
        {
            Owner = Owner,
#pragma warning disable WPF0001
            ThemeMode = Owner?.ThemeMode ?? ThemeMode.System,
#pragma warning restore WPF0001
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Title = Messages.LogTitle,
            Width = 740,
            Height = 480,
            Content = new TextBox
            {
                Text = log,
                IsReadOnly = true,
                TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Padding = new Thickness(12),
                FontFamily = new FontFamily("Consolas"),
                FontSize = 13
            }
        };
        window.ShowDialog();
    }
}
