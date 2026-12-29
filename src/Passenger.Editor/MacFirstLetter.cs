using System.Runtime.InteropServices;
using Avalonia.Threading;

namespace Passenger.Editor;

/// <summary>macOS' Korean puts a word's first letter into the text at once and looks whether the caret moved; only where it didn't does it compose from the next letter on, and that
/// first one is left standing apart (ㅎㅏㄴ for 한). A view with no text to tell of never says that it moved. So there the letter is kept from the view, and the same press is given to
/// the input method again, which composes it then. On the windows' thread alone.</summary>
internal static unsafe partial class MacFirstLetter
{
    private const string Objc = "/usr/lib/libobjc.A.dylib";
    private const char FirstLetter = '\u3131', LastLetter = '\u318E';

    /// <summary>Avalonia's own answer to a key; 0 until there is a view of its.</summary>
    private static delegate* unmanaged<nint, nint, nint, void> answers;

    private static bool isAsked, isAskedAgain;

    /// <summary>What was kept, and who types it should it come to nothing the second time.</summary>
    private static (string Letter, Action<string> Types)? kept;

    /// <summary>Comes before Avalonia's view at each key from now on, once there is one.</summary>
    public static void Follow()
    {
        if (answers != null || !OperatingSystem.IsMacOS() || Class("AvnView") is not (not 0 and nint view))
        {
            return;
        }
        nint method = InstanceMethod(view, Selector("keyDown:"));
        if (method != 0)
        {
            answers = (delegate* unmanaged<nint, nint, nint, void>)HaveDo(method, (nint)(delegate* unmanaged<nint, nint, nint, void>)&OnKey);
        }
    }

    /// <summary>Whether a text is such a letter, which is kept then. One that comes the second time too is the view's to type, as is what ends a composition.</summary>
    public static bool Keeps(string text, bool ends, Action<string> types)
    {
        if (isAskedAgain)
        {
            kept = null;
            return false;
        }
        if (!isAsked || ends || text is not [>= FirstLetter and <= LastLetter])
        {
            return false;
        }
        kept = (text, types);
        return true;
    }

    /// <summary>The input method composes: what was kept is in that.</summary>
    public static void Composes() => kept = isAskedAgain ? null : kept;

    [UnmanagedCallersOnly]
    private static void OnKey(nint view, nint name, nint pressed)
    {
        (isAsked, kept) = (true, null);
        answers(view, name, pressed);
        isAsked = false;
        if (kept is null)
        {
            return;
        }
        isAskedAgain = true;
        Send(Send(view, Selector("inputContext")), Selector("handleEvent:"), pressed);
        isAskedAgain = false;
        if (kept is var (letter, types))
        {
            // Nothing may be thrown into macOS.
            Dispatcher.UIThread.Post(() => types(letter), DispatcherPriority.Send);
        }
    }

    [LibraryImport(Objc, EntryPoint = "objc_getClass", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint Class(string name);

    [LibraryImport(Objc, EntryPoint = "sel_registerName", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint Selector(string name);

    [LibraryImport(Objc, EntryPoint = "class_getInstanceMethod")]
    private static partial nint InstanceMethod(nint type, nint selector);

    /// <summary>Has a method do something else from now on, and says what it did.</summary>
    [LibraryImport(Objc, EntryPoint = "method_setImplementation")]
    private static partial nint HaveDo(nint method, nint does);

    [LibraryImport(Objc, EntryPoint = "objc_msgSend")]
    private static partial nint Send(nint to, nint selector);

    [LibraryImport(Objc, EntryPoint = "objc_msgSend")]
    private static partial nint Send(nint to, nint selector, nint with);
}
