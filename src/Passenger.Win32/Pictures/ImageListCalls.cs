using System.Runtime.InteropServices;
using SkiaSharp;

namespace Passenger.Win32;

/// <summary>comctl32's image list: pictures of one size, each by its place.</summary>
internal sealed class ImageList(int width, int height)
{
    public const uint NoColor = 0xFFFFFFFF;

    public int Width { get; } = width;
    public int Height { get; } = height;
    public List<SKBitmap> Pictures { get; } = [];

    /// <summary>The color behind each picture as it is drawn; none where it shows what is there.</summary>
    public uint Back { get; set; } = NoColor;

    /// <summary>The bitmaps a picture was last told as, which are the list's own.</summary>
    public Dictionary<int, (nint Image, nint Mask)> Told { get; } = [];

    public static ImageList? Of(nint handle) => Handles.Of<ImageList>(handle);

    public bool Holds(int index) => index >= 0 && index < Pictures.Count;

    /// <summary>Lets go of the bitmaps told, as the pictures changed.</summary>
    public void Forget()
    {
        foreach ((nint image, nint mask) in Told.Values)
        {
            Handles.Remove(image);
            Handles.Remove(mask);
        }
        Told.Clear();
    }

    public void Draw(SKCanvas canvas, int index, SKRect at, float strength = 1)
    {
        if (Holds(index))
        {
            using SKImage image = SKImage.FromBitmap(Pictures[index]);
            using SKPaint paint = new() { Color = SKColors.White.WithAlpha((byte)(255 * strength)) };
            if (Back != NoColor)
            {
                using SKPaint ground = new() { Color = Contexts.ColorOf(Back) };
                canvas.DrawRect(at, ground);
            }
            canvas.DrawImage(image, at, new SKSamplingOptions(SKFilterMode.Linear), paint);
        }
    }
}

/// <summary>comctl32's functions over image lists.</summary>
[Answers]
internal static unsafe class ImageListCalls
{
    private const int None = -1;

    [StructLayout(LayoutKind.Sequential)]
    internal struct ImageDescribed
    {
        public nint Image, Mask;
        public int Unused1, Unused2;
        public Rect Area;
    }

    /// <summary>A bitmap cut into pictures of the list's size, what its mask has white left out of each.</summary>
    private static IEnumerable<SKBitmap> Cut(ImageList list, nint bitmap, nint mask)
    {
        const uint White = 128 << 16, Red = 0xFF0000;
        if (Handles.Of<GdiBitmap>(bitmap) is not { } given)
        {
            yield break;
        }
        SKBitmap from = given.SeenThrough ?? given.Surface.Plain;
        SKBitmap? hidden = Handles.Of<GdiBitmap>(mask)?.Surface.Plain;
        for (int at = 0; at == 0 || at + list.Width <= from.Width; at += list.Width)
        {
            SKBitmap picture = GdiIcon.Blank(list.Width, list.Height);
            uint[] colors = PixelRows.Part(from, at, 0, list.Width, list.Height), left = hidden is null ? [] : PixelRows.Part(hidden, at, 0, list.Width, list.Height);
            PixelRows.Fill(picture, (y, pixels) =>
            {
                for (int x = 0, place = y * list.Width; x < pixels.Length; x++, place++)
                {
                    pixels[x] = left.Length > 0 && (left[place] & Red) >= White ? 0 : colors[place];
                }
            });
            yield return picture;
        }
    }

    public static nint ImageList_Create(int width, int height, uint flags, int initial, int grow) => width > 0 && height > 0 ? Handles.Add(new ImageList(width, height)) : 0;

    public static int ImageList_Destroy(nint list)
    {
        if (ImageList.Of(list) is not { } held)
        {
            return 0;
        }
        held.Forget();
        Handles.Remove(list);
        return 1;
    }

    public static int ImageList_GetImageCount(nint list) => ImageList.Of(list)?.Pictures.Count ?? 0;

    public static int ImageList_GetIconSize(nint list, int* width, int* height)
    {
        if (ImageList.Of(list) is not { } held)
        {
            return 0;
        }
        (*width, *height) = (held.Width, held.Height);
        return 1;
    }

    public static uint ImageList_SetBkColor(nint list, uint color)
    {
        if (ImageList.Of(list) is not { } held)
        {
            return ImageList.NoColor;
        }
        uint before = held.Back;
        held.Back = color;
        return before;
    }

