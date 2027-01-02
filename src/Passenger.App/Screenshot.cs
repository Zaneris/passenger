using System.Diagnostics;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.App;

/// <summary>Renders the main window to a PNG and exits (<c>--screenshot PATH</c>), after opening what the command line
/// names and taking its steps, what one names waited for (<see cref="ScreenshotWaits"/>). It runs on Avalonia's headless
/// platform with real Skia drawing, so nothing appears on screen and nothing takes the focus. The picture is the
/// compositor's own frame, the path the desktop draws through, not a re-render into a bitmap, so it shows what a person
/// would see minus the system's window chrome; <c>--window-buttons</c> draws macOS's traffic lights back in
/// (<see cref="TrafficLights"/>). Pictures along the way (<c>--picture</c>) are of the same window, in the language and theme
/// its steps put in force as Settings would (<c>--set-language</c>, <c>--set-theme</c>, <c>--set-look</c>,
/// <c>--set-scheme</c>), so one setup is pictured in each. The window saves nothing by itself, as it only looks; a file a
/// step wrote (a save, a close or a run that saves first) is said on standard error.</summary>
[VerbatimWords("the headless screenshot run's words on standard error, which agents and tests drive and read in English")]
public static class Screenshot
{
    /// <summary>How long to wait for background work (colouring, indexing) before capturing anyway.</summary>
    private static readonly TimeSpan SettleLimit = TimeSpan.FromSeconds(90);

    /// <summary>How long an agent (<c>--agent</c>) may run, as long as the longest <c>--wait</c>.</summary>
    private static readonly TimeSpan AgentLimit = TimeSpan.FromMinutes(10);

    public static int Run(LaunchOptions launch, ScreenshotOptions options)
    {
        if (!Program.SetUpHeadless(launch))
        {
            return 2;
        }
        // A language a step puts in force is refused before the window opens, as the start's own is.
        if (options.Steps.OfType<ScriptStep.InLanguage>().Select(s => (s.Language, Why: ScriptFonts.Lacking(s.Language))).FirstOrDefault(s => s.Why is not null) is ({ } undrawn, { } why))
        {
            Console.Error.WriteLine($"screenshot: --set-language {undrawn.Tag}: {why.English}");
            return 2;
        }
        // Every folder a screenshot opens is trusted, but one it asks to see as a person's window first opens it.
        using IDisposable? asked = options.Untrusted && launch.Folder is { } held ? WorkspaceTrust.Ask(held) : null;

        // A capture lets in only its own agent: no socket at all without one.
        Written written = new();
        FileText.Writing += written.Add;
        MainWindow window = new() { Width = options.Size.Width, Height = options.Size.Height, Autosaves = false, AgentsAllowed = options.Steps.OfType<ScriptStep.Agent>().Any(), TakesLaunches = false,
            SaysLastCrash = true };
        window.OpenOnNamedSettings(launch, Settings.SettingsStore.KeptWhereNamed());
        window.SetRenderScaling(options.Scale);
        Camera camera = new(window, options);
        bool settled;
        try
        {
            settled = Prepare(window, launch, options.Steps, camera.Take);
            settled &= camera.Take(options.Path, said: false);
        }
        catch (StepRefused refused)
        {
            string? opened = window.Folder;
            PassengerApp.Quit();
            PassengerApp.End();
            written.Say(opened);
            Console.Error.WriteLine($"screenshot: {refused.Message}");
            return 2;
        }
        catch (ScreenshotWaits.NeverCame never)
        {
            // The window as it stands says what was there in place of what was waited for.
            camera.Take(options.Path, said: false);
            string? opened = window.Folder;
            PassengerApp.Quit();
            PassengerApp.End();
            written.Say(opened);
            Console.Error.WriteLine($"screenshot: {never.Message}; {options.Path} shows the window as it stood");
            return 1;
        }

        TimeSpan elapsed = Stopwatch.GetElapsedTime(Program.StartedAt);
        // A program or a build the steps started ends with the windows, as it does with the person's.
        string? folder = window.Folder;
        PassengerApp.Quit();
        PassengerApp.End();
        written.Say(folder);
        if (!settled)
        {
            // The picture is kept to show what was still going on, but it is not the settled window.
            Console.Error.WriteLine($"screenshot: {options.Path} taken with background work still pending after {Durations.Said(SettleLimit)}");
            return 1;
        }
        Console.WriteLine($"screenshot: {options.Path} after {Durations.Said(elapsed)}");
        return 0;
    }

