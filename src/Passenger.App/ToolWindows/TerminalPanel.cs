using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.App.Settings;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Terminal;

namespace Passenger.App.ToolWindows;

/// <summary>A tab of the Terminal window: a shell and its name (Local), or a program a run configuration runs there and
/// the configuration's name; its words as the tab shows them, which a shell's say in the person's language.</summary>
public sealed class TerminalTab(TerminalSession session, string name, Run.TerminalRun? run = null, Words? title = null) : Observable
{
    private bool isActive;
    private bool hasEnded;

    public TerminalSession Session { get; } = session;

    public string Name { get; } = name;

    /// <summary>The tab's words: a shell's in the person's language, a run's its configuration's name.</summary>
    public Words Title { get; } = title ?? Words.Verbatim(name);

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
/// the terminal runs its program in a tab of its own (<see cref="RunAsync"/>), which stays once it ends. Shown, it takes
/// the keys only as asked (<see cref="FocusView"/>, a tab started or chosen, stepped to by Next Tab or Previous Tab), never
/// because a layout shows it. Find searches its scrollback and screen (<see cref="Find"/>).</summary>
public sealed class TerminalPanel : DockPanel, ToolTabs.ITabbed
{
    private readonly ObservableCollection<TerminalTab> tabs = [];
    private readonly TerminalView view = new() { NothingSelected = Refusals.NothingSelected };
    private readonly Func<string> folder;
    private int opened;
    private bool firstComing;

