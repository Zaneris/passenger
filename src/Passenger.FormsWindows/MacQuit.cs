using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Input;
using Passenger.Win32;
using Passenger.WindowsForms;

namespace Passenger.FormsWindows;

/// <summary>What of a Mac's own menu and its keys an app made for Windows has a say in. Asked on the windows' thread alone.</summary>
internal static unsafe partial class MacQuit
{
    private const string Objc = "/usr/lib/libobjc.dylib";

    /// <summary>The two keys of a Mac's own menu that an app may have itself, as Control: Q quits and H hides.</summary>
    public const int Quits = 'Q', Hides = 'H';

    /// <summary>Whether macOS asks because the person signs out, restarts or shuts down: the event it asks by says why (kAEQuitReason). By the menu there is none, and the Dock's says nothing.</summary>
    public static bool IsSession()
    {
        const nint Why = 0x7768793F;
        const uint ShutDown = 0x73687574, Restart = 0x72657374, SignOut = 0x726C676F;
        if (!OperatingSystem.IsMacOS())
        {
            return false;
        }
        nint asked = Send(Send(objc_getClass("NSAppleEventManager"), "sharedAppleEventManager"), "currentAppleEvent");
        nint reason = asked == 0 ? 0 : Send(asked, sel_registerName("attributeDescriptorForKeyword:"), Why);
        return reason != 0 && (uint)Send(reason, "enumCodeValue") is ShutDown or Restart or SignOut;
    }

    public static void Hide() => Ask("hide:");

    /// <summary>The app's menu, as every Mac app has it, in the person's language: Avalonia's own is about Avalonia, and its Quit does nothing here.</summary>
    public static NativeMenu Menu()
    {
        return new NativeMenu
        {
            Item(BoxWords.MenuAbout, null, () => Ask("orderFrontStandardAboutPanel:")), new NativeMenuItemSeparator(),
            Item(BoxWords.MenuHide, new KeyGesture(Key.H, KeyModifiers.Meta), Hide), Item(BoxWords.MenuHideOthers, new KeyGesture(Key.H, KeyModifiers.Meta | KeyModifiers.Alt), () => Ask("hideOtherApplications:")),
            Item(BoxWords.MenuShowAll, null, () => Ask("unhideAllApplications:")), new NativeMenuItemSeparator(),
            Item(BoxWords.MenuQuit, new KeyGesture(Key.Q, KeyModifiers.Meta), () => Quitting.Quit()),
        };

        static NativeMenuItem Item(string words, KeyGesture? keys, Action does)
        {
            NativeMenuItem item = new(BoxWords.With(words, Starting.Title)) { Gesture = keys };
            item.Click += (_, _) => does();
            return item;
        }
    }

    private static void Ask(string what) => Send(Program, sel_registerName(what), 0);

    /// <summary>Has the window with the keys hear Command with Q and H before the menu does, as the app may have a shortcut of its own there. Where it takes neither, they do what
    /// they do in every app (<see cref="WindowSystem.LeftOver"/>). Control with Tab or a function key, by which tab pages and the windows within one are gone through, macOS would keep
    /// for going through its own parts of a window, of which there are none.</summary>
    public static void KeysFirst()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }
        nint view = objc_getClass("AvnView"), asks = sel_registerName("performKeyEquivalent:");
        if (view == 0 || class_addMethod(view, asks, (nint)(delegate* unmanaged<nint, nint, nint, byte>)&OnKey, "c@:@") == 0)
        {
            Failures.Tell("Command with Q quits before the app hears of it: Avalonia's view takes a Mac's keys in another way now");
        }
    }

    [UnmanagedCallersOnly]
    private static byte OnKey(nint view, nint asks, nint pressed)
    {
        const nint KeyDown = 10, Shift = 0x020000, Control = 0x040000, Command = 0x100000, All = 0x1E0000;
        nint held = Send(pressed, "modifierFlags") & All;
        if (Send(pressed, "type") == KeyDown && ((held == Command && Marshal.PtrToStringUTF8(Send(Send(pressed, "charactersIgnoringModifiers"), "UTF8String")) is "q" or "h")
            || ((held & ~Shift) == Control && KeySigns.StaysControl(KeyPlaces.KeyAtMacs((uint)Send(pressed, "keyCode"), MacLayout.Typed)))))
        {
            Send(view, sel_registerName("keyDown:"), pressed);
            return 1;
        }
        // What every view does with it.
        return ((delegate* unmanaged<nint, nint, nint, byte>)class_getMethodImplementation(objc_getClass("NSView"), asks))(view, asks, pressed);
    }

    private static nint Program => Send(objc_getClass("NSApplication"), "sharedApplication");

    private static nint Send(nint to, string what) => Send(to, sel_registerName(what));

    [LibraryImport(Objc, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint objc_getClass(string name);

    [LibraryImport(Objc, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint sel_registerName(string name);

    [LibraryImport(Objc, StringMarshalling = StringMarshalling.Utf8)]
    private static partial byte class_addMethod(nint to, nint name, nint does, string types);

    [LibraryImport(Objc)]
    private static partial nint class_getMethodImplementation(nint of, nint name);

    [LibraryImport(Objc, EntryPoint = "objc_msgSend")]
    private static partial nint Send(nint to, nint what);

    [LibraryImport(Objc, EntryPoint = "objc_msgSend")]
    private static partial nint Send(nint to, nint what, nint with);
}
