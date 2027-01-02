using SkiaSharp;

namespace Passenger.Win32;

/// <summary>gdi32's regions, and the one a device context may draw in.</summary>
[Answers]
internal static unsafe class Regions
{
    private const int And = 1, Or = 2, Xor = 3, Difference = 4, Copy = 5;

    private static GdiRegion? Of(nint handle) => Handles.Of<GdiRegion>(handle);

    public static nint CreateRectRgn(int left, int top, int right, int bottom) =>
        Handles.Add(new GdiRegion(new SKRegion(new SKRectI(Math.Min(left, right), Math.Min(top, bottom), Math.Max(left, right), Math.Max(top, bottom)))));

    public static nint CreateRoundRectRgn(int left, int top, int right, int bottom, int width, int height)
    {
        // Its last column and row are left out, as a filled round rectangle's are.
        using SKPathBuilder round = new();
        round.AddRoundRect(new SKRect(left, top, right - 1, bottom - 1), width / 2f, height / 2f);
        using SKPath path = round.Detach();
        SKRegion region = new();
        using SKRegion bounds = new(new SKRectI(left, top, right, bottom));
        region.SetPath(path, bounds);
        return Handles.Add(new GdiRegion(region));
    }

    public static int CombineRgn(nint into, nint one, nint other, int mode)
    {
        if (Of(into) is not { } made || Of(one) is not { } first || (mode != Copy && Of(other) is null))
        {
            return GdiRegion.Error;
        }
        SKRegion region = new(first.Region);
        if (mode != Copy)
        {
            region.Op(Of(other)!.Region, mode switch
            {
                And => SKRegionOperation.Intersect, Or => SKRegionOperation.Union, Xor => SKRegionOperation.XOR, Difference => SKRegionOperation.Difference,
                _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "no way to combine regions"),
            });
        }
        made.Region = region;
        return GdiRegion.KindOf(region);
    }

    public static int GetRgnBox(nint handle, Rect* box)
    {
        if (Of(handle) is not { Region: var region })
        {
            return GdiRegion.Error;
        }
        *box = region.Bounds;
        return GdiRegion.KindOf(region);
    }

    /// <summary>What a region's own numbers begin with (RGNDATAHEADER); its parts follow, from the top down and each row from the left.</summary>
    private struct Header
    {
        public uint Size, Kind, Count, Bytes;
        public Rect Bounds;
    }

    /// <summary>A region as its parts, by which a data grid moves its cells sideways; how much room they take where none is given, and 0 for too little.</summary>
    public static uint GetRegionData(nint handle, uint room, void* into)
    {
        const uint Rectangles = 1;
        if (Of(handle) is not { Region: var region })
        {
            return 0;
        }
        List<Rect> parts = [];
        using (SKRegion.RectIterator each = region.CreateRectIterator())
        {
            while (each.Next(out SKRectI part))
            {
                parts.Add(part);
            }
        }
        uint bytes = (uint)(parts.Count * sizeof(Rect)), needed = (uint)sizeof(Header) + bytes;
        if (into == null || room < needed)
        {
            return into == null ? needed : 0;
        }
        *(Header*)into = new Header { Size = (uint)sizeof(Header), Kind = Rectangles, Count = (uint)parts.Count, Bytes = bytes, Bounds = region.Bounds };
        parts.CopyTo(new Span<Rect>((byte*)into + sizeof(Header), parts.Count));
        return room;
    }

    /// <summary>A copy of the clip a device context was given, in its device units; 0 where it was given none.</summary>
    public static int GetClipRgn(nint context, nint into)
    {
        if (DeviceContext.Of(context) is not { } held || Of(into) is not { } region)
        {
            return -1;
        }
        if (held.State.Clip is not { } clip)
        {
            return 0;
        }
        region.Region = Painter.Moved(clip, -held.X, -held.Y);
        return 1;
    }

    /// <summary>The clip a device context is given, a region in its device units copied; none for no region.</summary>
    public static int SelectClipRgn(nint context, nint region)
    {
        if (DeviceContext.Of(context) is not { } held || (region != 0 && Of(region) is null))
        {
            return GdiRegion.Error;
        }
        held.State.Clip = Of(region) is { } given ? Painter.Moved(given.Region, held.X, held.Y) : null;
        return held.State.Clip is { } clip ? GdiRegion.KindOf(clip) : GdiRegion.Simple;
    }

    public static int IntersectClipRect(nint context, int left, int top, int right, int bottom)
    {
        if (DeviceContext.Of(context) is not { } held)
        {
            return GdiRegion.Error;
        }
        held.ClipTo(new Rect(left, top, right, bottom));
        return GdiRegion.KindOf(held.State.Clip!);
    }

    /// <summary>The bounds of what a device context may draw in, in its logical units.</summary>
    public static int GetClipBox(nint context, Rect* box)
    {
        if (DeviceContext.Of(context) is not { } held)
        {
            return GdiRegion.Error;
        }
        using SKRegion clip = held.Clip is { } cut ? new SKRegion(cut) : new SKRegion(new SKRectI(0, 0, held.Surface.Width, held.Surface.Height));
        *box = ((Rect)clip.Bounds).Offset(-held.Offset.X, -held.Offset.Y);
        return GdiRegion.KindOf(clip);
    }
}
