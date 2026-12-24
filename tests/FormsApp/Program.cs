namespace FormsApp;

internal static class Program
{
    private static readonly Lock Writing = new();

    [STAThread]
    private static void Main(string[] arguments)
    {
        const string FormOnceMainEnds = "late", EachColorMode = "modes", CallsUnanswered = "unanswered";
        ApplicationConfiguration.Initialize();
        Application.ThreadException += (_, thrown) => Say($"failed {thrown.Exception}");
        if (arguments is [FormOnceMainEnds])
        {
            ManualResetEventSlim ends = new();
            Thread late = new(() => Late(ends));
            late.SetApartmentState(ApartmentState.STA);
            late.Start();
            Say("Main ends");
            ends.Set();
            return;
        }
        if (arguments is [EachColorMode])
        {
            foreach (SystemColorMode mode in Enum.GetValues<SystemColorMode>())
            {
                Application.SetColorMode(mode);
                using Form form = new() { Text = mode.ToString() };
                form.Show();
                Application.DoEvents();
                Say($"{mode} goes on, {(Application.IsDarkModeEnabled ? "dark" : "light")}");
            }
            return;
        }
        if (arguments is [CallsUnanswered])
        {
            Swallows();
            Swallows();
            Asks();
            Asks();
            Say("goes on");
            return;
        }
        Application.Run(new MainForm());
        Say("Main ends");
    }

    /// <summary>Makes nothing of windows until Main is well past its end, as a thread with much to load first.</summary>
    private static void Late(ManualResetEventSlim mainEnds)
    {
        const int WellPast = 1500;
        mainEnds.Wait();
        Thread.CurrentThread.Join(WellPast);
        Application.Run(new Asking { Text = "Late", Name = "late" });
        Say("late ends");
    }

    /// <summary>A function of Windows' that no one answers, called by a program that takes whatever comes of it.</summary>
    [System.Runtime.InteropServices.DllImport("user32", EntryPoint = "PassengerAnswersNoSuchFunction")]
    private static extern int NoSuchFunction();

    /// <summary>Has Windows Forms call one that no one answers: what it gives back is that it isn't there.</summary>
    private static void Asks()
    {
        System.Windows.Forms.VisualStyles.VisualStyleRenderer button = new("BUTTON", 1, 1);
        using Bitmap picture = new(20, 20);
        using Graphics g = Graphics.FromImage(picture);
        button.HitTestBackground(g, new Rectangle(0, 0, 20, 20), new Point(5, 5), System.Windows.Forms.VisualStyles.HitTestOptions.BackgroundSegment);
        Say($"asked, {button.LastHResult:X}");
    }

    private static void Swallows()
    {
        try
        {
            _ = NoSuchFunction();
        }
        catch (EntryPointNotFoundException)
        {
        }
    }

    public static void Say(string what)
    {
        lock (Writing)
        {
            Console.Out.WriteLine(what);
            Console.Out.Flush();
        }
    }
}
