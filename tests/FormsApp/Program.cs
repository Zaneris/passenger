namespace FormsApp;

internal static class Program
{
    private static readonly Lock Writing = new();

    [STAThread]
    private static void Main(string[] arguments)
    {
        const string FormOnceMainEnds = "late", EachColorMode = "modes";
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

    public static void Say(string what)
    {
        lock (Writing)
        {
            Console.Out.WriteLine(what);
            Console.Out.Flush();
        }
    }
}
