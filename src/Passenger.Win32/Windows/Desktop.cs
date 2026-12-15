using SkiaSharp;

namespace Passenger.Win32;

/// <summary>What a host asks of the windows it holds: the scale they are drawn at, that they be painted, and their pictures.</summary>
public static class Desktop
{
    /// <summary>How many pixels a unit of 96 an inch is, for windows made from then on.</summary>
    public static float Scale { get => Screen.Scale; set => Screen.Scale = value; }

    /// <summary>Runs the calling thread's messages until none is left.</summary>
    public static void Settle()
    {
        while (Desk.Mine.Take(0, 0, 0, remove: true, out Message message) && message.Number != Wm.Quit)
        {
            MessageCalls.Dispatch(message);
        }
    }

    /// <summary>A window as its pixels show it, in PNG.</summary>
    public static byte[] Png(nint handle)
    {
        Window window = Desk.Of(handle) ?? throw new ArgumentException($"no window has the handle 0x{handle:X}", nameof(handle));
        Surface pixels = Painter.PixelsOf(window);
        Rect whole = new Rect(0, 0, window.Bounds.Width, window.Bounds.Height).Offset(window.PixelCorner.X, window.PixelCorner.Y);
        float scale = pixels.Scale;
        using SKImage shown = SKImage.FromBitmap(pixels.Bitmap);
        using SKImage cut = shown.Subset(SKRectI.Round(new SKRect(whole.Left * scale, whole.Top * scale, whole.Right * scale, whole.Bottom * scale)));
        using SKData png = cut.Encode(SKEncodedImageFormat.Png, 100);
        return png.ToArray();
    }
}
