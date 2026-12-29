using System.Runtime.InteropServices;

namespace Passenger.Win32;

/// <summary>oleacc and uiautomationcore, by which Windows Forms gives its accessible objects to who reads the screen and tells of what changes in them: it does the
/// second only while somebody listens.</summary>
[Answers(Failed = Results.Failed)]
internal static unsafe class ReaderCalls
{
    /// <summary>What WM_GETOBJECT comes to for a window that gave an object: any number but 0.</summary>
    private const nint Taken = 1;

    public static int UiaClientsAreListening() => ScreenReader.Listens ? 1 : 0;

    public static nint UiaReturnRawElementProvider(nint window, nint w, nint l, nint provider)
    {
        ScreenReader.Give(provider);
        return provider == 0 ? 0 : Taken;
    }

    public static nint LresultFromObject(Guid* face, nint w, nint unknown)
    {
        ScreenReader.Give(unknown);
        return unknown == 0 ? 0 : Taken;
    }

    public static int UiaDisconnectProvider(nint provider) => Results.Ok;

    /// <summary>What the system says of a window beside its program: nothing here, as a window's place and words are read from it.</summary>
    public static int UiaHostProviderFromHwnd(nint window, nint* made)
    {
        *made = 0;
        return Results.Ok;
    }

    public static int UiaRaiseAutomationEvent(nint provider, int what)
    {
        const int LiveRegionChanged = 20024;
        if (what == LiveRegionChanged && provider != 0 && Desk.Of(Desk.Active) is { } window)
        {
            // A label whose words a person is to hear as they change, wherever the keys are.
            Marshal.AddRef(provider);
            using Speaker? label = Speaker.Of(provider);
            if (label?.Name is { Length: > 0 } words)
            {
                WindowSystem.It?.Announce(window.Handle, words, label.IsUrgent);
            }
        }
        return Changed();
    }

    public static int UiaRaiseAutomationPropertyChangedEvent(nint provider, int property, IWindowAccessible.Which before, IWindowAccessible.Which now) => Changed();

    public static int UiaRaiseStructureChangedEvent(nint provider, int how, int* part, int count) => Changed();

    /// <summary>What a program has a reader say, as it is written.</summary>
    public static int UiaRaiseNotificationEvent(nint provider, int kind, int how, nint words, nint about)
    {
        const int MostRecent = 1;
        if (words != 0 && Desk.Of(Desk.Active) is { } window)
        {
            WindowSystem.It?.Announce(window.Handle, Marshal.PtrToStringBSTR(words), isUrgent: how <= MostRecent);
        }
        return Results.Ok;
    }

    /// <summary>What changed is read with the window it is in, which is the one in front for nearly all that changes with nothing drawn.</summary>
    private static int Changed()
    {
        if (Desk.Of(Desk.Active) is { } window)
        {
            ScreenReader.Drawn(window);
        }
        return Results.Ok;
    }
}
