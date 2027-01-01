using Avalonia.Platform.Storage;
using Passenger.App.Aspire;
using Passenger.App.Run;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.App;

/// <summary>Links: the Run (each part's of a run of several too), Debug, Build and Unit Tests consoles' stack frames, compiler
/// messages, web addresses and the folder a publish landed in (a click opens the file at its line, the folder in the file manager, or the address in the
/// browser) and the terminal's (its file paths on Cmd+click, Ctrl+click elsewhere, and its programs' own links); and Open browser after launch, which
/// opens a web project's launch URL once its program listens.</summary>
public partial class MainWindow
{
    private readonly List<Uri> browsed = [];

    /// <summary>Each launch's wait to open its browser, by its name: a launch of the same name again (a restart) ends the
    /// one before, a run's other parts never.</summary>
    private readonly Dictionary<string, CancellationTokenSource> browserWaits = new(StringComparer.Ordinal);

    /// <summary>Every address the window opened in the person's browser, in order, kept since the headless platform's
    /// launcher opens nothing.</summary>
    public IReadOnlyList<Uri> Browsed => browsed;

    private readonly List<string> browsersStarted = [];

    /// <summary>Every browser program the window started to open a page in (<see cref="PageBrowsers"/>), as its command line,
    /// in order, or would have where nobody sees it.</summary>
    public IReadOnlyList<string> BrowsersStarted => browsersStarted;

    private void AddLinks()
    {
        foreach (OutputView console in (OutputView[])[Bottom.Run, Bottom.Build])
        {
            console.LinkClicked += (_, target) => OpenLink(target);
        }
        // Every debugged program's console, each session's own, as it is made, and each part's of a run of several.
        Bottom.Debug.ConsoleLinkClicked += (_, target) => OpenLink(target);
        Bottom.RunWindow.LinkClicked += (_, target) => OpenLink(target);
        BindTelemetry(Bottom.RunWindow.Telemetry, ToolWindowIds.Run);
        Bottom.Tests.LinkClicked += (_, target) => OpenLink(target);
        // The project folder the Run window's program and the Debug window's came from is looked in first.
        Bottom.Run.Links.Follow(() => session, () => buildRun.RunProject);
        Bottom.Debug.Console.Links.Follow(() => session, () => buildRun.DebugProject);
        Bottom.Build.Links.Follow(() => session, () => null);
        Bottom.Tests.Links.Follow(() => session, () => null);
        Bottom.Tests.OpenFolder = () => Folder;
    }

    /// <summary>What the terminal's lines link, found as they are drawn; none until the Terminal window is first made.</summary>
    public ConsoleLinks? TerminalLinks { get; private set; }

    /// <summary>How often at most the system is asked whether a program in front of the terminal's shell runs a shell on
    /// another machine (<see cref="DotnetProcesses.ElsewhereInFront"/>): as the terminal draws, but never at a prompt this
    /// machine's shell marks as its own (<see cref="Terminal.TerminalScreen.AtOwnPrompt"/>), where nothing runs in front of
    /// it; and each second, in one turn after another, while one runs in front of a shell marking none, whose return may
    /// draw nothing more.</summary>
    private static readonly TimeSpan FrontAskedEvery = TimeSpan.FromSeconds(1);

