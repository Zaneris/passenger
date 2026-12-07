using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Passenger.Inspector.Wpf;

/// <summary>A picture of one of a WPF app's windows as the app itself draws it: WPF's RenderTargetBitmap of the window's
/// client area, so it is the same on the screen, behind other windows or off it, with the popups open over the window (a
/// menu, a drop-down) drawn where they are. Cropped to an element's part, or a part asked for.</summary>
internal static class Pictures
{
    /// <summary>The window drawn whole at the scale <see cref="Serving.PictureOf"/> gives, then cropped to the part it keeps.</summary>
    public static Picture Take(Inspector inspector, DependencyObject shown, Request request)
    {
        Visual top = shown is Visual visual && inspector.TopLevels().Contains(visual) ? visual
            : Inspector.TopOf(shown) ?? throw Serving.NoWindow(Details.Describe(shown));
        (top as UIElement)?.UpdateLayout();
        Size client = Shown.ClientSize(top);
        Rect window = new(client);
        (Box area, double scale) = Serving.PictureOf(request, Shown.RectIn(shown, top) is { } box ? new Box(box.X, box.Y, box.Width, box.Height) : null,
            Shown.Called(shown), window.Width, window.Height, Shown.Scaling(top));
        int width = Math.Max(1, (int)Math.Ceiling(window.Width * scale));
        int height = Math.Max(1, (int)Math.Ceiling(window.Height * scale));
        DrawingVisual drawn = new();
        using (DrawingContext context = drawn.RenderOpen())
        {
            context.DrawRectangle(Brush(Content(top), client), null, window);
            foreach (Visual popup in Popups(inspector, top))
            {
                if (popup is UIElement { IsVisible: true } root && At(popup, top) is { } at)
                {
                    root.UpdateLayout();
                    context.DrawRectangle(Brush(popup, root.RenderSize), null, new Rect(at, root.RenderSize));
                }
            }
        }
        RenderTargetBitmap whole = new(width, height, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        whole.Render(drawn);
        PicturePart kept = Serving.PartOf(area, scale, width, height);
        BitmapSource picture = kept.Width == width && kept.Height == height ? whole : new CroppedBitmap(whole, new Int32Rect(kept.X, kept.Y, kept.Width, kept.Height));
        PngBitmapEncoder encoder = new();
        encoder.Frames.Add(BitmapFrame.Create(picture));
        using MemoryStream png = new();
        encoder.Save(png);
        return new Picture(png.ToArray(), kept.Width, kept.Height, scale, kept.Area);
    }

    /// <summary>What a top level draws in its client area: a window's content (its frame is the system's), a popup root itself.</summary>
    private static Visual Content(Visual top) =>
        top is Window && VisualTreeHelper.GetChildrenCount(top) > 0 && VisualTreeHelper.GetChild(top, 0) is Visual content ? content : top;

    /// <summary>A visual drawn at its size, from its top left, as a brush fills a box.</summary>
    private static VisualBrush Brush(Visual visual, Size size) => new(visual)
    {
        Stretch = Stretch.None,
        AlignmentX = AlignmentX.Left,
        AlignmentY = AlignmentY.Top,
        ViewboxUnits = BrushMappingMode.Absolute,
        Viewbox = new Rect(size),
    };

    /// <summary>The popups open over a window, and theirs over them.</summary>
    private static IEnumerable<Visual> Popups(Inspector inspector, Visual top)
    {
        foreach (Visual other in inspector.TopLevels())
        {
            if (other == top || other is Window)
            {
                continue;
            }
            Visual? owner = inspector.OwnerOf(other);
            if (owner == top)
            {
                yield return other;
            }
        }
    }

    /// <summary>Where a popup's root is over a window's client area, in its units.</summary>
    private static Point? At(Visual popup, Visual top)
    {
        try
        {
            Visual client = Content(top);
            return client.PointFromScreen(popup.PointToScreen(new Point(0, 0)));
        }
        catch (InvalidOperationException)
        {
            // Not shown on a screen: nowhere to draw it.
            return null;
        }
    }
}
