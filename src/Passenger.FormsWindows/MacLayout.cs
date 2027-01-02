using System.Runtime.InteropServices;

namespace Passenger.FormsWindows;

/// <summary>What the keyboard layout a Mac's person types with has on its keys. The system answers only on its first thread, which is the windows'.</summary>
internal static unsafe partial class MacLayout
{
    private const string Carbon = "/System/Library/Frameworks/Carbon.framework/Carbon", Foundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    /// <summary>The character at a place, with Shift or without; none for a key that types nothing or more than one.</summary>
    public static char Typed(uint place, bool withShift)
    {
        const ushort Shown = 3;
        const uint Shift = 2, NoDeadKeys = 1, Room = 4;
        // An input method, as for Japanese, has no layout of its own: this is the one below it.
        nint source = TISCopyCurrentKeyboardLayoutInputSource();
        if (source == 0)
        {
            return '\0';
        }
        try
        {
            nint layout = TISGetInputSourceProperty(source, Property.Value);
            uint dead = 0;
            nuint count = 0;
            char* typed = stackalloc char[(int)Room];
            return layout != 0 && UCKeyTranslate(CFDataGetBytePtr(layout), (ushort)place, Shown, withShift ? Shift : 0, LMGetKbdType(), NoDeadKeys, &dead, Room, &count, typed) == 0 && count == 1 ? typed[0] : '\0';
        }
        finally
        {
            CFRelease(source);
        }
    }

    /// <summary>The name its layout's data is asked by (kTISPropertyUnicodeKeyLayoutData), which the library holds.</summary>
    private static readonly Lazy<nint> Property = new(() => *(nint*)NativeLibrary.GetExport(NativeLibrary.Load(Carbon), "kTISPropertyUnicodeKeyLayoutData"));

    [LibraryImport(Carbon)]
    private static partial nint TISCopyCurrentKeyboardLayoutInputSource();

    [LibraryImport(Carbon)]
    private static partial nint TISGetInputSourceProperty(nint source, nint name);

    [LibraryImport(Carbon)]
    private static partial byte LMGetKbdType();

    [LibraryImport(Carbon)]
    private static partial int UCKeyTranslate(nint layout, ushort place, ushort action, uint with, uint keyboard, uint options, uint* dead, nuint room, nuint* count, char* typed);

    [LibraryImport(Foundation)]
    private static partial nint CFDataGetBytePtr(nint data);

    [LibraryImport(Foundation)]
    private static partial void CFRelease(nint held);
}