    /// <summary>Shows the window, opens what the command line names and takes the steps, the background work each
    /// starts landed before the next: the window as its picture is taken, with no wait of its own. A picture a step asks
    /// for is taken by <paramref name="picture"/>. False when work was still pending at the limit.</summary>
    public static bool Prepare(MainWindow window, LaunchOptions launch, IReadOnlyList<ScriptStep> steps, Func<string, bool, bool>? picture = null)
    {
        // Started as it shows, as the person's window is, so a layout's Terminal starts in the folder it opens.
        window.Show();
        window.Start(launch);
        bool settled = Settle();
        ScreenshotWaits waits = new(window, Settle);
        foreach (ScriptStep step in steps)
        {
            if (step is ScriptStep.Open open)
            {
                // As the system's panel hands the window what was chosen.
                window.Open(open.Path);
            }
            else if (step is ScriptStep.FirstStart)
            {
                window.ShowFirstStart();
            }
            else if (step is ScriptStep.OfferAgents)
            {
                window.ShowAgentsOffer();
            }
            else if (step is ScriptStep.Agent agent)
            {
                RunAgent(window, agent);
            }
            else if (step is ScriptStep.Launch launched)
            {
                settled &= Start(window, launched.Start);
            }
            else if (step is ScriptStep.WaitFor waited)
            {
                waits.Until(waited);
            }
            else if (step is ScriptStep.InLanguage language)
            {
                UiLanguage.Put(language.Language);
            }
            else if (step is ScriptStep.Worn worn)
            {
                Program.Wear(Avalonia.Application.Current!, worn.Theme, worn.Look, worn.Scheme);
            }
            else if (step is ScriptStep.Picture taken)
            {
                settled &= (picture ?? throw new InvalidOperationException("A picture step was given no camera."))(taken.Path, true);
            }
            else if (step is ScriptStep.ClickNamed { Name: { } id } && id.Contains('.') && window.Frontmost == window && Named(window, id) is null)
            {
                // A name shaped as an action's id that no control shown has: the action, as Find Action runs it.
                Act(window, id);
            }
            else
            {
                // A dialog a step opened takes the next ones, as it takes a person's keys and clicks.
                Take(window.Frontmost, step);
            }
            settled &= Settle();
            // A dialog the step opened takes the window's scale at once, or what is under the pointer is found wrongly.
            if (window.Frontmost is { } front && front != window && front.RenderScaling != window.RenderScaling)
            {
                front.SetRenderScaling(window.RenderScaling);
                settled &= Settle();
            }
        }
        return settled;
    }

    /// <summary>Takes the window's pictures: of the window the steps left in front (a diff, a dialog), drawn at the
    /// window's scale, macOS's window buttons drawn in once where asked, kept to the crop.</summary>
    private sealed class Camera(MainWindow window, ScreenshotOptions options)
    {
        private bool buttonsDrawn;

