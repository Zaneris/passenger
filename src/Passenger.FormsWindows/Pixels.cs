using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using SkiaSharp;

namespace Passenger.FormsWindows;

/// <summary>The last picture of a window, written by the program's thread and drawn by the windows'.</summary>
internal sealed class Pixels
{
    private readonly Lock gate = new();
    private WriteableBitmap? shown;
    private double scale = 1;
    private bool waits;

    /// <summary>Takes part of a window's pixels as its picture; whether the window is to be told, as it was not since it last drew.</summary>
    public unsafe bool Take(SKBitmap from, SKRectI part, float scale)
    {
        lock (gate)
        {
            PixelSize size = new(part.Width, part.Height);
            this.scale = scale;
            if (shown is null || shown.PixelSize != size)
            {
                shown = new WriteableBitmap(size, new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
            }
            using ILockedFramebuffer into = shown.Lock();
            byte* source = (byte*)from.GetPixels() + (part.Top * from.RowBytes) + (part.Left * 4);
            for (int row = 0; row < size.Height; row++)
            {
                Buffer.MemoryCopy(source + (row * from.RowBytes), (byte*)into.Address + (row * into.RowBytes), into.RowBytes, size.Width * 4);
            }
            bool told = waits;
            waits = true;
            return !told;
        }
    }

    public void Draw(DrawingContext context)
    {
        lock (gate)
        {
            waits = false;
            if (shown is not null)
            {
                context.DrawImage(shown, new Rect(shown.Size), new Rect(shown.Size / scale));
            }
        }
    }
}
