using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Passenger.App;

/// <summary>Each window's input context on Windows, one for as long as the window stands. Avalonia takes a window's context off as a
/// text field in it loses the keys, and makes the window a new one as one gets them again, letting go of none
/// (AvaloniaUI/Avalonia#22958): a user object lost at every menu opened over the code, of the 10,000 Windows gives a
/// program. With its own there it makes none; the thread's default would not do, as Avalonia moves its caret for the
/// input method only where the context is another one than the last. To go with an Avalonia that keeps its own. UI thread
/// only.</summary>
public static partial class InputContexts
{
    private const string Imm32 = "imm32.dll";
    private const string User32 = "user32.dll";

    /// <summary>The context made for each window.</summary>
    private static readonly Dictionary<nint, nint> made = [];

    public static void Install()
    {
        if (OperatingSystem.IsWindows())
        {
            // Posted, so it lands between Avalonia's taking off and looking, both posted, for the window active then as those are.
            InputElement.TextInputMethodClientRequestedEvent.AddClassHandler<TopLevel>((top, _) => top.Dispatcher.Post(() => GiveBack(GetActiveWindow())),
                RoutingStrategies.Tunnel, handledEventsToo: true);
        }
    }

    /// <summary>Gives a window of this thread's its own context, made the first time.</summary>
    public static void GiveBack(nint window)
    {
        if (window == 0)
        {
            return;
        }
        if (!made.TryGetValue(window, out nint own))
        {
            LetGo();
            own = ImmCreateContext();
            if (own == 0)
            {
                return;
            }
            made[window] = own;
        }
        ImmAssociateContext(window, own);
    }

    /// <summary>Lets go of the contexts of windows that are gone.</summary>
    private static void LetGo()
    {
        foreach (nint gone in made.Keys.Where(window => IsWindow(window) == 0).ToList())
        {
            ImmDestroyContext(made[gone]);
            made.Remove(gone);
        }
    }

    [LibraryImport(User32)]
    private static partial nint GetActiveWindow();

    [LibraryImport(User32)]
    private static partial int IsWindow(nint window);

    [LibraryImport(Imm32)]
    private static partial nint ImmCreateContext();

    [LibraryImport(Imm32)]
    private static partial int ImmDestroyContext(nint context);

    [LibraryImport(Imm32)]
    private static partial nint ImmAssociateContext(nint window, nint context);
}
