namespace Passenger.Win32;

/// <summary>What a Windows Forms program is told of its screen where its calls of Windows are answered here, said before it
/// makes its first window; a program that says it is built with this file, as the answers are loaded apart from it. Windows
/// tells its own.</summary>
public static class FormsScreen
{
    /// <summary>The longest side a window's messages can carry (WM_SIZE's two 16-bit halves, signed).</summary>
    public const int Longest = short.MaxValue;

    /// <summary>Shared by the program and the answers, which are loaded apart from it.</summary>
    private const string MostData = "Passenger.Forms.MostWindow", ScaleData = "Passenger.Forms.Scale", FineData = "Passenger.Forms.SavesFine";

    /// <summary>The longest side a window may have, which Windows Forms holds every form to as it is given a size, where Windows'
    /// is a little over its screen's; null for that. A designer takes any: a form made for a larger screen is drawn whole.</summary>
    public static int? MostWindow
    {
        get => AppContext.GetData(MostData) as int?;
        set => AppContext.SetData(MostData, value);
    }

    /// <summary>How many pixels each unit is drawn with: the layout stays Windows' at 96 DPI, and what is drawn from then on is as
    /// fine as the screen it is shown on.</summary>
    public static float Scale
    {
        get => AppContext.GetData(ScaleData) is float scale ? scale : 1;
        set => AppContext.SetData(ScaleData, value);
    }

    /// <summary>Whether a picture saved now keeps each pixel it was drawn with, more than one to a unit where <see cref="Scale"/> is:
    /// a designer's own frame, on its way to the window that shows it. What an app saves is as large as the app made it, as on
    /// Windows.</summary>
    public static bool SavesFine
    {
        get => AppContext.GetData(FineData) is true;
        set => AppContext.SetData(FineData, value);
    }
}
