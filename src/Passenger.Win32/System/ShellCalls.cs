namespace Passenger.Win32;

/// <summary>What Windows Forms asks of the shell, the desktop's compositor, an input method, a screen reader and the session: none
/// is here, as a host of designs speaks to none, so each is answered as where there is none.</summary>
[Answers(Failed = Results.Failed)]
internal static unsafe class ShellCalls
{
    [Same]
    public static void DragAcceptFiles(nint window, int accept)
    {
    }

    [Same]
    public static int SHAutoComplete(nint window, uint flags) => Results.Ok;

    [Same]
    public static nint ImmAssociateContext(nint window, nint context) => 0;

    public static nint ImmGetContext(nint window) => 0;

    [Same]
    public static nint ImmCreateContext() => 0;

    public static int ImmReleaseContext(nint window, nint context) => 1;

    public static int ImmGetOpenStatus(nint context) => 0;

    public static void InitCommonControls()
    {
    }

    public static int InitCommonControlsEx(void* which) => 1;

    /// <summary>How the system frames a window is its own affair, but one that asks for a dark title bar is dark itself, which what the
    /// layer shows over it goes by.</summary>
    public static int DwmSetWindowAttribute(nint window, uint attribute, void* value, uint size)
    {
        const uint DarkTitleBefore = 19, DarkTitle = 20;
        if (attribute is DarkTitle or DarkTitleBefore && value != null && size >= sizeof(int) && Desk.Of(window) is { } titled)
        {
            titled.IsDark = *(int*)value != 0;
        }
        else
        {
            Failures.Same($"{nameof(DwmSetWindowAttribute)} of {attribute}");
        }
        return Results.Ok;
    }

    [Same]
    public static int DwmGetWindowAttribute(nint window, uint attribute, void* value, uint size) => Results.InvalidArgument;

    [Same]
    public static int WTSRegisterSessionNotification(nint window, uint flags) => 1;

    public static int WTSUnRegisterSessionNotification(nint window) => 1;

    [Same]
    public static nint LresultFromObject(Guid* face, nint w, nint unknown) => 0;

    public static int UiaDisconnectProvider(nint provider) => Results.Ok;

    public static int UiaClientsAreListening() => 0;

    [Same]
    public static nint UiaReturnRawElementProvider(nint window, nint w, nint l, nint provider) => 0;
}
