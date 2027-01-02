using System.Collections.Concurrent;
using Passenger.Core;
using Passenger.Host;

namespace Passenger.Workspace;

/// <summary>The step that writes a solution's classic projects in the .NET SDK's format (<see cref="ClassicConversion"/>), each on
/// its .NET Framework version, or the next one it can be built for without Visual Studio where the person takes that. A
/// converted text is evaluated before it is offered, and one whose builds would work from anything else leaves its project
/// whole, as does a project it references staying as it is.</summary>
public sealed class ClassicProjects : ISolutionStep
{
    /// <summary>The id of the change to a later .NET Framework version, which may be left out, and its project with it.</summary>
    public const string FrameworkChange = "framework";

    /// <summary>How many projects are evaluated at once.</summary>
    private const int AtOnce = 4;

    /// <summary>The evaluations made since the look opened, by project and text, as the person's choices change neither.</summary>
    private readonly ConcurrentDictionary<(string Project, string? Text), Task<MakesAnswer>> evaluated = new();

    public async Task<SolutionPlan> LookAsync(SolutionLook look, PlanChoices choices, CancellationToken cancel = default)
    {
        List<(ProjectModel Model, ClassicProject Classic, string Text)> classic = [];
        foreach (ProjectModel project in InOrder(look.Projects))
        {
            if (look.Read(project.Path) is { } text && ClassicProject.Read(text) is { } read)
            {
                classic.Add((project, read, text));
            }
        }
        // All at once first, as what follows takes them one after another.
        using SemaphoreSlim room = new(AtOnce);
        await Task.WhenAll(classic.Where(c => c.Classic.OnlyVisualStudios() is null).Select(async c =>
        {
            await room.WaitAsync(cancel).ConfigureAwait(false);
            try
            {
                await MakesAsync(look, c.Model.Path, c.Classic.Builds, null, cancel).ConfigureAwait(false);
            }
            finally
            {
                room.Release();
            }
        })).ConfigureAwait(false);
        Dictionary<string, string?> frameworks = new(PathNames.Comparer);
        List<ProjectPlan> plans = [];
        foreach ((ProjectModel model, ClassicProject read, string text) in classic)
        {
            cancel.ThrowIfCancellationRequested();
            if (choices.LeftOut.Contains(model.Path))
            {
                frameworks[model.Path] = null;
                plans.Add(new ProjectPlan(model.Path));
                continue;
            }
            (ProjectPlan plan, string? framework) = await PlanAsync(look, model, read, text, frameworks, choices, cancel).ConfigureAwait(false);
            frameworks[model.Path] = plan.Left is null ? framework : null;
            plans.Add(plan);
        }
        return new SolutionPlan(plans);
    }

    /// <summary>The projects a conversion of one takes with it: itself and those it references, whose build would else fail
    /// its own.</summary>
    public static IReadOnlyList<ProjectModel> With(ProjectModel project, IReadOnlyList<ProjectModel> all) => project.WithReferenced(all);

    internal static List<ProjectModel> InOrder(IReadOnlyList<ProjectModel> projects)
    {
        List<ProjectModel> ordered = [];
        HashSet<string> seen = new(PathNames.Comparer);
        foreach (ProjectModel project in projects)
        {
            Add(project);
        }
        return ordered;

        void Add(ProjectModel project)
        {
            if (!seen.Add(project.Path))
            {
                return;
            }
            foreach (string referenced in project.ProjectReferences)
            {
                if (projects.FirstOrDefault(p => PathNames.Same(p.Path, referenced)) is { } found)
                {
                    Add(found);
                }
            }
            ordered.Add(project);
        }
    }

    /// <summary>The id of the change that has app.config name the runtime the project now builds for.</summary>
    internal const string RuntimeChange = "runtime";

