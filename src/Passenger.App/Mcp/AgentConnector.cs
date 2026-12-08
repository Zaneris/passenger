using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using Avalonia.Controls;
using Passenger.App.Settings;
using Passenger.Core;

namespace Passenger.App.Mcp;

/// <summary>What was found of one agent on a machine with what can be done about it now: the plans that connect it for
/// every folder and for the open project, and those that disconnect each, every one made before it is offered, or why it
/// is refused.</summary>
public sealed record AgentOffer(AgentState State, AgentMachine Machine, (AgentPlan? Plan, Words? Refused) Everywhere, (AgentPlan? Plan, Words? Refused) Project,
    (AgentPlan? Plan, Words? Refused) LeaveEverywhere, (AgentPlan? Plan, Words? Refused) LeaveProject)
{
    /// <summary>Whether the agent is installed, not connected, and one click connects it: what the window offers once.</summary>
    public bool Offered => State is { Installed: true, Connected: false } && (Everywhere.Plan ?? Project.Plan) is not null;
}

/// <summary>A window's connecting of agents to this copy of Passenger (<see cref="AgentPlans"/>): what is installed and
/// connected, read off the window's thread; each change shown whole and asked of the person before it is made, whose
/// answer no agent's input gives; then the agent's own command run to its end, or its file written whole, a project's
/// through the window so Undo takes it back. A UI-thread object.</summary>
public sealed class AgentConnector(Func<string?> folder, Func<AppSettings> settings, Func<Words, string, Func<string?, (string? Text, Words? Problem)>, Task<Words?>> writeInProject)
{
    /// <summary>How long an agent's own command may take to add or remove a server.</summary>
    private static readonly TimeSpan CommandLimit = TimeSpan.FromSeconds(60);

    /// <summary>Why only the person answers a question that changes an agent's settings.</summary>
    public static Words PersonsAlone => Refusals.ConnectingIsThePersons(SettingsDialog.PlaceOf(SettingsDialog.AgentsPage));

    /// <summary>Every agent Passenger knows as found now, with what can be done about each.</summary>
    public Task<IReadOnlyList<AgentOffer>> ReadAsync()
    {
        UiThread.Check();
        string? open = folder();
        AgentSetup setup = AgentSetup.Here(open, settings().TerminalShell);
        return BackgroundWork.Run<IReadOnlyList<AgentOffer>>(() =>
        {
            AgentMachine machine = AgentMachine.Here();
            return [.. AgentStates.Read(machine, open).Select(state => new AgentOffer(state, machine,
                AgentPlans.Connect(state, machine, setup, AgentScope.Everywhere, open), AgentPlans.Connect(state, machine, setup, AgentScope.Project, open),
                AgentPlans.Disconnect(state, machine, AgentScope.Everywhere, open), AgentPlans.Disconnect(state, machine, AgentScope.Project, open)))];
        });
    }

    /// <summary>Asks whether to connect the agent as the plan says, showing the command it runs or the entry it writes, and
    /// does it on a yes; null once connected or left, else why it failed.</summary>
    public async Task<Words?> ConnectAsync(AgentOffer offer, AgentPlan plan, Window owner)
    {
        Words agent = offer.State.Surface.Name;
        Words does = plan.Commands.Count > 0 ? McpWords.ConnectRuns(agent)
            : plan.InProject ? McpWords.ConnectWritesProject(plan.FileShown ?? string.Empty)
            : McpWords.ConnectWrites(plan.FileShown ?? string.Empty);
        Words text = offer.State.Stale is [{ } stale, ..] ? Words.Joined(" ", McpWords.ConnectStale(agent, offer.Machine.Shown(stale.Program, null)), does) : does;
        return await AskAsync(McpWords.ConnectAsked(agent), text, McpWords.Connect, Shown(plan), owner) ? await ApplyAsync(plan) : null;
    }

    /// <summary>Asks whether to take Passenger out of the agent's settings as the plan says, and does it on a yes; null once
    /// done or left, else why it failed.</summary>
    public async Task<Words?> DisconnectAsync(AgentOffer offer, AgentPlan plan, Window owner)
    {
        Words agent = offer.State.Surface.Name;
        Words text = plan.Commands.Count > 0 ? McpWords.DisconnectRuns(agent) : McpWords.DisconnectWrites(plan.FileShown ?? string.Empty);
        return await AskAsync(McpWords.DisconnectAsked(agent), text, McpWords.Disconnect, plan.Commands.Count > 0 ? Shown(plan) : null, owner) ? await ApplyAsync(plan) : null;
    }

    /// <summary>What a plan does, as code a person can read whole: its command lines, or the entry it writes.</summary>
    public static string Shown(AgentPlan plan) =>
        plan.Commands.Count > 0 ? string.Join(Environment.NewLine, plan.Commands.Select(command => string.Join(' ', command.Select(ChildProcesses.Quote)))) : plan.Shown ?? string.Empty;

    /// <summary>Does what a plan says: its commands in turn, each to its end, then its file written whole. Null once done,
    /// else why not, what was done before a failure left as it is.</summary>
    public async Task<Words?> ApplyAsync(AgentPlan plan)
    {
        UiThread.Check();
        foreach (IReadOnlyList<string> command in plan.Commands)
        {
            ProcessStartInfo start = ChildProcesses.Command(command[0], command.Skip(1), plan.Folder);
            try
            {
                ChildResult ran = await ChildProcesses.RunAsync(start, limit: Waits.Of(CommandLimit));
                if (!ran.Succeeded)
                {
                    ChildResult masked = ran with { Output = Containers.ContainerSecrets.InSaid(ran.Output), Error = Containers.ContainerSecrets.InSaid(ran.Error) };
                    return McpWords.AgentCommandFailed(ChildProcesses.Shown(start), masked.Ending);
                }
            }
            catch (Exception failed) when (failed is Win32Exception or IOException or TimeoutException or InvalidOperationException)
            {
                return McpWords.AgentCommandFailed(ChildProcesses.Shown(start), RefusedException.Of(failed));
            }
        }
        if (plan.File is not { } file || plan.Change is not { } change)
        {
            return null;
        }
        return plan.InProject ? await writeInProject(McpWords.ConnectAsked(plan.Surface.Name), file, change) : await BackgroundWork.Run(() => Write(file, change));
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
        new ConfirmDialog(title, text, yes, detail: code is { Length: > 0 } ? ColouredCode.Plain(code) : null) { PersonsAlone = PersonsAlone }.ShowDialog<bool>(owner);
}
