using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using SkiaSharp;

namespace Passenger.Win32;

/// <summary>IPicture, its calls in their table's order: one left out would have a caller go on past the table's end.</summary>
[GeneratedComInterface, Guid("7BF80980-BF32-101A-8BBB-00AA00300CAB")]
internal unsafe partial interface IOlePicture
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

    [PreserveSig]
    int Render(nint context, int x, int y, int width, int height, int fromX, int fromY, int fromWidth, int fromHeight, nint bounds);

    [PreserveSig]
    int SetPalette(uint palette);

    [PreserveSig]
    int CurrentContext(out nint context);

    [PreserveSig]
    int SelectPicture(nint context, out nint before, out uint handle);

    [PreserveSig]
    int KeepsOriginal(out int keeps);

    [PreserveSig]
    int KeepOriginal(int keeps);

    [PreserveSig]
    int PictureChanged();

    /// <summary>Its size is told where it is asked for: Windows Forms gives no place for it.</summary>
    [PreserveSig]
    int SaveAsFile(nint stream, int copies, int* size);

    [PreserveSig]
    int Attributes(out uint attributes);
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

/// <summary>A picture of OLE's, as Windows Forms reads a cursor's file through one and writes an icon's: the icon it is made of, or that of
/// the stream it is loaded from.</summary>
[GeneratedComClass]
internal sealed unsafe partial class OlePicture(nint icon, bool isOwn) : IOlePicture, IStreamed
{
    private const short Uninitialized = -1, Icon = 3;

    /// <summary>The hundredths of a millimeter in an inch, a picture's size being told in them, and its pixels in one.</summary>
    private const int PerInch = 2540, Dpi = 96;

    private nint handle = icon;

    /// <summary>Whether the icon is the picture's own, which goes with it: one it was given to keep, or read.</summary>
    private bool isOwn = isOwn;

    /// <summary>Nobody has it any more; whoever took the icon out of it has a copy.</summary>
    ~OlePicture() => LetGo();

    private void LetGo()
    {
        if (isOwn)
        {
            Handles.Remove(handle);
        }
    }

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

    public int Render(nint context, int x, int y, int width, int height, int fromX, int fromY, int fromWidth, int fromHeight, nint bounds) => Results.NotImplemented;

    public int SetPalette(uint palette) => Results.NotImplemented;

    public int CurrentContext(out nint context)
    {
        context = 0;
        return Results.Ok;
    }

    public int SelectPicture(nint context, out nint before, out uint selected)
    {
        (before, selected) = (0, 0);
        return Results.Failed;
    }

    public int KeepsOriginal(out int keeps)
    {
        keeps = 1;
        return Results.Ok;
    }

    public int KeepOriginal(int keeps) => Results.Ok;

    public int PictureChanged() => Results.Ok;

    /// <summary>The picture as an .ico file.</summary>
    public int SaveAsFile(nint stream, int copies, int* size)
    {
        if (Handles.Of<GdiIcon>(handle) is not { } held)
        {
            return Results.Failed;
        }
        byte[] file = held.ToFile();
        ComStream.Write(stream, file);
        if (size != null)
        {
            *size = file.Length;
        }
        return Results.Ok;
    }

    /// <summary>Its file may be scaled, and it lets what is behind it through.</summary>
    public int Attributes(out uint attributes)
    {
        const uint Scalable = 1, Transparent = 2;
        attributes = Scalable | Transparent;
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
        LetGo();
        (handle, isOwn) = (Handles.Add(icon), true);
        return Results.Ok;
    }

    public int Save(nint stream, int clearDirty) => Results.NotImplemented;

    public int SizeMost(out long size)
    {
        size = 0;
        return Results.NotImplemented;
    }
}