    private async Task<(ProjectPlan Plan, string? Framework)> PlanAsync(SolutionLook look, ProjectModel model, ClassicProject classic, string text, Dictionary<string, string?> frameworks,
        PlanChoices choices, CancellationToken cancel)
    {
        string project = model.Path;
        if (classic.OnlyVisualStudios() is { } visualStudios)
        {
            return (ProjectPlan.LeftWhole(project, visualStudios.Why, visualStudios.Line), null);
        }
        if (Directory.EnumerateFiles(model.Folder).FirstOrDefault(f => WorkspaceModel.IsCSharpProject(f) && !PathNames.SameFile(f, project)) is { } beside)
        {
            return (ProjectPlan.LeftWhole(project, ConversionWords.LeftShares(Path.GetFileNameWithoutExtension(beside))), null);
        }
        if (model.ProjectReferences.FirstOrDefault(r => frameworks.TryGetValue(r, out string? referenced) && referenced is null) is { } staying)
        {
            return (ProjectPlan.LeftWhole(project, ConversionWords.LeftReferences(Path.GetFileNameWithoutExtension(staying))), null);
        }
        if (classic.Property(MSBuildNames.TargetFrameworkVersion) is not { } written || ClassicConversion.VersionOf(written.Value) is not { } framework)
        {
            return (ProjectPlan.LeftWhole(project, ConversionWords.LeftVersion), null);
        }
        MakesAnswer now = await MakesAsync(look, project, classic.Builds, null, cancel).ConfigureAwait(false);
        if (now.Problem is { } unread)
        {
            return (ProjectPlan.LeftWhole(project, ConversionWords.LeftUnread(Words.Verbatim(unread))), null);
        }
        (string Version, Words Why, bool Proposed)? raised = Raised(model, framework, now.Each[0], ClassicConversion.UsesWpf(framework, text, now.Each[0]), look.Read, frameworks);
        List<PlannedChange> changes = [];
        bool takes = true;
        if (raised is { } to)
        {
            bool runs = now.Each[0].Properties[MSBuildNames.OutputType].EndsWith("exe", StringComparison.OrdinalIgnoreCase);
            // A later 4.x runs what an earlier one built; from 2.0 or 3.5 the program moves to another runtime.
            takes = choices.Takes(project, FrameworkChange, to.Proposed && (framework[0] == '4' || framework.StartsWith("3.0", StringComparison.Ordinal)));
            changes.Add(new PlannedChange(FrameworkChange, ConversionWords.FrameworkRaised(from: framework, to: to.Version), runs ? Clauses.Then(to.Why, ConversionWords.NeededToRun(to.Version)) : to.Why, Optional: true, Chosen: takes));
        }
        string target = raised?.Version ?? framework;
        string bareText = ClassicConversion.Bare(target, now.Each[0].Properties[MSBuildNames.OutputType], ClassicConversion.UsesForms(target, now.Each[0]), ClassicConversion.UsesWpf(target, text, now.Each[0]));
        MakesAnswer bare = await MakesAsync(look, project, classic.Builds, bareText, cancel).ConfigureAwait(false);
        if (bare.Problem is { } unbuilt)
        {
            return (ProjectPlan.LeftWhole(project, ConversionWords.LeftUnread(Words.Verbatim(unbuilt))), null);
        }
        ConversionInput input = new(project, text, now.Each, bare.Each) { Framework = target, Read = look.Read, Exists = File.Exists };
        Converted converted = ClassicConversion.Of(input, choices);
        string? differs = null;
        // What Visual Studio's defaults gave is written once it is seen missing, then all looked at again.
        for (int round = 0; round < 3 && converted.Left is null; round++)
        {
            MakesAnswer then = await MakesAsync(look, project, classic.Builds, converted.Text, cancel).ConfigureAwait(false);
            if (then.Problem is { } broken)
            {
                return (ProjectPlan.LeftWhole(project, ConversionWords.LeftUnread(Words.Verbatim(broken))), null);
            }
            differs = ClassicConversion.Differs(input, then.Each, out IReadOnlyList<(string, string, string?)> wanted);
            if (differs is null || wanted.All(input.Wanted.Contains))
            {
                break;
            }
            input = input with { Wanted = [.. input.Wanted.Union(wanted)] };
            converted = ClassicConversion.Of(input, choices);
        }
        if (converted.Left is { } left)
        {
            return (ProjectPlan.LeftWhole(project, left.Why, left.Line), null);
        }
        if (differs is not null)
        {
            return (ProjectPlan.LeftWhole(project, ConversionWords.LeftDiffers(Words.Verbatim(differs))), null);
        }
        // Offered only where nothing else keeps the project as it is.
        if (!takes)
        {
            return (ProjectPlan.LeftWhole(project, ConversionWords.LeftFramework(target)) with { Changes = changes, Wants = target }, null);
        }
        List<PlannedWrite> writes = [new(project, text, converted.Text)];
        if (converted.TakesPackages && look.Read(input.PackagesFile) is { } packages)
        {
            writes.Add(new PlannedWrite(input.PackagesFile, packages, null));
        }
        if (raised is not null && RuntimeWritten(look, model.Folder, target) is { } configured)
        {
            writes.Add(configured);
            changes.Add(new PlannedChange(RuntimeChange, ConversionWords.RuntimeWritten(file: Path.GetFileName(configured.Path), version: target)));
        }
        return (new ProjectPlan(project) { Changes = [.. converted.Changes.Take(1), .. changes, .. converted.Changes.Skip(1)], Notes = converted.Notes, Writes = writes }, target);
    }

