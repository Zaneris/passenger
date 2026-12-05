using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Passenger.Core;

namespace Passenger.App.Godot;

/// <summary>A top-level window's own picture as Windows composes it (Windows.Graphics.Capture, from Windows 10 1903): what
/// its program last drew, whatever stands over it on the screen, read from the compositor and asking the program nothing,
/// so a game every thread of which a debugger holds gives its last frame. The WinRT and Direct3D 11 objects are called by
/// their vtable slots, as the system's headers number them, every reference let go before it returns.</summary>
[SupportedOSPlatform("windows")]
internal static unsafe partial class WindowPictures
{
    private static readonly Guid ItemInterop = new("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356");
    private static readonly Guid Item = new("79C3F95B-31F7-4EC2-A464-632EF5D30760");
    private static readonly Guid PoolStatics = new("589B103F-6BBC-5DF5-A991-02E28B3B66D5");
    private static readonly Guid SessionCursor = new("2C39AE40-7D2E-5044-804E-8B6799D4CF9E");
    private static readonly Guid SessionBorder = new("F2CDD966-22AE-5EA1-9596-3A289344C3BE");
    private static readonly Guid Closable = new("30D5A829-7FA4-4026-83BB-D75BAE4EA99E");
    private static readonly Guid DxgiDevice = new("54EC77FA-1377-44E6-8C32-88FD5F44C84C");
    private static readonly Guid Direct3DDevice = new("A37624AB-8D5F-4650-9D3E-9EAE3D9BC670");
    private static readonly Guid DxgiAccess = new("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1");
    private static readonly Guid Texture = new("6F15AAF2-D208-4E89-9AB4-489535D34F9C");

    private const string ItemClass = "Windows.Graphics.Capture.GraphicsCaptureItem";
    private const string PoolClass = "Windows.Graphics.Capture.Direct3D11CaptureFramePool";

    /// <summary>IGraphicsCaptureItemInterop's CreateForWindow and IDirect3DDxgiInterfaceAccess's GetInterface, after IUnknown's.</summary>
    private const int CreateForWindow = 3;
    private const int GetInterface = 3;

    /// <summary>The WinRT interfaces' methods, after IInspectable's six: IGraphicsCaptureItem's get_Size, the frame pool
    /// statics' CreateFreeThreaded, the pool's TryGetNextFrame and CreateCaptureSession, the session's StartCapture, its
    /// put_IsCursorCaptureEnabled and put_IsBorderRequired, the frame's get_Surface and get_ContentSize, IClosable's Close.</summary>
    private const int GetSize = 7;
    private const int CreateFreeThreaded = 6;
    private const int TryGetNextFrame = 7;
    private const int CreateCaptureSession = 10;
    private const int StartCapture = 6;
    private const int PutCursorCaptured = 7;
    private const int PutBorderRequired = 7;
    private const int GetSurface = 6;
    private const int GetContentSize = 8;
    private const int Close = 6;

    /// <summary>ID3D11Device's CreateTexture2D and GetImmediateContext, ID3D11Texture2D's GetDesc, ID3D11DeviceContext's Map,
    /// Unmap and CopyResource.</summary>
    private const int CreateTexture2D = 5;
    private const int GetDesc = 10;
    private const int Map = 14;
    private const int Unmap = 15;
    private const int CopyResource = 47;

    private const int Hardware = 1;
    private const int Warp = 5;
    private const uint BgraSupport = 0x20;
    private const uint SdkVersion = 7;

    /// <summary>DirectXPixelFormat.B8G8R8A8UIntNormalized; D3D11_USAGE_STAGING, D3D11_CPU_ACCESS_READ, D3D11_MAP_READ.</summary>
    private const int Bgra = 87;
    private const uint Staging = 3;
    private const uint CpuReads = 0x20000;
    private const uint Read = 1;

    /// <summary>RO_INIT_MULTITHREADED.</summary>
    private const int Multithreaded = 1;

