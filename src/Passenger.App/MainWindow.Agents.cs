using System.Net.Sockets;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Passenger.App.Mcp;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>Agents in the window: its own socket, open to them from its start (<c>--no-mcp</c> aside), on which an
/// agent works once let in: by Enable MCP Server (turning it off shuts them out), by the folder's Always, or by the
/// person's Allow when its first call comes; the person's leave before an agent's call of a tool that changes something,
/// once or for the session, or for every tool at once at the agent's request, and before it opens another folder here; and
/// the status bar's word on who is on the window and what they run there.</summary>
public partial class MainWindow
{
    private readonly List<string> agentWork = [];

    /// <summary>The questions agents' calls wait on, as the status bar says them, while the person is asked.</summary>
    private readonly List<Words> agentQuestions = [];

    /// <summary>The questions' dialogs, as <see cref="agentQuestions"/> words them, which a click on the status bar's words
    /// brings forward.</summary>
    private readonly List<Window> agentDialogs = [];

    /// <summary>The questions taken away as the window left the folder they were asked in, which close answering so.</summary>
    private readonly HashSet<Window> leftBehind = [];

    private Mcp.AgentSocket? agentSocket;

    /// <summary>What says to every Passenger that this window lets no agent in, while it is a person's with no socket.</summary>
    private Mcp.ShutWindow? shut;
    private int agents;

    /// <summary>Whether Enable MCP Server was on when last followed, so turning it off shuts the agents out.</summary>
    private bool agentsLetIn;

    /// <summary>Whether this window may let agents in at all; <c>--no-mcp</c>, <c>--mcp</c>'s own window and a screenshot's
    /// without an agent say never.</summary>
    public bool AgentsAllowed { get; init; } = true;

    /// <summary>How long an agent's call waits for the person to answer a question it asks (whether it may work in the
    /// window, use a tool, open a folder), after which the call says nobody answered and a later one asks again.</summary>
    public TimeSpan AgentAnswerLimit { get; init; } = TimeSpan.FromMinutes(2);

    /// <summary>The socket agents reach this window through, else null.</summary>
    public string? AgentSocket => agentSocket?.Path;

    /// <summary>A test's slow agent: the next line the window writes to an agent stalls this long, its end not yet written
    /// (<see cref="Mcp.AgentSocket.StallNextLine"/>).</summary>
    public void StallNextAgentLine(TimeSpan stall) => agentSocket?.StallNextLine(stall);

    /// <summary>Agents let into the window and still connected.</summary>
    public int Agents
    {
        get => agents;
        set
        {
            agents = value;
            ShowAgents();
        }
    }

    /// <summary>What the status bar says of agents on the window, or null while it says nothing.</summary>
    public string? AgentStatus => AgentButton.IsVisible ? AgentText.Text : null;

    /// <summary>Whether nobody is at the window to ask: a screenshot's that runs an agent (<c>--agent</c>), which lets in
    /// its agent unasked and lets it use every tool. Set before its agent starts.</summary>
    public bool AgentsUnattended { get; private set; }

    /// <summary>Whether an agent is let in without asking: Enable MCP Server, the folder's Always, or nobody at the window.</summary>
    public bool LetsAgentsIn => AgentsUnattended || settings.McpServer || AlwaysLetsAgentsIn;

    /// <summary>Whether the open folder lets agents in always (Always for this folder): it is among Settings' folders agents
    /// join unasked.</summary>
    public bool AlwaysLetsAgentsIn => Folder is { } folder && LetsIn(settings, folder);

    private static bool LetsIn(Settings.AppSettings with, string folder) => with.AgentFolders.Any(f => PathNames.Same(f, folder));

    private void AddAgents()
    {
        Opened += (_, _) =>
        {
            ListenForAgents(settings.McpServer);
            if (TakesLaunches)
            {
                Mcp.AppSocket.Listen();
            }
        };
        Closed += (_, _) =>
        {
            AgentsUnattended = false;
            agentSocket?.Dispose();
            agentSocket = null;
            shut?.Dispose();
            shut = null;
            if (!PassengerApp.Windows.Any(w => w != this && (w.AgentSocket is not null || w.TakesLaunches)))
            {
                Mcp.AppSocket.Close();
            }
        };
    }

    /// <summary>What a screenshot's agent finds this Passenger by: its executable, and its process's id to attach to.</summary>
    [IdentifierHome]
    public const string AgentExecutableVariable = "PASSENGER";
    [IdentifierHome]
    public const string AgentPidVariable = "PASSENGER_PID";

