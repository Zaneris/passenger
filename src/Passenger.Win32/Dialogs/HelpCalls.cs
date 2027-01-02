namespace Passenger.Win32;

/// <summary>hhctrl's one function: a control's own help is shown (HH_DISPLAY_TEXT_POPUP), and a help file is told to be Windows' alone.</summary>
[Answers(Failed = 0)]
internal static unsafe class HelpCalls
{
    [HandsOn]
    public static nint HtmlHelpW(nint caller, char* file, uint command, [HasText] nint with)
    {
        const uint ShowsText = 0xE, EndsAll = 0x12;
        // HH_POPUP: after its size, the program's instance and the number of a text in it.
        const int TextAt = 24, PlaceAt = 32;
        if (command == ShowsText && with != 0 && *(char**)(with + TextAt) is var words && words != null)
        {
            return HelpText.Show(new string(words), *(Point*)(with + PlaceAt));
        }
        if (command != EndsAll)
        {
            Failures.Tell("a Windows help file (.chm) opens only on Windows, so nothing is shown for it");
        }
        return 0;
    }
}
