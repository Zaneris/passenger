using Passenger.App.Containers;
using Passenger.Core;

namespace Passenger.App;

/// <summary>The containers of runs Detach let go of, asked about as the person leaves the folder (quitting, closing the
/// window or the solution, opening another folder here) while any still run: Stop takes them down with the folder, as
/// everything it started goes; Leave Running makes them the person's, which no take-down or clean-up of Passenger's touches
/// from then on (<see cref="ContainerLabels.LeaveToPersonAsync"/>), the Containers window still listing them; Cancel keeps the
/// folder open. A Passenger nobody sees, or an agent's, never asks: they go with the folder.</summary>
public partial class MainWindow
{
    /// <summary>Whether leaving the folder asks about runs let go of first: some are, and a person is there to answer.</summary>
    private bool AsksOfLetGo => session.RunsLetGo.Count > 0 && !Unseen && !AgentsOwn;

    /// <summary>Asks, where a run let go of still has containers running, whether to stop them or leave them running as the
    /// person's, leaving the folder as <paramref name="leaving"/> says (<see cref="LeavingSolution"/> and its kin, opening
    /// the folder <paramref name="opening"/>): true to go on (either answer, or none running), false for Cancel.</summary>
    private async Task<bool> LetGoAskedAsync(string leaving, string? opening = null, Mcp.AgentOpening? opener = null)
    {
        ProjectSession asked = session;
        List<(ContainerRun Run, IReadOnlyList<string> Containers, IReadOnlyList<string> Networks)> up = [];
        foreach (ContainerRun run in asked.RunsLetGo.ToList())
        {
            (IReadOnlyList<string> containers, IReadOnlyList<string> networks) = await BackgroundWork.Run(() => MadeForAsync(run));
            if (containers.Count > 0)
            {
                up.Add((run, containers, networks));
            }
        }
        if (session != asked)
        {
            return false;
        }
        if (up.Count == 0)
        {
            asked.RunsLetGo.Clear();
            return true;
        }
        Words names = Plural.Listed(Words.Names(up.Select(u => u.Run.Name)));
        Words? answer = await AskLeavingAsync(WindowWords.ContainersLeftRunning, WindowWords.LetGoAsked(up.Count, names, leaving, opening ?? string.Empty),
            [WindowWords.StopContainers, WindowWords.LeaveRunning], WindowWords.StopContainers, opener);
        if (answer is null || session != asked)
        {
            return false;
        }
        if (answer == WindowWords.LeaveRunning)
        {
            foreach ((ContainerRun run, IReadOnlyList<string> containers, IReadOnlyList<string> networks) in up)
            {
                asked.Containers.EndedProject(run.Plan.Compose);
                await ContainerLabels.LeaveToPersonAsync(run.Engine, [.. containers, .. networks]);
            }
        }
        asked.RunsLetGo.Clear();
        return true;
    }

    /// <summary>The containers running, and the networks, this process made for a run's Compose project and folder, by short
    /// id; none where the engine does not answer.</summary>
    private static async Task<(IReadOnlyList<string> Containers, IReadOnlyList<string> Networks)> MadeForAsync(ContainerRun run)
    {
        string[] ours = ContainerLabels.Ours(run.Plan.ProjectName, run.LabelledFor);
        try
        {
            ChildResult containers = await run.Engine.RunAsync(["ps", "-q", .. ours], ContainerEngine.AskLimit);
            ChildResult networks = await run.Engine.RunAsync(["network", "ls", "-q", .. ours], ContainerEngine.AskLimit);
            return (Ids(containers), Ids(networks));
        }
        catch (Exception unasked) when (ChildFailures.Of(unasked))
        {
            return ([], []);
        }

        static IReadOnlyList<string> Ids(ChildResult said) => said.Succeeded
            ? [.. said.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)]
            : [];
    }

    /// <summary>Close Solution once the runs let go of are answered for.</summary>
    private async Task CloseSolutionLetGoAsync()
    {
        if (await LetGoAskedAsync(LeavingSolution))
        {
            CloseSolution();
        }
    }

    /// <summary>Another folder opened here over runs let go of: asked, it opens once answered, else not at all.</summary>
    private async Task OpenLetGoAsync(string path, string folder, Mcp.AgentOpening? opener, Action? opened) =>
        await OpenOnceAnsweredAsync(await LetGoAskedAsync(Opening, Path.GetFileName(folder), opener), path, opener, opened);
}
