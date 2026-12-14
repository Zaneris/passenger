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
                Child = Words(box.Field, 4, VerticalAlignment.Top),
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

    /// <summary>A box's name in its top corner, where what it holds stands least; a title in the middle of its bar.</summary>
    private static TextBlock Words(string text, double left, VerticalAlignment placed) => new()
    {
        Text = text, FontSize = 12, FontFamily = Selawik, Foreground = Brushes.Black, Margin = new Thickness(left, 1, 4, 0), VerticalAlignment = placed,
        TextTrimming = TextTrimming.CharacterEllipsis,
    };

    /// <summary>The face a form's text is drawn in: Segoe UI's widths, the system's faces for what it lacks.</summary>
    private static readonly FontFamily Selawik = new("avares://Passenger.FormStandIns/Fonts#Selawik");

    /// <summary>A system colour as Windows gives it, as carried.</summary>
    private static SolidColorBrush Brush(StandInForm form, string name) =>
        new(form.Facts.Facts.Colours.TryGetValue(name, out uint argb) ? Color.FromUInt32(argb) : Colors.Gray);
}