        /// <summary>Writes the picture to <paramref name="path"/>, saying so where <paramref name="said"/>; false where work
        /// was still pending at the limit.</summary>
        public bool Take(string path, bool said)
        {
            bool settled = true;
            Avalonia.Controls.Window front = window.Frontmost;
            if (front != window)
            {
                front.SetRenderScaling(options.Scale);
                settled &= Settle();
            }
            else if (options.WindowButtons && !buttonsDrawn)
            {
                buttonsDrawn = true;
                if (window.DrawTrafficLights())
                {
                    settled &= Settle();
                }
            }
            if (options.Crop is { } crop && front != window && (crop.Right > front.ClientSize.Width || crop.Bottom > front.ClientSize.Height))
            {
                throw new StepRefused(FormattableString.Invariant(
                    $"--crop {crop.X},{crop.Y},{crop.Width},{crop.Height} reaches past the {front.ClientSize.Width}x{front.ClientSize.Height} window the steps left in front ({front.Title}), which the picture is of"));
            }
            using WriteableBitmap frame = front.CaptureRenderedFrame()
                ?? throw new InvalidOperationException("The headless window rendered no frame.");
            if (options.Crop is { } part)
            {
                using WriteableBitmap kept = Crop(frame, PixelRect.FromRect(part, options.Scale));
                kept.Save(path, PngBitmapEncoderOptions.Default);
            }
            else
            {
                frame.Save(path, PngBitmapEncoderOptions.Default);
            }
            if (said && settled)
            {
                Console.WriteLine($"screenshot: {path} after {Durations.Said(Stopwatch.GetElapsedTime(Program.StartedAt))}");
            }
            else if (said)
            {
                Console.Error.WriteLine($"screenshot: {path} taken with background work still pending after {Durations.Said(SettleLimit)}");
            }
            return settled;
        }
    }

    private static void Take(Avalonia.Controls.Window window, ScriptStep step)
    {
        switch (step)
        {
            case ScriptStep.Type type:
                window.KeyTextInput(type.Text);
                break;
            case ScriptStep.Key key:
                RawInputModifiers modifiers = Raw(key.Stroke.Modifiers);
                string? typed = key.Stroke.Types;
                // A dialog its key closes (Enter on Attach to Process) takes no release: it has gone.
                bool closed = false;
                bool taken = false;
                EventHandler gone = (_, _) => closed = true;
                EventHandler<KeyEventArgs> handled = (_, e) => taken = e.Handled;
                window.Closed += gone;
                window.AddHandler(InputElement.KeyDownEvent, handled, Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
                window.KeyPress(key.Stroke.Key, modifiers, PhysicalKey.None, typed);
                window.RemoveHandler(InputElement.KeyDownEvent, handled);
                window.Closed -= gone;
                // As a keyboard types: the character comes as text unless the key was taken as a shortcut.
                if (!closed && !taken && typed is not null)
                {
                    window.KeyTextInput(typed);
                }
                if (!closed)
                {
                    window.KeyRelease(key.Stroke.Key, modifiers, PhysicalKey.None, typed);
                }
                break;
            case ScriptStep.Wait wait:
                Pump(wait.For);
                break;
            case ScriptStep.Hover hover:
                window.MouseMove(hover.At, Raw(hover.Held));
                // Past the editor's hover delay, and the card's answer.
                Take(window, new ScriptStep.Wait(TimeSpan.FromMilliseconds(1500)));
                break;
            case ScriptStep.Scroll scroll:
                window.MouseMove(scroll.At, RawInputModifiers.None);
                // Avalonia's wheel turns up with a positive delta, the way the content moves.
                window.MouseWheel(scroll.At, new Vector(0, -scroll.Notches));
                break;
            case ScriptStep.Drag drag:
                window.MouseDown(drag.From, MouseButton.Left, RawInputModifiers.None);
                for (int i = 1; i <= 10; i++)
                {
                    window.MouseMove(drag.From + ((drag.To - drag.From) * (i / 10.0)), RawInputModifiers.LeftMouseButton);
                }
                if (drag.Release)
                {
                    window.MouseUp(drag.To, MouseButton.Left, RawInputModifiers.None);
                }
                break;
            case ScriptStep.Click click:
                for (int i = 0; i < click.Count; i++)
                {
                    window.MouseDown(click.At, click.Button, RawInputModifiers.None);
                    window.MouseUp(click.At, click.Button, RawInputModifiers.None);
                }
                break;
            case ScriptStep.ClickNamed named:
                Point centre = Centre(window, named.Name);
                // The pointer goes there first, as a person's does, so the control is under it as it is pressed.
                window.MouseMove(centre, RawInputModifiers.None);
                Take(window, new ScriptStep.Click(centre, 1));
                break;
        }
    }

    /// <summary>The centre of the control of a name shown in a window (<see cref="Named"/>); a name no control shown has is
    /// refused, since a step that clicks nothing would picture the wrong thing.</summary>
    private static Point Centre(Avalonia.Controls.Window window, string name)
    {
        Avalonia.Controls.Control control = Named(window, name) ?? throw new StepRefused($"--click-name {name}: no control named {name} is shown in the window");
        return control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)
            ?? throw new StepRefused($"--click-name {name}: {name} is not in the window");
    }

