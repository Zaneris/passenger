using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Passenger.Core;

namespace Passenger.FormStandIns;

/// <summary>A form drawn as plain boxes: its client area in Windows' control colour under a title bar with its text, each
/// control an outlined box at its place with its name, its holder's ground showing through, as a PNG at 96 DPI.</summary>
public static class BoxDrawing
{
    public static byte[] Png(StandInForm form, WrittenLayout layout)
    {
        DesignedBox root = layout.Boxes[0];
        int width = Math.Max(1, (int)root.Width);
        int height = Math.Max(1, (int)root.Height);
        Canvas canvas = new() { Width = width, Height = height, Background = Brush(form, "Control") };
        if (layout.Bar > 0)
        {
            Border bar = new()
            {
                Width = width, Height = layout.Bar, Background = Brush(form, "ControlLightLight"), BorderBrush = Brush(form, "ControlLight"), BorderThickness = new Thickness(0, 0, 0, 1),
                Child = Words(form.ValueOf(string.Empty, "Text") is { Kind: DesignerValueKinds.Literal, Text: { } title } ? title : string.Empty, 10, VerticalAlignment.Center),
            };
            canvas.Children.Add(bar);
        }
        foreach (DesignedBox box in layout.Boxes.Skip(1).Where(b => b is { Control: true, Width: > 0, Height: > 0 }))
        {
            Border drawn = new()
            {
                Width = box.Width, Height = box.Height, BorderBrush = Brush(form, "ControlDark"), BorderThickness = new Thickness(1),
                Child = Named(box.Field, box.Width - 2, box.Height - 2),
            };
            Canvas.SetLeft(drawn, box.X);
            Canvas.SetTop(drawn, box.Y);
            canvas.Children.Add(drawn);
        }
        canvas.Measure(new Size(width, height));
        canvas.Arrange(new Rect(0, 0, width, height));
        using RenderTargetBitmap bitmap = new(new PixelSize(width, height), new Vector(96, 96));
        bitmap.Render(canvas);
        using MemoryStream png = new();
        bitmap.Save(png, PngBitmapEncoderOptions.Default);
        return png.ToArray();
    }

    /// <summary>The size a box's name is drawn at, a little under a form's own text, so a one-line control's box holds it.</summary>
    private const double NameSize = 11;

    /// <summary>A box's name in its top corner, where what it holds stands least, cut with an ellipsis where it is wider than
    /// the box and kept inside its edges; none in a box too small for a letter (<paramref name="width"/> and
    /// <paramref name="height"/>, the room inside its edges).</summary>
    private static Control? Named(string name, double width, double height)
    {
        if (width < NameSize || height < NameSize * 0.75)
        {
            return null;
        }
        TextBlock words = Words(name, 2, VerticalAlignment.Top);
        words.FontSize = NameSize;
        words.Measure(Size.Infinity);
        // A line taller than the box stands in its middle, its letters inside it, the leading above and below cut.
        words.VerticalAlignment = words.DesiredSize.Height > height ? VerticalAlignment.Center : VerticalAlignment.Top;
        return new Panel { ClipToBounds = true, Children = { words } };
    }

    /// <summary>Words in a bar or a box, cut with an ellipsis at its end where they are wider than their room.</summary>
    private static TextBlock Words(string text, double left, VerticalAlignment placed) => new()
    {
        Text = text, FontSize = 12, FontFamily = Selawik, Foreground = Brushes.Black, Margin = new Thickness(left, 0, 2, 0), VerticalAlignment = placed,
        TextTrimming = Cut,
    };

    /// <summary>The end of words cut short: three periods, as GDI ends them, where Selawik's U+2026 gives one dot's bounds
    /// for its three, so macOS draws one.</summary>
    private static readonly TextTrimming Cut = new TextTrailingTrimming("...", isWordBased: false);

    /// <summary>The face a form's text is drawn in: Segoe UI's widths, the system's faces for what it lacks.</summary>
    private static readonly FontFamily Selawik = new("avares://Passenger.FormStandIns/Fonts#Selawik");

    /// <summary>A system colour as Windows gives it, as carried.</summary>
    private static SolidColorBrush Brush(StandInForm form, string name) =>
        new(form.Facts.Facts.Colours.TryGetValue(name, out uint argb) ? Color.FromUInt32(argb) : Colors.Gray);
}
