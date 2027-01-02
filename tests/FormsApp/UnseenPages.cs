namespace FormsApp;

/// <summary>A web page that no window shows, as an app has it that prints one or reads it: gone to from the control's own thread or from one of the pool's, or put on a form once it is there, with what the app has
/// changed in it.</summary>
internal static class UnseenPages
{
    public const string Own = "own", Pool = "pool", Later = "later";

    public static void Run(string file, string way)
    {
        const int GivesUp = 30000, Stays = 2500;
        using Control nowhere = new();
        using Form form = new() { Text = "Later", ClientSize = new Size(300, 200) };
        using WebBrowser page = new() { Parent = nowhere };
        int there = 0;
        page.DocumentCompleted += (_, e) =>
        {
            Program.Say($"there {++there}, reads {page.Document?.Body?.InnerText}");
            if (way != Later)
            {
                Application.ExitThread();
            }
            else if (there == 1)
            {
                page.Document!.Body!.InnerText = "changed";
                (page.Parent, page.Dock) = (form, DockStyle.Fill);
                form.Show();
                After(Stays, () =>
                {
                    Program.Say($"on its form reads {page.Document?.Body?.InnerText}, there {there}");
                    Application.ExitThread();
                });
            }
        };
        After(GivesUp, () =>
        {
            Program.Say("given up");
            Application.ExitThread();
        });
        if (way == Pool)
        {
            ThreadPool.UnsafeQueueUserWorkItem(_ => page.Navigate(file), null);
        }
        else
        {
            page.Navigate(file);
        }
        Application.Run();
        Program.Say("ends");
    }

    private static void After(int milliseconds, Action does)
    {
        System.Windows.Forms.Timer timer = new() { Interval = milliseconds };
        timer.Tick += (_, _) =>
        {
            timer.Dispose();
            does();
        };
        timer.Start();
    }
}
