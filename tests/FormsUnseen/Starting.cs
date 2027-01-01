using System.Globalization;
using System.IO.Pipes;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Input.Raw;
using Avalonia.Input.TextInput;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Passenger.FormsWindows;
using Passenger.Win32;
using PixelFormat = Avalonia.Platform.PixelFormat;
using Point = Avalonia.Point;
using Rect = Avalonia.Rect;
using Window = Avalonia.Controls.Window;

namespace FormsUnseen;

/// <summary>What passenger-forms starts to show a program's windows: on no screen, and driven through the pipe a variable names.</summary>
public static class Starting
{
    private const string PipeVariable = "PASSENGER_UNSEEN_PIPE";

    public static void Start()
    {
        // Avalonia's dispatcher is of the first thread that asks for it, never the pipe's: that is followed once the windows' own has it.
        TaskCompletionSource stands = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Window.WindowOpenedEvent.AddClassHandler<Window>((opened, _) => Hands.Opened(opened));
        Window.HeightProperty.Changed.AddClassHandler<Window>((window, _) => Hands.Sizes(window));
        Window.WindowStateProperty.Changed.AddClassHandler<Window>((window, changed) => Dispatcher.UIThread.Post(() => Desktop.Stood(window, changed.GetNewValue<WindowState>())));
        ReaderWatch.It = Listener.Watch;
        Passenger.FormsWindows.Starting.Start(builder => builder.UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).AfterSetup(_ => stands.SetResult()), hasPopups: false);
        (AvaloniaWindows.Panels, AvaloniaWindows.Icons, PageView.Made, AvaloniaWindows.Beeps) = (Panels.Ask, Icons.Held, UnseenPage.Make, Hands.Beeped);
        string pipe = Environment.GetEnvironmentVariable(PipeVariable) ?? throw new InvalidOperationException($"{PipeVariable} names no pipe");
        _ = Task.Run(async () =>
        {
            await stands.Task;
            await Hands.FollowAsync(pipe);
        });
    }
}

/// <summary>What a desktop does as a window is made large or itself again, which Avalonia's headless windows only say of themselves: it stands on all of the screen's free part, or
/// of the screen, and goes back to where it was. That comes after the word of its state, as GNOME has it; made large by the person it comes before, as a Mac's grows first.</summary>
internal static class Desktop
{
    private static readonly ConditionalWeakTable<Window, object> Before = [];

    public static void Stood(Window window, WindowState state)
    {
        if (!window.IsVisible)
        {
            // Made so once it is there (Hands.Opened), as a desktop has nothing to do with it before.
            return;
        }
        if (state is WindowState.Maximized or WindowState.FullScreen && window.Screens.Primary is { } screen)
        {
            Before.TryAdd(window, (window.Position, window.Width, window.Height));
            // A title bar takes its part of it, as high as the program reckons one to be.
            const int TitleBar = 31;
            PixelRect all = state == WindowState.FullScreen ? screen.Bounds : screen.WorkingArea;
            int bar = window.WindowDecorations == WindowDecorations.None || state == WindowState.FullScreen ? 0 : (int)(TitleBar * screen.Scaling);
            all = new PixelRect(all.X, all.Y + bar, all.Width, all.Height - bar);
            (window.Position, window.Width, window.Height) = (all.Position, all.Width / screen.Scaling, all.Height / screen.Scaling);
        }
        else if (state == WindowState.Normal && Before.TryGetValue(window, out object? held) && held is (PixelPoint at, double width, double height))
        {
            Before.Remove(window);
            (window.Position, window.Width, window.Height) = (at, width, height);
        }
    }
}

/// <summary>A person's hands on the windows: each line of the pipe one thing done, answered by a line once it is.</summary>
internal static class Hands
{
    public static async Task FollowAsync(string name)
    {
        try
        {
            using NamedPipeClientStream pipe = new(".", name, PipeDirection.InOut);
            await pipe.ConnectAsync();
            using StreamReader asked = new(pipe);
            using StreamWriter answers = new(pipe) { AutoFlush = true };
            while (await asked.ReadLineAsync() is { } line)
            {
                string[] words = line.Split(' ');
                await answers.WriteLineAsync(await DoneAsync(words));
            }
        }
        catch (Exception e)
        {
            // Hands that are gone would leave the test waiting for what they never do.
            Environment.FailFast("the pipe's end: " + e);
        }
    }

