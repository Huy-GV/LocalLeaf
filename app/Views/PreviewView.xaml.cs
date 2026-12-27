using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using LocalLeaf.Core;

namespace LocalLeaf;

public partial class PreviewView : UserControl
{
    private DeskSettings settings = null!;
    private Preview? preview;
    private double zoom = 1;
    private enum Sizing
    {
        Width,
        Page,
        Manual
    }

    private Sizing sizing = Sizing.Width;

    public PreviewView()
    {
        InitializeComponent();
    }

    internal void Initialize(PreviewViewModel previewViewModel, DeskSettings settings)
    {
        this.settings = settings;
        DataContext = previewViewModel;
        previewViewModel.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(previewViewModel.Preview))
            {
                Refresh(previewViewModel.Preview);
            }
        };
        Refresh(previewViewModel.Preview);
    }

    internal void ResetScroll()
    {
        Viewer.ScrollToTop();
        Viewer.ScrollToLeftEnd();
    }

    private void Refresh(Preview? next)
    {
        if (ReferenceEquals(preview, next))
        {
            return;
        }

        var previousPage = preview?.Page;
        preview = next;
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
    internal void ZoomOut(object? s, RoutedEventArgs e) => Adjust(1 / settings.ZoomStep);
    internal void ZoomIn(object? s, RoutedEventArgs e) => Adjust(settings.ZoomStep);
    internal void FitWidth(object? s, RoutedEventArgs e)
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
}