    /// <summary>The .NET Framework version a project has to move to so that it builds without Visual Studio, and why: for
    /// pictures in its resources, for WPF, for a project it references that moves, or as nothing carries 3.0's reference assemblies;
    /// null where it stays. One for WPF alone isn't proposed: who has so old an app converts it to move it to modern .NET.</summary>
    private static (string Version, Words Why, bool Proposed)? Raised(ProjectModel model, string framework, ProjectMakes now, bool wpf, Func<string, string?> read, Dictionary<string, string?> frameworks)
    {
        (Version Version, Words Why)? to = null;
        Version own = Version.Parse(framework);
        List<string> resources = [.. now.Items.Where(i => i.Type == MSBuildNames.EmbeddedResource && Path.GetExtension(i.Path).Equals(".resx", StringComparison.OrdinalIgnoreCase)).Select(i => i.Path)];
        if (ClassicConversion.PicturesNeed(own) is { } pictures && resources.Any(r => read(r) is { } resx && ClassicConversion.HoldsObjects(resx)))
        {
            to = (pictures, ConversionWords.FrameworkForPictures);
        }
        else if (own < ClassicConversion.ResourcesFrom && resources.Count > 0)
        {
            to = (ClassicConversion.ResourcesFrom, ConversionWords.FrameworkForResources);
        }
        bool proposed = true;
        if (wpf && ClassicConversion.WpfNeeds(own) is { } needs && needs > (to?.Version ?? own))
        {
            (to, proposed) = ((needs, ConversionWords.FrameworkForWpf(ClassicConversion.WpfFrom.ToString())), false);
        }
        foreach (string reference in model.ProjectReferences)
        {
            if (frameworks.GetValueOrDefault(reference) is { } theirs && Version.Parse(theirs) is var needed && needed > own && needed > (to?.Version ?? own))
            {
                to = (needed, ConversionWords.FrameworkForReference(project: Path.GetFileNameWithoutExtension(reference), version: theirs));
            }
        }
        if (to is null && own == new Version(3, 0))
        {
            to = (new Version(3, 5), ConversionWords.FrameworkWithout(framework));
        }
        return to is { } found ? (found.Version.ToString(), found.Why, proposed) : null;
    }

    /// <summary>The app.config whose startup names an earlier runtime than the project now targets, naming that one, so
    /// Windows starts the program on it; null where none does.</summary>
    private static PlannedWrite? RuntimeWritten(SolutionLook look, string folder, string framework)
    {
        if (Directory.EnumerateFiles(folder).FirstOrDefault(f => Path.GetFileName(f).Equals("app.config", StringComparison.OrdinalIgnoreCase)) is not { } file || look.Read(file) is not { } text)
        {
            return null;
        }
        string? written = StartupRuntime.Written(text, framework);
        return written is null || written == text ? null : new PlannedWrite(file, text, written);
    }

    /// <summary>What a project's builds work from, its text on disk or the one given, for each of its configurations.</summary>
    internal Task<MakesAnswer> MakesAsync(SolutionLook look, string project, IReadOnlyList<(string Configuration, string Platform)> builds, string? text, CancellationToken cancel)
    {
        if (evaluated.TryGetValue((project, text), out Task<MakesAnswer>? had) && (had.IsCompletedSuccessfully || !had.IsCompleted))
        {
            return had;
        }
        return evaluated[(project, text)] = AskAsync();

        async Task<MakesAnswer> AskAsync()
        {
            IReadOnlyDictionary<string, string> given = look.PropertiesOf(project);
            List<IReadOnlyDictionary<string, string>> each = [.. builds.Select(b => new Dictionary<string, string>(given, StringComparer.OrdinalIgnoreCase)
            {
                [MSBuildNames.Configuration] = b.Configuration,
                [MSBuildNames.Platform] = b.Platform,
            })];
            ProjectHost host = await look.HostOf(Path.GetDirectoryName(project)!, cancel).ConfigureAwait(false);
            return await host.MakesAsync(new MakesParams(project, text ?? look.Read(project), each, ClassicConversion.Asked, ClassicConversion.ItemTypes), cancel).ConfigureAwait(false);
        }
    }
}
