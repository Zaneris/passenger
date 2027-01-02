namespace Passenger.Win32;

/// <summary>comdlg32's functions that ask a person with a dialog, and why the last of them could not (CDERR_, CFERR_).</summary>
[Answers]
internal static unsafe class ChooserCalls
{
    private const uint WrongSize = 0x1, NoHook = 0xB, MostUnderLeast = 0x2002;

    [ThreadStatic]
    private static uint error;

    /// <summary>Why the last dialog asked for on this thread could not be; 0 where it could.</summary>
    internal static uint Error { get => error; set => error = value; }

    public static uint CommDlgExtendedError() => error;

    [HandsOn]
    public static int ChooseColorW(ColorAsked* asked) =>
        IsAsked(asked != null && asked->Size == sizeof(ColorAsked) && asked->Custom != null, asked != null && (asked->Flags & ColorAsked.HasHook) != 0 && asked->Hook == 0) && ColorChooser.Ask(asked) ? 1 : 0;

    [HandsOn]
    public static int ChooseFontW(FontAsked* asked)
    {
        bool isWhole = asked != null && asked->Size == sizeof(FontAsked) && asked->Font != null;
        if (!IsAsked(isWhole, isWhole && (asked->Flags & FontAsked.HasHook) != 0 && asked->Hook == 0))
        {
            return 0;
        }
        if ((asked->Flags & FontAsked.HasLimits) != 0 && asked->Most < asked->Least)
        {
            error = MostUnderLeast;
            return 0;
        }
        return FontChooser.Ask(asked) ? 1 : 0;
    }

    private static bool IsAsked(bool isWhole, bool lacksHook)
    {
        error = !isWhole ? WrongSize : lacksHook ? NoHook : 0;
        return error == 0;
    }
}