    /// <param name="folder">Where a new shell starts: the folder the window holds or is opening, else the home folder.</param>
    public TerminalPanel(Func<string> folder)
    {
        this.folder = folder;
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
            if (tabs.Count == 0 && !firstComing)
            {
                // After what the window does as it shows, so a layout's Terminal starts in the folder it opens then.
                firstComing = true;
                UiThread.Post(() =>
                {
                    firstComing = false;
                    if (tabs.Count == 0)
                    {
                        IdeErrors.Observe(NewSessionAsync(null, focus: false));
                    }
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
    /// of that name, and shows it, the keys going to it. The program gets the terminal's variables over those the start
    /// sets, and leads a process group of its own (a session, on macOS and Linux). Throws a <see cref="Run.LaunchException"/>
    /// saying why it could not start, which its tab says too.</summary>
    public async Task<Run.TerminalRun> RunAsync(string name, System.Diagnostics.ProcessStartInfo start, Words? title = null)
    {
        UiThread.Check();
        int at = tabs.Count;
        if (tabs.FirstOrDefault(t => t.HasEnded && t.Name == name) is { } ended)
        {
            at = tabs.IndexOf(ended);
            tabs.RemoveAt(at);
            IdeErrors.Observe(ended.Session.DisposeAsync().AsTask());
        }
        TerminalSession session = new(view.Session?.Screen.Columns ?? 120, view.Session?.Screen.Rows ?? 30);
        Run.TerminalRun run = new(name, session, start);
        TerminalTab tab = new(session, name, run, title);
        tabs.Insert(at, tab);
        Show(tab);
        if (view.Bounds.Width <= 0)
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
        run.Started(session.ProcessId ?? 0);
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
    public Task<TerminalSession> NewSessionAsync(string? at = null) => NewSessionAsync(at, focus: true);

    /// <summary>Starts a shell in a tab of its own and shows it, with the keys only where <paramref name="focus"/> says.</summary>
    private async Task<TerminalSession> NewSessionAsync(string? at, bool focus)
    {
        TerminalSession session = new(view.Session?.Screen.Columns ?? 120, view.Session?.Screen.Rows ?? 30);
        string name = ++opened == 1 ? "Local" : string.Create(CultureInfo.InvariantCulture, $"Local ({opened})");
        TerminalTab tab = new(session, name, title: opened == 1 ? ToolWindowWords.LocalShell : ToolWindowWords.LocalShellCounted(opened));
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
            Close(tab);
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
            await StartShellAsync(session, at ?? folder(), Shell);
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

    /// <summary>The name of the tab agents' commands run in.</summary>
    public const string AgentShellName = "Agent Shell";

    /// <summary>How long the agents' shell is given to prompt as it starts.</summary>
    private static readonly TimeSpan AgentPromptLimit = TimeSpan.FromSeconds(20);

    /// <summary>The agents' tab, and its start: done once its shell has prompted, with why not where it could not.</summary>
    private (TerminalTab Tab, Task<(TerminalSession Shell, string? Problem)> Ready)? agents;

    /// <summary>The shell agents' commands run in (terminal_run), in a tab of its own, never a person's: null until the first
    /// is started (<see cref="AgentShellAsync"/>), and again once its shell has ended.</summary>
    public TerminalSession? AgentShell => agents is { } own && tabs.Contains(own.Tab) ? own.Tab.Session : null;

    /// <summary>The shell agents' commands run in, at its first prompt, in the window's one tab of it: the one running or
    /// starting, else one started in the open folder, in place of one that could not start; shown with the keys only where
    /// <paramref name="show"/> says (an agent's own IDE), else shown only while no tab is, the keys left where they are. Its
    /// problem is why it could not start, or ended before it prompted, else null.</summary>
    public Task<(TerminalSession Shell, string? Problem)> AgentShellAsync(bool show)
    {
        UiThread.Check();
        int at = tabs.Count;
        if (agents is { } own && tabs.IndexOf(own.Tab) is int index and >= 0)
        {
            if (!own.Ready.IsCompleted || own.Tab.Session.IsRunning)
            {
                return own.Ready;
            }
            // One that could not start keeps its tab, saying why, until the next start takes its place.
            at = index;
            tabs.RemoveAt(at);
            IdeErrors.Observe(own.Tab.Session.DisposeAsync().AsTask());
        }
        TerminalSession session = new(view.Session?.Screen.Columns ?? 120, view.Session?.Screen.Rows ?? 30);
        TerminalTab tab = new(session, AgentShellName, title: ToolWindowWords.AgentShell);
        tabs.Insert(at, tab);
        if (show || ActiveTab is null)
        {
            Show(tab, focus: show);
        }
        int code = 0;
        session.Exited += (_, exited) =>
        {
            code = exited;
            Close(tab);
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

    /// <summary>A shell's tab closed as its × closes it, what runs in it stopped: asked first where a program other than the
    /// shell runs in it, whose unsaved text or work would go with it. A program Run started there is ended as its Stop ends it.</summary>
    private void CloseByPerson(TerminalTab tab)
    {
        if (AskToEnd is { } ask && tab.Programs is { Count: > 0 } running)
        {
            IdeErrors.Observe(CloseAskedAsync());
            return;
        }
        tab.Run?.End();
        Close(tab);

        async Task CloseAskedAsync()
        {
            if (await ask(running))
            {
                Close(tab);
            }
        }
    }

    /// <summary>The programs running in the shells' tabs, each once, which closing the window or the solution ends.</summary>
    public IReadOnlyList<string> Programs => [.. tabs.SelectMany(t => t.Programs).Distinct(StringComparer.Ordinal)];

    private void Close(TerminalTab tab)
    {
        int index = tabs.IndexOf(tab);
        if (index < 0)
        {
            return;
        }
        tabs.RemoveAt(index);
        IdeErrors.Observe(tab.Session.DisposeAsync().AsTask());
        if (tabs.Count == 0)
        {
            view.Session = null;
            Emptied?.Invoke(this, EventArgs.Empty);
            return;
        }
        if (tab.IsActive)
        {
            Show(tabs[Math.Min(index, tabs.Count - 1)]);
        }
    }

    /// <summary>A shell's tab for whichever shell the strip hands it: its name, muted once the shell has ended, and its ×,
    /// which stops what runs in the shell it shows and closes it.</summary>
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
        }, ToolWindowWords.CloseSession);
        button.Click += (_, _) =>
        {
            if (button.DataContext is TerminalTab tab)
            {
                Show(tab);
            }
        };
        return button.Showing<TerminalTab>(tab =>
        {
            ShownWords.Set(name, TextBlock.TextProperty, tab.Title);
            name.Classes.Set(StyleClasses.Muted, tab.HasEnded);
            button.IsChecked = tab.IsActive;
        });
    }
}
