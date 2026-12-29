using System.Runtime.InteropServices;
using Avalonia.Platform;
using Passenger.Win32;
using Rect = Passenger.Win32.Rect;

namespace Passenger.FormsWindows;

/// <summary>Cuts a web view to what of it shows. It is a window or a view of the system's own over all that the program draws, so a control in front of the page's would lie
/// under it, and take no press. On the windows' thread alone.</summary>
internal static unsafe partial class PageCut
{
    private const string X = "libX11.so.6", Shapes = "libXext.so.6", Objc = "/usr/lib/libobjc.dylib", Graphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";

    private static readonly Lazy<nint> Server = new(() => XOpenDisplay(0));

    /// <param name="top">The window it lies in.</param>
    /// <param name="scale">How many of the screen's pixels one of the program's has.</param>
    /// <param name="height">How high the page is.</param>
    /// <param name="parts">What of it shows, from its corner; null for all of it.</param>
    public static void To(IPlatformHandle? view, IPlatformHandle? top, double scale, int height, Rect[]? parts)
    {
        try
        {
            if (view is IAppleWKWebViewPlatformHandle apple)
            {
                OnMac(Send(apple.WKWebView, "superview"), parts, height);
            }
            else if (view is { HandleDescriptor: "XID" } && top is { HandleDescriptor: "XID" } && Server.Value is not 0 and nint server)
            {
                OnX(server, view.Handle, top.Handle, scale, parts);
                if (view is IGtkWebViewPlatformHandle gtk)
                {
                    // What was hidden comes back in GTK's own ground: the page is drawn there only once it is asked for.
                    nint page = gtk.WebKitWebView;
                    WebBridge.OnGtk(() => gtk_widget_queue_draw(page));
                }
            }
        }
        catch (Exception missing) when (missing is DllNotFoundException or EntryPointNotFoundException)
        {
            Failures.Of("a control in front of a web page", missing);
        }
    }

    /// <summary>Cuts the window that holds the page's, or that itself where none does: what is cut out of a window is neither drawn nor pressed, nor is any window in it there.</summary>
    private static void OnX(nint server, nint view, nint top, double scale, Rect[]? parts)
    {
        WindowCut.Part[]? pixels = parts is null ? null
            : [.. parts.Select(part => (Left: (short)Math.Floor(part.Left * scale), Top: (short)Math.Floor(part.Top * scale), Part: part)).Select(each => new WindowCut.Part(each.Left, each.Top, (ushort)(Math.Ceiling(each.Part.Right * scale) - each.Left), (ushort)(Math.Ceiling(each.Part.Bottom * scale) - each.Top)))];
        nint root, holder;
        nint* children = null;
        uint count;
        if (XQueryTree(server, view, &root, &holder, &children, &count) == 0)
        {
            return;
        }
        if (children != null)
        {
            _ = XFree(children);
        }
        const int Bounding = 0;
        Shape(server, holder == top || holder == root ? view : holder, Bounding, pixels);
        _ = XSync(server, 0);
    }

    /// <summary>Has a window of the X server's take presses, and be seen, no further than parts of it; all of it for null.</summary>
    public static void Shape(nint window, WindowCut.Part[]? pressed, WindowCut.Part[]? seen)
    {
        const int Bounding = 0, Input = 2;
        try
        {
            if (Server.Value is not 0 and nint server)
            {
                Shape(server, window, Input, pressed);
                Shape(server, window, Bounding, seen);
                _ = XSync(server, 0);
            }
        }
        catch (Exception missing) when (missing is DllNotFoundException or EntryPointNotFoundException)
        {
            Failures.Of("a window that is partly seen through", missing);
        }
    }

    private static void Shape(nint server, nint window, int kind, WindowCut.Part[]? parts)
    {
        const int Put = 0, InNoOrder = 0;
        if (parts is null)
        {
            XShapeCombineMask(server, window, kind, 0, 0, 0, Put);
            return;
        }
        fixed (WindowCut.Part* all = parts)
        {
            XShapeCombineRectangles(server, window, kind, 0, 0, all, parts.Length, Put, InNoOrder);
        }
    }

    /// <summary>What shows of each view that is cut, for the presses on it, and how high it is.</summary>
    private static readonly Dictionary<nint, (Rect[] Parts, int Height)> Cut = [];

    /// <summary>The classes made here, each of one of Avalonia's or the system's for the views that hold a page.</summary>
    private static readonly Dictionary<nint, nint> Classes = [];

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Spot(double X, double Y);

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Area(double X, double Y, double Width, double Height);