    /// <summary>A screenshot's agent (<c>--agent</c>): the window's socket opened to it, and its command line run in a tab
    /// of the Terminal window, which it joins the window from as any agent does, with <c>$PASSENGER --mcp-attach
    /// $PASSENGER_PID</c>. Throws saying why agents cannot reach the window.</summary>
    internal Task<Run.TerminalRun> RunAgent(IReadOnlyList<string> command)
    {
        AgentsUnattended = true;
        if (AgentsAllowed && agentSocket is null)
        {
            agentSocket = Mcp.AgentSocket.Open(this);
            agentSocket.Describe(Folder);
        }
        System.Diagnostics.ProcessStartInfo start = Core.ChildProcesses.Command(command[0], command.Skip(1), Folder ?? Environment.CurrentDirectory);
        start.Environment[AgentExecutableVariable] = Core.Product.Program;
        start.Environment[AgentPidVariable] = Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return ShowInTerminal(McpWords.AgentTab.Shown, start);
    }

    /// <summary>Opens the window's socket to agents once it is shown, with the process's for agents asking it to open a
    /// folder; Enable MCP Server turned off ends the connections of the agents on it, who are asked at their next call.</summary>
    private void ListenForAgents(bool serverOn)
    {
        bool wasOn = agentsLetIn;
        agentsLetIn = serverOn;
        if (AgentsAllowed && agentSocket is null && IsVisible)
        {
            try
            {
                agentSocket = Mcp.AgentSocket.Open(this);
                agentSocket.Describe(Folder);
                Mcp.AppSocket.Listen();
            }
            catch (Exception error) when (error is IOException or SocketException or ArgumentException or UnauthorizedAccessException)
            {
                Say(McpWords.CannotReachWindow(RefusedException.Of(error)));
                // Logged too: an agent waiting for the window learns why only from the log (a socket folder another user made first).
                IdeErrors.Write($"Agents: the window on {Folder ?? "no folder"} cannot listen for agents: {error.Message}");
            }
        }
        // An agent's own window and a screenshot's, which take no launch either, are nobody's to keep agents from.
        if (agentSocket is null && IsVisible && TakesLaunches)
        {
            shut ??= new Mcp.ShutWindow();
            shut.Describe(Folder);
        }
        else
        {
            shut?.Dispose();
            shut = null;
        }
        if (wasOn && !serverOn && !AgentsUnattended)
        {
            agentSocket?.ShutOut();
        }
    }

    /// <summary>The window's folder taken off the folders agents join unasked (Settings' Remove) shuts out the agents on it
    /// while Enable MCP Server is off: each is asked again at its next call.</summary>
    private void FollowAgentFolders(Settings.AppSettings before, Settings.AppSettings next)
    {
        if (Folder is { } folder && !next.McpServer && !AgentsUnattended && LetsIn(before, folder) && !LetsIn(next, folder))
        {
            agentSocket?.ShutOut();
        }
    }

    /// <summary>The window leaves its folder for <paramref name="folder"/> (none when it closes it): every question an
    /// agent's call waits on goes, the call refused saying so (<see cref="Admission.FolderChanged"/>), so an answer only
    /// ever allows what it named where it named it; the agents let in on the folder it leaves are shut out, each asked again
    /// at its next call, unless the window lets agents in unasked where it goes; the agent whose own open it is
    /// (<paramref name="opener"/>) stays. Those that stay are asked again for each tool there.</summary>
    private void AgentsGoTo(string? folder, Mcp.AgentConnection? opener)
    {
        // Allowed until the window closes, as long as it shows the folder they were allowed in.
        allowedUntilClose.Clear();
        foreach (Window asking in agentDialogs.Where(d => d.IsVisible).ToList())
        {
            leftBehind.Add(asking);
            asking.Close();
        }
        agentSocket?.Moving(AgentsUnattended || settings.McpServer || (folder is not null && LetsIn(settings, folder)), opener);
    }

