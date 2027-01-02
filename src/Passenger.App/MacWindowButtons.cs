using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Platform;
using static Passenger.App.MacObjC;

namespace Passenger.App;

/// <summary>macOS's own close, minimise and zoom buttons of a window whose title bar Passenger draws: kept in the middle of a
/// bar of any height, where macOS centres them in its own, lower one. They keep the size and the distances the system gives
/// them, which differ with its version and with the SDK the program says it was built with. macOS lays them out again as the
/// window is resized or leaves full screen: they are put right as it says so, and once more when it is done, as a button it is
/// moving takes no other place meanwhile. In full screen they are the system's alone. For the main thread, as AppKit is.</summary>
public sealed unsafe class MacWindowButtons : IDisposable
{
    /// <summary>The first button's left edge, where macOS has it in a bar about as high as Passenger's (an app's with a compact
    /// toolbar), in points.</summary>
    public const double Left = 12;

    private const string Observer = "PassengerWindowButtons";

    /// <summary>NSWindowStyleMask's bit of a window in full screen.</summary>
    private const nint FullScreen = 1 << 14;

    /// <summary>How often the buttons are put right for one change at most.</summary>
    private const int Passes = 5;

    /// <summary>Whose frames each observer hears of.</summary>
    private static readonly Dictionary<nint, MacWindowButtons> Heard = [];

    private readonly nint window;
    private readonly nint observer;

    /// <summary>Where each button's left edge was last put: one that stands elsewhere is where the system has put it since, which
    /// lays them out one at a time.</summary>
    private readonly double[] placed = [double.NaN, double.NaN, double.NaN];

    /// <summary>From where the system has the first button to where it stands here.</summary>
    private double across;

    private double height;
    private bool placing;

    /// <summary>Whether a frame changed while they were being placed, by the placing itself or by macOS, which answers a changed
    /// frame by laying out more of them.</summary>
    private bool changed;

    /// <summary>Whether they are to be looked at again at the run loop's next turn.</summary>
    private bool again;

    private MacWindowButtons(nint window)
    {
        this.window = window;
        observer = Send(Send(ObserverClass(), Selector("alloc")), Selector("init"));
        Heard[observer] = this;
        nint[] buttons = Buttons();
        foreach (nint view in (nint[])[Above(Above(buttons[0])), .. buttons])
        {
            Send(view, Selector("setPostsFrameChangedNotifications:"), true);
            Hear("NSViewFrameDidChangeNotification", view);
        }
        Hear("NSWindowDidResizeNotification", window);
        Hear("NSWindowDidExitFullScreenNotification", window);
    }

    private void Hear(string what, nint of) =>
        Send(Send(Class("NSNotificationCenter"), Selector("defaultCenter")), Selector("addObserver:selector:name:object:"), observer, Selector("framesChanged:"),
            Send(Class("NSString"), Selector("stringWithUTF8String:"), what), of);

    /// <summary>The last button's right edge as last placed, in points from the window's left; 0 before.</summary>
    public double Right { get; private set; }

    /// <summary>Raised where <see cref="Right"/> is another than it was.</summary>
    public event EventHandler? Moved;

    /// <summary>The buttons of a window on macOS's screen; null for any other, and for one that has none.</summary>
    public static MacWindowButtons? Of(Window window) =>
        OperatingSystem.IsMacOS() && window.TryGetPlatformHandle() is { HandleDescriptor: "NSWindow", Handle: var handle } ? Of(handle) : null;

    /// <summary>The buttons of an NSWindow; null where it has none, or they don't lie as a title bar's do.</summary>
    public static MacWindowButtons? Of(nint window) =>
        Send(window, Selector("standardWindowButton:"), (nint)0) is not 0 and var close && Holder(close) != 0 ? new MacWindowButtons(window) : null;

    /// <summary>Puts the buttons in the middle of a bar this high, in points, and keeps them there.</summary>
    public void Place(double bar)
    {
        height = bar;
        Place();
    }

