using System.Text.Json;
using Passenger.App.Conversion;
using Passenger.App.CSharp;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Mcp;

public sealed partial class PassengerTools
{
    private const string UpgradeFramework = "upgrade_net_framework";

    /// <summary>Upgrade .NET Framework Projects for an agent, by the window's own look and writes (MainWindow.SolutionSteps.cs): what
    /// it would change in each project and why, what a person has to look at and what stays, or, once the person let the
    /// call go on, that written as one command of Undo and built.</summary>
    private async Task<RefactorAnswer> UpgradeFrameworkAsync(string? path, JsonElement? options, bool describe, CancellationToken cancel)
    {
        string? project = path is null ? null : await UpgradedAsync(path, cancel);
        if (window.WhyNotUpgrade(project) is { } refused)
        {
            throw new InvalidOperationException(refused.English);
        }
        IReadOnlyList<ProjectModel> scope = window.UpgradeScope(project);
        FrameworkUpgrade step = new();
        PlanChoices choices = LeftOut(options, scope);
        SolutionPlan looked = await window.LookAsync(step, scope, choices, cancel);
        IReadOnlyList<ProjectPlan> plans = looked.Projects;
        List<string> stays = [.. plans.Where(p => p.Left is not null).Select(p => $"{Relative(p.Project)}{(p.LeftLine is { } line ? $":{Numbers.Said(line)}" : string.Empty)} stays as it is: {p.Left!.English}"),
            .. plans.SelectMany(p => (IEnumerable<PlannedNote>)[.. p.Notes, .. p.Done]).Select(n => $"{Relative(n.Path)}:{Numbers.Said(n.Line)}: {n.What.English}")];
        List<ProjectPlan> agreed = [.. plans.Where(p => p.Writes.Count > 0)];
        List<RefactorFile> files = [.. agreed.SelectMany(p => p.Writes.Select((write, at) => new RefactorFile(Relative(write.Path),
            describe ? "unchanged" : Words(write.After is null ? RefactoredChange.Deleted : RefactoredChange.Changed), [],
            at == 0 ? string.Join("; ", p.Changes.Select(Said)) : write.After is null ? "deleted" : null)))];
        if (describe || agreed.Count == 0)
        {
            return new RefactorAnswer(UpgradeFramework, $"{StepWords.UpgradeCommand.English} would upgrade {Plural.Of(agreed.Count, "project")} as one command of Undo, then build", files, stays);
        }
        window.KeepNotes(plans);
        Words? said = await window.MakeStepAsync(agreed, StepWords.UpgradeCommand);
        bool written = said != null && agreed.All(p => window.TextNow(p.Project) == p.Writes[0].After);
        return new RefactorAnswer(UpgradeFramework, said?.English ?? string.Empty, written ? files : [], stays);

        static string Said(PlannedChange change) => change.What.English + (change.Why is { } why ? $" ({why.English})" : string.Empty)
            + (change.Optional ? $" [{change.Id}{(change.Chosen ? string.Empty : ", left out")}]" : string.Empty);
    }

    /// <summary>The project an agent wants upgraded: by its file's path or by its name, one that is there before one the solution only names, held by the solution
    /// or beside it.</summary>
    private async Task<string> UpgradedAsync(string asked, CancellationToken cancel)
    {
        if (WorkspaceModel.IsCSharpProject(asked) && Resolve(asked) is var file && File.Exists(file))
        {
            return PathNames.Canonical(file);
        }
        if (NamedProjects.Of([.. Session.Projects.Where(p => p.Exists).Select(p => (p.Path, p.Name))], asked).Count == 0 && Session.Workspace is { Folder: { } folder })
        {
            IReadOnlyList<string> beside = await BackgroundWork.Run(() => WorkspaceModel.ProjectsUnder(folder)).WaitAsync(cancel);
            switch (NamedProjects.Of([.. beside.Select(p => (p, Path.GetFileNameWithoutExtension(p)))], asked))
            {
                case [string only]:
                    return only;
                case { Count: > 1 } several:
                    throw new ArgumentException($"{asked} names several projects, {string.Join(", ", several.Select(Relative))}: name one by its path");
            }
        }
        return NamedProject(asked);
    }

    /// <summary>What an agent leaves out: projects by name, and a project's change by its id ("Shop:clickonce").</summary>
    private PlanChoices LeftOut(JsonElement? options, IReadOnlyList<ProjectModel> scope)
    {
        HashSet<string> projects = new(PathNames.Comparer);
        Dictionary<(string, string), bool> changes = [];
        foreach ((string list, bool takes) in (ReadOnlySpan<(string, bool)>)[("leaveOut", false), ("take", true)])
        {
            foreach (string named in JsonMembers.Texts(options, list))
            {
                string[] parts = named.Split(':', 2);
                ProjectModel project = scope.FirstOrDefault(p => p.Name.Equals(parts[0], StringComparison.OrdinalIgnoreCase) || Path.GetFileName(p.Path).Equals(parts[0], StringComparison.OrdinalIgnoreCase))
                    ?? throw new ArgumentException($"{list} names no project '{parts[0]}'; there are {string.Join(", ", scope.Select(p => p.Name))}");
                if (parts.Length == 2)
                {
                    changes[(project.Path, parts[1])] = takes;
                }
                else if (!takes)
                {
                    projects.Add(project.Path);
                }
            }
        }
        return new PlanChoices(projects, changes) { Major = JsonMembers.Number(options, "release") };
    }
}