    public static int ImageList_Add(nint list, nint bitmap, nint mask)
    {
        if (ImageList.Of(list) is not { } held)
        {
            return None;
        }
        int at = held.Pictures.Count;
        held.Pictures.AddRange(Cut(held, bitmap, mask));
        return held.Pictures.Count > at ? at : None;
    }

    public static int ImageList_Replace(nint list, int index, nint bitmap, nint mask)
    {
        if (ImageList.Of(list) is not { } held || !held.Holds(index) || Cut(held, bitmap, mask).FirstOrDefault() is not { } picture)
        {
            return 0;
        }
        held.Forget();
        held.Pictures[index] = picture;
        return 1;
    }

    /// <summary>An icon put in a picture's place, or added where none is named; its place.</summary>
    public static int ImageList_ReplaceIcon(nint list, int index, nint icon)
    {
        if (ImageList.Of(list) is not { } held || Handles.Of<GdiIcon>(icon) is not { } given || (index >= 0 && !held.Holds(index)))
        {
            return None;
        }
        SKBitmap picture = given.At(held.Width, held.Height).Picture;
        if (index < 0)
        {
            held.Pictures.Add(picture);
            return held.Pictures.Count - 1;
        }
        held.Forget();
        held.Pictures[index] = picture;
        return index;
    }

    public static int ImageList_Remove(nint list, int index)
    {
        if (ImageList.Of(list) is not { } held || (index >= 0 && !held.Holds(index)))
        {
            return 0;
        }
        held.Forget();
        held.Pictures.RemoveRange(Math.Max(index, 0), index < 0 ? held.Pictures.Count : 1);
        return 1;
    }

    public static int ImageList_Draw(nint list, int index, nint context, int x, int y, uint style) => ImageList_DrawEx(list, index, context, x, y, 0, 0, ImageList.NoColor, ImageList.NoColor, style);

    public static int ImageList_DrawEx(nint list, int index, nint context, int x, int y, int width, int height, uint back, uint fore, uint style)
    {
        // Mixed a quarter, or a half, with the highlight (ILD_BLEND).
        const uint Blended = 0x2, Selected = 0x4;
        const float Quarter = 0.75f, Half = 0.5f;
        if (ImageList.Of(list) is not { } held || !held.Holds(index) || DeviceContext.Of(context) is not { } to)
        {
            return 0;
        }
        SKRect at = SKRect.Create(x, y, width == 0 ? held.Width : width, height == 0 ? held.Height : height);
        to.Draw(canvas => held.Draw(canvas, index, at, (style & Selected) != 0 ? Half : (style & Blended) != 0 ? Quarter : 1));
        return 1;
    }

    /// <summary>A picture's bitmap and its mask, the picture the whole of each, the list's own to let go of.</summary>
    public static int ImageList_GetImageInfo(nint list, int index, ImageDescribed* into)
    {
        if (ImageList.Of(list) is not { } held || !held.Holds(index))
        {
            return 0;
        }
        if (!held.Told.TryGetValue(index, out (nint Image, nint Mask) told))
        {
            SKBitmap picture = held.Pictures[index];
            held.Told[index] = told = (Handles.Add(new GdiBitmap(new Surface(picture.Copy()))), Handles.Add(new GdiBitmap(IconCalls.MaskOf(picture)) { BitCount = 1 }));
        }
        *into = new ImageDescribed { Image = told.Image, Mask = told.Mask, Area = new Rect(0, 0, held.Width, held.Height) };
        return 1;
    }

    public static nint ImageList_Read(nint stream) => ImageListFile.Read(ComStream.Read(stream)) is { } read ? Handles.Add(read) : 0;

    public static int ImageList_WriteEx(nint list, uint flags, nint stream)
    {
        if (ImageList.Of(list) is not { } held)
        {
            return Results.InvalidArgument;
        }
        ComStream.Write(stream, ImageListFile.Write(held));
        return Results.Ok;
    }

    public static int ImageList_Write(nint list, nint stream) => ImageList_WriteEx(list, 0, stream) == Results.Ok ? 1 : 0;

    public static nint ImageList_Duplicate(nint list)
    {
        if (ImageList.Of(list) is not { } held)
        {
            return 0;
        }
        ImageList copy = new(held.Width, held.Height) { Back = held.Back };
        copy.Pictures.AddRange(held.Pictures.Select(picture => picture.Copy()));
        return Handles.Add(copy);
    }
}
