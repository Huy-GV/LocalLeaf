using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using LocalLeaf.Core;

namespace LocalLeaf;

public partial class MainWindow : Window
{
    private readonly LatexEditor latex;
    private readonly WindowTheme theme;
    private bool loading;
    private string? error;
    internal PreviewView PreviewPane => (PreviewView)Resources["PreviewPane"];
    internal RedactionView RedactionPane => (RedactionView)Resources["RedactionPane"];

    public DocumentViewModel ViewModel
    {
        get;
    }

    public MainWindow(DocumentViewModel viewModel, DeskSettings settings,
        ThemePreferences? preferences = null, Func<bool>? systemIsDark = null)
    {
        ViewModel = viewModel;
        InitializeComponent();
        PreviewPane.Initialize(viewModel.Rendering, settings);
        RedactionPane.DataContext = viewModel.Redaction;
        DataContext = viewModel;
        latex = new LatexEditor(Editor, settings);
        SetupRedaction();
        theme = new WindowTheme(this, latex, preferences, systemIsDark);
        MaxHeight = SystemParameters.VirtualScreenHeight;
        Width = Math.Min(settings.InitialWidth, SystemParameters.WorkArea.Width);
        Height = Math.Min(settings.InitialHeight, SystemParameters.WorkArea.Height);
        viewModel.DocumentLoaded += LoadEditor;
        viewModel.Rendering.PropertyChanged += RefreshError;
        viewModel.Operations.CloseReady += () => Dispatcher.InvokeAsync(Close);
        Editor.TextChanged += (_, _) =>
        {
            if (!loading)
            {
                viewModel.Edit(Editor.Text);
            }
        };
        Editor.TextArea.Caret.PositionChanged += (_, _) =>
        {
            if (!loading)
            {
                viewModel.Caret = Editor.CaretOffset;
            }
        };
        Loaded += (_, _) =>
        {
            Editor.Focus();
            Editor.TextArea.Caret.BringCaretToView();
        };
    }

    internal void RefreshSystemTheme() => theme.Refresh();

    private void LoadEditor()
    {
        loading = true;
        try
        {
            Editor.Text = ViewModel.Text;
            Editor.Document.UndoStack.ClearAll();
            Editor.CaretOffset = ViewModel.Caret;
            Editor.ScrollToHome();
            PreviewPane.ResetScroll();
        }
        finally
        {
            loading = false;
        }
    }

    private void RefreshError(object? sender, PropertyChangedEventArgs e)
    {
        if (error != ViewModel.Rendering.ErrorLog)
        {
            error = ViewModel.Rendering.ErrorLog;
            if (error == null)
            {
                latex.ClearError();
            }
            else
            {
                latex.ShowError(error);
            }
        }
    }

    private void WindowClosing(object? sender, CancelEventArgs e)
    {
        e.Cancel = !ViewModel.TryClose();
        if (ViewModel.Operations.IsClosing)
        {
            Editor.IsReadOnly = true;
        }
    }

    private void Shortcut(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && !ViewModel.Operations.IsIdle)
        {
            ViewModel.Rendering.Render.Execute();
            e.Handled = true;
            return;
        }

        if (ViewModel.Redaction.Redacting && e.Key == Key.Escape)
        {
            ViewModel.Redaction.ToggleRedaction();
            e.Handled = true;
            return;
        }

        if (ViewModel.Redaction.Redacting && e.Key == Key.S && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            _ = ViewModel.Redaction.ExportCopyAsync(!Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
            e.Handled = true;
            return;
        }

        if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            return;
        }

        if (e.Key is Key.Add or Key.OemPlus)
        {
            PreviewPane.ZoomIn(sender, e);
        }
        else if (e.Key is Key.Subtract or Key.OemMinus)
        {
            PreviewPane.ZoomOut(sender, e);
        }
        else if (e.Key == Key.D0)
        {
            PreviewPane.FitWidth(sender, e);
        }
        else if (e.Key == Key.Enter)
        {
            if (ViewModel.Operations.IsIdle)
            {
                ViewModel.Rendering.Render.Execute();
            }
        }
        else if (e.Key == Key.S)
        {
            if (ViewModel.Operations.IsIdle)
            {
                if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
                {
                    ViewModel.SaveSource.Execute();
                }
                else
                {
                    ViewModel.Export.Execute();
                }
            }
        }
        else if (e.Key == Key.O && ViewModel.Operations.IsIdle)
        {
            ViewModel.Open.Execute();
        }
        else
        {
            return;
        }

        e.Handled = true;
    }

    private void Dragging(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            return;
        }

        var canDrop = ViewModel.Operations.IsIdle && e.Data.GetData(DataFormats.FileDrop) is string[] { Length: 1 } paths
            && paths[0].EndsWith(".tex", StringComparison.OrdinalIgnoreCase);
        e.Effects = canDrop ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void Dropped(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            return;
        }

        if (ViewModel.Operations.IsIdle && e.Data.GetData(DataFormats.FileDrop) is string[] { Length: 1 } paths)
        {
            ViewModel.LoadFile(paths[0]);
        }

        e.Handled = true;
    }
}
