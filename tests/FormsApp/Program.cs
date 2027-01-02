namespace FormsApp;

internal static class Program
{
    private static readonly Lock Writing = new();

    /// <summary>What it does once its last form is closed, as many an app saves its settings there.</summary>
    public static Action? After { get; set; }

    [STAThread]
    private static void Main(string[] arguments)
    {
        const string FormOnceMainEnds = "late", EachColorMode = "modes", CallsUnanswered = "unanswered", GetsLess = "less", TypesAway = "types", WindowsPaths = "paths", KeepsInRegistry = "registry", StartsOthers = "starts", StartsAtLogin = "login", AsksManagement = "management", CallsByHand = "hand", ShowsPages = "pages", WindowsInside = "inside";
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
        if (arguments is [Computers.Asked])
        {
            Computers.Say();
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
        if (arguments is ["times"])
        {
            Times.Run();
            return;
        }
        if (arguments is ["activex", { } which, { } how])
        {
            ActiveX.Run(which, how);
            return;
        }
        if (arguments is [TypesAway])
        {
            ByHand.TypesAway();
            return;
        }
        if (arguments is [GetsLess])
        {
            ByHand.GetsLess();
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
        if (arguments is [WindowsPaths])
        {
            Paths();
            return;
        }
        if (arguments is [KeepsInRegistry, { } word])
        {
            Kept.Run(word);
            return;
        }
        if (arguments is [CallsByHand])
        {
            ByHand.Run();
            return;
        }
        if (arguments is [AsksManagement, { } file])
        {
            Managed.Ask(file);
            return;
        }
        if (arguments is [AsksManagement])
        {
            Managed.Empties();
            return;
        }
        const string MakesOfCom = "com", TriesAreas = "areas";
        if (arguments is [TriesAreas])
        {
            Areas.Run();
            return;
        }
        if (arguments is [MakesOfCom])
        {
            Com();
            return;
        }
        if (arguments is ["unseen-page", { } unseen, { } way])
        {
            UnseenPages.Run(unseen, way);
            return;
        }
        if (arguments is [ShowsPages, { } shown])
        {
            WebShown.Run(shown);
            return;
        }
        if (arguments is [StartsAtLogin, { } turned])
        {
            Kept.AtLogin(turned);
            return;
        }
        if (arguments is [StartsOthers, { } what])
        {
            Starts.Run(what);
            return;
        }
        if (arguments is [WindowsInside, .. var look])
        {
            Application.SetColorMode(look is ["dark"] ? SystemColorMode.Dark : SystemColorMode.Classic);
            Application.Run(new Inside());
            return;
        }
        Application.Run(new MainForm());
        After?.Invoke();
        Say("Main ends");
    }

    /// <summary>How long a form takes that takes its time as it is closed, in milliseconds.</summary>
    public const int SlowTime = 2500;

    /// <summary>A form on a thread of its own that takes its time as it is closed.</summary>
    /// <param name="holds">Whether the program goes on until its thread has ended.</param>
    public static void SlowBeside(Action shown, bool holds = false)
    {
        Thread beside = new(() =>
        {
            Form slow = new() { Text = "Slow" };
            slow.Shown += (_, _) => shown();
            slow.FormClosed += (_, _) =>
            {
                Say("slow form closed");
                Thread.Sleep(SlowTime);
            };
            Wakes();
            Application.Run(slow);
        }) { IsBackground = !holds };
        beside.SetApartmentState(ApartmentState.STA);
        beside.Start();
    }

    /// <summary>Has the thread's loop do something again and again, as one does with a clock in it.</summary>
    public static void Wakes() => new System.Windows.Forms.Timer { Interval = 50, Enabled = true }.Tick += (_, _) => { };

    /// <summary>A loop with nothing to show on a thread of its own, as one has that listens for something as long as the program runs.</summary>
    public static void LoopBeside()
    {
        Thread beside = new(() =>
        {
            Application.Run(new ApplicationContext());
            Say("loop beside over");
        });
        beside.SetApartmentState(ApartmentState.STA);
        beside.Start();
    }

    /// <summary>A loop that waits with nothing to show as what opens the next form comes to it, and that a busy machine lets run on only much later.</summary>
    public static void WakesLate()
    {
        using Control hidden = new();
        _ = hidden.Handle;
        ApplicationContext loop = new();
        SynchronizationContext.SetSynchronizationContext(new LateToWake(() => hidden.BeginInvoke(() =>
        {
            Form next = new() { Text = "Next" };
            next.Shown += (_, _) => Say("next shown");
            next.FormClosed += (_, _) => loop.ExitThread();
            next.Show();
        })));
        Application.Run(loop);
        Say("next loop over");
    }

    /// <summary>What .NET asks to wait for a thread in its stead: as it first waits, something comes, and the thread is let run on late.</summary>
    private sealed class LateToWake : SynchronizationContext
    {
        private readonly Action comes;
        private bool came;

        public LateToWake(Action comes)
        {
            this.comes = comes;
            SetWaitNotificationRequired();
        }

        public override int Wait(nint[] waitHandles, bool waitAll, int millisecondsTimeout)
        {
            const int ItsTime = 700;
            if (!came)
            {
                came = true;
                comes();
                Thread.Sleep(ItsTime);
            }
            return WaitHelper(waitHandles, waitAll, millisecondsTimeout);
        }
    }

    /// <summary>As a program does that has much to read before its main form is there.</summary>
    public static void Loads()
    {
        const int ItsTime = 1200;
        Thread.Sleep(ItsTime);
        Next();
    }

    /// <summary>As a program does whose first form asks who it is: another one, in a loop of its own.</summary>
    public static void Next()
    {
        const int ToLookAt = 1500;
        using Form next = new() { Text = "Next" };
        next.Shown += (_, _) =>
        {
            Application.DoEvents();
            Say("next shown");
            Thread.Sleep(ToLookAt);
        };
        Application.Run(next);
        Say("next loop over");
    }

    [System.Runtime.InteropServices.ComImport, System.Runtime.InteropServices.Guid("12345678-0000-0000-C000-000000000046")]
    private class Declared
    {
    }

    /// <summary>Asks for a class of COM's nobody has, each way a program does, and says what making one ends in.</summary>
    private static void Com()
    {
        Guid number = new("12345678-0000-0000-C000-000000000046");
        foreach (Func<Type?> asks in new Func<Type?>[] { () => Type.GetTypeFromCLSID(number), () => Type.GetTypeFromCLSID(number, throwOnError: true), () => System.Runtime.InteropServices.Marshal.GetTypeFromCLSID(number) })
        {
            Type? type = asks();
            try
            {
                Say($"com {type?.FullName} {type?.GUID == number} {type?.IsCOMObject} made {Activator.CreateInstance(type!)}");
            }
            catch (Exception e) when (e is System.Runtime.InteropServices.COMException or ArgumentException or PlatformNotSupportedException or System.Reflection.TargetInvocationException)
            {
                Say($"com {type?.FullName} {type?.GUID == number} {type?.IsCOMObject} {e.GetType().Name} {e.HResult:X8}");
            }
        }
        try
        {
            Say($"com made {new Declared()}");
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or PlatformNotSupportedException)
        {
            Say($"com declared {e.GetType().Name} {e.HResult:X8}");
        }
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

    /// <summary>SHFILEOPSTRUCTW, as programs declare it for .NET.</summary>
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    internal struct Operation
    {
        public nint Owner;
        public uint Kind;
        public string From;
        public string To;
        public ushort Flags;
        public bool Aborted;
        public nint Names;
        public string? Title;
    }

    [System.Runtime.InteropServices.DllImport("shell32", EntryPoint = "SHFileOperationW", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    internal static extern int SHFileOperation(ref Operation operation);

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

    /// <summary>What Windows Forms itself opens and writes by a path, each as an app written for Windows has it.</summary>
    private static void Paths()
    {
        const string Folder = @"C:\Pictures";
        Directory.CreateDirectory(Folder);
        using (Bitmap made = new(7, 5))
        {
            made.Save(Folder + "\\One.png");
        }
        using (FileStream icon = File.Create(@"C:\Pictures\app.ico"))
        {
            SystemIcons.Application.Save(icon);
        }
        Told("a bitmap", () => new Bitmap(@"C:\pictures\ONE.png").Width);
        Told("a picture", () => Image.FromFile(@"\Pictures\One.png").Height);
        Told("an icon", () => new Icon(@"C:\Pictures\app.ico").Width > 0);
        Told("a picture box", () =>
        {
            using PictureBox box = new();
            box.Load(Folder + @"\One.png");
            return box.Image?.Width;
        });
        Told("rich text", () =>
        {
            using RichTextBox box = new() { Text = "kept" };
            // .NET 11.0.1 loses the text of one whose window is only made as it saves.
            box.CreateControl();
            box.SaveFile(Folder + @"\text.txt", RichTextBoxStreamType.PlainText);
            box.Text = string.Empty;
            box.LoadFile(Folder + @"\Text.TXT", RichTextBoxStreamType.PlainText);
            return box.Text;
        });
        Told("My.Computer", () => new Microsoft.VisualBasic.Devices.Computer().FileSystem.GetFileInfo(Folder + @"\one.PNG").FullName);
        Told("beside", () => string.Join(' ', new[] { AppContext.BaseDirectory, AppDomain.CurrentDomain.BaseDirectory, Application.StartupPath }.Select(folder => File.Exists(Path.Combine(folder, "FormsApp.dll")))));
        Told("app data", () => string.Join(' ', new[] { Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData }.Select(folder => Directory.Exists(Environment.GetFolderPath(folder)))));
        Say("paths end");

        static void Told(string what, Func<object?> does)
        {
            try
            {
                Say($"{what}: {does()}");
            }
            catch (Exception e)
            {
                Say($"{what} failed: {e}");
            }
        }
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
        try
        {
            _ = Console.Title;
        }
        catch (PlatformNotSupportedException)
        {
        }
        try
        {
            throw new PlatformNotSupportedException("the program's own, which nobody else tells of");
        }
        catch (PlatformNotSupportedException)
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