    /// <summary>The terminal's links: web addresses and stack frames as the consoles find them, and any path to a file, a
    /// relative one under the folder the shell said it is in, then the open folder's, each asked of the disk off the window's
    /// thread; no relative one while the shell says it is in another machine's folder (OSC 7) or runs a shell on another
    /// machine in front of it, until this machine's shell is back (<see cref="FrontAskedEvery"/>), which ends that folder
    /// too. A line's links are made once for each time they are found, so a frame drawing the line again makes nothing.</summary>
    private void AddTerminalLinks(ToolWindows.TerminalPanel terminal)
    {
        ConsoleLinks links = new() { FilePaths = true };
        TerminalLinks = links;
        System.Runtime.CompilerServices.ConditionalWeakTable<FoundLink[], (int Start, int Length, object Target, bool Hidden)[]> given = [];
        string? shellFolder = null;
        bool elsewhere = false;
        // The shell the system last told of, and whether a program in front of it ran a shell on another machine.
        int toldOf = 0;
        bool inFront = false;
        bool asking = false;
        long asked = 0;
        links.Folders = () => elsewhere ? [] : session.ConsoleFolders(shellFolder);
        // Drawn again in a frame of its own: a change of the shell's folder forgets what was found while a frame is drawn.
        links.Changed += (_, _) => UiThread.Post(terminal.View.InvalidateVisual);
        terminal.View.Links = text =>
        {
            Terminal.TerminalSession? active = terminal.Active;
            bool atPrompt = active?.Screen.AtOwnPrompt == true;
            if (!atPrompt)
            {
                AskElsewhere();
            }
            else if (toldOf == active!.ProcessId)
            {
                // Its own prompt is a later word than the system's last: nothing runs in front of it.
                inFront = false;
            }
            string? at = active?.Screen.WorkingDirectory;
            bool away = active is not null && (active.Screen.IsElsewhere || !atPrompt && inFront && toldOf == active.ProcessId);
            if (at != shellFolder || away != elsewhere)
            {
                shellFolder = at;
                elsewhere = away;
                links.Forget();
            }
            FoundLink[] found = links.In(text);
            if (found.Length == 0)
            {
                return [];
            }
            if (!given.TryGetValue(found, out (int Start, int Length, object Target, bool Hidden)[]? each))
            {
                each = new (int, int, object, bool)[found.Length];
                for (int i = 0; i < found.Length; i++)
                {
                    each[i] = (found[i].Start, found[i].Length, found[i].Target, found[i].Hidden);
                }
                given.Add(found, each);
            }
            return each;
        };
        terminal.View.LinkTo = ProgramLink;
        terminal.View.LinkClicked += (_, target) => OpenLink((LinkTarget)target);

        void AskElsewhere()
        {
            if (asking || System.Diagnostics.Stopwatch.GetElapsedTime(asked) < FrontAskedEvery || terminal.Active?.ProcessId is not int shell)
            {
                return;
            }
            asking = true;
            IdeErrors.Observe(AskAsync(shell));
        }

        async Task AskAsync(int shell)
        {
            try
            {
                bool again;
                do
                {
                    asked = System.Diagnostics.Stopwatch.GetTimestamp();
                    // Asked as a frame is drawn, the answer is taken in a turn of its own however soon it came.
                    bool? said = await BackgroundWork.Run(() => DotnetProcesses.ElsewhereInFront(shell))
                        .ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.ForceYielding);
                    Terminal.TerminalSession? shown = terminal.Active is { } active && active.ProcessId == shell ? active : null;
                    if (said == false && inFront && shell == toldOf)
                    {
                        // What ran a shell elsewhere in front of this shell is gone, and with it the folder it said.
                        shown?.Screen.BackInFront();
                    }
                    // The shell's own prompt, come since the system was asked, is the later word.
                    bool now = said == true && shown?.Screen.AtOwnPrompt != true;
                    if (now != inFront || shell != toldOf)
                    {
                        toldOf = shell;
                        inFront = now;
                        terminal.View.InvalidateVisual();
                    }
                    again = now && shown is { Screen.MarksOwnPrompts: false };
                    if (again)
                    {
                        await Task.Delay(FrontAskedEvery);
                        again = terminal.Active?.ProcessId == shell;
                    }
                }
                while (again);
            }
            finally
            {
                asking = false;
            }
        }
    }

    /// <summary>What a link a program made in the terminal opens (OSC 8, as Spectre.Console's link markup writes): a web
    /// address in the browser, a file address on this machine its file or folder once clicked; null for any other, which
    /// stays text. The view asks it as it draws, so it asks nothing of the disk, and an address naming another host, a
    /// share, a device or an automount root is never a link (<see cref="FoundPaths.OfFileAddress"/>): drawing a line reaches
    /// no other machine, nor mounts anything.</summary>
    public static LinkTarget? ProgramLink(string address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out Uri? uri))
        {
            return null;
        }
        if (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
        {
            return new WebLink(uri);
        }
        return FileOf(uri);
    }

    /// <summary>A file address' file or folder on this machine, at the lines its fragment names (#L240-L263); null for another's.</summary>
    private static ProgramFileLink? FileOf(Uri address) =>
        FoundPaths.OfFileAddress(address) is { } path ? new ProgramFileLink(path, LinkedLines.OfFragment(address.Fragment)) : null;

    /// <summary>What an address written in a file's comment or string opens (<see cref="DocumentDecorations.Addresses"/>), its
    /// editor's Go to Declaration following it: a web address in the browser, a file address on this machine its file or
    /// folder once followed, as a program's link in the terminal (<see cref="ProgramLink"/>), so drawing it asks nothing of
    /// the disk; null for any other, which stays text.</summary>
    public static readonly Func<string, object?> WrittenLink = address => WebAddresses.Parse(address) is not { } uri ? null
        : uri.IsFile ? FileOf(uri)
        : new WebLink(uri);

    /// <summary>Opens a path a program linked, once clicked: its file in the editor, else its folder in the file manager,
    /// as the disk has them, asked off the window's thread; one that is neither is said in the status bar. A name there is none of
    /// may have its lines written after it (File.cs:240, or a #L240 an agent escaped as part of the name).</summary>
    private async Task OpenProgramFileAsync(string path, LinkedLines? lines)
    {
        (string? file, bool folder) = await BackgroundWork.Run(() => File.Exists(path) ? (PathNames.Canonical(path), false) : ((string?)null, Directory.Exists(path)));
        if (file is null && !folder && lines is null && LinkedLines.After(path) is ({ } before, { } after))
        {
            file = await FoundPaths.FileAsync(before);
            lines = after;
        }
        if (file is not null)
        {
            OpenLink(new FileLink(file, lines?.From ?? default) { Last = lines?.Last });
        }
        else if (folder)
        {
            ShowInFileManager(path);
        }
        else
        {
            Say(WindowWords.LinkNamesMissing(path));
        }
    }

    /// <summary>Opens what a link names: a file at its line and column in the editor, a folder in the person's file
    /// manager, an address a program serves on this machine in the browser Settings names and any other in the system's, or a breakpoint in the Breakpoints window.</summary>
    public void OpenLink(LinkTarget target)
    {
        UiThread.Check();
        switch (target)
        {
            case FileLink file:
                if (file.CompiledLines)
                {
                    NavigateTo(file.Path, CSharp.ServerPlaces.PositionOfCompiled(file.Path, CSharp.ServerPlaces.TextOf(Editors, file.Path),
                        new Lsp.LspPosition(file.Position.Line, file.Position.Column)));
                }
                else
                {
                    NavigateTo(file.Path, file.Position);
                }
                if (Editors.Active is { } active && PathNames.Same(active.Path, file.Path))
                {
                    if (file.Last is { } last)
                    {
                        Editors.CodeEditor.ShowLines(file.Position.Line, last);
                    }
                    Editors.CodeEditor.Focus();
                }
                break;
            case FolderLink folder:
                ShowInFileManager(folder.Path);
                break;
            case WebLink web when session.Aspire.Apps.FirstOrDefault(app => app.Dashboard?.Opens(web.Address) == true) is { } signedIn:
                // A run's dashboard login as its AppHost writes it, opened signed in, its token on no command line.
                OpenDashboard(signedIn);
                break;
            case WebLink web when WebAddress.OnItsOwnMachine(web.Address):
                // What a program serves here, opened as its page is from Requests, Containers and Aspire.
                BrowsePage(web.Address);
                break;
            case WebLink web:
                Browse(web.Address);
                break;
            case ProgramFileLink named:
                IdeErrors.Observe(OpenProgramFileAsync(named.Path, named.Lines));
                break;
            case BreakpointLink breakpoint:
                ShowBreakpoints(breakpoint.Breakpoint);
                break;
            case RestartLink:
                RestartForBrowser();
                break;
        }
    }

    /// <summary>Opens an address in the person's browser, through the system's launcher as every link the IDE opens is: the
    /// browser is the person's, never ended with the IDE.</summary>
    public void Browse(Uri address) => Browse(address, null);

    /// <summary>Opens a page a run serves (a resource's endpoint, a container's port) in the browser Settings names, else the
    /// system's default.</summary>
    private void BrowsePage(Uri page) => Browse(page, PageBrowsers.Of(settings.Browser));

    /// <summary>Opens an address in the person's browser: through the system's launcher as every link the IDE opens is, or
    /// in the browser program a run names (<paramref name="browser"/>), started apart; a window nobody sees opens neither.
    /// The browser is the person's, never ended with the IDE.</summary>
    public void Browse(Uri address, PageBrowser? browser)
    {
        UiThread.Check();
        browsed.Add(address);
        if (browser is not null)
        {
            IdeErrors.Observe(BrowseInAsync(address, browser));
        }
        else if (!Unseen)
        {
            IdeErrors.Observe(Launcher.LaunchUriAsync(address));
        }
    }

    /// <summary>Opens an address in a browser program, its command found off the window's thread (a name on the PATH as
    /// the login shell has it); what fails is said in the status bar.</summary>
    private async Task BrowseInAsync(Uri address, PageBrowser browser)
    {
        (System.Diagnostics.ProcessStartInfo? start, bool bundle, Words? whyNot) = await BackgroundWork.Run(() => PageBrowsers.Opening(browser, address));
        if (start is null)
        {
            status.Text = PageBrowsers.NotOpened(address, whyNot!);
            return;
        }
        browsersStarted.Add(ChildProcesses.Display(start));
        if (Unseen)
        {
            return;
        }
        try
        {
            if (bundle)
            {
                // The system's open ends once the app has the page.
                ChildResult opened = await ChildProcesses.RunAsync(start, limit: TimeSpan.FromSeconds(30));
                if (!opened.Succeeded)
                {
                    status.Text = PageBrowsers.NotOpened(address, LaunchWords.BrowserDidNotOpen(browser.Where, browser.Line, opened.Worded));
                }
                return;
            }
            ChildProcesses.StartApart(start);
        }
        catch (Exception failed) when (ChildFailures.Of(failed))
        {
            status.Text = PageBrowsers.NotOpened(address, LaunchWords.BrowserDidNotStart(browser.Where, browser.Line, RefusedException.Of(failed)));
        }
    }

    private readonly List<string> played = [];
    private readonly List<string> handed = [];

    /// <summary>Every sound file the window was asked to play, in order, kept since a window shown nowhere plays none.</summary>
    public IReadOnlyList<string> Played => played;

    /// <summary>Every file the window handed the system's player, in order, or would have where nobody sees it: a sound as it
    /// is, or the WAV an Ogg Vorbis or MP3 was decoded to.</summary>
    public IReadOnlyList<string> SoundsHanded => handed;

    /// <summary>Plays a sound file through the system's player (<see cref="Sounds"/>), decoded off the window's thread where
    /// the player takes it only so; why where it cannot, said in the status bar unless not <paramref name="sayWhyNot"/>. A
    /// window nobody sees (<see cref="Unseen"/>) plays nothing.</summary>
    public async Task<Words?> PlaySoundAsync(string file, bool sayWhyNot = true)
    {
        UiThread.Check();
        played.Add(file);
        (string? playable, Words? whyNot) = await BackgroundWork.Run(() => Sounds.Playable(file, State.StateStore.CacheIn(StateFolder, "sounds")));
        if (playable is null)
        {
            return Said(whyNot);
        }
        handed.Add(playable);
        if (Unseen)
        {
            return null;
        }
        return Said(await Sounds.PlayAsync(playable));

        Words? Said(Words? why)
        {
            if (sayWhyNot && why is not null)
            {
                status.Text = why;
            }
            return why;
        }
    }

    private readonly List<string> shownInFileManager = [];

    /// <summary>Every file and folder the window showed in the file manager, in order (where a publish landed, the
    /// Explorer's Reveal, the log), kept since the headless platform opens nothing.</summary>
    public IReadOnlyList<string> ShownInFileManager => shownInFileManager;

    /// <summary>Shows a file chosen in its folder, or a folder's contents, in the person's file manager: the only way the
    /// IDE opens it (<see cref="FileManager"/>), the file manager the person's, never ended with the IDE.</summary>
    public void ShowInFileManager(string path)
    {
        UiThread.Check();
        shownInFileManager.Add(path);
        FileManager.Show(this, path);
    }

    /// <summary>Open browser after launch: the plan's browser URL opens once its program listens there (its port takes
    /// a connection), or a container's service answers HTTP there, the status adding to what it says meanwhile that it
    /// waits, and saying what it said alone once the page opens; never once the program ended, nor for a launch of the same
    /// name that came after it. Each part of a run waits for its own.</summary>
    private void OpenBrowserOnceListening(LaunchPlan plan, Task ended)
    {
        if (BrowserLaunch.Address(plan.BrowserUrl) is { } address)
        {
            PageBrowser? browser = PageBrowsers.Of(plan.BrowserLine, plan.Name, settings.Browser);
            OpenOnceUp(plan.Name, address, plan.BrowserService, ended, () => Browse(address, browser));
        }
    }

    /// <summary>Open browser after launch, an AppHost's: its dashboard, signed in (<see cref="OpenDashboard"/>), once it
    /// answers at its page; where its orchestrator places that, once placed.</summary>
    private void OpenDashboardOnceAnswering(AspireAppRun app)
    {
        if (app.Dashboard is not { } dashboard)
        {
            app.DashboardAwaited = true;
            return;
        }
        app.DashboardAwaited = false;
        OpenOnceUp(app.Name, dashboard.Page, app.Name, app.Runner.Ended, () => OpenDashboard(app));
    }

    /// <summary>An AppHost's dashboard in the browser its configuration or Settings names, signed in, its token on no command
    /// line (<see cref="DashboardLogin"/>); nothing once its run ends.</summary>
    private void OpenDashboard(AspireAppRun app)
    {
        if (app.Dashboard is { } dashboard && !app.Lifetime.IsCancellationRequested)
        {
            Browse(dashboard.Next(), PageBrowsers.Of(app.Configuration.Browser, app.Name, settings.Browser));
        }
    }

    /// <summary>Opens a run's page (<paramref name="open"/>) once its program listens at <paramref name="address"/>, or, for
    /// a <paramref name="service"/>, answers HTTP there, the status saying meanwhile that it waits; never once
    /// <paramref name="ended"/>, nor for a later wait of the same <paramref name="name"/>.</summary>
    private void OpenOnceUp(string name, Uri address, string? service, Task ended, Action open)
    {
        browserWaits.GetValueOrDefault(name)?.Cancel();
        CancellationTokenSource waiting = browserWaits[name] = new CancellationTokenSource();
        IdeErrors.Observe(ended.ContinueWith(_ => waiting.Cancel(), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default));
        TimeSpan limit = Waits.Of(BrowserLaunch.AnswerLimit);
        (Words? Text, ProblemSeverity? Severity, StatusPlace? Place) before = status.Said;
        Words? saying = service is null ? null : BrowserLaunch.Waiting(before.Text, service, address);
        if (saying is not null)
        {
            status.Say(saying, before.Severity, before.Place);
        }
        // Not background work: it lasts as long as the program takes to listen, which no screenshot or settling test waits for.
        IdeErrors.Observe(BackgroundWork.Unheld(async () =>
        {
            bool? up = service is null ? await BrowserLaunch.ListeningAsync(address, waiting.Token) : await BrowserLaunch.AnsweringAsync(address, limit, waiting.Token);
            UiThread.Post(() =>
            {
                // The wait's words give way to those before, unless anything since (a later launch's wait too) took their place.
                if (saying is not null && ReferenceEquals(browserWaits.GetValueOrDefault(name), waiting) && status.Text == saying && up != false)
                {
                    status.SayAgain(before);
                }
                if (ReferenceEquals(browserWaits.GetValueOrDefault(name), waiting))
                {
                    browserWaits.Remove(name);
                }
                if (up is null || waiting.IsCancellationRequested)
                {
                    return;
                }
                if (up == true)
                {
                    open();
                }
                else
                {
                    status.Text = service is null ? BrowserLaunch.NotResponding(address) : BrowserLaunch.NotAnswered(service, address, limit);
                }
            });
        }));
    }
}
