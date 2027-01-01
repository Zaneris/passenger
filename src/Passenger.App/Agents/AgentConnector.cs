using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using Avalonia.Controls;
using Passenger.App.Mcp;
using Passenger.App.Settings;
using Passenger.Core;

namespace Passenger.App.Agents;

/// <summary>What was found of one agent on a machine with what can be done about it now: the plans that connect it for
/// every folder and for the open project, and those that disconnect each, every one made before it is offered, or why it
/// is refused.</summary>
public sealed record AgentOffer(AgentState State, AgentMachine Machine, (AgentPlan? Plan, Words? Refused) Everywhere, (AgentPlan? Plan, Words? Refused) Project,
    (AgentPlan? Plan, Words? Refused) LeaveEverywhere, (AgentPlan? Plan, Words? Refused) LeaveProject)
{
    /// <summary>The plans that write its own rules by names of before anew (<see cref="AgentRules"/>); none where it has no such rule.</summary>
    public IReadOnlyList<AgentPlan> Rules { get; init; } = [];

    /// <summary>Whether a rule of its own that blocked a tool of Passenger's blocks none now.</summary>
    public bool Unblocked => State.Rules.Any(found => found.Rules.Any(rule => rule.Blocks));

    /// <summary>Whether the agent is installed, not connected, and one click connects it: what the window offers once.</summary>
    public bool Offered => State is { Installed: true, Connected: false } && (Everywhere.Plan ?? Project.Plan) is not null;
}

/// <summary>A window's connecting of agents to this copy of Passenger (<see cref="AgentPlans"/>): what is installed and
/// connected, read off the window's thread, no program run; each change shown whole and asked of the person before it is
/// made, whose answer no agent's input gives; then the agent's own command run to its end, or its file written whole, a
/// project's through the window so Undo takes it back. An agent whose entry depends on its version is asked it only as
/// the person chooses to connect it (<see cref="SettledAsync"/>). A UI-thread object.</summary>
public sealed class AgentConnector(Func<string?> folder, Func<AppSettings> settings, Func<Words, string, Func<string?, (string? Text, Words? Problem)>, Task<Words?>> writeInProject)
{
    /// <summary>How long an agent's own command may take to add or remove a server.</summary>
    private static readonly TimeSpan CommandLimit = TimeSpan.FromSeconds(60);

    /// <summary>How long an agent's own command may take to say its version.</summary>
    private static readonly TimeSpan VersionLimit = TimeSpan.FromSeconds(10);

    /// <summary>What each agent's command said of its version when the person's click asked it, by its program, so the
    /// listings after ask nothing.</summary>
    private readonly Dictionary<string, AgentVersion> versions = new(PathNames.Comparer);

    /// <summary>Why only the person answers a question that changes an agent's settings.</summary>
    public static Words PersonsAlone => Refusals.ConnectingIsThePersons(SettingsDialog.PlaceOf(SettingsDialog.AgentsPage));

    /// <summary>Every agent Passenger knows as found now, with what can be done about each.</summary>
    public Task<IReadOnlyList<AgentOffer>> ReadAsync()
    {
        UiThread.Check();
        string? open = folder();
        AgentSetup setup = AgentSetup.Here(open, settings().TerminalShell);
        Dictionary<string, AgentVersion> said = new(versions, PathNames.Comparer);
        return BackgroundWork.Run<IReadOnlyList<AgentOffer>>(() =>
        {
            AgentMachine machine = AgentMachine.Here();
            return [.. AgentStates.Read(machine, open, McpTools.Renames).Select(state =>
            {
                AgentVersion? told = state.Program is { } program && said.TryGetValue(program, out AgentVersion version) ? version : null;
                return new AgentOffer(state, machine,
                    AgentPlans.Connect(state, machine, setup, AgentScope.Everywhere, open, told), AgentPlans.Connect(state, machine, setup, AgentScope.Project, open, told),
                    AgentPlans.Disconnect(state, machine, AgentScope.Everywhere, open), AgentPlans.Disconnect(state, machine, AgentScope.Project, open))
                {
                    Rules = AgentPlans.Rules(state, machine, McpTools.Renames, open),
                };
            })];
        });
    }

