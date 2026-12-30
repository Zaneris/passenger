using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace Passenger.Editor;

/// <summary>macOS hears that a word is no longer composed only from a window that has the keys (#3745). Avalonia tells it once they are gone, for another window or another program, so the
/// input method keeps the word and brings it as they come back: typed again, or composed further. So it is told once more then, before a key is. On the windows' thread alone.</summary>
internal static partial class MacHalfWords
{
    private const string Objc = "/usr/lib/libobjc.A.dylib";

    /// <summary>Whether a window lost the keys with a word half composed, which the input method has still.</summary>
    private static readonly AttachedProperty<bool> KeptProperty = AvaloniaProperty.RegisterAttached<WindowBase, bool>("Kept", typeof(MacHalfWords));

    public static void Follow() => WindowBase.IsActiveProperty.Changed.AddClassHandler<WindowBase>((window, _) =>
    {
        if (window.IsActive && window.GetValue(KeptProperty))
        {
            window.ClearValue(KeptProperty);
            if (window.TryGetPlatformHandle() is { HandleDescriptor: "NSWindow" } shown)
            {
                Forget(shown.Handle);
            }
        }
    });

    /// <summary>A field's word was finished. As the keys go elsewhere in its window, macOS hears of that.</summary>
    public static void Finished(Visual field)
    {
        TopLevel? holds = TopLevel.GetTopLevel(field);
        while (holds is PopupRoot { ParentTopLevel: { } under })
        {
            holds = under;
        }
        if (holds is WindowBase { IsActive: false } window)
        {
            window.SetValue(KeptProperty, true);
        }
    }

    private static void Forget(nint window) => Send(Send(Send(window, Selector("firstResponder")), Selector("inputContext")), Selector("discardMarkedText"));

    [LibraryImport(Objc, EntryPoint = "sel_registerName", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint Selector(string name);

    [LibraryImport(Objc, EntryPoint = "objc_msgSend")]
    private static partial nint Send(nint to, nint selector);
}