    /// <summary>Asks the person whether an agent may work in the window, its calls waiting: Allow, with Always for this
    /// folder kept with the folder, Don't allow, or no answer within <see cref="AgentAnswerLimit"/> or before
    /// <paramref name="takenAway"/> (no call waits any more, or the agent went), which takes the question away.</summary>
    internal async Task<Admission> AskToLetInAsync(Words agent, CancellationToken takenAway)
    {
        UiThread.Check();
        string? folder = Folder;
        AgentAdmissionDialog dialog = new(agent, folder);
        IdeErrors.Write($"Agents: {agent.English} asks to work in the window on {folder ?? "no folder"}");
        Admission said = await AskForAgentAsync(dialog, () => dialog.Answered, McpWords.WaitsToLetIn(agent), takenAway);
        if (said == Admission.Allowed && dialog.Always && folder is not null && !LetsIn(settings, folder))
        {
            // Settings' list, which every window over the folder follows and the person's settings keep.
            ApplySettings(settings with { AgentFolders = [.. settings.AgentFolders, folder] });
        }
        IdeErrors.Write($"Agents: {agent.English} {(said switch
        {
            Admission.Allowed => dialog.Always ? "let in always" : "let in",
            Admission.NotAllowed => "not let in",
            Admission.FolderChanged => "not answered before the window left",
            _ => "not answered",
        })} on {folder ?? "no folder"}");
        return said;
    }

    /// <summary>Asks the person whether an agent may open another folder or solution in the window, replacing the one
    /// open: refused where they don't allow it (<see cref="AnswersOpeningAsync"/>).</summary>
    internal async Task AllowAgentOpenAsync(Mcp.AgentOpening opener, string replacing)
    {
        ConfirmDialog dialog = new(McpWords.OpenHere(NameOf(opener)), McpWords.WantsToOpen(opener.Connection.Agent, Words.Verbatim(opener.Path), Words.Verbatim(replacing)),
            McpWords.Allow, McpWords.DontAllow)
        {
            Lasting = false,
            EnterAgrees = false,
        };
        await AnswersOpeningAsync(dialog, () => dialog.Answered == true, opener, replacing);
    }

    private static Words NameOf(Mcp.AgentOpening opener) =>
        Words.Verbatim(Path.GetFileName(opener.Path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)));

    /// <summary>Puts a question of an agent's open to the person as an agent's questions are (<see cref="AskForAgentAsync"/>), and
    /// goes on where they agreed: a no, no answer within <see cref="AgentAnswerLimit"/> or a folder opened meanwhile refuses the
    /// open, as does the agent giving up on its call, which takes the question away.</summary>
    private async Task AnswersOpeningAsync(Window dialog, Func<bool> agreed, Mcp.AgentOpening opener, string replacing)
    {
        UiThread.Check();
        Words agent = opener.Connection.Agent;
        AgentCall? call = AgentCall.Current;
        call?.Waits($"Waiting for the person at {AgentConnection.Where(this).English} to let {agent.English} open {opener.Path} (at most {AgentConnection.Limit(this)})");
        Admission said = await AskForAgentAsync(dialog, () => agreed() ? Admission.Allowed : Admission.NotAllowed, McpWords.WaitsToOpen(agent, NameOf(opener)), opener.Cancel);
        call?.Waited(said.ToString());
        opener.Cancel.ThrowIfCancellationRequested();
        if (said != Admission.Allowed)
        {
            throw opener.Refused(this, said, replacing);
        }
    }

    /// <summary>A question leaving the folder asks, of several ways to go on: over the window for the person's own leaving, and put to
    /// them as an agent's questions are for an agent's open (<paramref name="opener"/>), a Cancel of theirs refusing it.</summary>
    private async Task<Words?> AskLeavingAsync(Words title, Words text, IReadOnlyList<Words> choices, Words? chosen, Mcp.AgentOpening? opener)
    {
        if (opener is null)
        {
            return await AskAsync(title, text, choices, chosen);
        }
        ChoiceDialog dialog = new(title, text, choices, chosen) { EnterAnswers = false };
        await AnswersOpeningAsync(dialog, () => dialog.Answered is not null, opener, session.Folder ?? string.Empty);
        return dialog.Answered;
    }

    /// <summary>As <see cref="AskLeavingAsync"/>, a question whether to go on though what it says is lost.</summary>
    private async Task<bool> ConfirmLeavingAsync(Words title, Words text, Words yes, Mcp.AgentOpening? opener)
    {
        if (opener is null)
        {
            return await ConfirmAsync(title, text, yes, null, lasting: true);
        }
        ConfirmDialog dialog = new(title, text, yes) { Lasting = true, EnterAgrees = false };
        await AnswersOpeningAsync(dialog, () => dialog.Answered == true, opener, session.Folder ?? string.Empty);
        return true;
    }

    /// <summary>Asks the person whether an agent's call of a tool that changes something may go on, showing what it would do
    /// and what it asked with, in the person's words (<see cref="AgentToolDialog"/>, <see cref="Mcp.ToolsInWords"/>): Allow
    /// Once, Allow until Close, Allow Always (never for input to Passenger's own windows) or Deny, the window keeping an
    /// allowance beyond the call under <paramref name="key"/>; no answer within <see cref="AgentAnswerLimit"/>, or
    /// <paramref name="cancel"/>, takes the question away.</summary>
    internal Task<Admission> AllowAgentAsync(Words agent, string key, string tool, bool ownWindows, IReadOnlyList<(string Name, string Value)> arguments,
        CancellationToken cancel)
    {
        UiThread.Check();
        Words does = Mcp.ToolsInWords.Does(tool) ?? Words.Verbatim(tool);
        IReadOnlyList<AskedRow> asked = [.. arguments.Select(a => new AskedRow(Mcp.ToolsInWords.Argument(tool, a.Name) ?? Words.Verbatim(a.Name), ArgumentShown(a.Value)))];
        return AllowAgentAsync(agent, key, ownWindows ? $"{tool} in Passenger's windows" : tool, McpWords.WaitsToAllow(agent, does),
            new AgentToolDialog(agent, does, ownWindows, asked, !ownWindows && KeepsAllowedTools), cancel);
    }

    /// <summary>An argument's value as an agent's question shows it (<see cref="Mcp.AskedArguments"/>), saying where it was
    /// cut and how long it is.</summary>
    private static Words ArgumentShown(string value) => Mcp.AskedArguments.Cut(value) is int cut && cut < value.Length
        ? McpWords.ValueCut(Words.Verbatim(Mcp.AskedArguments.Shown(value)), cut, value.Length)
        : Words.Verbatim(Mcp.AskedArguments.Shown(value));

    /// <summary>Asks the person whether an agent may use every tool that changes something, <paramref name="tools"/>, without
    /// a question at each call (<see cref="AgentToolDialog"/>), naming what each does: Allow Once for the agent's connection,
    /// Allow until Close, Allow Always or Deny, kept as a tool's are under <paramref name="key"/>; no answer within
    /// <see cref="AgentAnswerLimit"/>, or <paramref name="cancel"/>, takes the question away.</summary>
    internal Task<Admission> AllowAgentEveryToolAsync(Words agent, string key, IEnumerable<string> tools, CancellationToken cancel)
    {
        UiThread.Check();
        Words listed = Plural.Listed([.. tools.Select(t => Mcp.ToolsInWords.Does(t) ?? Words.Verbatim(t)).OrderBy(t => t.Shown, Collation.Shown)]).Capitalized();
        return AllowAgentAsync(agent, key, "every tool", McpWords.WaitsToAllowEveryTool(agent), new AgentToolDialog(agent, listed, KeepsAllowedTools), cancel);
    }

    /// <summary>Asks the person a question of an agent's use of tools, <paramref name="named"/> as the log names them in
    /// English, <paramref name="waiting"/> as the status bar says the agent waits; an Allow until Close or Allow Always kept
    /// under <paramref name="key"/> by the window or its folder, the person's alone, else answered as a Deny.</summary>
    private async Task<Admission> AllowAgentAsync(Words agent, string key, string named, Words waiting, AgentToolDialog dialog, CancellationToken cancel)
    {
        IdeErrors.Write($"Agents: {agent.English} asks to use {named} in the window on {Folder ?? "no folder"}");
        string? folder = Folder;
        Admission said = await AskForAgentAsync(dialog, () => dialog.Answered, waiting, cancel);
        if ((said is Admission.AllowedUntilClose or Admission.AllowedAlways) && !AllowBeyondCall(folder, key, said == Admission.AllowedAlways))
        {
            said = Admission.NotAllowed;
        }
        IdeErrors.Write($"Agents: {agent.English} {(said switch
        {
            Admission.AllowedAlways => $"allowed {named} in this folder for good",
            Admission.AllowedUntilClose => $"allowed {named} until the window closes",
            Admission.AllowedOnce => $"allowed {named} once",
            Admission.NotAllowed => $"not allowed {named}",
            Admission.FolderChanged => $"not answered before the window left whether it may use {named}",
            _ => $"not answered within {AgentConnection.Limit(this)} whether it may use {named}",
        })} on {folder ?? "no folder"}");
        return said;
    }

    /// <summary>The tools any agent uses unasked in the window until it closes or leaves its folder (Allow until Close), by
    /// the keys their questions were asked under.</summary>
    private readonly HashSet<string> allowedUntilClose = new(StringComparer.Ordinal);

    /// <summary>Whether the window keeps its folder's allowances (Allow Always): a person's window on a folder.</summary>
    private bool KeepsAllowedTools => session.State is not null && session.Folder is not null;

    /// <summary>Whether any agent uses the tool keyed so unasked here: allowed until the window closes, or for good in its folder.</summary>
    internal bool AllowsToolHere(string key) => allowedUntilClose.Contains(key) || KeepsAllowedTools && session.State!.AgentTools.Value.Allows(key);

    /// <summary>Keeps an allowance given in <paramref name="folder"/> while the window is still on it: until the window closes,
    /// or for good in the folder's state (<paramref name="always"/>); never one an agent's input gave
    /// (<see cref="AgentAsks.PersonsAlone"/>). Whether it was kept.</summary>
    private bool AllowBeyondCall(string? folder, string key, bool always)
    {
        if (folder is null || session.Folder is not { } open || !PathNames.Same(folder, open) || AgentAsks.PersonsAlone(Refusals.AllowingToolsIsThePersons))
        {
            return false;
        }
        if (!always)
        {
            allowedUntilClose.Add(key);
            return true;
        }
        if (!KeepsAllowedTools)
        {
            return false;
        }
        State.StateDocument<Mcp.AgentToolsAllowedState> allowed = session.State!.AgentTools;
        allowed.Set(allowed.Value.With(key));
        return true;
    }

    /// <summary>The tools allowed always in the open folder, as Settings' Agents page lists them, and what takes back those
    /// it no longer lists; null where the window keeps none.</summary>
    internal Settings.AllowedAgentTools? AllowedToolsForSettings() => KeepsAllowedTools
        ? new Settings.AllowedAgentTools(session.State!.AgentTools.Value, TakeBackTools)
        : null;

    /// <summary>The tools Settings no longer lists taken back, those allowed since it opened staying: what the folder keeps then.</summary>
    private Mcp.AgentToolsAllowedState TakeBackTools(Mcp.AgentToolsAllowedState from, Mcp.AgentToolsAllowedState to)
    {
        if (!KeepsAllowedTools)
        {
            return to;
        }
        State.StateDocument<Mcp.AgentToolsAllowedState> allowed = session.State!.AgentTools;
        Mcp.AgentToolsAllowedState now = allowed.Value;
        foreach (string gone in from.Allowed.Where(key => !to.Allows(key)))
        {
            now = now.Without(gone);
        }
        allowed.Set(now);
        return now;
    }

    private static Admission? Answered(bool? said) => said switch
    {
        true => Admission.Allowed,
        false => Admission.NotAllowed,
        null => null,
    };

    /// <summary>A question an agent's call waits on, put to the person: shown over the window with the keys left where they
    /// are, the system asked for their attention and the status bar saying who waits on what, until they answer
    /// (<paramref name="answered"/>, read as it closes); closing the dialog answers no, <paramref name="cancel"/> or
    /// <see cref="AgentAnswerLimit"/> takes it away unanswered, and the window leaving its folder takes it away so.</summary>
    private async Task<Admission> AskForAgentAsync(Window dialog, Func<Admission?> answered, Words waiting, CancellationToken cancel)
    {
        UiThread.Check();
        bool takenAway = false;
        using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(AgentAnswerLimit);
        using CancellationTokenRegistration closing = limit.Token.Register(() => UiThread.Post(() =>
        {
            // An answer that came first stands.
            if (dialog.IsVisible)
            {
                takenAway = true;
                dialog.Close();
            }
        }));
        TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        bool hadKeys = false;
        dialog.Closing += (_, _) => hadKeys = dialog.IsActive || dialog.IsKeyboardFocusWithin;
        dialog.Closed += (_, _) => closed.TrySetResult();
        agentQuestions.Add(waiting);
        agentDialogs.Add(dialog);
        ShowAgents();
        // It comes whenever the agent calls, so what the person types (an Enter in the editor) never reaches it unchosen.
        dialog.ShowActivated = false;
        dialog.Show(this);
        // The person may be in another window or program, which keeps the keys.
        using IDisposable attention = Attention.Ask(this);
        try
        {
            await closed.Task;
            return leftBehind.Remove(dialog) ? Admission.FolderChanged : takenAway ? Admission.Unanswered : answered() ?? Admission.NotAllowed;
        }
        finally
        {
            agentQuestions.Remove(waiting);
            agentDialogs.Remove(dialog);
            ShowAgents();
            if (hadKeys && IsVisible)
            {
                Activate();
            }
        }
    }

    /// <summary>Why an agent's input through the inspector (app_click, app_key, app_type and app_scroll on app ide) may not
    /// reach one of Passenger's own top levels, else null: a question Passenger asks the person on an agent's behalf, the
    /// question whether to trust a folder, one whose answer only the person gives (<see cref="ConfirmDialog.PersonsAlone"/>),
    /// or Settings, where the person alone says what agents may do; a popup or dialog of any is it. The process's, as the
    /// inspector loaded into it is (<see cref="LiveTree.LiveApp.Own"/>).</summary>
    internal static string? KeptFromAgents(object reached)
    {
        UiThread.Check();
        for (TopLevel? at = reached as TopLevel; at is not null; at = at is Avalonia.Controls.Primitives.PopupRoot { ParentTopLevel: { } parent } ? parent : (at as Window)?.Owner)
        {
            if (at is Settings.SettingsDialog)
            {
                return "Settings is the person's alone: no agent's input reaches it (settings_set changes what an agent may)";
            }
            if (at is WorkspaceTrustDialog)
            {
                return Refusals.TrustAnsweredByThePerson.English;
            }
            if (at is ConfirmDialog { PersonsAlone: { } persons })
            {
                return persons.English;
            }
            if (at is Window asking && PassengerApp.Windows.Any(w => w.agentDialogs.Contains(asking)))
            {
                return $"\"{asking.Title}\" is Passenger's question to the person on an agent's behalf: only they answer it, never an agent's input";
            }
        }
        return null;
    }

    /// <summary>Whether an agent asks for an action: its ide_action on a person's window (<see cref="ActionContext.ByAgent"/>), or
    /// anything in its own Passenger, which nobody is at, whose ide_action runs as the window's own.</summary>
    private bool AskedByAgent(ActionContext context) => context.ByAgent || AgentsOwn;

    /// <summary>Whether what only the person does (trusting a folder, an install, a change of their shell) was asked for by
    /// an agent's input into the window, or work it started (<see cref="AgentAsks.PersonsAlone"/>): refused, the agent and
    /// the status bar told <paramref name="why"/>.</summary>
    private bool RefusedToAgentsInput(Words why)
    {
        if (!AgentAsks.PersonsAlone(why))
        {
            return false;
        }
        Refuse(why);
        return true;
    }

    /// <summary>An agent's call of <paramref name="tool"/>, which changes something, began: the status bar says what it does.</summary>
    internal void AgentWorkStarted(string tool)
    {
        agentWork.Add(tool);
        ShowAgents();
    }

    internal void AgentWorkEnded(string tool)
    {
        agentWork.Remove(tool);
        ShowAgents();
    }

    /// <summary>The status bar's word on agents: a question one waits on first, which the person may not have seen, then
    /// what one runs, then how many are on the window.</summary>
    private void ShowAgents()
    {
        bool asking = agentQuestions.Count > 0;
        AgentButton.IsVisible = agents > 0 || agentWork.Count > 0 || asking;
        AgentButton.Classes.Set(StyleClasses.Asking, asking);
        AgentIcon.IsVisible = asking;
        ShownWords.Set(AgentText, TextBlock.TextProperty, asking ? agentQuestions[^1]
            : agentWork.Count > 0 ? McpWords.AgentWorking(Mcp.ToolsInWords.Does(agentWork[^1])?.Capitalized() ?? Words.Verbatim(agentWork[^1]))
            : McpWords.AgentsConnected(agents));
        ShownWords.Set(AgentButton, ToolTip.TipProperty, asking ? McpWords.AgentAskingTip : McpWords.AgentUsingTip);
    }

    /// <summary>The status bar's words on agents, clicked: the question one waits on comes forward.</summary>
    private void OnAgentClicked(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (agentDialogs.LastOrDefault() is { } dialog)
        {
            dialog.Activate();
        }
    }
}