    /// <summary>The control of a name shown in a window, the window's own before a template's part of that name; null for none.</summary>
    private static Avalonia.Controls.Control? Named(Avalonia.Controls.Window window, string name) =>
        window.GetVisualDescendants().OfType<Avalonia.Controls.Control>()
            .Where(c => c.Name == name && c.IsEffectivelyVisible && c.Bounds.Width > 0 && c.Bounds.Height > 0)
            .OrderBy(c => c.TemplatedParent is null ? 0 : 1)
            .FirstOrDefault();

    /// <summary>Runs the window's action of an id as Find Action runs its choice; an id no action has is refused naming the
    /// nearest ids, and an action that cannot run here saying why, since a step that runs nothing would picture the wrong
    /// thing.</summary>
    private static void Act(MainWindow window, string id)
    {
        if (window.Actions[id] is not { } action)
        {
            throw new StepRefused($"--click-name {id}: no control named {id} is shown in the window, and no action has that id; the nearest ids are "
                + string.Join(", ", Spelling.Nearest(id, window.Actions.All.Select(a => a.Id))));
        }
        if (window.RunAsChosen(id) is { } why)
        {
            throw new StepRefused($"--click-name {id}: {action.Title.English} cannot run: {why.English}");
        }
    }

    /// <summary>Runs an agent in the Terminal window, its calls answered by the window as they come, until it ends: held as
    /// background work all the while, so the picture waits for it; refused unless it ends in time with exit code 0, since
    /// an agent that failed would picture the wrong thing.</summary>
    private static void RunAgent(MainWindow window, ScriptStep.Agent agent)
    {
        string named = $"--agent '{agent.Text}'";
        Task<Run.TerminalRun> starting;
        try
        {
            starting = window.RunAgent(agent.Command);
        }
        catch (Exception error) when (error is IOException or System.Net.Sockets.SocketException or ArgumentException or UnauthorizedAccessException)
        {
            throw new StepRefused($"{named}: no agent can reach the window: {error.Message}");
        }
        Task<int> ended = Ended(starting);
        BackgroundWork.Track(ended);
        Stopwatch waited = Stopwatch.StartNew();
        while (!ended.IsCompleted && waited.Elapsed < AgentLimit)
        {
            Pump(TimeSpan.FromMilliseconds(100));
        }
        if (!ended.IsCompleted)
        {
            if (starting.IsCompletedSuccessfully)
            {
                starting.Result.Stop();
            }
            throw new StepRefused($"{named} was still running after {Durations.Said(AgentLimit)}");
        }
        if (ended.IsFaulted)
        {
            throw new StepRefused($"{named}: {ended.Exception!.GetBaseException().Message}");
        }
        if (ended.Result != 0)
        {
            throw new StepRefused($"{named} ended with {ExitCodes.Said(ended.Result)}");
        }

        static async Task<int> Ended(Task<Run.TerminalRun> starting) => await (await starting).Ended;
    }

