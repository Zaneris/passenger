using System.Collections.ObjectModel;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Passenger.App.Settings;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Terminal;

namespace Passenger.App.ToolWindows;

/// <summary>A tab of the Terminal window: a shell, called after what runs in it, else the folder it waits in, or a program a
/// run configuration runs there, called after the configuration; or whatever name the person gave it, which stays.</summary>
public sealed class TerminalTab(TerminalSession session, string name, Run.TerminalRun? run = null, Words? title = null, string? folder = null) : Observable
{
    private bool isActive;
    private bool hasEnded;
    private readonly Words? titled = title;
    private Words shown = title ?? Words.Verbatim(name);

    public TerminalSession Session { get; } = session;

    public string Name { get; } = name;

    /// <summary>The tab's words as it shows them, told apart from another's of the same (<see cref="TerminalPanel"/>).</summary>
    public Words Title
    {
        get => shown;
        internal set
        {
            if (value.Shown != shown.Shown)
            {
                Set(ref shown, value);
            }
        }
    }

    /// <summary>The name the person gave it, or null.</summary>
    public string? Given { get; internal set; }

    /// <summary>What runs in its shell now, as the tab names it, or null at a prompt.</summary>
    internal string? Running { get; set; }

    /// <summary>Whether it is a person's shell, whose given name its folder keeps.</summary>
    public bool IsShell => folder is not null;

    /// <summary>What it is called where the person gave it no name: a program's or the agents' by its own, a shell after what
    /// runs in it, else its folder, the home folder as a shell writes it.</summary>
    internal Words Own
    {
        get
        {
            if (folder is null)
            {
                return titled ?? Words.Verbatim(Name);
            }
            string at = Path.TrimEndingDirectorySeparator(Session.Screen.WorkingDirectory ?? folder);
            return Words.Verbatim(Running ?? (PathNames.Same(at, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)) ? "~"
                : Path.GetFileName(at) is { Length: > 0 } last ? last : at));
        }
    }

    /// <summary>The program the tab runs in place of a shell, or null for a shell's.</summary>
    public Run.TerminalRun? Run { get; } = run;

    /// <summary>The programs running in its shell, by name (<see cref="TerminalPrograms"/>); none in a program's own tab.</summary>
    public IReadOnlyList<string> Programs => Run is null && !HasEnded && Session.ProcessId is int shell ? TerminalPrograms.Of(shell) : [];

    public bool IsActive
    {
        get => isActive;
        set => Set(ref isActive, value);
    }

    /// <summary>Whether its program has ended, the tab kept to say how.</summary>
    public bool HasEnded
    {
        get => hasEnded;
        set => Set(ref hasEnded, value);
    }
}

/// <summary>The Terminal window: a shell per tab in the open folder, the first started when the window is first
/// shown, + for another; a tab whose shell ends closes, and the window hides with its last. A run configuration that uses
/// the terminal runs its program in a tab of its own (<see cref="RunAsync"/>), which stays once it ends. A tab the person
/// named comes back with its folder, a new shell in it. Shown, it takes the keys only as asked (<see cref="FocusView"/>, a
/// tab started or chosen), never because a layout shows it. Find searches its scrollback and screen.</summary>
public sealed class TerminalPanel : DockPanel, ToolTabs.ITabbed
{
    private readonly ObservableCollection<TerminalTab> tabs = [];
    private readonly TerminalView view = new() { NothingSelected = Refusals.NothingSelected };
    private readonly Func<string> folder;
    private readonly Func<IReadOnlyList<string>?> named;
    private bool firstComing;

    /// <summary>Whether the tabs the person named in this folder came back.</summary>
    private bool cameBack;