    private void Place()
    {
        if (placing)
        {
            changed = true;
            return;
        }
        if (height <= 0 || (Send(window, Selector("styleMask")) & FullScreen) != 0)
        {
            return;
        }
        nint[] buttons = Buttons();
        if (Holder(buttons[0]) is not (not 0 and var holder))
        {
            return;
        }
        placing = true;
        try
        {
            // Until a pass finds all as it put it; a macOS that never agrees is let be.
            changed = true;
            for (int pass = 0; changed && pass < Passes; pass++)
            {
                changed = false;
                Pass(buttons, holder);
            }
            if (!again && !Enumerable.Range(0, buttons.Length).All(i => SendForRect(buttons[i], Selector("frame")).X == placed[i]))
            {
                // One is being moved as this is heard: looked at again at the run loop's next turn.
                again = true;
                Send(observer, Selector("performSelector:withObject:afterDelay:"), Selector("framesChanged:"), 0, 0.0);
            }
        }
        finally
        {
            placing = false;
        }
    }

    private void Pass(nint[] buttons, nint holder)
    {
        CGRect frame = SendForRect(Above(holder), Selector("frame"));
        Put(holder, new CGRect(0, frame.Height - height, frame.Width, height));
        Put(Above(buttons[0]), new CGRect(0, 0, frame.Width, height));
        double right = 0;
        for (int i = 0; i < buttons.Length; i++)
        {
            CGRect at = SendForRect(buttons[i], Selector("frame"));
            if (i == 0 && at.X != placed[0])
            {
                across = Left - at.X;
            }
            placed[i] = at.X == placed[i] ? at.X : at.X + across;
            Put(buttons[i], at with { X = placed[i], Y = (height - at.Height) / 2 });
            right = placed[i] + at.Width;
        }
        if (right != Right)
        {
            Right = right;
            Moved?.Invoke(this, EventArgs.Empty);
        }
    }

    private static void Put(nint view, CGRect frame)
    {
        if (SendForRect(view, Selector("frame")) != frame)
        {
            Send(view, Selector("setFrame:"), frame);
        }
    }

    private nint[] Buttons() => [.. Enumerable.Range(0, 3).Select(each => Send(window, Selector("standardWindowButton:"), (nint)each)).Where(button => button != 0)];

    private static nint Above(nint view) => view == 0 ? 0 : Send(view, Selector("superview"));

    /// <summary>What holds a window's title bar over its content, which is as high as the system's bar: 0 where a button lies in
    /// none, as in a macOS that arranges them otherwise.</summary>
    private static nint Holder(nint button) =>
        Above(Above(button)) is not 0 and var holder && Above(holder) != 0
        && Marshal.PtrToStringUTF8(ClassName(holder))?.Contains("Titlebar", StringComparison.OrdinalIgnoreCase) == true ? holder : 0;

    private static nint ObserverClass()
    {
        if (Class(Observer) is not 0 and var made)
        {
            return made;
        }
        nint type = AllocateClassPair(Class("NSObject"), Observer, 0);
        // The runtime keeps the types' words for as long as the class lasts, which is as long as the process.
        AddMethod(type, Selector("framesChanged:"), (nint)(delegate* unmanaged<nint, nint, nint, void>)&FramesChanged, Marshal.StringToCoTaskMemUTF8("v@:@"));
        RegisterClassPair(type);
        return type;
    }

    [UnmanagedCallersOnly]
    private static void FramesChanged(nint self, nint selector, nint notification)
    {
        try
        {
            if (Heard.GetValueOrDefault(self) is { } buttons)
            {
                // The run loop's turn comes with no notification.
                buttons.again &= notification != 0;
                buttons.Place();
            }
        }
        catch (Exception error)
        {
            // Nothing managed may leave through AppKit.
            IdeErrors.Report(error);
        }
    }

    public void Dispose()
    {
        if (Heard.Remove(observer))
        {
            Send(Send(Class("NSNotificationCenter"), Selector("defaultCenter")), Selector("removeObserver:"), observer);
            Send(Class("NSObject"), Selector("cancelPreviousPerformRequestsWithTarget:"), observer);
            Send(observer, Selector("release"));
        }
    }
}