    /// <summary>Lays a mask over the view that holds the page, and has that say of a press beside what shows that it isn't its.</summary>
    private static void OnMac(nint holder, Rect[]? parts, int height)
    {
        if (holder == 0 || (parts is null && !Cut.Remove(holder)))
        {
            return;
        }
        objc_msgSend(holder, sel_registerName("setWantsLayer:"), 1);
        nint layer = Send(holder, "layer");
        if (parts is null)
        {
            objc_msgSend(layer, sel_registerName("setMask:"), 0);
            return;
        }
        Cut[holder] = (parts, height);
        nint own = object_getClass(holder);
        if (!Classes.ContainsValue(own))
        {
            object_setClass(holder, Classes.TryGetValue(own, out nint made) ? made : Classes[own] = Made(own));
        }
        nint path = CGPathCreateMutable(), mask = Send(objc_getClass("CAShapeLayer"), "layer");
        foreach (Rect part in parts)
        {
            CGPathAddRect(path, 0, new Area(part.Left, IsFromTop(holder) ? part.Top : height - part.Bottom, part.Width, part.Height));
        }
        objc_msgSend(mask, sel_registerName("setPath:"), path);
        CGPathRelease(path);
        objc_msgSend(layer, sel_registerName("setMask:"), mask);
    }

    /// <summary>Whether a view counts from its top, as most of a Mac's don't.</summary>
    private static bool IsFromTop(nint view) => (byte)Send(view, "isFlipped") != 0;

    private static nint Made(nint from)
    {
        nint made = objc_allocateClassPair(from, $"PassengerCutPage{Classes.Count}", 0);
        class_addMethod(made, sel_registerName("hitTest:"), (nint)(delegate* unmanaged<nint, nint, Spot, nint>)&OnPress, "@@:{CGPoint=dd}");
        objc_registerClassPair(made);
        return made;
    }

    /// <summary>Whose a press is, given where the view that holds this one has it: nobody's here beside what shows, so it goes on to what the program draws under it.</summary>
    [UnmanagedCallersOnly]
    private static nint OnPress(nint self, nint asked, Spot at)
    {
        Spot here = Turned(self, sel_registerName("convertPoint:fromView:"), at, Send(self, "superview"));
        if (Cut.TryGetValue(self, out (Rect[] Parts, int Height) cut))
        {
            double down = IsFromTop(self) ? here.Y : cut.Height - here.Y;
            if (!Array.Exists(cut.Parts, part => here.X >= part.Left && here.X < part.Right && down >= part.Top && down < part.Bottom))
            {
                return 0;
            }
        }
        return ((delegate* unmanaged<nint, nint, Spot, nint>)class_getMethodImplementation(class_getSuperclass(object_getClass(self)), asked))(self, asked, at);
    }

    private static nint Send(nint to, string what) => objc_msgSend(to, sel_registerName(what));

    [LibraryImport(X)]
    private static partial nint XOpenDisplay(nint name);

    [LibraryImport(X)]
    private static partial int XQueryTree(nint server, nint window, nint* root, nint* holder, nint** children, uint* count);

    [LibraryImport(X)]
    private static partial int XFree(nint* held);

    [LibraryImport(X)]
    private static partial int XSync(nint server, int dropsAll);

    [LibraryImport("libgtk-3.so.0")]
    private static partial void gtk_widget_queue_draw(nint widget);

    [LibraryImport(Shapes)]
    private static partial void XShapeCombineRectangles(nint server, nint window, int kind, int x, int y, WindowCut.Part* parts, int count, int how, int order);

    [LibraryImport(Shapes)]
    private static partial void XShapeCombineMask(nint server, nint window, int kind, int x, int y, nint mask, int how);

    [LibraryImport(Graphics)]
    private static partial nint CGPathCreateMutable();

    [LibraryImport(Graphics)]
    private static partial void CGPathAddRect(nint path, nint turned, Area area);

    [LibraryImport(Graphics)]
    private static partial void CGPathRelease(nint path);

    [LibraryImport(Objc, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint objc_getClass(string name);

    [LibraryImport(Objc, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint sel_registerName(string name);

    [LibraryImport(Objc)]
    private static partial nint object_getClass(nint of);

    [LibraryImport(Objc)]
    private static partial nint object_setClass(nint of, nint to);

    [LibraryImport(Objc)]
    private static partial nint class_getSuperclass(nint of);

    [LibraryImport(Objc)]
    private static partial nint class_getMethodImplementation(nint of, nint what);

    [LibraryImport(Objc, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint objc_allocateClassPair(nint from, string name, nint more);

    [LibraryImport(Objc)]
    private static partial void objc_registerClassPair(nint made);

    [LibraryImport(Objc, StringMarshalling = StringMarshalling.Utf8)]
    private static partial byte class_addMethod(nint to, nint what, nint does, string types);

    [LibraryImport(Objc)]
    private static partial nint objc_msgSend(nint to, nint what);

    [LibraryImport(Objc)]
    private static partial nint objc_msgSend(nint to, nint what, nint with);

    [LibraryImport(Objc, EntryPoint = "objc_msgSend")]
    private static partial Spot Turned(nint to, nint what, Spot at, nint from);
}