    /// <param name="folder">Where a new shell starts: the folder the window holds or is opening, else the home folder.</param>
    /// <param name="named">The names the person gave shells' tabs in the folder, as it keeps them; null while it is opening
    /// and they are not read yet, until <see cref="FolderCame"/>.</param>
    public TerminalPanel(Func<string> folder, Func<IReadOnlyList<string>?> named)
    {
        this.folder = folder;
        this.named = named;
        tabs.CollectionChanged += (_, _) => Retitle();
        // The shells' tabs are in the window's header, after its title, then New Session.
        ItemsControl strip = new()
        {
            ItemsSource = tabs,
            VerticalAlignment = VerticalAlignment.Center,
            ItemsPanel = new FuncTemplate<Panel?>(ToolTabs.Row),
        };
        ReusedRows.Use(strip, Tab);
        Children.Add(view);
        Bind(BackgroundProperty, this.GetResourceObservable(TokenKeys.Terminal_Background));
        AttachedToVisualTree += (_, _) =>
        {
            if (!firstComing)
            {
                // After what the window does as it shows, so a layout's Terminal starts in the folder it opens then.
                firstComing = true;
                UiThread.Post(() =>
                {
                    firstComing = false;
                    ComeShown();
                });
            }
        };
        Button add = ToolButtons.Of(AppActions.NewTerminalSession, IconKeys.Add, ActionTitles.NewTerminalSession, action => ActionRequested?.Invoke(this, action));
        HeaderTools = new ShrinkingRow { Spacing = Gaps.Tight, Children = { strip, add } };
    }

    /// <summary>Raised when the last shell has ended, so the window can hide.</summary>
    public event EventHandler? Emptied;

    /// <summary>One of the window's actions asked for by its button.</summary>
    public event EventHandler<string>? ActionRequested;

    /// <summary>The names the person gave shells' tabs changed (<see cref="GivenNames"/>).</summary>
    public event EventHandler? NamesChanged;

    /// <summary>A command the shell of a person's tab ran failed, with its exit status (<see cref="TerminalSession.CommandEnded"/>).</summary>
    public event EventHandler<int>? CommandFailed;

    /// <summary>The window header's own tools: New Session.</summary>
    public Control HeaderTools { get; }

    /// <summary>The shell to start in place of the user's, and its arguments.</summary>
    public (string App, string[] Arguments)? Shell { get; set; }

    public TerminalView View => view;

    private Editors.FindBar? find;

    /// <summary>Find over the terminal's scrollback and screen, as a console's Find over its text, made over it the first
    /// time it is asked for.</summary>
    public Editors.FindBar Find
    {
        get
        {
            if (find is null)
            {
                find = new Editors.FindBar { [DockProperty] = Dock.Top };
                Children.Insert(Children.IndexOf(view), find);
                find.Attach(view);
            }
            return find;
        }
    }

    public IReadOnlyList<TerminalTab> Tabs => tabs;

    public TerminalSession? Active => ActiveTab?.Session;

    /// <summary>The tab shown, a shell's or a program's.</summary>
    public TerminalTab? ActiveTab => tabs.FirstOrDefault(t => t.IsActive);