    /// <summary>A plan ready to be shown and done: itself, or, where it waits on the agent's version
    /// (<see cref="AgentPlan.Asks"/>), the plan for the version its command says, asked now and kept; none, with why,
    /// where the command told no version.</summary>
    public async Task<(AgentPlan? Plan, Words? Refused)> SettledAsync(AgentPlan plan)
    {
        UiThread.Check();
        if (plan.Asks is not { } asks || plan.Told is not { } told)
        {
            return (plan, null);
        }
        ProcessStartInfo start = ChildProcesses.Command(asks[0], asks.Skip(1), plan.Folder);
        AgentVersion version = new((await RunAsync(start, VersionLimit)).Ran is { Succeeded: true } ran ? AgentPlans.MajorIn(ran.Output) ?? AgentPlans.MajorIn(ran.Error) : null);
        versions[asks[0]] = version;
        return version.Major is null
            ? (null, AgentWords.AgentVersionUnsaid(command: Words.Code(Line(asks)), agent: plan.Surface.Name, place: SettingsDialog.PlaceOf(SettingsDialog.AgentsPage)))
            : await BackgroundWork.Run(() => told(version));
    }

    /// <summary>A program run to its end within a limit: what it came to, or why it never started or ended.</summary>
    private static async Task<(ChildResult? Ran, Words? Failed)> RunAsync(ProcessStartInfo start, TimeSpan limit)
    {
        try
        {
            return (await ChildProcesses.RunAsync(start, limit: Waits.Of(limit)), null);
        }
        catch (Exception failed) when (failed is Win32Exception or IOException or TimeoutException or InvalidOperationException)
        {
            return (null, RefusedException.Of(failed));
        }
    }

    /// <summary>Asks whether to connect the agent as the plan says, showing the command it runs or the entry it writes, and
    /// does it on a yes; null once connected or left, else why it failed.</summary>
    public async Task<Words?> ConnectAsync(AgentOffer offer, AgentPlan plan, Window owner)
    {
        (AgentPlan? settled, Words? refused) = await SettledAsync(plan);
        if (settled is null)
        {
            return refused;
        }
        Words agent = offer.State.Surface.Name;
        Words does = settled.Commands.Count > 0 ? AgentWords.ConnectRuns(agent)
            : settled.InProject ? AgentWords.ConnectWritesProject(settled.FileShown ?? string.Empty)
            : AgentWords.ConnectWrites(settled.FileShown ?? string.Empty);
        Words text = offer.State.Stale is [{ } stale, ..] ? Words.Joined(" ", AgentWords.ConnectStale(agent, offer.Machine.Shown(stale.Program, null)), does) : does;
        return await AskAsync(AgentWords.ConnectAsked(agent), text, AgentWords.Connect, Shown(settled), owner) ? await ApplyAsync(settled) : null;
    }

    /// <summary>Asks whether to take Passenger out of the agent's settings as the plan says, and does it on a yes; null once
    /// done or left, else why it failed.</summary>
    public async Task<Words?> DisconnectAsync(AgentOffer offer, AgentPlan plan, Window owner)
    {
        Words agent = offer.State.Surface.Name;
        Words text = plan.Commands.Count > 0 ? AgentWords.DisconnectRuns(agent) : AgentWords.DisconnectWrites(plan.FileShown ?? string.Empty);
        return await AskAsync(AgentWords.DisconnectAsked(agent), text, AgentWords.Disconnect, plan.Commands.Count > 0 ? Shown(plan) : null, owner) ? await ApplyAsync(plan) : null;
    }

    /// <summary>Asks whether to write the agents' own rules by names of before anew, showing each file's change, and does it on a yes;
    /// null once done or left, else why the first that failed did.</summary>
    public async Task<Words?> WriteRulesAsync(IReadOnlyList<AgentOffer> offers, Window owner)
    {
        AgentPlan[] plans = [.. offers.SelectMany(offer => offer.Rules)];
        if (plans.Length == 0)
        {
            return null;
        }
        Words agents = Plural.Listed([.. offers.Where(offer => offer.Rules.Count > 0).Select(offer => offer.State.Surface.Name)]);
        StackPanel files = FormRows.Asked(plans.Select(plan => AskedRow.Of(Words.Verbatim(plan.FileShown ?? string.Empty), [.. (plan.Shown ?? string.Empty).Split('\n').Select(line => Words.Verbatim(line))])));
        if (!await AskAsync(AgentWords.RulesAnewAsked(agents), AgentWords.RulesAnewSays, AgentWords.WriteAnew, files, owner))
        {
            return null;
        }
        Words? failed = null;
        foreach (AgentPlan plan in plans)
        {
            failed = await ApplyAsync(plan) is { } why ? failed ?? AgentWords.AgentNotChanged(plan.Surface.Name, why) : failed;
        }
        return failed;
    }

