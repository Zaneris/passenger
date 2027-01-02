using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Rendering.Composition;
using Avalonia.Threading;

/// <summary>Loaded by the runtime before Passenger's Main; it does nothing in any other process, and no child inherits it.</summary>
internal static class StartupHook
{
    public static void Initialize()
    {
        string? to = Environment.GetEnvironmentVariable("METER_OUT");
        string[] steps = (Environment.GetEnvironmentVariable("METER_DO") ?? "start").Split(',');
        string scroll = Environment.GetEnvironmentVariable("METER_SCROLL") ?? string.Empty;
        string line = Environment.GetEnvironmentVariable("METER_LINE") ?? "1";
        foreach (string name in (string[])["DOTNET_STARTUP_HOOKS", "METER_OUT", "METER_DO", "METER_SCROLL", "METER_LINE"])
        {
            Environment.SetEnvironmentVariable(name, null);
        }
        if (to is null || Path.GetFileNameWithoutExtension(Environment.ProcessPath) != "Passenger")
        {
            return;
        }
        new Thread(() => Begin(to, steps, scroll, int.Parse(line, CultureInfo.InvariantCulture))) { IsBackground = true, Name = "meter" }.Start();
    }

    /// <summary>Apart, so that no Avalonia type is asked for before the app loaded its own.</summary>
    private static void Begin(string to, string[] steps, string scroll, int line)
    {
        while (!AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == "Avalonia.Controls"))
        {
            Thread.Sleep(1);
        }
        new Meter(to, scroll, line).Run(steps);
    }
}

