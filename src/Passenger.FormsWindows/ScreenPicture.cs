using System.Runtime.InteropServices;
using SkiaSharp;

namespace Passenger.FormsWindows;

/// <summary>What the screen shows, every program's windows with it, where a session gives it to any program: an X server's own, by a connection of its own whose errors
/// are answers. Below a Wayland desktop that server knows its own windows alone, and on a Mac the person is asked first, so neither is read here.</summary>
internal static unsafe partial class ScreenPicture
{
    private const string Library = "libxcb.so.1";

    /// <summary>Whether the desktop's variables name no Wayland, which is asked too, as an older X server below one doesn't say so itself.</summary>
    private static readonly Lazy<bool> IsNamedPlain = new(() => Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") is not { Length: > 0 }
        && Environment.GetEnvironmentVariable("XDG_SESSION_TYPE") != "wayland");

    /// <summary>A part of the screen in the server's pixels, black where it lies beyond it; null where there is none to be had.</summary>
    public static SKBitmap? Of(SKRectI part)
    {
        if (!OperatingSystem.IsLinux() || part.Width <= 0 || part.Height <= 0)
        {
            return null;
        }
        nint connection = 0;
        try
        {
            int screen;
            connection = xcb_connect(0, &screen);
            return xcb_connection_has_error(connection) != 0 || IsBelowWayland(connection) || !IsNamedPlain.Value ? null : Read(connection, part);
        }
        catch (Exception missing) when (missing is DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
        finally
        {
            if (connection != 0)
            {
                xcb_disconnect(connection);
            }
        }
    }

    /// <summary>The X server's own word for it, an extension of that name: the variables may well be missing.</summary>
    private static bool IsBelowWayland(nint connection)
    {
        ReadOnlySpan<byte> name = "XWAYLAND"u8;
        const int IsThere = 8;
        fixed (byte* letters = name)
        {
            byte* told = xcb_query_extension_reply(connection, xcb_query_extension(connection, (ushort)name.Length, letters), 0);
            bool isSo = told != null && told[IsThere] != 0;
            NativeMemory.Free(told);
            return isSo;
        }
    }

    private static SKBitmap? Read(nint connection, SKRectI part)
    {
        // xcb_screen_t: its root first, then how wide and how high it is. xcb_get_image_reply_t: how many bits of a color matter.
        const int Width = 20, Height = 22, Depth = 1;
        const byte InPixels = 2, Colors = 24, WithRest = 32;
        byte* screen = (byte*)xcb_setup_roots_iterator(xcb_get_setup(connection)).Data;
        SKBitmap whole = new(new SKImageInfo(part.Width, part.Height, SKColorType.Bgra8888, SKAlphaType.Opaque));
        whole.Erase(SKColors.Black);
        SKRectI there = SKRectI.Intersect(part, new SKRectI(0, 0, *(ushort*)(screen + Width), *(ushort*)(screen + Height)));
        if (there.IsEmpty)
        {
            return whole;
        }
        uint asked = xcb_get_image(connection, InPixels, *(uint*)screen, (short)there.Left, (short)there.Top, (ushort)there.Width, (ushort)there.Height, uint.MaxValue);
        byte* told = xcb_get_image_reply(connection, asked, 0);
        try
        {
            int row = there.Width * sizeof(uint);
            if (told == null || told[Depth] is not (Colors or WithRest) || xcb_get_image_data_length(told) < (long)row * there.Height)
            {
                whole.Dispose();
                return null;
            }
            byte* from = xcb_get_image_data(told);
            uint* onto = (uint*)whole.GetPixels();
            for (int y = 0; y < there.Height; y++)
            {
                uint* pixels = (uint*)(from + ((long)y * row)), to = onto + ((long)(y + there.Top - part.Top) * part.Width) + there.Left - part.Left;
                for (int x = 0; x < there.Width; x++)
                {
                    const uint Opaque = 0xFF000000;
                    to[x] = pixels[x] | Opaque;
                }
            }
            whole.NotifyPixelsChanged();
            return whole;
        }
        finally
        {
            NativeMemory.Free(told);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Screens
    {
        public void* Data;
        public int Rest;
        public int Index;
    }

    [LibraryImport(Library)]
    private static partial nint xcb_connect(nint display, int* screen);

    [LibraryImport(Library)]
    private static partial int xcb_connection_has_error(nint connection);

    [LibraryImport(Library)]
    private static partial void xcb_disconnect(nint connection);

    [LibraryImport(Library)]
    private static partial byte* xcb_get_setup(nint connection);

    [LibraryImport(Library)]
    private static partial Screens xcb_setup_roots_iterator(byte* setup);

    [LibraryImport(Library)]
    private static partial uint xcb_query_extension(nint connection, ushort length, byte* name);

    [LibraryImport(Library)]
    private static partial byte* xcb_query_extension_reply(nint connection, uint asked, nint error);

    [LibraryImport(Library)]
    private static partial uint xcb_get_image(nint connection, byte format, uint window, short x, short y, ushort width, ushort height, uint planes);

    [LibraryImport(Library)]
    private static partial byte* xcb_get_image_reply(nint connection, uint asked, nint error);

    [LibraryImport(Library)]
    private static partial byte* xcb_get_image_data(byte* reply);

    [LibraryImport(Library)]
    private static partial int xcb_get_image_data_length(byte* reply);
}
