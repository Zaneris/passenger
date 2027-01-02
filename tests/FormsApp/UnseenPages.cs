namespace FormsApp;

/// <summary>A web page that no window shows, as an app has it that prints one or reads it: gone to from the control's own thread or from one of the pool's, or put on a form once it is there, with what the app has
/// changed in it.</summary>
internal static class UnseenPages
{
    public const string Own = "own", Pool = "pool", Later = "later", Raises = "raises", Eleven = "version-11";

    public static void Run(string file, string way)
    {
        const int GivesUp = 30000, Stays = 2500;
        if (way == Eleven)
        {
            // As an app asks for the ways of Internet Explorer 11, by its own name.
            const string Emulation = @"Software\Microsoft\Internet Explorer\Main\FeatureControl\FEATURE_BROWSER_EMULATION";
            using Microsoft.Win32.RegistryKey key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(Emulation);
            key.SetValue(Path.GetFileNameWithoutExtension(Application.ExecutablePath) + ".exe", 11001, Microsoft.Win32.RegistryValueKind.DWord);
        }
        using Control nowhere = new();
        using Form form = new() { Text = "Later", ClientSize = new Size(300, 200) };
        using WebBrowser page = new() { Parent = nowhere, Size = new Size(640, 480) };
        int there = 0;
        page.DocumentCompleted += (_, e) =>
        {
            Program.Say($"there {++there}, reads {page.Document?.Body?.InnerText}, as wide as its control {IsAsWide(page)}");
            Program.Say($"its tags {(page.Document?.Body?.OuterHtml.Contains("<BODY", StringComparison.Ordinal) is true ? "in capitals" : "in small letters")}");
            if (way == Raises)
            {
                Raise(page.Document!);
            }
            else if (way != Later)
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
                    Program.Say($"on its form reads {page.Document?.Body?.InnerText}, there {there}, as wide as its control {IsAsWide(page)}");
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

    /// <summary>Whether the page finds itself as wide as its control, but for a scroll bar: an app that makes a picture of a page measures it so.</summary>
    private static bool IsAsWide(WebBrowser page)
    {
        const int Bar = 30;
        return page.Document?.Body?.Parent?.ClientRectangle.Width is { } wide && wide <= page.Width && wide > page.Width - Bar;
    }

    /// <summary>Events an app raises itself: what its handler wrote is read in the next line, but where the page is busy for longer than anyone waits.</summary>
    private static void Raise(HtmlDocument document)
    {
        const int Busy = 5000, Held = 4000;
        string heard = "nothing";
        HtmlElement element = document.CreateElement("button")!, slow = document.CreateElement("button")!;
        document.Body!.AppendChild(element);
        document.Body.AppendChild(slow);
        element.Click += (_, _) => heard = "a click";
        element.RaiseEvent("onclick");
        Program.Say($"raised, heard {heard}");
        heard = "nothing";
        element.InvokeMember("click");
        Program.Say($"called, heard {heard}");
        heard = "nothing";
        document.AttachEventHandler("onclick", (_, _) => heard = "one of the document's");
        element.RaiseEvent("onclick");
        Program.Say($"raised below it, heard {heard}");
        slow.Id = "slow";
        document.InvokeScript("eval", [$"document.getElementById('slow').addEventListener('click', function () {{ var from = Date.now(); while (Date.now() - from < {Busy}); }})"]);
        int late = 0;
        slow.Click += (_, _) => Program.Say($"heard late {++late}");
        System.Diagnostics.Stopwatch takes = System.Diagnostics.Stopwatch.StartNew();
        slow.RaiseEvent("onclick");
        Program.Say($"busy, held {(takes.ElapsedMilliseconds < Held ? "for a while" : "for too long")}, heard {late}");
        After(2 * Busy, Application.ExitThread);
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
