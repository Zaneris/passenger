using static Passenger.Win32.Flat;

namespace Passenger.Win32;

/// <summary>GDI+'s functions for what a picture's file says of it beside its pixels: how long each frame of a GIF is shown, how often it repeats, its colors.</summary>
[Answers(Failed = GenericError)]
internal static unsafe class PropertyCalls
{
    private const int NotFound = 19;

    /// <summary>PropertyItem.</summary>
    public struct Item
    {
        public uint Id, Length;
        public ushort Kind;
        public nint Value;
    }

    private static PictureProperty[] Of(nint image) => Flat.Of<GpImage>(image).Properties;

    public static int GdipGetPropertyCount(nint image, uint* n) => Give(n, (uint)Of(image).Length);

    public static int GdipGetPropertyIdList(nint image, uint n, uint* ids)
    {
        if (n != Of(image).Length)
        {
            return InvalidParameter;
        }
        for (int i = 0; i < n; i++)
        {
            ids[i] = Of(image)[i].Id;
        }
        return Ok;
    }

    public static int GdipGetPropertyItemSize(nint image, uint id, uint* size)
    {
        PictureProperty? found = Array.Find(Of(image), each => each.Id == id);
        *size = found is null ? 0 : (uint)(sizeof(Item) + found.Value.Length);
        return found is null ? NotFound : Ok;
    }

    /// <summary>One of them, its bytes right behind it.</summary>
    public static int GdipGetPropertyItem(nint image, uint id, uint size, Item* into)
    {
        if (Array.Find(Of(image), each => each.Id == id) is not { } found)
        {
            return NotFound;
        }
        if (size != sizeof(Item) + found.Value.Length)
        {
            return InvalidParameter;
        }
        Put(found, into, (byte*)(into + 1));
        return Ok;
    }

    public static int GdipGetPropertySize(nint image, uint* size, uint* n)
    {
        (*size, *n) = ((uint)Of(image).Sum(each => sizeof(Item) + each.Value.Length), (uint)Of(image).Length);
        return Ok;
    }

    /// <summary>All of them, one behind the other, and then the bytes of each.</summary>
    public static int GdipGetAllPropertyItems(nint image, uint size, uint n, Item* into)
    {
        PictureProperty[] all = Of(image);
        if (n != all.Length || size != all.Sum(each => sizeof(Item) + each.Value.Length))
        {
            return InvalidParameter;
        }
        byte* values = (byte*)(into + n);
        foreach (PictureProperty each in all)
        {
            Put(each, into++, values);
            values += each.Value.Length;
        }
        return Ok;
    }

    private static void Put(PictureProperty from, Item* into, byte* value)
    {
        *into = new Item { Id = from.Id, Length = (uint)from.Value.Length, Kind = from.Kind, Value = (nint)value };
        from.Value.CopyTo(new Span<byte>(value, from.Value.Length));
    }
}
