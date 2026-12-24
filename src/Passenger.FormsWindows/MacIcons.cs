using System.Runtime.InteropServices;
using Passenger.App;
using Passenger.Win32;
using SkiaSharp;

namespace Passenger.FormsWindows;

/// <summary>Icons in macOS's menu bar: a status item each, whose button says every press of it, as the program shows its own menu. Notes
/// aren't shown yet, as macOS takes them from an app bundle alone.</summary>
internal unsafe class MacIcons(Func<int> screenHeight) : TrayIcons
{
    private const string Pressed = "passengerPressed:";

    /// <summary>The icon a button is of, by the button.</summary>
    private static readonly Dictionary<nint, IconKey> Buttons = [];

    private static Func<int> height = () => 0;
    private static nint target;

    private readonly Dictionary<IconKey, (nint Item, nint Button)> items = [];

    public override bool IsThere => true;

    protected static nint Selector(string name) => MacObjC.Selector(name);

    public override void Put(ShownIcon icon)
    {
        nint pool = MacObjC.PoolPush();
        try
        {
            if (!items.TryGetValue(icon.Key, out (nint Item, nint Button) shown))
            {
                items[icon.Key] = shown = Made();
                Buttons[shown.Button] = icon.Key;
                Follow(shown.Button);
            }
            MacObjC.Send(shown.Button, Selector("setToolTip:"), Text(icon.Tip));
            MacObjC.Send(shown.Button, Selector("setImage:"), icon.Picture is { } picture ? Image(picture) : 0);
        }
        finally
        {
            MacObjC.PoolPop(pool);
        }
    }

    /// <summary>A new item in the bar, held until it is taken out, and its button.</summary>
    protected virtual (nint Item, nint Button) Made()
    {
        const double AsWideAsItsPicture = -1;
        nint item = MacObjC.Send(MacObjC.Send(MacObjC.Class("NSStatusBar"), Selector("systemStatusBar")), Selector("statusItemWithLength:"), AsWideAsItsPicture);
        MacObjC.Send(item, Selector("retain"));
        return (item, MacObjC.Send(item, Selector("button")));
    }

    protected virtual void TakeOut(nint item) => MacObjC.Send(MacObjC.Send(MacObjC.Class("NSStatusBar"), Selector("systemStatusBar")), Selector("removeStatusItem:"), item);

    /// <summary>Has a button say each press of any of the mouse's, as it is let go.</summary>
    private void Follow(nint button)
    {
        // NSEventMask of the left, the right and any other button let go.
        const nint LetGo = (1 << 2) | (1 << 4) | (1 << 26);
        height = screenHeight;
        MacObjC.Send(button, Selector("setTarget:"), Target());
        MacObjC.Send(button, Selector("setAction:"), Selector(Pressed));
        MacObjC.Send(button, Selector("sendActionOn:"), LetGo);
    }

    /// <summary>The button of the icon shown last, for a test to press.</summary>
    protected nint LastButton => items.Count == 0 ? 0 : items.Values.Last().Button;

    /// <summary>An object whose one method is told of every press, of a class made for it.</summary>
    private static nint Target()
    {
        if (target == 0)
        {
            nint type = MacObjC.AllocateClassPair(MacObjC.Class("NSObject"), "PassengerStatusItems", 0);
            fixed (byte* types = "v@:@\0"u8)
            {
                MacObjC.AddMethod(type, Selector(Pressed), (nint)(delegate* unmanaged<nint, nint, nint, void>)&OnPressed, (nint)types);
            }
            MacObjC.RegisterClassPair(type);
            target = MacObjC.Send(type, Selector("new"));
        }
        return target;
    }

    [UnmanagedCallersOnly]
    private static void OnPressed(nint self, nint selector, nint button)
    {
        const nint RightUp = 4, OtherUp = 26, Control = 1 << 18;
        if (!Buttons.TryGetValue(button, out IconKey key))
        {
            return;
        }
        nint now = MacObjC.Send(MacObjC.Send(MacObjC.Class("NSApplication"), Selector("sharedApplication")), Selector("currentEvent"));
        nint kind = MacObjC.Send(now, Selector("type"));
        // A press with Control held is the right button's on a Mac.
        PointerButton pressed = kind == RightUp || (MacObjC.Send(now, Selector("modifierFlags")) & Control) != 0 ? PointerButton.Right : kind == OtherUp ? PointerButton.Middle : PointerButton.Left;
        bool twice = pressed == PointerButton.Left && MacObjC.Send(now, Selector("clickCount")) == 2;
        // Below the bar, where a menu has room; macOS counts from the main screen's foot.
        MacObjC.CGRect at = MacObjC.SendForRect(MacObjC.Send(button, Selector("window")), Selector("frame"));
        Heard.IconPressed(key, pressed, twice, new Passenger.Win32.Point((int)at.X, height() - (int)at.Y));
    }

    /// <summary>A picture as high as the bar takes one, in its own colors.</summary>
    private static nint Image(SKBitmap picture)
    {
        const double High = 18;
        using SKData png = picture.Encode(SKEncodedImageFormat.Png, 100);
        nint data = MacObjC.Send(MacObjC.Class("NSData"), Selector("dataWithBytes:length:"), png.Data, (nint)png.Size);
        nint image = MacObjC.Send(MacObjC.Send(MacObjC.Send(MacObjC.Class("NSImage"), Selector("alloc")), Selector("initWithData:"), data), Selector("autorelease"));
        // NSSize is two doubles, as a point is.
        MacObjC.Send(image, Selector("setSize:"), new MacObjC.CGPoint(High * picture.Width / picture.Height, High));
        return image;
    }

    private static nint Text(string text) => MacObjC.Send(MacObjC.Class("NSString"), Selector("stringWithUTF8String:"), text);

    public override void End(IconKey icon)
    {
        if (items.Remove(icon, out (nint Item, nint Button) shown))
        {
            Buttons.Remove(shown.Button);
            TakeOut(shown.Item);
            MacObjC.Send(shown.Item, Selector("release"));
        }
    }

    public override void Note(ShownNote note) => Answers.Log?.Invoke($"a note to the person is not shown on macOS yet: {note.Title}");
}
