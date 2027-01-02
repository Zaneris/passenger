using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO.Pipes;
using Passenger.App.Godot;
using Passenger.Core;
using Passenger.Tests.Debugging.Helpers;
using SkiaSharp;

namespace Passenger.Tests.Forms;

/// <summary>tests/FormsApp run over Passenger's answers in windows, what it says of itself read as it says it, and a person's
/// hands on its windows: the off-screen platform's, or an X server's own.</summary>
internal sealed class FormsAppRun : IAsyncDisposable
{
    private static readonly TimeSpan Most = TimeSpan.FromSeconds(30);

    /// <summary>Whether the apps a test starts take the X server for one below a Wayland desktop.</summary>
    public static readonly AsyncLocal<bool> IsWayland = new();

    /// <summary>The session bus of such an app, by its address: one of the test's own, or none, and never the one of whoever runs the tests.</summary>
    public static readonly AsyncLocal<string?> Bus = new();

    /// <summary>FormsApp as somebody else has it, built with the package Passenger.WindowsForms and started by its own file, in the place of the one passenger-forms runs.</summary>
    public static readonly AsyncLocal<string?> Packaged = new();

    /// <summary>How many pixels of an X server's screen there are to one of the app's, as on a screen of 144 points an inch (1.5); none where it is as it is.</summary>
    public static readonly AsyncLocal<double?> Scale = new();

    private readonly Process process;
    private readonly ConcurrentQueue<string> said = new();
    private readonly ConcurrentQueue<string> errors = new();
    private readonly Task heard;

    private FormsAppRun(Process process, IHands hands)
    {
        (this.process, Hands) = (process, hands);
        heard = ChildProcesses.Hear(process, said.Enqueue, errors.Enqueue);
    }

    public IHands Hands { get; }