    /// <summary>What came of a thing: where it fails, as at no window, that is the answer, so that the test says it and the program goes on as it is.</summary>
    private static async Task<string> DoneAsync(string[] words)
    {
        try
        {
            return words[0] switch
            {
                "stands" => await StandsAsync(),
                "sized" => await Dispatcher.UIThread.InvokeAsync(() => sized),
                "called" => await Dispatcher.UIThread.InvokeAsync(() => Avalonia.Application.Current!.Name ?? string.Empty),
                "clip" => await ClipAsync(null),
                "clip-put" => await ClipAsync(string.Join(' ', words[1..])),
                "clip-format" => await FormatAsync(words[1], null),
                "clip-put-format" => await FormatAsync(words[1], string.Join(' ', words[2..])),
                "drag" => await DragAsync(words),
                "page" when words is [_, "calls", ..] => await UnseenPage.CallAsync(string.Join(' ', words[2..])),
                "page" => await Dispatcher.UIThread.InvokeAsync(() => UnseenPage.Do(words[1..])),
                "icon-rows" => await Icons.Held.RowsAsync(),
                "icon-number" => (await Icons.Held.NumberAsync(words[1])).ToString(CultureInfo.InvariantCulture),
                "icon-opens" => await Icons.Held.OpenAsync(words[1]),
                // icon-press-row TIP NUMBER: as a panel whose menu has been open since that number was read.
                "icon-press-row" => Icons.Held.PressRow(words[1], int.Parse(words[2], CultureInfo.InvariantCulture)),
                "icon-choose" => await Icons.Held.ChooseAsync(string.Join(' ', words[1..])),
                _ => await InTurnAsync(words),
            };
        }
        catch (Exception e)
        {
            return Failed(e);
        }
    }

    /// <summary>The size a window was given last, and the one the system had been asked for right after.</summary>
    private static string sized = "nothing";

    /// <summary>A window is given a size. The system does what it is asked for in turn, as X11 does: looked at right behind that, and before the next frame, which asks for any size set by
    /// then, it has this one only where it was asked for at once.</summary>
    public static void Sizes(Window window) => Dispatcher.UIThread.Post(() => Dispatcher.UIThread.Post(
        () => sized = $"set {Whole(window.Width)},{Whole(window.Height)} asked {Whole(window.ClientSize.Width)},{Whole(window.ClientSize.Height)}", DispatcherPriority.Send), DispatcherPriority.Send);

    private static string Failed(Exception why) => $"failed: {why}".ReplaceLineEndings(" ");

    /// <summary>Does a thing once the mouse isn't on its way over a window that has just opened, and a key only once a window has the keys: the program may have said that it is there before.</summary>
    private static async Task<string> InTurnAsync(string[] words)
    {
        const int Soon = 5;
        while (true)
        {
            if (await Dispatcher.UIThread.InvokeAsync(() => isTold || (words[0] is "key" or "made" && !Windows.Any(window => window.IsActive)) ? null : Do(words)) is { } done)
            {
                return done;
            }
            await Task.Delay(Soon);
        }
    }

    /// <summary>Whether an opened window is being told of the mouse at rest over it.</summary>
    private static bool isTold;

    private static string Whole(double number) => ((int)Math.Round(number)).ToString(CultureInfo.InvariantCulture);

