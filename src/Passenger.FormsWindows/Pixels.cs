using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using SkiaSharp;

namespace Passenger.FormsWindows;

/// <summary>The last picture of a window, written by the program's thread and drawn by the windows'; and over it a small one of what alone changed since,
/// which a caret going on and off does twice a second.</summary>
internal sealed class Pixels
{
    private readonly Lock gate = new();
    private WriteableBitmap? shown;
    private WriteableBitmap? patch;
    private PixelRect patched;
    private double scale = 1;
    private bool waits;

    /// <summary>Where the small one lies, in the window's units; none where there is none.</summary>
    public Rect? PatchedAt
    {
        get
        {
            lock (gate)
            {
                return patched.Width > 0 ? new Rect(patched.X / scale, patched.Y / scale, patched.Width / scale, patched.Height / scale) : null;
            }
        }
    }

    /// <summary>Takes part of a window's pixels as its picture; whether the window is to be told, as it was not since it last drew.</summary>
    public bool Take(SKBitmap from, SKRectI part, float scale)
    {
        lock (gate)
        {
            (this.scale, patched) = (scale, default);
            shown = Copied(from, part, shown);
            bool told = waits;
            waits = true;
            return !told;
        }
    }

    /// <summary>Takes what changed of a picture taken before, the rest of it as it was; false where there is none such.</summary>
    public bool Patch(SKBitmap from, SKRectI part, SKRectI changed)
    {
        lock (gate)
        {
            if (shown is null || shown.PixelSize != new PixelSize(part.Width, part.Height))
            {
                return false;
            }
            if (changed is { Width: > 0, Height: > 0 })
            {
                patch = Copied(from, changed, patch);
                patched = new PixelRect(changed.Left - part.Left, changed.Top - part.Top, changed.Width, changed.Height);
            }
            return true;
        }
    }

    private static unsafe WriteableBitmap Copied(SKBitmap from, SKRectI part, WriteableBitmap? before)
    {
        PixelSize size = new(part.Width, part.Height);
        AlphaFormat solid = from.AlphaType == SKAlphaType.Premul ? AlphaFormat.Premul : AlphaFormat.Opaque;
        WriteableBitmap copy = before?.PixelSize == size && before.AlphaFormat == solid ? before : new WriteableBitmap(size, new Vector(96, 96), PixelFormat.Bgra8888, solid);
        using ILockedFramebuffer into = copy.Lock();
        byte* source = (byte*)from.GetPixels() + (part.Top * from.RowBytes) + (part.Left * 4);
        for (int row = 0; row < size.Height; row++)
        {
            Buffer.MemoryCopy(source + (row * from.RowBytes), (byte*)into.Address + (row * into.RowBytes), into.RowBytes, size.Width * 4);
        }
        if (copy != before)
        {
            // A drawing of it still under way holds on to its pixels itself.
            before?.Dispose();
        }
        return copy;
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

    public void DrawPatch(DrawingContext context)
    {
        lock (gate)
        {
            if (patch is not null && patched.Width > 0)
            {
                context.DrawImage(patch, new Rect(patch.Size), new Rect(patch.Size / scale));
            }
        }
    }
}