    /// <summary>A test's app by its project's name, as this build made it.</summary>
    public static string Built(string name) => Path.Combine(Debuggees.Root, "artifacts", "bin", name, Path.GetFileName(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory)), name + ".dll");

    /// <summary>The app with nothing that shows its windows.</summary>
    public static ProcessStartInfo Command(params string[] arguments) => Packaged.Value is { } own ? Unseen(ChildProcesses.Command(own, arguments), Pipe()) : ChildProcesses.FormsCommand(Built("FormsApp"), arguments);

    /// <summary>An app that shows its windows itself, shown to nobody: .NET's hook for what runs before a program gives it the off-screen platform.</summary>
    public static ProcessStartInfo Unseen(ProcessStartInfo app, string pipe)
    {
        (app.Environment[RuntimeVariables.StartupHooks], app.Environment[PipeVariable]) = (Built("FormsUnseen"), pipe);
        return app;
    }

    private const string PipeVariable = "PASSENGER_UNSEEN_PIPE";

    private static string Pipe() => $"unseen-{Guid.NewGuid():N}"[..20];

    /// <summary>Gives a start a home of the test's, where the app's own drives and data are. A Mac names those folders by the account, whatever
    /// HOME says, unless Core Foundation is told of another.</summary>
    public static void AtHome(ProcessStartInfo start, string home)
    {
        (start.Environment["HOME"], start.Environment["XDG_DATA_HOME"], start.Environment["XDG_CONFIG_HOME"], start.Environment["CFFIXED_USER_HOME"]) = (home, Path.Combine(home, "data"), Path.Combine(home, "config"), home);
        // Said besides, so that no way of finding a home leads a test's databases among the person's.
        start.Environment[SqlServerRig.FolderVariable] = Path.Combine(home, "databases");
    }

    /// <summary>The app on the off-screen platform, or in the windows of an X server that draws to memory; null where there is no such server.</summary>
    public static Task<FormsAppRun?> StartAsync(bool seen, params string[] arguments) => StartAsync(seen, home: null, arguments);

    /// <summary>One whose person has a home of the test's, where the app's own drives are; another app than FormsApp where one is named.</summary>
    public static async Task<FormsAppRun?> StartAsync(bool seen, string? home, string[] arguments, string? printServer = null, string? app = null)
    {
        const string DisplayVariable = "DISPLAY";
        string? display = seen ? await VirtualDisplays.OpenAsync(TestContext.Current.CancellationToken) : null;
        if (seen && display is null)
        {
            return null;
        }
        string pipe = Pipe();
        ProcessStartInfo start;
        if (app is null && Packaged.Value is { } own)
        {
            start = ChildProcesses.Command(own, arguments);
            start = seen ? start : Unseen(start, pipe);
        }
        else
        {
            app ??= Built("FormsApp");
            start = ChildProcesses.FormsCommand(app, arguments);
            int program = start.ArgumentList.IndexOf(app);
            start.ArgumentList.Insert(program, Built(seen ? "Passenger.FormsWindows" : "FormsUnseen"));
            start.ArgumentList.Insert(program, "--windows");
        }
        (start.RedirectStandardInput, start.RedirectStandardOutput, start.RedirectStandardError) = (true, true, true);
        start.Environment[seen ? DisplayVariable : PipeVariable] = seen ? display : pipe;
        if (seen && IsWayland.Value)
        {
            // Only what tells a program where it is: its windows are the X server's all the same.
            start.Environment["WAYLAND_DISPLAY"] = "nobody";
        }
        if (seen && Bus.Value is { } bus)
        {
            start.Environment["DBUS_SESSION_BUS_ADDRESS"] = bus;
        }
        if (printServer is not null)
        {
            start.Environment["CUPS_SERVER"] = printServer;
        }
        AtHome(start, home ?? PathNames.Canonical(TestFolders.Create("forms-home-")));
        IHands hands = seen ? new XHands(display!) : new UnseenHands(pipe);
        if (seen && Scale.Value is { } scale)
        {
            start.Environment["AVALONIA_GLOBAL_SCALE_FACTOR"] = scale.ToString(CultureInfo.InvariantCulture);
            hands = new ScaledHands(hands, scale);
        }
        return new FormsAppRun(await ChildProcesses.StartAsync(start), hands);
    }

    /// <summary>The app in real windows of a Mac.</summary>
    public static Task<FormsAppRun> OnScreenAsync(params string[] arguments) => OnScreenOfAsync(Built("FormsApp"), home: null, arguments);

    /// <summary>The same of another app than FormsApp.</summary>
    public static async Task<FormsAppRun> OnScreenOfAsync(string app, string? home, params string[] arguments)
    {
        ProcessStartInfo start = ChildProcesses.FormsCommand(app, arguments);
        int program = start.ArgumentList.IndexOf(app);
        start.ArgumentList.Insert(program, Built("Passenger.FormsWindows"));
        start.ArgumentList.Insert(program, "--windows");
        (start.RedirectStandardInput, start.RedirectStandardOutput, start.RedirectStandardError) = (true, true, true);
        AtHome(start, home ?? PathNames.Canonical(TestFolders.Create("forms-home-")));
        Process started = await ChildProcesses.StartAsync(start);
        return new FormsAppRun(started, new MacHands(started.Id));
    }

    /// <summary>What the app says next that begins so; all before it is passed over, into a list where one is given.</summary>
    public async Task<string> SaysAsync(string begins, List<string>? before = null)
    {
        before ??= [];
        string? found = null;
        await Waiting.UntilAsync(() => Found() || !DotnetProcesses.Runs(process.Id), Most, TestContext.Current.CancellationToken);
        if (found is null && !DotnetProcesses.Runs(process.Id))
        {
            // What it said last may come once it is gone.
            await heard.WaitAsync(Most.Scaled(), TestContext.Current.CancellationToken);
            Found();
        }
        if (found is not null)
        {
            return found;
        }
        string hands = await Hands.PointerAsync();
        throw new InvalidOperationException($"the app never said \"{begins}\", but: {string.Join(" | ", before)}; {hands}; it {await StandsAsync()}\n{string.Join('\n', errors)}");

        bool Found()
        {
            while (found is null && said.TryDequeue(out string? line))
            {
                if (line.StartsWith(begins, StringComparison.Ordinal))
                {
                    found = line;
                }
                else
                {
                    before.Add(line);
                }
            }
            return found is not null;
        }
    }

    /// <summary>Whether it still runs, or what it ended with: a crash below .NET says nothing itself.</summary>
    private async Task<string> StandsAsync()
    {
        if (DotnetProcesses.Runs(process.Id))
        {
            return "still runs";
        }
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        return $"has ended with {process.ExitCode}";
    }

    /// <summary>What it has said since it was last read.</summary>
    public List<string> Said()
    {
        List<string> lines = [];
        while (said.TryDequeue(out string? line))
        {
            lines.Add(line);
        }
        return lines;
    }

    public async Task AskAsync(string line) => await process.StandardInput.WriteLineAsync(line);

    /// <summary>Where the app says a part of it stands on the screen.</summary>
    public static SKRectI Place(string told)
    {
        int[] at = [.. told.Split(' ').First(word => word.Count(c => c == ',') == 3).Split(',').Select(part => int.Parse(part, CultureInfo.InvariantCulture))];
        return SKRectI.Create(at[0], at[1], at[2], at[3]);
    }

    /// <summary>What the program and its host wrote to standard error so far.</summary>
    public IReadOnlyList<string> ErrorsNow => [.. errors];

    /// <summary>What the program and its host wrote to standard error by its end.</summary>
    public async Task<IReadOnlyList<string>> ErrorsAsync()
    {
        await process.WaitForExitAsync(TestContext.Current.CancellationToken).WaitAsync(Most.Scaled(), TestContext.Current.CancellationToken);
        await heard;
        return [.. errors];
    }

    /// <param name="tells">A part of what its author is told that the test brings about, which is then no error.</param>
    public async Task<int> EndsAsync(string? tells = null)
    {
        await process.WaitForExitAsync(TestContext.Current.CancellationToken).WaitAsync(Most.Scaled(), TestContext.Current.CancellationToken);
        await heard;
        // A machine with no graphics card has its libraries say so as a web page is shown, and one whose desktop nobody is signed in to that it has no accessibility bus.
        string[] machines = ["libEGL warning: ", "accessibility bus", "a11y bus"];
        string[] own = [.. errors.Where(line => line.Length > 0 && !machines.Any(word => line.Contains(word, StringComparison.Ordinal)) && (tells is null || !line.Contains(tells, StringComparison.Ordinal)))];
        Assert.True(own.Length == 0, $"the app's errors: {string.Join('\n', own)}");
        return process.ExitCode;
    }

    /// <summary>Has the system ask the app to end, as it does where a person signs out.</summary>
    public void Terminate() => OwnProcess.Of(process).Terminate();

    public async ValueTask DisposeAsync()
    {
        bool isGone = !DotnetProcesses.Runs(process.Id);
        ChildProcesses.Kill(process);
        await heard;
        if (isGone)
        {
            // Gone from the system, it may not be known here as such yet.
            await process.WaitForExitAsync(CancellationToken.None).WaitAsync(Most.Scaled(), CancellationToken.None);
        }
        if (isGone && process.ExitCode != 0)
        {
            // One that nobody ended says why, whatever the test was told instead: the hands on its windows only find them gone.
            TestContext.Current.TestOutputHelper?.WriteLine($"the app had ended by itself with {process.ExitCode.ToString(CultureInfo.InvariantCulture)}: {string.Join('\n', errors)}");
        }
        Hands.Dispose();
        process.Dispose();
    }
}

