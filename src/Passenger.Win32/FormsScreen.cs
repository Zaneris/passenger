namespace Passenger.Win32;

/// <summary>What a Windows Forms program is told of its screen where its calls of Windows are answered here, said before it
/// makes its first window; a program that says it is built with this file, as the answers are loaded apart from it. Windows
/// tells its own.</summary>
public static class FormsScreen
{
    /// <summary>The longest side a window's messages can carry (WM_SIZE's two 16-bit halves, signed).</summary>
    public const int Longest = short.MaxValue;

    /// <summary>Shared by the program and the answers, which are loaded apart from it.</summary>
    private const string MostData = "Passenger.Forms.MostWindow";

    /// <summary>The longest side a window may have, which Windows Forms holds every form to as it is given a size, where Windows'
    /// is a little over its screen's; null for that. A designer takes any: a form made for a larger screen is drawn whole.</summary>
    public static int? MostWindow
    {
        get => AppContext.GetData(MostData) as int?;
        set => AppContext.SetData(MostData, value);
    }
}
