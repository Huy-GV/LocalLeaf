using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using LocalLeaf.Core;

namespace LocalLeaf;

public partial class MainWindow : Window
{
    private readonly DeskSettings settings;
    private readonly LatexEditor latex;
    private readonly WindowTheme theme;
    private bool loading;
    private Preview? preview;
    private string? error;
    private double zoom = 1;
    private enum Sizing
    {
        Width,
        Page,
        Manual
    }

    private Sizing sizing = Sizing.Width;

    public EditorViewModel ViewModel
    {
        get;
    }

    public MainWindow(EditorViewModel viewModel, DeskSettings settings,
        ThemePreferences? preferences = null, Func<bool>? systemIsDark = null)
    {
        this.settings = settings;
        ViewModel = viewModel;
        InitializeComponent();
        DataContext = viewModel;
        latex = new LatexEditor(Editor, settings);
        SetupRedaction();
        theme = new WindowTheme(this, latex, preferences, systemIsDark);
        MaxHeight = SystemParameters.VirtualScreenHeight;
        Width = Math.Min(settings.InitialWidth, SystemParameters.WorkArea.Width);
        Height = Math.Min(settings.InitialHeight, SystemParameters.WorkArea.Height);
        viewModel.DocumentLoaded += LoadEditor;
        viewModel.PropertyChanged += RefreshPreview;
        viewModel.CloseReady += () => Dispatcher.InvokeAsync(Close);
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
            Viewer.ScrollToTop();
            Viewer.ScrollToLeftEnd();
        }
        finally
        {
            loading = false;
        }
    }

    private void RefreshPreview(object? sender, PropertyChangedEventArgs e)
    {
        if (error != ViewModel.ErrorLog)
        {
            error = ViewModel.ErrorLog;
            if (error == null)
            {
                latex.ClearError();
            }
            else
            {
                latex.ShowError(error);
            }
        }

        if (ReferenceEquals(preview, ViewModel.Preview))
        {
            return;
        }

        var previousPage = preview?.Page;
        preview = ViewModel.Preview;
        if (preview == null)
        {
            PageImage.Source = null;
            return;
        }

        using var stream = new MemoryStream(preview.Png);
        var image = BitmapFrame.Create(stream, BitmapCreateOptions.IgnoreImageCache, BitmapCacheOption.OnLoad);
        image.Freeze();
        PageImage.Source = image;
        if (previousPage != preview.Page)
        {
            Viewer.ScrollToTop();
        }

        Scale();
    }

    private void WindowClosing(object? sender, CancelEventArgs e)
    {
        e.Cancel = !ViewModel.TryClose();
        if (ViewModel.IsClosing)
        {
            Editor.IsReadOnly = true;
        }
    }

    private void Scale()
    {
        if (preview == null || Viewer.ActualWidth <= 40 || Viewer.ActualHeight <= 40)
        {
            return;
        }

        var image = (BitmapSource)PageImage.Source;
        var aspect = (double)image.PixelHeight / image.PixelWidth;
        var fit = Math.Max(1, Viewer.ActualWidth - 36);
        if (sizing == Sizing.Width)
        {
            if (fit * aspect > Viewer.ActualHeight - 36)
            {
                fit -= SystemParameters.VerticalScrollBarWidth;
            }

            zoom = fit / preview.Width;
        }

        if (sizing == Sizing.Page)
        {
            zoom = Math.Min(fit, (Viewer.ActualHeight - 36) / aspect) / preview.Width;
        }

        PageImage.Width = preview.Width * zoom;
        PageImage.Height = PageImage.Width * aspect;
        Percent.Text = $"{zoom:P0}".Replace(" ", "");
    }

    private void Adjust(double factor)
    {
        if (preview == null)
        {
            return;
        }

        var old = zoom;
        var x = Viewer.HorizontalOffset + Viewer.ViewportWidth / 2;
        var y = Viewer.VerticalOffset + Viewer.ViewportHeight / 2;
        sizing = Sizing.Manual;
        zoom = Math.Clamp(zoom * factor, settings.MinZoom, settings.MaxZoom);
        Scale();
        Viewer.ScrollToHorizontalOffset(x * zoom / old - Viewer.ViewportWidth / 2);
        Viewer.ScrollToVerticalOffset(y * zoom / old - Viewer.ViewportHeight / 2);
    }

    private void SizePreview(object s, SizeChangedEventArgs e) => Scale();
    private void ZoomOut(object? s, RoutedEventArgs e) => Adjust(1 / settings.ZoomStep);
    private void ZoomIn(object? s, RoutedEventArgs e) => Adjust(settings.ZoomStep);
    private void FitWidth(object? s, RoutedEventArgs e)
    {
        sizing = Sizing.Width;
        Scale();
    }

    private void FitPage(object? s, RoutedEventArgs e)
    {
        sizing = Sizing.Page;
        Scale();
    }

    private void Wheel(object s, MouseWheelEventArgs e)
    {
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            Adjust(e.Delta > 0 ? settings.ZoomStep : 1 / settings.ZoomStep);
            e.Handled = true;
        }
    }

    private void Shortcut(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && !ViewModel.IsIdle)
        {
            ViewModel.Render.Execute();
            e.Handled = true;
            return;
        }

        if (ViewModel.Redacting && e.Key == Key.Escape)
        {
            ViewModel.ToggleRedaction();
            e.Handled = true;
            return;
        }

        if (ViewModel.Redacting && e.Key == Key.S && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            _ = ViewModel.ExportCopyAsync(!Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
            e.Handled = true;
            return;
        }

        if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            return;
        }

        if (e.Key is Key.Add or Key.OemPlus)
        {
            Adjust(settings.ZoomStep);
        }
        else if (e.Key is Key.Subtract or Key.OemMinus)
        {
            Adjust(1 / settings.ZoomStep);
        }
        else if (e.Key == Key.D0)
        {
            FitWidth(sender, e);
        }
        else if (e.Key == Key.Enter)
        {
            if (ViewModel.IsIdle)
            {
                ViewModel.Render.Execute();
            }
        }
        else if (e.Key == Key.S)
        {
            if (ViewModel.IsIdle)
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
        else if (e.Key == Key.O && ViewModel.IsIdle)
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

        var canDrop = ViewModel.IsIdle && e.Data.GetData(DataFormats.FileDrop) is string[] { Length: 1 } paths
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

        if (ViewModel.IsIdle && e.Data.GetData(DataFormats.FileDrop) is string[] { Length: 1 } paths)
        {
            ViewModel.LoadFile(paths[0]);
        }

        e.Handled = true;
    }
}