/// <summary>A window as the system has it: its title, where what is in it stands, and more where the system tells.</summary>
internal sealed record SystemWindow(string Title, SKRectI Place, string State, string Owner);

/// <summary>A person's hands on a program's windows, at points of the screen.</summary>
internal interface IHands : IDisposable
{
    /// <summary>Whether the platform has something that makes windows small and large and moves them, as a window manager does.</summary>
    bool HasManager { get; }

    Task<IReadOnlyList<SystemWindow>> WindowsAsync();

    /// <summary>Where the platform has the pointer, and over which window: what a failure to hear of the mouse is read by.</summary>
    Task<string> PointerAsync();

    Task MoveAsync(int x, int y);

    Task ButtonAsync(string button, bool down, int x, int y);

    /// <summary>The wheel, a notch up or down.</summary>
    Task TurnAsync(int notches, int x, int y);

    Task KeyAsync(string key, string types, bool control = false, bool shift = false);

    Task SizeAsync(string title, int width, int height);

    Task StateAsync(string title, string state);

    Task CloseAsync(string title);
}

/// <summary>Hands on a screen that has more pixels than the app's own to a place: what is asked and told is in the app's.</summary>
internal sealed class ScaledHands(IHands pixels, double scale) : IHands
{
    public bool HasManager => pixels.HasManager;

    public async Task<IReadOnlyList<SystemWindow>> WindowsAsync() =>
        [.. (await pixels.WindowsAsync()).Select(window => window with { Place = SKRectI.Create(Unit(window.Place.Left), Unit(window.Place.Top), Unit(window.Place.Width), Unit(window.Place.Height)) })];

    public Task<string> PointerAsync() => pixels.PointerAsync();

    public Task MoveAsync(int x, int y) => pixels.MoveAsync(Pixel(x), Pixel(y));

    public Task ButtonAsync(string button, bool down, int x, int y) => pixels.ButtonAsync(button, down, Pixel(x), Pixel(y));

    public Task TurnAsync(int notches, int x, int y) => pixels.TurnAsync(notches, Pixel(x), Pixel(y));

    public Task KeyAsync(string key, string types, bool control = false, bool shift = false) => pixels.KeyAsync(key, types, control, shift);

    public Task SizeAsync(string title, int width, int height) => pixels.SizeAsync(title, (int)Math.Round(width * scale), (int)Math.Round(height * scale));

    public Task StateAsync(string title, string state) => pixels.StateAsync(title, state);

    public Task CloseAsync(string title) => pixels.CloseAsync(title);

    public void Dispose() => pixels.Dispose();

    /// <summary>In the middle of one of the app's: at its edge the window's own place, a whole pixel too, would decide which it is.</summary>
    private int Pixel(int unit) => (int)((unit + 0.5) * scale);

    private int Unit(int pixel) => (int)Math.Round(pixel / scale);
}