/// <summary>What is measured inside the app: when its window shows and answers, how long it did not answer, and what a key,
/// a completion list and a scrolled row cost, in time to the frame drawn and in bytes the window's thread allocates.</summary>
internal sealed class Meter(string to, string scroll, int line)
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly DateTime Started = Process.GetCurrentProcess().StartTime;
    private readonly StreamWriter said = new(to, append: true) { AutoFlush = true };
    private Window window = null!;
    private volatile bool beating = true;

    private static double SinceStart => (DateTime.Now - Started).TotalMilliseconds;

    public void Run(string[] steps)
    {
        try
        {
            while (Shown() is null)
            {
                Thread.Sleep(1);
            }
            window = Shown()!;
            while (!Dispatcher.UIThread.Invoke(() => window.IsVisible && ElementComposition.GetElementVisual(window) is not null))
            {
                Thread.Sleep(1);
            }
            Dispatcher.UIThread.InvokeAsync(DrawnAsync).GetAwaiter().GetResult();
            Say("start: window drawn", SinceStart, "ms");
            Dispatcher.UIThread.InvokeAsync(static () => { }, DispatcherPriority.Background).GetAwaiter().GetResult();
            Say("start: window answers", SinceStart, "ms");
            Thread beat = new(Beat) { IsBackground = true, Name = "meter beat" };
            beat.Start();
            if (steps.Contains("open"))
            {
                Opened();
            }
            beating = false;
            beat.Join();
            if (steps.Contains("rest"))
            {
                // Until compare.py has read the memory everything holds once quiet.
                Say("rest", 1, "");
                while (!File.Exists(to + ".go"))
                {
                    Thread.Sleep(100);
                }
            }
            if (steps.Contains("work"))
            {
                Quiet();
                Dispatcher.UIThread.InvokeAsync(WorkAsync).GetAwaiter().GetResult();
            }
            Say("done", 1, "");
        }
        catch (Exception failed)
        {
            Say("failed: " + failed, 0, "");
        }
    }

    /// <summary>The first window Passenger keeps among its own, a headless one too; null before there is one.</summary>
    private static Window? Shown() => AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("Passenger.App.PassengerApp")).FirstOrDefault(t => t is not null) is { } app
        && app.GetProperty("Windows", Any)!.GetValue(null) is System.Collections.IList { Count: > 0 } open ? (Window)open[0]! : null;

    private void Say(string what, double value, string unit)
    {
        lock (said)
        {
            said.WriteLine(JsonSerializer.Serialize(new { what, value = Math.Round(value, 3), unit }));
        }
    }

    /// <summary>The solution opened: its projects listed, its C# ready, what that allocated.</summary>
    private void Opened()
    {
        Until(() => Of(Of(window, "session"), "WorkspaceRead") is Task { IsCompleted: true } && Of(Of(window, "session"), "Workspace") is not null, "the projects to be listed");
        Say("open: projects listed", SinceStart, "ms");
        Until(() => Of(window, "CSharpService") is { } csharp && Of(csharp, "IsReady") is true, "C# to be ready");
        Say("open: C# ready", SinceStart, "ms");
        Say("open: allocated by then", GC.GetTotalAllocatedBytes() / 1048576.0, "MB");
        Say("open: allocated by then on the window's thread", Dispatcher.UIThread.Invoke(GC.GetAllocatedBytesForCurrentThread) / 1048576.0, "MB");
    }

    /// <summary>Asks the window's thread for a turn every 20 ms at the keys' priority: how long the longest wait was, and how
    /// much of the time a key would have waited 100 ms or more.</summary>
    private void Beat()
    {
        double longest = 0;
        double stuck = 0;
        while (beating)
        {
            long asked = Stopwatch.GetTimestamp();
            Dispatcher.UIThread.InvokeAsync(static () => { }, DispatcherPriority.Input).GetAwaiter().GetResult();
            double waited = Stopwatch.GetElapsedTime(asked).TotalMilliseconds;
            longest = Math.Max(longest, waited);
            stuck += waited >= 100 ? waited : 0;
            Thread.Sleep(20);
        }
        Say("open: longest the window did not answer", longest, "ms");
        Say("open: time in waits of 100 ms and more", stuck, "ms");
    }

    /// <summary>No background work for 5 s on end.</summary>
    private void Quiet()
    {
        PropertyInfo pending = Type("Passenger.Core.BackgroundWork").GetProperty("Pending", Any)!;
        long since = Stopwatch.GetTimestamp();
        long began = since;
        while (Stopwatch.GetElapsedTime(since).TotalSeconds < 5)
        {
            if ((int)pending.GetValue(null)! > 0)
            {
                since = Stopwatch.GetTimestamp();
            }
            if (Stopwatch.GetElapsedTime(began).TotalMinutes > 6)
            {
                Say("note: still at work after 6 minutes, measured beside it", 1, "");
                return;
            }
            Thread.Sleep(25);
        }
    }

    private async Task WorkAsync()
    {
        object editor = Of(Of(window, "EditorArea")!, "CodeEditor")!;
        ((InputElement)editor).Focus();
        GoTo(editor, line - 1);
        await Task.Delay(500);
        Press(Key.End);
        Press(Key.Enter);
        await Task.Delay(2000);
        (double idle, double poll) = await IdleAsync();
        Say("idle: allocated in 120 ms", idle, "B");
        await TypedAsync("key in a comment", "// what a plain key costs, typed at an even pace by nobody in particular", idle);
        Press(Key.Enter);
        await Task.Delay(1000);
        await TypedAsync("key in code", "string measured = System.String.Concat(System.Environment.NewLine, System.String.Empty);", idle);
        Press(Key.Escape);
        Press(Key.Enter);
        await Task.Delay(2000);
        await CompletionAsync(poll);
        await Task.Delay(1500);
        Picture("typed");
        await ScrollAsync(idle);
        Picture("scrolled");
    }

    /// <summary>The window as it stands, beside the rows, to look at what was measured.</summary>
    private void Picture(string name)
    {
        using Avalonia.Media.Imaging.RenderTargetBitmap drawn = new(PixelSize.FromSize(window.ClientSize, 1));
        drawn.Render(window);
        drawn.Save($"{to}.{name}.png", new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    }

    /// <summary>What the meter itself allocates in the pause after a key, and in one look at whether a list is open.</summary>
    private async Task<(double Pause, double Poll)> IdleAsync()
    {
        List<double> pauses = [];
        for (int i = 0; i < 20; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            await DrawnAsync();
            await Task.Delay(120);
            pauses.Add(GC.GetAllocatedBytesForCurrentThread() - before);
        }
        long polling = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            _ = Of(Of(window, "Assist")!, "IsCompletionOpen");
            await Task.Delay(1);
        }
        return (Middle(pauses, 0.5), (GC.GetAllocatedBytesForCurrentThread() - polling) / 100.0);
    }

    private async Task TypedAsync(string what, string text, double idle)
    {
        List<double> bytes = [];
        List<double> times = [];
        foreach (char typed in text)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            long at = Stopwatch.GetTimestamp();
            Type(typed);
            await DrawnAsync();
            times.Add(Stopwatch.GetElapsedTime(at).TotalMilliseconds);
            await Task.Delay(120);
            bytes.Add(Math.Max(0, GC.GetAllocatedBytesForCurrentThread() - before - idle));
        }
        Spread(what + ": to the frame drawn", times, "ms");
        Spread(what + ": allocated on the window's thread", bytes.ConvertAll(b => b / 1024), "KB");
    }

    /// <summary>A member list after a dot, ten times: to its frame drawn, and what the window's thread allocates for it.</summary>
    private async Task CompletionAsync(double poll)
    {
        object assist = Of(window, "Assist")!;
        foreach (char typed in "System.Environment")
        {
            Type(typed);
            await Task.Delay(60);
        }
        for (int i = 0; i < 10; i++)
        {
            Press(Key.Escape);
            await Task.Delay(1500);
            long before = GC.GetAllocatedBytesForCurrentThread();
            long at = Stopwatch.GetTimestamp();
            Type('.');
            int polls = 0;
            while (Of(assist, "IsCompletionOpen") is not true && Stopwatch.GetElapsedTime(at).TotalSeconds < 20)
            {
                polls++;
                await Task.Delay(1);
            }
            bool open = Of(assist, "IsCompletionOpen") is true;
            await DrawnAsync();
            double took = Stopwatch.GetElapsedTime(at).TotalMilliseconds;
            long used = GC.GetAllocatedBytesForCurrentThread() - before;
            if (!open)
            {
                Say("note: no completion list opened within 20 s", 1, "");
                continue;
            }
            Say("completion list: to the frame drawn", took, "ms");
            Say("completion list: allocated on the window's thread", (used - polls * poll) / 1024, "KB");
            Press(Key.Escape);
            await Task.Delay(200);
            Press(Key.Back);
        }
    }

    /// <summary>A large file scrolled down by the wheel, three times: each notch to its frame, and what a row that came costs.</summary>
    private async Task ScrollAsync(double idle)
    {
        window.GetType().GetMethod("OpenFile", Any, [typeof(string)])!.Invoke(window, [scroll]);
        await Task.Delay(15000);
        object editor = Of(Of(window, "EditorArea")!, "CodeEditor")!;
        double height = (double)Of(editor, "LineHeight")!;
        for (int pass = 0; pass < 3; pass++)
        {
            GoTo(editor, 0);
            await Task.Delay(2000);
            double from = Offset();
            List<double> times = [];
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int notch = 0; notch < 200; notch++)
            {
                long at = Stopwatch.GetTimestamp();
                Wheel((Control)editor);
                await DrawnAsync();
                times.Add(Stopwatch.GetElapsedTime(at).TotalMilliseconds);
            }
            await Task.Delay(1000);
            double rows = (Offset() - from) / height;
            if (rows < 50)
            {
                Say($"note: 200 notches scrolled only {rows:0} rows", 1, "");
                return;
            }
            Spread("scroll: a notch to its frame", times, "ms");
            Say("scroll: allocated per row on the window's thread", (GC.GetAllocatedBytesForCurrentThread() - before - idle) / rows / 1024, "KB");
            Say("scroll: rows in 200 notches", rows, "rows");
        }

        double Offset() => ((Vector)Of(editor, "ScrollOffset")!).Y;
    }

    /// <summary>Done once what the window's thread changed so far is drawn.</summary>
    private Task DrawnAsync() => ElementComposition.GetElementVisual(window)!.Compositor.RequestCompositionBatchCommitAsync().Rendered;

    private static void GoTo(object editor, int row)
    {
        Type position = Type("Passenger.Text.TextPosition");
        editor.GetType().GetMethod("GoTo", Any, [position])!.Invoke(editor, [Activator.CreateInstance(position, row, 0)]);
    }

    private void Type(char typed)
    {
        Key key = typed switch
        {
            >= 'a' and <= 'z' => Key.A + (typed - 'a'),
            >= 'A' and <= 'Z' => Key.A + (typed - 'A'),
            ' ' => Key.Space,
            '.' => Key.OemPeriod,
            _ => Key.None,
        };
        string text = typed.ToString();
        if (key is Key.None || !Press(key, char.IsUpper(typed) ? RawInputModifiers.Shift : RawInputModifiers.None, text))
        {
            window.PlatformImpl!.Input!(new RawTextInputEventArgs(Keyboard, Now, Root, text));
        }
    }

    /// <summary>A key down and up, as the platform gives them; whether something took it.</summary>
    private bool Press(Key key, RawInputModifiers held = RawInputModifiers.None, string? text = null)
    {
        RawKeyEventArgs down = new(Keyboard, Now, Root, RawKeyEventType.KeyDown, key, held, PhysicalKey.None, text);
        window.PlatformImpl!.Input!(down);
        window.PlatformImpl!.Input!(new RawKeyEventArgs(Keyboard, Now, Root, RawKeyEventType.KeyUp, key, held, PhysicalKey.None, text));
        return down.Handled;
    }

    private void Wheel(Control over)
    {
        Point at = over.TranslatePoint(new Point(over.Bounds.Width / 2, over.Bounds.Height / 2), window)!.Value;
        IInputDevice mouse = (IInputDevice)(Of(window.PlatformImpl!, "MouseDevice") ?? Avalonia.AvaloniaLocator.Current.GetService(typeof(IMouseDevice))!);
        window.PlatformImpl!.Input!(new RawMouseWheelEventArgs(mouse, Now, Root, at, new Vector(0, -1), RawInputModifiers.None));
    }

    private static ulong Now => (ulong)Environment.TickCount64;

    private static IKeyboardDevice Keyboard => (IKeyboardDevice)AvaloniaLocator.Current.GetService(typeof(IKeyboardDevice))!;

    private IInputRoot Root => (IInputRoot)typeof(TopLevel).GetProperty("InputRoot", Any)!.GetValue(window)!;

    private void Spread(string what, List<double> values, string unit)
    {
        Say(what + ", median", Middle(values, 0.5), unit);
        Say(what + ", 95th of 100", Middle(values, 0.95), unit);
        Say(what + ", most", values.Max(), unit);
    }

    private static double Middle(List<double> values, double at) => values.Order().ElementAt(Math.Min(values.Count - 1, (int)(values.Count * at)));

    private static void Until(Func<bool> done, string what)
    {
        long began = Stopwatch.GetTimestamp();
        while (!Dispatcher.UIThread.InvokeAsync(done, DispatcherPriority.Background).GetAwaiter().GetResult())
        {
            if (Stopwatch.GetElapsedTime(began).TotalMinutes > 12)
            {
                throw new TimeoutException("waited 12 minutes for " + what);
            }
            Thread.Sleep(10);
        }
    }

    private static Type Type(string name) =>
        AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(name)).First(t => t is not null)!;

    /// <summary>A property's or a field's value by its name, wherever in the type's line it is declared.</summary>
    private static object? Of(object? from, string name)
    {
        for (Type? type = from?.GetType(); type is not null; type = type.BaseType)
        {
            if (type.GetProperty(name, Any | BindingFlags.DeclaredOnly) is { } property)
            {
                return property.GetValue(from);
            }
            if (type.GetField(name, Any | BindingFlags.DeclaredOnly) is { } field)
            {
                return field.GetValue(from);
            }
        }
        return from is null ? null : throw new MissingMemberException(from.GetType().FullName, name);
    }
}
