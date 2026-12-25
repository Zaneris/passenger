namespace Passenger.Win32;

/// <summary>comdlg32's functions that ask a person with a dialog, and why the last of them could not (CDERR_, CFERR_).</summary>
[Answers]
internal static unsafe class ChooserCalls
{
    private const uint WrongSize = 0x1, NoHook = 0xB;

    [ThreadStatic]
    private static uint error;

    public static uint CommDlgExtendedError() => error;

    public static int ChooseColorW(ColorAsked* asked) =>
        IsAsked(asked != null && asked->Size == sizeof(ColorAsked) && asked->Custom != null, asked != null && (asked->Flags & ColorAsked.HasHook) != 0 && asked->Hook == 0) && ColorChooser.Ask(asked) ? 1 : 0;

    private static bool IsAsked(bool isWhole, bool lacksHook)
    {
        error = !isWhole ? WrongSize : lacksHook ? NoHook : 0;
        return error == 0;
    }
}
