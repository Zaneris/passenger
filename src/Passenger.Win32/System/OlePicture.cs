using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using SkiaSharp;

namespace Passenger.Win32;

/// <summary>IPicture as far as it is asked: what kind of picture it is, its handle and its size.</summary>
[GeneratedComInterface, Guid("7BF80980-BF32-101A-8BBB-00AA00300CAB")]
internal partial interface IOlePicture
{
    [PreserveSig]
    int Handle(out uint handle);

    [PreserveSig]
    int Palette(out uint palette);

    [PreserveSig]
    int Kind(out short kind);

    [PreserveSig]
    int Width(out int width);

    [PreserveSig]
    int Height(out int height);
}

/// <summary>IPersistStream, its calls in their table's order.</summary>
[GeneratedComInterface, Guid("00000109-0000-0000-C000-000000000046")]
internal partial interface IStreamed
{
    [PreserveSig]
    int ClassId(out Guid id);

    [PreserveSig]
    int IsDirty();

    [PreserveSig]
    int Load(nint stream);

    [PreserveSig]
    int Save(nint stream, int clearDirty);

    [PreserveSig]
    int SizeMost(out long size);
}

/// <summary>A picture of OLE's, as Windows Forms reads a cursor's file through one: an icon once its stream is loaded.</summary>
[GeneratedComClass]
internal sealed partial class OlePicture : IOlePicture, IStreamed
{
    private const short Uninitialized = -1, Icon = 3;

    /// <summary>The hundredths of a millimeter in an inch, a picture's size being told in them, and its pixels in one.</summary>
    private const int PerInch = 2540, Dpi = 96;

    private nint handle;

    private SKBitmap? Picture => Handles.Of<GdiIcon>(handle)?.Picture;

    public int Handle(out uint into)
    {
        into = (uint)handle;
        return Results.Ok;
    }

    public int Palette(out uint into)
    {
        into = 0;
        return Results.Ok;
    }

    public int Kind(out short into)
    {
        into = handle == 0 ? Uninitialized : Icon;
        return Results.Ok;
    }

    public int Width(out int into)
    {
        into = (Picture?.Width ?? 0) * PerInch / Dpi;
        return Results.Ok;
    }

    public int Height(out int into)
    {
        into = (Picture?.Height ?? 0) * PerInch / Dpi;
        return Results.Ok;
    }

    public int ClassId(out Guid id)
    {
        id = new Guid("00000315-0000-0000-C000-000000000046");
        return Results.Ok;
    }

    public int IsDirty() => Results.False;

    public int Load(nint stream)
    {
        if (GdiIcon.FromFile(ComStream.Read(stream)) is not { } icon)
        {
            return Results.Failed;
        }
        handle = Handles.Add(icon);
        return Results.Ok;
    }

    public int Save(nint stream, int clearDirty) => Results.NotImplemented;

    public int SizeMost(out long size)
    {
        size = 0;
        return Results.NotImplemented;
    }
}
