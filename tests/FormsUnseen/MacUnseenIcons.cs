using System.Globalization;
using System.Runtime.InteropServices;
using Avalonia.Headless;
using Avalonia.Input;
using Passenger.App;
using Passenger.FormsWindows;
using Passenger.Win32;

namespace FormsUnseen;

/// <summary>macOS's icons with a button that is in no window in place of the menu bar's, so nothing of them is seen: their pictures, and
/// presses made of the system's own events, which the button hands on as the bar's does.</summary>
internal sealed partial class MacUnseenIcons() : MacIcons(() => ScreenHeight)
{
    private const int ScreenHeight = 1000;
    private const string CoreGraphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics", AppKit = "/System/Library/Frameworks/AppKit.framework/AppKit", Runtime = "/usr/lib/libobjc.A.dylib";

    [LibraryImport(CoreGraphics)]
    private static partial nint CGEventCreateMouseEvent(nint source, uint type, double x, double y, uint button);

    [LibraryImport(CoreGraphics)]
    private static partial void CGEventSetIntegerValueField(nint made, uint field, long value);

    [LibraryImport(CoreGraphics)]
    private static partial void CGEventSetFlags(nint made, ulong flags);

    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")]
    private static partial nint Next(nint app, nint selector, ulong mask, nint until, nint mode, [MarshalAs(UnmanagedType.U1)] bool takes);

    protected override (nint Item, nint Button) Made()
    {
        NativeLibrary.Load(AppKit);
        MacObjC.Send(MacObjC.Class("NSApplication"), Selector("sharedApplication"));
        nint button = MacObjC.Send(MacObjC.Send(MacObjC.Class("NSButton"), Selector("alloc")), Selector("init"));
        return (button, button);
    }

    protected override void TakeOut(nint item)
    {
    }

    /// <summary>Lets a button of the mouse go over the icon shown last: "Left", "Right", "Middle", or "Control" for a left press with that key
    /// held.</summary>
    public string Press(string button, bool twice)
    {
        const uint LeftUp = 2, RightUp = 4, OtherUp = 26, ClickState = 1, MiddleButton = 2;
        const ulong Control = 1 << 18, Any = ulong.MaxValue;
        if (LastButton == 0)
        {
            return "no icon is there";
        }
        nint pool = MacObjC.PoolPush();
        try
        {
            nint made = CGEventCreateMouseEvent(0, button switch { "Right" => RightUp, "Middle" => OtherUp, _ => LeftUp }, 0, 0, button switch { "Right" => 1u, "Middle" => MiddleButton, _ => 0u });
            CGEventSetIntegerValueField(made, ClickState, twice ? 2 : 1);
            CGEventSetFlags(made, button == "Control" ? Control : 0);
            nint app = MacObjC.Send(MacObjC.Class("NSApplication"), Selector("sharedApplication")), mode = MacObjC.Send(MacObjC.Class("NSString"), Selector("stringWithUTF8String:"), "kCFRunLoopDefaultMode");
            // The event taken off the queue is the current one, by which a press is told.
            MacObjC.Send(app, Selector("postEvent:atStart:"), MacObjC.Send(MacObjC.Class("NSEvent"), Selector("eventWithCGEvent:"), made), 1);
            Next(app, Selector("nextEventMatchingMask:untilDate:inMode:dequeue:"), Any, 0, mode, takes: true);
            MacObjC.Send(LastButton, Selector("sendAction:to:"), MacObjC.Send(LastButton, Selector("action")), MacObjC.Send(LastButton, Selector("target")));
            return "done";
        }
        finally
        {
            MacObjC.PoolPop(pool);
        }
    }

    /// <summary>Whether macOS has given the icons their place in the bar; until then it says they are at the screen's foot.</summary>
    public bool AreInBar { get; set; } = true;

    /// <summary>How far to the right of their place they are.</summary>
    public int Moved { get; set; }

    protected override MacObjC.CGRect FrameOf(IconKey icon)
    {
        const int Left = 1500, Width = 30, Height = 24;
        return AreInBar ? new MacObjC.CGRect(Left + Moved, ScreenHeight - Height, Width, Height) : new MacObjC.CGRect(0, 0, Width, Height);
    }

    /// <summary>What a person does with the note that is shown, and what it is: "said", "press", "over" as the mouse comes on it, "away" as it goes, "picture" into a file.</summary>
    public string OfNote(string does, string? file)
    {
        if (Told is not { IsVisible: true } note)
        {
            return "no note";
        }
        Avalonia.Point middle = new(note.Width / 2, note.Height / 2);
        switch (does)
        {
            case "press":
                note.MouseMove(middle);
                note.MouseDown(middle, MouseButton.Left);
                note.MouseUp(middle, MouseButton.Left);
                break;
            case "picture":
                note.CaptureRenderedFrame()?.Save(file!, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
                break;
            case "over":
                note.MouseMove(middle);
                break;
            case "away":
                note.MouseMove(new Avalonia.Point(-1, -1));
                break;
        }
        return does != "said" ? "done" : string.Create(CultureInfo.InvariantCulture, $"{note.Title} at {note.Position.X},{note.Position.Y},{(int)note.Width},{(int)note.Height}{(note.IsActive ? " with the keys" : "")}");
    }

    /// <summary>What the icon shown last says under the mouse, and whether it has a picture macOS can draw.</summary>
    public string Said()
    {
        nint image = MacObjC.Send(LastButton, Selector("image")), tip = MacObjC.Send(MacObjC.Send(LastButton, Selector("toolTip")), Selector("UTF8String"));
        return LastButton == 0 ? "no icon is there" : $"{Marshal.PtrToStringUTF8(tip)} {(image != 0 && (MacObjC.Send(image, Selector("isValid")) & 1) == 1 ? "drawn" : "with no picture")}";
    }
}