    /// <summary>Runs or debugs a configuration as the window's own <c>--run</c> does, held as background work until its
    /// action has run and its start handed over, so the picture waits for its build and start, never its program; refused
    /// where it could not start, since the picture of a run that never began would be the wrong one. False when work was
    /// still pending at the limit.</summary>
    private static bool Start(MainWindow window, ConfigurationStart start)
    {
        Task<Words?> starting = window.StartConfigurationAsync(start);
        BackgroundWork.Track(starting);
        bool settled = Settle();
        if (starting.IsFaulted)
        {
            throw new StepRefused($"{start.Flag}: {starting.Exception!.GetBaseException().Message}");
        }
        return starting.IsCompletedSuccessfully && (starting.Result ?? window.NotStarted) is { } refused ? throw new StepRefused(refused.English) : settled;
    }

    /// <summary>The files the run's saves wrote, heard from any thread.</summary>
    private sealed class Written
    {
        private readonly HashSet<string> paths = new(PathNames.Comparer);

        public void Add(string path)
        {
            lock (paths)
            {
                paths.Add(path);
            }
        }

        /// <summary>Says each file written on standard error, from the open folder where it is in it.</summary>
        public void Say(string? folder)
        {
            FileText.Writing -= Add;
            lock (paths)
            {
                foreach (string path in paths.Order(PathNames.Comparer))
                {
                    Console.Error.WriteLine($"screenshot: wrote {PathNames.Shown(path, folder)}");
                }
            }
        }
    }

    /// <summary>A step the window cannot take as asked, which ends the screenshot with exit code 2 and why.</summary>
    private sealed class StepRefused(string message) : Exception(message);

    /// <summary>Runs the dispatcher's loop for a while: its timers (the editor's hover, a caret's blink)
    /// fire only inside a running frame, which running the queued jobs alone never is.</summary>
    public static void Pump(TimeSpan duration)
    {
        DispatcherFrame frame = new();
        DispatcherTimer.RunOnce(() => frame.Continue = false, duration, DispatcherPriority.Send);
        Dispatcher.UIThread.PushFrame(frame);
        AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
    }

    /// <summary>Lets queued UI work, rendering and background work finish, so the picture shows the
    /// settled state rather than a frame mid-way; false when work was still pending at the limit.</summary>
    private static bool Settle()
    {
        Stopwatch waited = Stopwatch.StartNew();
        do
        {
            Dispatcher.UIThread.RunJobs();
            if (BackgroundWork.Pending == 0)
            {
                // Draw what the last UI jobs laid out (such as a fetched theme applied as its work ended), ensuring no new work starts.
                AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
                Dispatcher.UIThread.RunJobs();
                if (BackgroundWork.Pending == 0)
                {
                    AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
                    Dispatcher.UIThread.RunJobs();
                    if (BackgroundWork.Pending == 0)
                    {
                        return true;
                    }
                }
            }
            else
            {
                AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
                Dispatcher.UIThread.RunJobs();
            }
            Thread.Sleep(5);
        }
        while (waited.Elapsed < SettleLimit);
        return false;
    }

    /// <summary>A copy of one region of a frame, clamped to the frame.</summary>
    private static WriteableBitmap Crop(WriteableBitmap frame, PixelRect region)
    {
        PixelRect bounds = region.Intersect(new PixelRect(frame.PixelSize));
        WriteableBitmap part = new(bounds.Size, frame.Dpi, frame.Format, AlphaFormat.Premul);
        using ILockedFramebuffer target = part.Lock();
        frame.CopyPixels(bounds, target.Address, target.RowBytes * bounds.Height, target.RowBytes);
        return part;
    }

    private static RawInputModifiers Raw(KeyModifiers modifiers)
    {
        RawInputModifiers raw = RawInputModifiers.None;
        if (modifiers.HasFlag(KeyModifiers.Shift))
        {
            raw |= RawInputModifiers.Shift;
        }
        if (modifiers.HasFlag(KeyModifiers.Control))
        {
            raw |= RawInputModifiers.Control;
        }
        if (modifiers.HasFlag(KeyModifiers.Alt))
        {
            raw |= RawInputModifiers.Alt;
        }
        if (modifiers.HasFlag(KeyModifiers.Meta))
        {
            raw |= RawInputModifiers.Meta;
        }
        return raw;
    }
}