    /// <summary>The window's picture, its first frame waited for until <paramref name="limit"/>; null where Windows gives
    /// none (a Windows before 10 1903, a window it captures nothing of, no Direct3D device), <paramref name="whyNone"/>
    /// naming the call that refused it and how, or the wait.</summary>
    public static GamePicture? Of(nint window, TimeSpan limit, out string? whyNone)
    {
        nint device = 0, context = 0, dxgi = 0, inspectable = 0, direct3D = 0, interop = 0, item = 0, statics = 0, pool = 0, session = 0;
        // A thread of its own apartment (the window's) keeps it; one of none joins the process's many-threaded one for the call.
        bool joined = RoInitialize(Multithreaded) >= 0;
        try
        {
            Guid itemId = Item;
            Size size = default;
            whyNone = Refused("D3D11CreateDevice", Device(out device, out context))
                ?? Refused("the device's IDXGIDevice", Marshal.QueryInterface(device, in DxgiDevice, out dxgi))
                ?? Refused("CreateDirect3D11DeviceFromDXGIDevice", CreateDirect3D11DeviceFromDXGIDevice(dxgi, out inspectable))
                ?? Refused("the device's IDirect3DDevice", Marshal.QueryInterface(inspectable, in Direct3DDevice, out direct3D))
                ?? Refused("GraphicsCaptureItem's activation factory", Factory(ItemClass, ItemInterop, out interop))
                ?? Refused("CreateForWindow", ((delegate* unmanaged[Stdcall]<nint, nint, Guid*, nint*, int>)ComCalls.Slot(interop, CreateForWindow))(interop, window, &itemId, &item))
                ?? Refused("the capture item's Size", ((delegate* unmanaged[Stdcall]<nint, Size*, int>)ComCalls.Slot(item, GetSize))(item, &size))
                ?? (size.Width <= 0 || size.Height <= 0 ? string.Create(CultureInfo.InvariantCulture, $"the capture item is {size.Width}x{size.Height}") : null)
                ?? Refused("the frame pool's activation factory", Factory(PoolClass, PoolStatics, out statics))
                ?? Refused("CreateFreeThreaded", ((delegate* unmanaged[Stdcall]<nint, nint, int, int, Size, nint*, int>)ComCalls.Slot(statics, CreateFreeThreaded))(statics, direct3D, Bgra, 1, size, &pool))
                ?? Refused("CreateCaptureSession", ((delegate* unmanaged[Stdcall]<nint, nint, nint*, int>)ComCalls.Slot(pool, CreateCaptureSession))(pool, item, &session));
            if (whyNone is not null)
            {
                return null;
            }
            // Neither the pointer nor the yellow frame of a capture belongs in a game's picture; a Windows lacking either setting keeps its own.
            Put(session, SessionCursor, PutCursorCaptured, false);
            Put(session, SessionBorder, PutBorderRequired, false);
            whyNone = Refused("StartCapture", ((delegate* unmanaged[Stdcall]<nint, int>)ComCalls.Slot(session, StartCapture))(session));
            return whyNone is null ? First(pool, device, context, Deadline.In(limit), limit, out whyNone) : null;
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException)
        {
            // A Windows without the compositor's capture: the caller reads the screen.
            whyNone = $"this Windows lacks the compositor's capture ({error.Message})";
            return null;
        }
        finally
        {
            Closed(session);
            Closed(pool);
            foreach (nint reference in (nint[])[statics, item, interop, direct3D, inspectable, dxgi, context, device])
            {
                ComCalls.Release(reference);
            }
            if (joined)
            {
                RoUninitialize();
            }
        }
    }

    /// <summary>Words naming a call that failed and its HRESULT; null where it succeeded.</summary>
    private static string? Refused(string call, int result) =>
        result >= 0 ? null : string.Create(CultureInfo.InvariantCulture, $"Windows refused {call} (0x{result:X8})");

    /// <summary>The pool's first frame copied out, waited for until <paramref name="until"/>; null where none came, saying why.</summary>
    private static GamePicture? First(nint pool, nint device, nint context, Deadline until, TimeSpan limit, out string? whyNone)
    {
        nint frame = 0;
        int asked;
        while ((asked = ((delegate* unmanaged[Stdcall]<nint, nint*, int>)ComCalls.Slot(pool, TryGetNextFrame))(pool, &frame)) >= 0 && frame == 0)
        {
            if (until.Passed)
            {
                whyNone = string.Create(CultureInfo.InvariantCulture, $"no frame of the window came within {limit.TotalMilliseconds:0} ms");
                return null;
            }
            Thread.Sleep(2);
        }
        whyNone = Refused("TryGetNextFrame", asked);
        nint surface = 0, access = 0, texture = 0, staging = 0;
        try
        {
            Size content;
            Guid textureId = Texture;
            if (frame == 0 || ((delegate* unmanaged[Stdcall]<nint, Size*, int>)ComCalls.Slot(frame, GetContentSize))(frame, &content) < 0
                || ((delegate* unmanaged[Stdcall]<nint, nint*, int>)ComCalls.Slot(frame, GetSurface))(frame, &surface) < 0
                || Marshal.QueryInterface(surface, in DxgiAccess, out access) < 0
                || ((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)ComCalls.Slot(access, GetInterface))(access, &textureId, &texture) < 0)
            {
                return null;
            }
            TextureShape shape;
            ((delegate* unmanaged[Stdcall]<nint, TextureShape*, void>)ComCalls.Slot(texture, GetDesc))(texture, &shape);
            shape = shape with { MipLevels = 1, ArraySize = 1, SampleCount = 1, SampleQuality = 0, Usage = Staging, BindFlags = 0, CpuAccessFlags = CpuReads, MiscFlags = 0 };
            if (((delegate* unmanaged[Stdcall]<nint, TextureShape*, void*, nint*, int>)ComCalls.Slot(device, CreateTexture2D))(device, &shape, null, &staging) < 0)
            {
                return null;
            }
            ((delegate* unmanaged[Stdcall]<nint, nint, nint, void>)ComCalls.Slot(context, CopyResource))(context, staging, texture);
            Mapped mapped;
            if (((delegate* unmanaged[Stdcall]<nint, nint, uint, uint, uint, Mapped*, int>)ComCalls.Slot(context, Map))(context, staging, 0, Read, 0, &mapped) < 0)
            {
                return null;
            }
            try
            {
                int width = Math.Min(content.Width, (int)shape.Width);
                int height = Math.Min(content.Height, (int)shape.Height);
                if (width <= 0 || height <= 0)
                {
                    return null;
                }
                byte[] bgra = new byte[width * height * 4];
                for (int row = 0; row < height; row++)
                {
                    new ReadOnlySpan<byte>((byte*)mapped.Data + ((long)row * mapped.RowPitch), width * 4).CopyTo(bgra.AsSpan(row * width * 4));
                }
                return new GamePicture(width, height, bgra);
            }
            finally
            {
                ((delegate* unmanaged[Stdcall]<nint, nint, uint, void>)ComCalls.Slot(context, Unmap))(context, staging, 0);
            }
        }
        finally
        {
            foreach (nint reference in (nint[])[staging, texture, access, surface])
            {
                ComCalls.Release(reference);
            }
            Closed(frame);
        }
    }