    /// <summary>What a plan does, as code a person can read whole: its command lines, or the entry it writes.</summary>
    public static string Shown(AgentPlan plan) => plan.Commands.Count > 0 ? string.Join(Environment.NewLine, plan.Commands.Select(Line)) : plan.Shown ?? string.Empty;

    /// <summary>A command as a line a shell would take: its program, then its arguments.</summary>
    private static string Line(IReadOnlyList<string> command) => string.Join(' ', command.Select(ChildProcesses.Quote));

    /// <summary>Does what a plan says, asking the agent's version first where it waits on it: its commands in turn, each
    /// to its end, then its file written whole. Null once done, else why not, what was done before a failure left as it is.</summary>
    public async Task<Words?> ApplyAsync(AgentPlan plan)
    {
        (AgentPlan? settled, Words? refused) = await SettledAsync(plan);
        if (settled is null)
        {
            return refused;
        }
        foreach (IReadOnlyList<string> command in settled.Commands)
        {
            ProcessStartInfo start = ChildProcesses.Command(command[0], command.Skip(1), settled.Folder);
            (ChildResult? ran, Words? failed) = await RunAsync(start, CommandLimit);
            if (ran is null)
            {
                return failed is null ? null : AgentWords.AgentCommandFailed(ChildProcesses.Shown(start), failed);
            }
            if (!ran.Succeeded)
            {
                ChildResult masked = ran with { Output = Containers.ContainerSecrets.InSaid(ran.Output), Error = Containers.ContainerSecrets.InSaid(ran.Error) };
                return AgentWords.AgentCommandFailed(ChildProcesses.Shown(start), masked.Ending);
            }
        }
        if (settled.File is not { } file || settled.Change is not { } change)
        {
            return null;
        }
        Words title = settled.Title is { } named ? named : settled.Leaves ? AgentWords.DisconnectAsked(settled.Surface.Name) : AgentWords.ConnectAsked(settled.Surface.Name);
        return settled.InProject ? await writeInProject(title, file, change) : await BackgroundWork.Run(() => Write(file, change));
    }

    /// <summary>An agent's own file changed and written whole, from its text as it is now: as UTF-8 with the mark it began
    /// with if it had one, the file a link names where it is one. Null once written, else why not, the disk's words too.</summary>
    public static Words? Write(string path, Func<string?, (string? Text, Words? Problem)> change)
    {
        try
        {
            string target = AtomicFile.Target(path);
            byte[]? had = File.Exists(target) ? File.ReadAllBytes(target) : null;
            bool marked = had is not null && had.AsSpan().StartsWith(Encoding.UTF8.Preamble);
            (string? text, Words? problem) = change(had is null ? null : Encoding.UTF8.GetString(had.AsSpan(marked ? Encoding.UTF8.Preamble.Length : 0)));
            if (text is not null)
            {
                byte[] bytes = Encoding.UTF8.GetBytes(text);
                AtomicFile.Write(target, marked ? [.. Encoding.UTF8.GetPreamble(), .. bytes] : bytes);
            }
            return problem;
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            return RefusedException.Of(refused);
        }
    }

    /// <summary>A question only the person answers, over the window it was asked from, with what it would do shown as code.</summary>
    private static Task<bool> AskAsync(Words title, Words text, Words yes, string? code, Window owner) =>
        AskAsync(title, text, yes, code is { Length: > 0 } ? ColouredCode.Plain(code) : null, owner);

    private static Task<bool> AskAsync(Words title, Words text, Words yes, Control? detail, Window owner) =>
        new ConfirmDialog(title, text, yes, detail: detail) { Lasting = false, PersonsAlone = PersonsAlone }.AskAsync(owner);
}
