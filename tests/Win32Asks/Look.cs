using System.Runtime.InteropServices;
using Passenger.Inspector.WinForms;

namespace Win32Asks;

/// <summary>A form of the controls whose edges Windows draws round their windows, with scroll bars of its own: how an app shows it
/// on Windows' screen, which the designer's drawing of it (<see cref="ControlDrawing"/>) is held to.</summary>
public partial class Look : Form
{
    /// <summary>PW_RENDERFULLCONTENT: the window as the desktop composes it, at its own scale whatever the screen's.</summary>
    private const uint Composed = 2;

    public Look() => InitializeComponent();

    /// <summary>Shown as one of a person's windows that is not in front: with no caret and nothing focused.</summary>
    protected override bool ShowWithoutActivation => true;

    [LibraryImport("user32.dll")]
    private static partial int PrintWindow(nint window, nint device, uint flags);

    /// <summary>The form as the screen shows it, what its frame holds, in a folder; where no screen does, as the designer draws
    /// it.</summary>
    public static void Picture(string into)
    {
        const int Settled = 1500, Step = 50;
        using Look look = new() { StartPosition = FormStartPosition.Manual, Location = new Point(40, 40), ShowInTaskbar = false };
        look.Show();
        for (int waited = 0; waited < (OperatingSystem.IsWindows() ? Settled : Step); waited += Step)
        {
            Application.DoEvents();
            Thread.Sleep(Step);
        }
        using Bitmap window = new(look.Width, look.Height);
        Point client = look.PointToScreen(Point.Empty) - new Size(look.Location);
        using (Graphics g = Graphics.FromImage(window))
        {
            if (OperatingSystem.IsWindows())
            {
                nint device = g.GetHdc();
                PrintWindow(look.Handle, device, Composed);
                g.ReleaseHdc(device);
            }
            else
            {
                ControlDrawing.Client(g, look, client);
            }
        }
        using Bitmap picture = window.Clone(new Rectangle(client, look.ClientSize + ControlDrawing.BarsOf(look)), window.PixelFormat);
        picture.Save(Path.Combine(into, "look.png"));
    }
}