    /// <summary>A Direct3D 11 device of the machine's adapter, else of Windows' software one, as a server with no adapter has.</summary>
    private static int Device(out nint device, out nint context)
    {
        int made = D3D11CreateDevice(0, Hardware, 0, BgraSupport, null, 0, SdkVersion, out device, out _, out context);
        return made >= 0 ? made : D3D11CreateDevice(0, Warp, 0, BgraSupport, null, 0, SdkVersion, out device, out _, out context);
    }

    /// <summary>A WinRT class's activation factory as the interface <paramref name="id"/>.</summary>
    private static int Factory(string name, Guid id, out nint factory)
    {
        factory = 0;
        int made = WindowsCreateString(name, (uint)name.Length, out nint words);
        if (made < 0)
        {
            return made;
        }
        try
        {
            return RoGetActivationFactory(words, in id, out factory);
        }
        finally
        {
            WindowsDeleteString(words);
        }
    }

    /// <summary>A boolean setting of the session's, through the interface <paramref name="id"/> that declares it, where it has it.</summary>
    private static void Put(nint session, Guid id, int slot, bool value)
    {
        if (Marshal.QueryInterface(session, in id, out nint setting) >= 0)
        {
            ((delegate* unmanaged[Stdcall]<nint, byte, int>)ComCalls.Slot(setting, slot))(setting, value ? (byte)1 : (byte)0);
            ComCalls.Release(setting);
        }
    }

    /// <summary>A WinRT object closed, as its resources go only then, and let go of.</summary>
    private static void Closed(nint closable)
    {
        if (closable == 0)
        {
            return;
        }
        if (Marshal.QueryInterface(closable, in Closable, out nint closing) >= 0)
        {
            ((delegate* unmanaged[Stdcall]<nint, int>)ComCalls.Slot(closing, Close))(closing);
            ComCalls.Release(closing);
        }
        ComCalls.Release(closable);
    }

    /// <summary>Windows.Graphics.SizeInt32.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Size
    {
        public int Width;
        public int Height;
    }

    /// <summary>D3D11_TEXTURE2D_DESC.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private record struct TextureShape(uint Width, uint Height, uint MipLevels, uint ArraySize, uint Format, uint SampleCount, uint SampleQuality, uint Usage,
        uint BindFlags, uint CpuAccessFlags, uint MiscFlags);

    /// <summary>D3D11_MAPPED_SUBRESOURCE.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Mapped
    {
        public nint Data;
        public uint RowPitch;
        public uint DepthPitch;
    }

    [LibraryImport("d3d11.dll")]
    private static partial int D3D11CreateDevice(nint adapter, int driver, nint software, uint flags, int* levels, uint count, uint sdk, out nint device, out int level, out nint context);

    [LibraryImport("d3d11.dll")]
    private static partial int CreateDirect3D11DeviceFromDXGIDevice(nint dxgi, out nint device);

    [LibraryImport("combase.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int WindowsCreateString(string text, uint length, out nint words);

    [LibraryImport("combase.dll")]
    private static partial int WindowsDeleteString(nint words);

    [LibraryImport("combase.dll")]
    private static partial int RoGetActivationFactory(nint name, in Guid id, out nint factory);

    [LibraryImport("combase.dll")]
    private static partial int RoInitialize(int kind);

    [LibraryImport("combase.dll")]
    private static partial void RoUninitialize();
}