    /// <summary>The clipboard this platform has in memory: what is on it, its text or how large its picture is with its last pixel or its files, or text,
    /// a picture or files put there as by another program. A line's end is written out, \r or \n.</summary>
    private static Task<string> ClipAsync(string? put) => Dispatcher.UIThread.InvokeAsync(async () =>
    {
        Window window = Windows.First();
        IClipboard clipboard = window.Clipboard!;
        if (put is "a picture")
        {
            // The clipboard has it from now on.
            WriteableBitmap drawn = new(new PixelSize(4, 3), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
            using (ILockedFramebuffer into = drawn.Lock())
            {
                Marshal.WriteInt32(into.Address + (2 * into.RowBytes) + (3 * sizeof(int)), unchecked((int)0xFF1E0AC8));
            }
            await clipboard.SetBitmapAsync(drawn);
        }
        else if (put is not null && put.StartsWith("file ", StringComparison.Ordinal))
        {
            await clipboard.SetFileAsync((await window.StorageProvider.TryGetFileFromPathAsync(put["file ".Length..]))!);
        }
        else if (put is not null)
        {
            await clipboard.SetTextAsync(put.Replace("\\n", "\n", StringComparison.Ordinal));
        }
        if (await clipboard.TryGetFilesAsync() is { Length: > 0 } files)
        {
            return "files " + string.Join(' ', files.Select(file => file.TryGetLocalPath()));
        }
        Bitmap? picture = await clipboard.TryGetBitmapAsync();
        return picture is not null ? $"picture {picture.PixelSize.Width}x{picture.PixelSize.Height}" : (await clipboard.TryGetTextAsync())?.Replace("\r", "\\r", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal) ?? "nothing";
    });

    /// <summary>A format on this clipboard by its name on a system, as another program asks for it, a line's end written out; or one put there with a text beside it, as another
    /// program does.</summary>
    private static Task<string> FormatAsync(string name, string? put) => Dispatcher.UIThread.InvokeAsync(async () =>
    {
        IClipboard clipboard = Windows.First().Clipboard!;
        DataFormat<byte[]> format = DataFormat.CreateBytesPlatformFormat(name);
        if (put is not null)
        {
            DataTransferItem one = new();
            one.SetText("beside it");
            one.Set(format, System.Text.Encoding.UTF8.GetBytes(put));
            DataTransfer all = new();
            all.Add(one);
            await clipboard.SetDataAsync(all);
        }
        return await clipboard.TryGetValueAsync(format) is { } bytes
            ? System.Text.Encoding.UTF8.GetString(bytes).Replace("\r", "\\r", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal)
            : $"none, but {string.Join(' ', (await clipboard.GetDataFormatsAsync()).Select(each => each.Identifier))}";
    });

    /// <summary>drag DragEnter|DragOver|DragLeave|Drop X Y file PATH, or text WORD: what another program drags over the window there, or drops on it.</summary>
    private static Task<string> DragAsync(string[] asked) => Dispatcher.UIThread.InvokeAsync(async () =>
    {
        PixelPoint now = new(Number(asked[2]), Number(asked[3]));
        Window over = Under(now) ?? throw new InvalidOperationException($"no window is at {now}");
        DataTransfer given = new();
        given.Add(asked[4] == "file" ? DataTransferItem.CreateFile((await over.StorageProvider.TryGetFileFromPathAsync(asked[5]))!) : DataTransferItem.CreateText(asked[5]));
        // What the app would do with it, as the program it comes from is told at just that place.
        DragDropEffects does = DragDropEffects.None;
        EventHandler<DragEventArgs> hears = (_, e) => does = e.DragEffects;
        over.AddHandler(DragDrop.DragEnterEvent, hears, RoutingStrategies.Bubble, handledEventsToo: true);
        over.AddHandler(DragDrop.DropEvent, hears, RoutingStrategies.Bubble, handledEventsToo: true);
        over.DragDrop(new Point(now.X - over.Position.X, now.Y - over.Position.Y), Enum.Parse<RawDragEventType>(asked[1]), given, DragDropEffects.Copy | DragDropEffects.Move);
        over.RemoveHandler(DragDrop.DragEnterEvent, hears);
        over.RemoveHandler(DragDrop.DropEvent, hears);
        return $"done {does}";
    });

    /// <summary>How each window and its thread stand, for a test that has waited in vain: a press lost and a program that hangs look alike.</summary>
    private static async Task<string> StandsAsync()
    {
        TimeSpan most = TimeSpan.FromSeconds(3);
        List<string> told = [];
        Task<(nint[] Handles, string Done)> shown = Dispatcher.UIThread.InvokeAsync(() => (((AvaloniaWindows)WindowSystem.It!).Handles.ToArray(), string.Join(", ", done))).GetTask();
        if (await Task.WhenAny(shown, Task.Delay(most)) != shown)
        {
            return "the thread of the system's windows does not answer";
        }
        foreach (nint handle in (await shown).Handles)
        {
            if (Desk.Of(handle) is not { } window)
            {
                told.Add($"{handle:X} is no window of the program's");
                continue;
            }
            MessageQueue queue = Desk.Queue(window.Thread);
            TaskCompletionSource<string> says = new(TaskCreationOptions.RunContinuationsAsynchronously);
            string waits = string.Join(',', queue.Input.Waiting.Select(input => input.ToString()));
            queue.Tell(() => says.TrySetResult($"its thread answers: in front {queue.Input.Active:X}, keys {queue.Input.Focus:X}, mouse {queue.Input.Capture:X}"));
            string thread = await Task.WhenAny(says.Task, Task.Delay(most)) == says.Task ? await says.Task : $"its thread does not answer, {queue.Owner.ThreadState}";
            (int left, int top) = (window.Bounds.Left, window.Bounds.Top);
            told.Add($"{handle:X} \"{window.Text}\" at {left},{top}, {(window.IsEnabled ? "enabled" : "disabled")}; {thread}; waiting: [{waits}]");
        }
        told.Add($"last done: {(await shown).Done}");
        return string.Join(" / ", told).ReplaceLineEndings(" ");
    }

    /// <summary>The last things done, for <see cref="StandsAsync"/>.</summary>
    private static readonly Queue<string> done = new();

    private static void Keep(string[] asked)
    {
        const int Most = 6;
        done.Enqueue(string.Join(' ', asked));
        if (done.Count > Most)
        {
            done.Dequeue();
        }
    }

    /// <summary>A window has opened: one that did where the mouse rests is told of it, as a system does.</summary>
    public static void Opened(Window opened) => Dispatcher.UIThread.Post(() =>
    {
        Desktop.Stood(opened, opened.WindowState);
        if (rests is { } at && Under(at) == opened)
        {
            // A move does what waits before it: a press that came meanwhile would have the mouse back where it was, off the button, before it is let go.
            isTold = true;
            try
            {
                opened.MouseMove(new Point(at.X - opened.Position.X, at.Y - opened.Position.Y));
            }
            catch (ObjectDisposedException)
            {
                // What waited closed it.
            }
            finally
            {
                isTold = false;
            }
        }
    }, DispatcherPriority.Background);

    /// <summary>The person went to another program: whichever of this one's windows was in front is so no longer.</summary>
    private static void Away()
    {
        foreach (nint window in ((AvaloniaWindows)WindowSystem.It!).Handles.ToArray())
        {
            Heard.Activated(window, false);
        }
    }

    private static int beeps;

    public static void Beeped() => beeps++;

    /// <summary>The window a button went down in, which has the mouse until it is let go.</summary>
    private static Window? held;

    /// <summary>Where on the screen the mouse is, once it has been moved.</summary>
    private static PixelPoint? rests;

    private static IEnumerable<Window> Windows => ((AvaloniaWindows)WindowSystem.It!).Windows;

    private static int Number(string text) => int.Parse(text, CultureInfo.InvariantCulture);

    private static string Do(string[] asked)
    {
        Keep(asked);
        switch (asked[0])
        {
            case "windows":
                return string.Join('|', Windows.Where(window => window.IsVisible).Select(window => string.Create(CultureInfo.InvariantCulture, $"{window.Title};{window.Position.X},{window.Position.Y},{window.ClientSize.Width},{window.ClientSize.Height};{window.WindowState};{window.IsActive};{(window.Owner as Window)?.Title}")));
            case "move" or "down" or "up" or "wheel":
                Point(asked);
                return "done";
            case "key":
                Window keys = Windows.First(window => window.IsActive);
                Key key = Enum.Parse<Key>(asked[1]);
                RawInputModifiers held = asked.Length > 3 ? Enum.Parse<RawInputModifiers>(asked[3]) : RawInputModifiers.None;
                // A space is written so as not to end a word of the line.
                string? types = asked.Length > 2 && asked[2] != "-" ? asked[2].Replace('␣', ' ') : null;
                keys.KeyPress(key, held, PhysicalKey.None, types);
                if (types is not null && held is RawInputModifiers.None or RawInputModifiers.Shift)
                {
                    keys.KeyTextInput(types);
                }
                keys.KeyRelease(key, held, PhysicalKey.None, types);
                return "done";
            case "made":
                // made TEXT [KEY]: a letter a dead key made, as X11 tells it, a key of no name, or a sign on a figure's key, one of no symbol; and the text only where that isn't taken.
                Window makes = Windows.First(window => window.IsActive);
                KeyEventArgs nameless = new() { RoutedEvent = InputElement.KeyDownEvent, Key = asked.Length > 2 ? Enum.Parse<Key>(asked[2]) : Key.None };
                ((InputElement)makes.FocusManager!.GetFocusedElement()!).RaiseEvent(nameless);
                if (!nameless.Handled)
                {
                    makes.KeyTextInput(asked[1]);
                }
                return "done";
            case "size":
                (Named(asked[1]).Width, Named(asked[1]).Height) = (Number(asked[2]), Number(asked[3]));
                return "done";
            case "place":
                Named(asked[1]).Position = new PixelPoint(Number(asked[2]), Number(asked[3]));
                return "done";
            case "state":
                WindowState state = Enum.Parse<WindowState>(asked[2]);
                if (state == WindowState.Maximized)
                {
                    Desktop.Stood(Named(asked[1]), state);
                    Dispatcher.UIThread.RunJobs();
                }
                Named(asked[1]).WindowState = state;
                return "done";
            case "close":
                Named(asked[1]).Close();
                return "done";
            case "picture":
                Named(asked[1]).CaptureRenderedFrame()?.Save(asked[2], Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
                return "done";
            case "scale":
                // scale TITLE PERCENT: the window is on a screen of another scale from now on.
                Named(asked[1]).SetRenderScaling(Number(asked[2]) / 100.0);
                return "done";
            case "compose":
                // compose AT TEXT: what an input method composes where the program types, as a system tells it.
                Window composes = Windows.First(window => window.IsActive);
                TextInputMethodClientRequestedEventArgs client = new() { RoutedEvent = InputElement.TextInputMethodClientRequestedEvent };
                InputElement typesIn = (InputElement)composes.FocusManager!.GetFocusedElement()!;
                if (!InputMethod.GetIsInputMethodEnabled(typesIn))
                {
                    return "nothing is composed here";
                }
                typesIn.RaiseEvent(client);
                client.Client!.SetPreeditText(asked.Length > 2 ? asked[2] : null, asked.Length > 2 ? Number(asked[1]) : null);
                Rect at = client.Client.CursorRectangle;
                return $"at {Whole(at.X)},{Whole(at.Y)},{Whole(at.Width)},{Whole(at.Height)}";
            case "listens":
                return Listener.Listen(Windows);
            case "listens-up":
                return Listener.Up(Windows, asked[1]);
            case "reader-goes":
                return Listener.Go();
            case "read":
                return ScreenReader.Listens ? "somebody reads" : "nobody reads";
            case "heard":
                return Listener.Heard();
            case "reader":
                // reader press|focus|choose|open|shut|write NAME [WORDS]: what a person has their screen reader do.
                return Listener.Do(Windows, asked[1], asked[2], string.Join(' ', asked[3..]));
            case "reader-keeps":
                return Listener.Keep(Windows, asked[1], asked[2], string.Join(' ', asked[3..]));
            case "reader-kept":
                // What the last reader-keeps found is done, whatever the program did since.
                return Listener.Kept();
            case "icons":
                return Icons.Held.Said();
            case "icon":
                // icon BUTTON once|twice X Y: the last icon shown is pressed there.
                return Icons.Held.Press(Enum.Parse<PointerButton>(asked[1]), asked[2] == "twice", new Passenger.Win32.Point(Number(asked[3]), Number(asked[4])));
            case "mac-icons":
                return Icons.Held.Mac?.Said() ?? "this is no Mac";
            case "mac-icon":
                // mac-icon Left|Right|Middle|Control once|twice: the last icon shown, by an event of macOS's own.
                return Icons.Held.Mac?.Press(asked[1], asked[2] == "twice") ?? "this is no Mac";
            case "mac-notes":
                Icons.Held.TellsAsAMac = asked[1] == "on";
                return "done";
            case "mac-bar":
                // mac-bar there [RIGHT]|not-yet: whether the icons have their place in it, and how far to its right they are moved.
                Icons.Held.Mac?.AreInBar = asked[1] == "there";
                Icons.Held.Mac?.Moved = asked.Length > 2 ? int.Parse(asked[2], CultureInfo.InvariantCulture) : 0;
                return "done";
            case "mac-note":
                return Icons.Held.Mac?.OfNote(asked[1], asked.ElementAtOrDefault(2)) ?? "this is no Mac";
            case "panel":
                // panel there|gone: whether the desktop shows icons.
                Icons.Held.Come(asked[1] == "there");
                return "done";
            case "away":
                // The person presses on another program: the window in front is so no longer.
                Away();
                return "done";
            case "quit":
                // quit [SECONDS]: the person quits by a Mac's menu; how long the program then has for the rest.
                Quitting.ToEnd = asked.Length > 1 ? TimeSpan.FromSeconds(int.Parse(asked[1], CultureInfo.InvariantCulture)) : Quitting.ToEnd;
                Quitting.Quit();
                return "done";
            case "beeps":
                // How often the program has had the system make its sound.
                return beeps.ToString(CultureInfo.InvariantCulture);
            case "settling":
                // The windows a timer runs for until they stand still.
                return string.Join('|', ((AvaloniaWindows)WindowSystem.It!).Forms.Where(form => form.IsSettling).Select(form => form.Window.Title));
            case "late":
                // late TITLE: the system's word that this window is in front, on its way while the program shows another one over it.
                nint first = ((AvaloniaWindows)WindowSystem.It!).Handles.Single(handle => Desk.Of(handle)!.Text.Replace(' ', '_') == asked[1]);
                SpinWait.SpinUntil(() => Desk.Tops.Count(top => top.IsVisible) > 1, TimeSpan.FromSeconds(20));
                Heard.Activated(first, true);
                return "done";
            case "queue":
                // queue there|gone|cups: whether the system has printers, which stand in for real ones; or CUPS' own library, where it is told of a server that does.
                if (asked[1] == "cups" && Environment.GetEnvironmentVariable("CUPS_SERVER")?.StartsWith("127.0.0.1:", StringComparison.Ordinal) != true)
                {
                    return "the system's own printers are never asked here";
                }
                PrintSystem.It = asked[1] switch { "there" => Queue.Held, "cups" => new Cups(), _ => PrintSystem.None };
                return "done";
            case "printed":
                return Queue.Held.Said();
            case "choose":
                // Paths apart by bars, none to leave the panel; the kind's place first, or a dash.
                string[] chosen = string.Join(' ', asked[1..]).Split('|');
                return Panels.Answer(chosen[0] == "-" ? null : Number(chosen[0]), [.. chosen[1..].Where(path => path.Length > 0)]);
            default:
                return $"no such thing to do: {asked[0]}";
        }
    }

    private static Window Named(string title) => Windows.First(window => window.Title?.Replace(' ', '_') == title);

    /// <summary>The windows there are, the front one last: as each was shown or, since then, pressed.</summary>
    private static readonly List<Window> Stand = [];

    private static Window? Under(PixelPoint at)
    {
        Window[] now = [.. Windows.Where(window => window.IsVisible)];
        Stand.RemoveAll(window => !now.Contains(window));
        Stand.AddRange(now.Except(Stand));
        return Stand.LastOrDefault(window => new Rect(window.Position.X, window.Position.Y, window.ClientSize.Width, window.ClientSize.Height).Contains(new Point(at.X, at.Y)));
    }

    /// <summary>A desktop brings the window that is pressed to the front, those it owns still over it.</summary>
    private static void Raise(Window pressed)
    {
        Window[] raised = [pressed, .. Stand.Where(window => window.Owner == pressed)];
        Stand.RemoveAll(raised.Contains);
        Stand.AddRange(raised);
    }

    /// <summary>The mouse at a point of the screen, over the window that is there, the front one before any other.</summary>
    private static void Point(string[] asked)
    {
        (int x, int y) = (Number(asked[^2]), Number(asked[^1]));
        PixelPoint now = new(x, y);
        rests = now;
        Window over = held ?? Under(now) ?? throw new InvalidOperationException($"no window is at {now}");
        Point at = new(x - over.Position.X, y - over.Position.Y);
        switch (asked[0])
        {
            case "move":
                over.MouseMove(at);
                break;
            case "down":
                over.MouseMove(at);
                Raise(over);
                over.MouseDown(at, Enum.Parse<MouseButton>(asked[1]));
                held = over;
                break;
            case "up":
                held = null;
                over.MouseUp(at, Enum.Parse<MouseButton>(asked[1]));
                break;
            default:
                over.MouseWheel(at, new Vector(0, Number(asked[1])));
                break;
        }
    }
}