/// <summary>The off-screen platform's, asked through a pipe (tests/FormsUnseen).</summary>
internal sealed class UnseenHands : IHands
{
    private readonly NamedPipeServerStream pipe;
    private readonly Lazy<Task<(StreamReader, StreamWriter)>> talk;
    private string pointer = "no place";

    public UnseenHands(string name)
    {
        pipe = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        talk = new(async () =>
        {
            await pipe.WaitForConnectionAsync(TestContext.Current.CancellationToken);
            return (new StreamReader(pipe), new StreamWriter(pipe) { AutoFlush = true });
        });
    }

    public bool HasManager => true;

    /// <summary>One thing done, and its answer; null where the program ended at it. Windows no thread serves any more never answer.</summary>
    private async Task<string?> AnswerAsync(string asked)
    {
        TimeSpan most = TimeSpan.FromSeconds(30);
        (StreamReader answers, StreamWriter asks) = await talk.Value.WaitAsync(most.Scaled(), TestContext.Current.CancellationToken);
        await asks.WriteLineAsync(asked);
        try
        {
            return await answers.ReadLineAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(most.Scaled(), TestContext.Current.CancellationToken);
        }
        catch (TimeoutException)
        {
            throw new InvalidOperationException($"the windows' side never answered \"{asked}\": no thread serves the windows any more");
        }
    }

    private async Task<string> DoAsync(string asked) => await AnswerAsync(asked) ?? throw new InvalidOperationException($"the windows' side ended at \"{asked}\"");

    private async Task DoneAsync(string asked) => Assert.Equal("done", await DoAsync(asked));

    public async Task<IReadOnlyList<SystemWindow>> WindowsAsync() =>
        [.. (await DoAsync("windows")).Split('|', StringSplitOptions.RemoveEmptyEntries).Select(each => each.Split(';')).Select(parts => new SystemWindow(parts[0], FormsAppRun.Place(parts[1]), parts[2], parts[4]))];

    public async Task<string> PointerAsync()
    {
        string stands;
        try
        {
            stands = await AnswerAsync("stands") ?? "the windows' side has ended";
        }
        catch (Exception e) when (e is InvalidOperationException or TimeoutException or IOException)
        {
            stands = e.Message;
        }
        return $"the pointer was last put at {pointer}; {stands}";
    }

    /// <summary>The person moves a window by its frame.</summary>
    public Task PlaceAsync(string title, int x, int y) => DoneAsync($"place {Named(title)} {x} {y}");

    public Task MoveAsync(int x, int y)
    {
        pointer = $"{x},{y}";
        return DoneAsync($"move {x} {y}");
    }

    /// <summary>A program may end as the button is let go, which is what the press is for: what it said of it is asked of itself.</summary>
    public async Task ButtonAsync(string button, bool down, int x, int y)
    {
        string? answer = await AnswerAsync($"{(down ? "down" : "up")} {button} {x} {y}");
        Assert.True(answer == "done" || (answer is null && !down), $"the windows' side answered {answer ?? "nothing"}");
    }

    public Task TurnAsync(int notches, int x, int y) => DoneAsync($"wheel {notches} {x} {y}");

    public Task KeyAsync(string key, string types, bool control, bool shift) => DoneAsync($"key {key} {types} {(control ? "Control" : shift ? "Shift" : "None")}");

    /// <summary>A key with whichever others held, as Avalonia names them.</summary>
    public Task HeldAsync(string key, string types, string held) => DoneAsync($"key {key} {types} {held}");

    /// <summary>Has the unseen desktop do or say something else of its own: its clipboard, its input method.</summary>
    public Task<string> OfDeskAsync(string asked) => DoAsync(asked);

    public Task SizeAsync(string title, int width, int height) => DoneAsync($"size {Named(title)} {width} {height}");

    public Task StateAsync(string title, string state) => DoneAsync($"state {Named(title)} {state}");

    /// <summary>Has the unseen desktop do or say something of icons in its notification area.</summary>
    public Task<string> OfIconsAsync(string asked) => DoAsync(asked);

    /// <summary>Answers the system's panel for files once one is up, with a kind of files by its place and paths, or none to leave it; what it
    /// was asked with.</summary>
    public async Task<string> ChooseAsync(int? kind, params string[] paths)
    {
        const string None = "no panel is up";
        string told = None;
        await FormsWindowsTests.UntilAsync(async () => (told = await DoAsync($"choose {(kind is { } at ? at.ToString(CultureInfo.InvariantCulture) : "-")}|{string.Join('|', paths)}")) != None, "the program asked for no file");
        return told;
    }

    public Task CloseAsync(string title) => DoneAsync($"close {Named(title)}");

    private static string Named(string title) => title.Replace(' ', '_');

    public void Dispose() => pipe.Dispose();
}