    /// <summary>Runs a program in a tab of its own named for what runs it (a run configuration), or titled so, in place of an ended one
    /// of that name, and shows it, the keys going to it; an attached agent's comes behind the tab the person has the keys in,
    /// else without them. The program gets the terminal's variables over those the start
    /// sets, and leads a process group of its own (a session, on macOS and Linux). Throws a <see cref="Run.LaunchException"/>
    /// saying why it could not start, which its tab says too.</summary>
    public async Task<Run.TerminalRun> RunAsync(string name, System.Diagnostics.ProcessStartInfo start, Words? title = null)
    {
        UiThread.Check();
        bool agents = AgentAsks.Beside;
        bool keysStay = agents && view.IsFocused;
        TerminalTab? held = keysStay ? ActiveTab : null;
        int at = tabs.Count;
        if (tabs.FirstOrDefault(t => t.HasEnded && t.Name == name && t != held) is { } ended)
        {
            at = tabs.IndexOf(ended);
            tabs.RemoveAt(at);
            IdeErrors.Observe(ended.Session.DisposeAsync().AsTask());
        }
        TerminalSession session = new(view.Session?.Screen.Columns ?? 120, view.Session?.Screen.Rows ?? 30);
        Run.TerminalRun run = new(name, session, start);
        TerminalTab tab = new(session, name, run, title);
        tabs.Insert(at, tab);
        if (!keysStay)
        {
            Show(tab, focus: !agents);
        }
        if (!keysStay && view.Bounds.Width <= 0)
        {
            // The window just shown: the view is laid out, and the screen takes its size, before the program draws.
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => view.Session = session, Avalonia.Threading.DispatcherPriority.Loaded);
        }
        session.Exited += (_, code) =>
        {
            tab.HasEnded = true;
            run.OnExited(code);
        };
        try
        {
            await session.StartAsync(start.WorkingDirectory, start.FileName, [.. start.ArgumentList], Variables(start));
        }
        catch (Exception failed) when (failed is IOException or InvalidOperationException or ArgumentException or System.ComponentModel.Win32Exception)
        {
            Words problem = ToolWindowWords.CouldNotStart(Path.GetFileName(start.FileName), RefusedException.Of(failed));
            tab.HasEnded = true;
            run.Failed(problem);
            throw new Run.LaunchException(problem);
        }
        if (session.ProcessId is int process)
        {
            run.Started(process);
        }
        else
        {
            run.NeverStarted();
        }
        return run;
    }

    /// <summary>A start's environment as the terminal takes it, over the IDE's own: each variable it sets, and an empty value
    /// for each it takes away (a git hook's, for one).</summary>
    private static Dictionary<string, string> Variables(System.Diagnostics.ProcessStartInfo start)
    {
        Dictionary<string, string> variables = new(start.Environment.Count, OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        foreach ((string name, string? value) in start.Environment)
        {
            variables[name] = value ?? string.Empty;
        }
        foreach (System.Collections.DictionaryEntry inherited in Environment.GetEnvironmentVariables())
        {
            if (inherited.Key is string name && !start.Environment.ContainsKey(name))
            {
                variables[name] = string.Empty;
            }
        }
        return variables;
    }

    /// <summary>Starts a shell in a tab of its own and shows it with the keys: in the open folder, or in another (Open In,
    /// Terminal).</summary>
    public Task<TerminalSession> NewSessionAsync(string? at = null)
    {
        ComeBack();
        return NewSessionAsync(at, focus: true);
    }

    /// <summary>The names the person gave the shells' tabs, in the tabs' order: those not come back yet too.</summary>
    public IReadOnlyList<string> GivenNames => [.. Coming, .. tabs.Where(t => t.IsShell).Select(t => t.Given).OfType<string>()];

    /// <summary>The names whose tabs have not come back yet: none but those of no tab still here.</summary>
    private IEnumerable<string> Coming => cameBack ? [] : (named() ?? []).Where(name => !tabs.Any(t => t.Given == name));

    /// <summary>A folder opened and the names it keeps are read: its tabs come back, at once where the Terminal is shown.</summary>
    public void FolderCame()
    {
        cameBack = false;
        if (this.IsAttachedToVisualTree())
        {
            ComeShown();
        }
    }

    /// <summary>What the Terminal shows as it comes into sight: the folder's named tabs, else a shell where it has no tab yet;
    /// none while the folder's names are still being read, whose coming starts them (<see cref="FolderCame"/>).</summary>
    private void ComeShown()
    {
        if (named() is null)
        {
            return;
        }
        TerminalTab? shown = ActiveTab;
        ComeBack();
        if (tabs.Count == 0)
        {
            IdeErrors.Observe(NewSessionAsync(null, focus: false));
        }
        else if ((shown ?? tabs[0]) is { IsActive: false } first)
        {
            Show(first, focus: false);
        }
    }

    /// <summary>Starts a shell for each tab the person named in the folder when it was last open, once.</summary>
    private void ComeBack()
    {
        if (cameBack || named() is null)
        {
            return;
        }
        string[] coming = [.. Coming];
        cameBack = true;
        foreach (string name in coming)
        {
            IdeErrors.Observe(NewSessionAsync(null, focus: false, name));
        }
    }

    /// <summary>Gives a tab the person's name for it, or its own back for the one it would have.</summary>
    public void Rename(TerminalTab tab, string name)
    {
        tab.Given = name.Length == 0 || name == tab.Own.Shown ? null : name;
        Retitle();
        NamesChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Gives each tab its words: the person's name for it, else its own, numbered where a tab before it has the same.</summary>
    private void Retitle()
    {
        Dictionary<string, int> met = new(StringComparer.Ordinal);
        foreach (TerminalTab tab in tabs)
        {
            Words own = tab.Given is { } given ? Words.Verbatim(given) : tab.Own;
            int count = met[own.Shown] = met.GetValueOrDefault(own.Shown) + 1;
            tab.Title = count == 1 || tab.Given is not null ? own : ToolWindowWords.TerminalTabCounted(name: own, count: count);
            if (tab.IsActive)
            {
                ShownWords.Set(view, Avalonia.Automation.AutomationProperties.NameProperty, tab.Title);
            }
        }
    }

    /// <summary>How long a command has run before its tab is named after it, so one that ends at once changes nothing.</summary>
    private static readonly TimeSpan NamedAfter = TimeSpan.FromMilliseconds(400);

    /// <summary>Has a shell's tab named after what runs in it, once that has run a moment, and after its folder at each prompt.</summary>
    private void FollowRuns(TerminalTab tab)
    {
        TerminalScreen screen = tab.Session.Screen;
        Debounce looking = new(NamedAfter, LookAsync);
        screen.CommandStarted += looking.Restart;
        screen.Prompted += () =>
        {
            looking.Stop();
            tab.Running = null;
            Retitle();
        };
        tab.Session.Exited += (_, _) => looking.Stop();

        async Task LookAsync()
        {
            if (screen.Command is not { Own: true, Status: null } run)
            {
                return;
            }
            // A shell that doesn't say its line is asked of the system, by the program in front of it.
            string? name = run.Line is { } line ? TerminalPrograms.CommandOf(line)
                : tab.Session.ProcessId is int shell ? await BackgroundWork.Run(() => TerminalPrograms.Of(shell) is [var first, ..] ? first : null) : null;
            if (name is not null && screen.Command == run && run.Status is null && tabs.Contains(tab))
            {
                tab.Running = name;
                Retitle();
            }
        }
    }

    /// <summary>Starts a shell in a tab of its own, <paramref name="given"/> the person's name for it, and shows it, with the
    /// keys only where <paramref name="focus"/> says.</summary>
    private async Task<TerminalSession> NewSessionAsync(string? at, bool focus, string? given = null)
    {
        at ??= folder();
        TerminalSession session = new(view.Session?.Screen.Columns ?? 120, view.Session?.Screen.Rows ?? 30);
        TerminalTab tab = new(session, ShellName, folder: at) { Given = given };
        FollowRuns(tab);
        tabs.Add(tab);
        Show(tab, focus);
        session.Exited += (_, code) =>
        {
            // A shell failing before anything reached it (a program not there, an option refused) ended as it started.
            if (code != 0 && !session.TookInput && tabs.Contains(tab))
            {
                tab.HasEnded = true;
                session.Screen.Feed($"{ToolWindowWords.ShellUnstarted(ExitCodes.Words(code)).Shown}\r\n");
                return;
            }
            Close(tab, keys: view.IsFocused);
        };
        session.CommandEnded += (_, status) =>
        {
            if (status != 0)
            {
                CommandFailed?.Invoke(this, status);
            }
        };
        try
        {
            await StartShellAsync(session, at, Shell);
        }
        catch (Exception failed) when (failed is IOException or InvalidOperationException or ArgumentException or System.ComponentModel.Win32Exception)
        {
            tab.HasEnded = true;
            session.Screen.Feed($"{ToolWindowWords.ShellUnstarted(RefusedException.Of(failed)).Shown}\r\n");
        }
        return session;
    }

    /// <summary>Starts a shell in a session: the one Settings gives (<see cref="Shell"/>), else the system's; throws saying
    /// why where Settings names no program. Where the folder's projects take another .NET installation than the one found
    /// for every folder (<see cref="Dotnet.Apart"/>), the shell finds the dotnet the folder runs first, through its folder
    /// where it holds .NET's layout alone, else one lending it that dotnet alone (<see cref="Dotnet.PathFolder"/>), and has
    /// the installation as DOTNET_ROOT; elsewhere its environment is the IDE's.</summary>
    private static async Task StartShellAsync(TerminalSession session, string at, (string App, string[] Arguments)? shell)
    {
        if (shell is { } given && string.IsNullOrWhiteSpace(given.App))
        {
            throw new RefusedException(ToolWindowWords.ShellPathNamesNone(SettingsDialog.PlaceOf(SettingsDialog.TerminalPage, SettingsWords.TerminalShellLabel)));
        }
        (FirstOnPath? first, string zsh) = await BackgroundWork.Run(() =>
        {
            string zsh = FirstOnPath.ZshFolder(State.StateStore.Cache("terminal"));
            return (Dotnet.Apart(at) is { } root ? new FirstOnPath(Dotnet.PathFolder(Dotnet.HostFolder(at), State.StateStore.DefaultRoot), RuntimeVariables.Root, root, zsh) : null, zsh);
        });
        await session.StartAsync(at, shell?.App, shell?.Arguments, first: first, marks: zsh);
    }

    /// <summary>What a shell's tab is called where nothing says what runs in it or where.</summary>
    private const string ShellName = "Shell";

    /// <summary>The name of the tab agents' commands run in.</summary>
    [VerbatimWords("the name the tab is known by, its title said in the person's language")]
    public const string AgentShellName = "Agent Shell";

    private static bool IsAgentShell(TerminalTab tab) => tab.Run is null && tab.Name == AgentShellName;

    /// <summary>How long the agents' shell is given to prompt as it starts.</summary>
    private static readonly TimeSpan AgentPromptLimit = TimeSpan.FromSeconds(20);

    /// <summary>The agents' tab, and its start: done once its shell has prompted, with why not where it could not.</summary>
    private (TerminalTab Tab, Task<(TerminalSession Shell, string? Problem)> Ready)? agents;

    /// <summary>The shell agents' commands run in (terminal_run), in a tab of its own, never a person's: null until the first
    /// is started (<see cref="AgentShellAsync"/>), and again once its shell has ended.</summary>
    public TerminalSession? AgentShell => agents is { } own && tabs.Contains(own.Tab) ? own.Tab.Session : null;

    /// <summary>The shell agents' commands run in, at its first prompt, in the window's one tab of it: the one running or
    /// starting, else one started in the open folder, in place of one that could not start; shown with the keys only where
    /// <paramref name="show"/> says (an agent's own IDE), else shown only while no tab is and the person hasn't the keys here, the keys left where they are. Its
    /// problem is why it could not start, or ended before it prompted, else null.</summary>
    public Task<(TerminalSession Shell, string? Problem)> AgentShellAsync(bool show)
    {
        UiThread.Check();
        if (agents is { } own && tabs.Contains(own.Tab) && (!own.Ready.IsCompleted || own.Tab.Session.IsRunning))
        {
            return own.Ready;
        }
        int at = tabs.Count;
        bool keysStay = !show && view.IsFocused;
        TerminalTab? held = keysStay ? ActiveTab : null;
        // One that ended, or could not start and says why, keeps its tab until the next start takes its place: never one the person has the keys in.
        if (tabs.FirstOrDefault(t => IsAgentShell(t) && t != held) is { } ended)
        {
            at = tabs.IndexOf(ended);
            tabs.RemoveAt(at);
            IdeErrors.Observe(ended.Session.DisposeAsync().AsTask());
        }
        TerminalSession session = new(view.Session?.Screen.Columns ?? 120, view.Session?.Screen.Rows ?? 30);
        TerminalTab tab = new(session, AgentShellName, title: ToolWindowWords.AgentShell);
        tabs.Insert(at, tab);
        if (show || ActiveTab is null && !keysStay)
        {
            Show(tab, focus: show);
        }
        int code = 0;
        session.Exited += (_, exited) =>
        {
            code = exited;
            if (tab.IsActive && view.IsFocused)
            {
                // The person's keys are in it: it stays, ended, until the next start takes its place.
                tab.HasEnded = true;
                return;
            }
            Close(tab, keys: false);
        };
        Task<(TerminalSession, string?)> ready = StartAsync();
        agents = (tab, ready);
        return ready;

        async Task<(TerminalSession, string?)> StartAsync()
        {
            (string App, string[] Arguments)? given = Shell;
            string program = (given ?? TerminalSession.DefaultShell()).App;
            try
            {
                await StartShellAsync(session, folder(), given);
            }
            catch (Exception failed) when (failed is IOException or InvalidOperationException or ArgumentException or System.ComponentModel.Win32Exception)
            {
                session.Screen.Feed($"{ToolWindowWords.ShellUnstarted(RefusedException.Of(failed)).Shown}\r\n");
                return (session, $"Passenger could not start the Agent Shell's shell, '{program}': {failed.Message}");
            }
            // Its first prompt before anything is typed: output alone is not it, since ConPTY clears the screen before the shell starts.
            long began = Stopwatch.GetTimestamp();
            long changed = began;
            int version = -1;
            while (Stopwatch.GetElapsedTime(began) < AgentPromptLimit
                && (Prompt(session.Screen).Length == 0 || Stopwatch.GetElapsedTime(changed) < TimeSpan.FromMilliseconds(300)))
            {
                if (!session.IsRunning)
                {
                    string said = string.Join(' ', session.Screen.Lines.Select(l => l.Text().Trim()).Where(l => l.Length > 0)).Trim();
                    return (session, $"The Agent Shell's shell, '{program}', ended as it started, with {ExitCodes.Said(code)}{(said.Length > 0 ? $": {said}" : string.Empty)}");
                }
                if (session.Screen.Version != version)
                {
                    version = session.Screen.Version;
                    changed = Stopwatch.GetTimestamp();
                }
                await Task.Delay(50);
            }
            return (session, null);
        }
    }

    /// <summary>The text before the cursor on its line, which at a shell waiting for a command is its prompt.</summary>
    public static string Prompt(TerminalScreen screen) =>
        screen.IsAlternate ? string.Empty : screen.Lines[screen.CursorRow].Text(0, screen.CursorColumn);

    /// <summary>Ends every shell, and every program with all it started, as the IDE closes.</summary>
    public Task CloseAllAsync()
    {
        TerminalTab[] closing = [.. tabs];
        tabs.Clear();
        cameBack = false;
        view.Session = null;
        foreach (TerminalTab tab in closing)
        {
            tab.Run?.End();
        }
        return Task.WhenAll(closing.Select(tab => tab.Session.DisposeAsync().AsTask()));
    }

    public bool StepTab(int step)
    {
        if (tabs.Count < 2 || ActiveTab is not { } shown)
        {
            return false;
        }
        Show(tabs[(((tabs.IndexOf(shown) + step) % tabs.Count) + tabs.Count) % tabs.Count]);
        return true;
    }

    private void Show(TerminalTab tab, bool focus = true)
    {
        foreach (TerminalTab each in tabs)
        {
            each.IsActive = each == tab;
        }
        view.Session = tab.Session;
        ShownWords.Set(view, Avalonia.Automation.AutomationProperties.NameProperty, tab.Title);
        if (focus)
        {
            FocusView();
        }
    }

    /// <summary>The keys to the shell, once the view is laid out (a control not yet arranged cannot take the focus).</summary>
    public void FocusView() => Avalonia.Threading.Dispatcher.UIThread.Post(() => view.Focus(), Avalonia.Threading.DispatcherPriority.Loaded);

    public bool CloseTab()
    {
        if (ActiveTab is not { } shown)
        {
            return false;
        }
        CloseByPerson(shown);
        return true;
    }

    /// <summary>Asks the person whether to end the programs named, which run in a shell whose tab closes; null where nobody is
    /// there to ask, and they end unasked.</summary>
    public Func<IReadOnlyList<string>, Task<bool>>? AskToEnd { get; set; }

    /// <summary>Tabs closed as their × closes one, what runs in them stopped: asked first, once for them all, where a program
    /// other than a shell runs in one, whose unsaved text or work would go with it. A program Run started there is ended as
    /// its Stop ends it.</summary>
    private void CloseByPerson(params IReadOnlyList<TerminalTab> closing)
    {
        if (AskToEnd is { } ask && closing.SelectMany(tab => tab.Programs).Distinct(StringComparer.Ordinal).ToArray() is { Length: > 0 } running)
        {
            IdeErrors.Observe(CloseAskedAsync());
            return;
        }
        CloseEach();

        void CloseEach()
        {
            foreach (TerminalTab tab in closing)
            {
                tab.Run?.End();
                Close(tab);
            }
        }

        async Task CloseAskedAsync()
        {
            if (await ask(running))
            {
                CloseEach();
            }
        }
    }

    /// <summary>The programs running in the shells' tabs, each once, which closing the window or the solution ends.</summary>
    public IReadOnlyList<string> Programs => [.. tabs.SelectMany(t => t.Programs).Distinct(StringComparer.Ordinal)];

    /// <summary>Closes a tab, the one beside it shown in its place, with the keys as <paramref name="keys"/> says.</summary>
    private void Close(TerminalTab tab, bool keys = true)
    {
        int index = tabs.IndexOf(tab);
        if (index < 0)
        {
            return;
        }
        tabs.RemoveAt(index);
        if (tab.IsShell && tab.Given is not null)
        {
            NamesChanged?.Invoke(this, EventArgs.Empty);
        }
        IdeErrors.Observe(tab.Session.DisposeAsync().AsTask());
        if (tabs.Count == 0)
        {
            view.Session = null;
            Emptied?.Invoke(this, EventArgs.Empty);
            return;
        }
        if (tab.IsActive)
        {
            // The agents' shell only where nothing else is left: what the person types on would go to it.
            Show(tabs.Skip(index).Concat(tabs.Take(index).Reverse()).OrderBy(IsAgentShell).First(), keys);
        }
    }

    /// <summary>Close Other Tabs, from a tab's menu or its × clicked with Alt held.</summary>
    private void CloseOthers(TerminalTab tab) => CloseByPerson([.. tabs.Where(other => other != tab)]);

    /// <summary>A tab's menu: Rename…, which shows it first, Close, Close Other Tabs, and another shell.</summary>
    private Control[] MenuOf(TerminalTab tab) =>
    [
        ListMenus.Keyed(ActionTitles.Rename, AppActions.RenameTerminalTab, () =>
        {
            Show(tab);
            ActionRequested?.Invoke(this, AppActions.RenameTerminalTab);
        }),
        ListMenus.Item(SharedWords.Close, () => CloseByPerson(tab)),
        ListMenus.Item(ActionTitles.CloseOtherTabs, () => CloseOthers(tab), tabs.Count > 1 ? null : Refusals.NoOtherTab),
        new Separator(),
        ListMenus.Keyed(ActionTitles.NewTerminalSession, AppActions.NewTerminalSession, () => ActionRequested?.Invoke(this, AppActions.NewTerminalSession)),
    ];

    /// <summary>A shell's tab for whichever shell the strip hands it: its name, muted once the shell has ended, its menu, and
    /// its ×, which stops what runs in the shell it shows and closes it.</summary>
    private Control Tab()
    {
        TextBlock name = new() { VerticalAlignment = VerticalAlignment.Center };
        ToggleButton button = null!;
        button = ToolTabs.Tab(name, () =>
        {
            if (button.DataContext is not TerminalTab tab)
            {
                return;
            }
            CloseByPerson(tab);
        }, ToolWindowWords.CloseSession, () =>
        {
            if (button.DataContext is TerminalTab tab)
            {
                Show(tab);
                CloseOthers(tab);
            }
        });
        button.Click += (_, _) =>
        {
            if (button.DataContext is TerminalTab tab)
            {
                Show(tab);
            }
        };
        ContextMenu menu = new();
        menu.Opening += (_, _) => menu.ItemsSource = button.DataContext is TerminalTab tab ? MenuOf(tab) : [];
        button.ContextMenu = menu;
        return button.Showing<TerminalTab>(tab =>
        {
            ShownWords.Set(name, TextBlock.TextProperty, tab.Title);
            name.Classes.Set(StyleClasses.Muted, tab.HasEnded);
            button.IsChecked = tab.IsActive;
        });
    }
}
