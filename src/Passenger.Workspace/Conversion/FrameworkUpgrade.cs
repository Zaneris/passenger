using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Passenger.Core;
using Passenger.Host;

namespace Passenger.Workspace;

/// <summary>The step that takes a solution on from .NET Framework and from a .NET older than those offered: its classic projects in
/// the SDK's format (<see cref="ClassicProjects"/>), then each project on modern .NET, those that use each other together. What a
/// project uses that modern .NET hasn't is found first, so the move is proposed only where nothing of it surely fails to compile,
/// and what is left for a person is listed with its place whether the project moves or not. The code of one on .NET Core or .NET 5
/// to 9 already is as modern .NET has it, but for what a later one took away.</summary>
/// <param name="olderAlone">Whether it leaves .NET Framework's projects as they are.</param>
public sealed class FrameworkUpgrade(bool olderAlone = false) : ISolutionStep
{
    /// <summary>The id of the change to modern .NET, which may be left out.</summary>
    public const string ModernChange = "modern";

    /// <summary>The builds looked at in a project of the SDK's format.</summary>
    private static readonly IReadOnlyList<(string Configuration, string Platform)> Builds = [("Debug", "AnyCPU"), ("Release", "AnyCPU")];

    private readonly ClassicProjects classic = new();

    /// <summary>What was found of each project, by its text and the .NET it would move to, as the person's choices change neither; found again
    /// once a file it was read from changed (<see cref="FoundAsync"/>).</summary>
    private readonly ConcurrentDictionary<(string Project, string Text, int Major), Task<Found>> found = new();

    /// <summary>What MSBuild made of the projects it hadn't evaluated for the solution, one beside it that it doesn't hold among them, as the person's choices don't change it.</summary>
    private readonly ConcurrentDictionary<string, Task<ProjectModel>> read = new(PathNames.Comparer);

    /// <summary>Whether a project is one to upgrade, as its own file says, whatever a solution knows of it.</summary>
    public static bool Takes(string project, string text) => WorkspaceModel.IsCSharpProject(project) && (ClassicProject.Read(text) is not null || ModernProject.From(text) is not null);

    /// <summary>The same of a project as MSBuild has it: a classic one, or one for a single framework it moves from, wherever that is said.</summary>
    public static bool Takes(ProjectModel project) => project.IsClassic || (WorkspaceModel.IsCSharpProject(project.Path) && project.TargetFrameworks is [{ } only] && ModernProject.Moves(only) && !IsForHost(project));

    /// <summary>The assemblies .NET Framework's WPF is made of, any of which a project refers to that uses it.</summary>
    private static readonly HashSet<string> OfWpf = new(StringComparer.OrdinalIgnoreCase)
    {
        "PresentationCore", "PresentationFramework", "ReachFramework", "System.Printing", "System.Xaml", "UIAutomationClient", "UIAutomationClientsideProviders", "UIAutomationProvider", "UIAutomationTypes",
        "WindowsBase",
    };

    /// <summary>Whether another program loads what it builds and says for which .NET: Godot its game's, Azure Functions an app's that runs in its own process.</summary>
    public static bool IsForHost(ProjectModel project) => project.GodotFolder is not null
        || project.Evaluated?.Dependencies.Any(framework => framework.Packages.Any(package => package.Name.Equals("Microsoft.NET.Sdk.Functions", StringComparison.OrdinalIgnoreCase))) == true;

    /// <summary>Whether a framework is .NET's own, and not .NET Framework's.</summary>
    private static bool IsOlder(string framework) => FrameworkNames.VersionOf(framework) is not null;

    private bool IsMovable(ProjectModel project, string text) => ModernProject.From(text) is { } from && IsLeft(from) && !IsForHost(project);

    /// <summary>Whether this step moves projects from a framework.</summary>
    private bool IsLeft(string framework) => !olderAlone || IsOlder(framework);

    public async Task<SolutionPlan> LookAsync(SolutionLook look, PlanChoices choices, CancellationToken cancel = default)
    {
        look = look with { Projects = await ReachedAsync(look, cancel).ConfigureAwait(false) };
        Dictionary<string, ProjectPlan> plans = (await classic.LookAsync(look, choices, cancel).ConfigureAwait(false)).Projects.ToDictionary(p => p.Project, PathNames.Comparer);
        // One that stays only for want of a later .NET Framework, which its move to modern .NET makes no question of.
        Dictionary<string, (ProjectPlan Stays, ProjectPlan Raised)> staying = new(PathNames.Comparer);
        List<string> waiting = [.. plans.Values.Where(p => p.Left is not null && p.Changes.Any(c => c.Id == ClassicProjects.FrameworkChange)).Select(p => p.Project)];
        if (waiting.Count > 0)
        {
            PlanChoices raised = choices with { Changes = new Dictionary<(string, string), bool>([.. choices.Changes.Where(c => c.Key.Item2 != ClassicProjects.FrameworkChange || !waiting.Contains(c.Key.Item1)), .. waiting.Select(p => KeyValuePair.Create((p, ClassicProjects.FrameworkChange), true))]) };
            foreach (ProjectPlan plan in (await classic.LookAsync(look, raised, cancel).ConfigureAwait(false)).Projects.Where(p => p.Left is null && plans[p.Project].Left is not null))
            {
                staying[plan.Project] = (plans[plan.Project], plan);
                plans[plan.Project] = plan;
            }
        }
        List<ProjectModel> ordered = ClassicProjects.InOrder(look.Projects);
        List<(ProjectModel Model, string Text)> movable = [];
        foreach (ProjectModel project in ordered)
        {
            ProjectPlan? plan = plans.GetValueOrDefault(project.Path);
            if (plan is null && !project.Exists && look.Read(project.Path) is null)
            {
                plans[project.Path] = ProjectPlan.LeftWhole(project.Path, ConversionWords.LeftGone(PathNames.Shown(project.Path, null)));
                continue;
            }
            if (plan is null && !WorkspaceModel.IsCSharpProject(project.Path) && project.TargetFrameworks.Any(FrameworkNames.IsNetFramework) && !choices.LeftOut.Contains(project.Path))
            {
                plans[project.Path] = ProjectPlan.LeftWhole(project.Path, ConversionWords.LeftLanguage);
                continue;
            }
            string? text = plan?.Writes.FirstOrDefault(w => PathNames.Same(w.Path, project.Path))?.After ?? (plan is null ? look.Read(project.Path) : null);
            if (text is not null && !choices.LeftOut.Contains(project.Path) && IsMovable(project, text))
            {
                movable.Add((project, text));
            }
            else if (plan is null && text is not null && !choices.LeftOut.Contains(project.Path) && Takes(project) && IsLeft(project.TargetFrameworks[0]) && ModernProject.From(text) is null)
            {
                plans[project.Path] = ProjectPlan.LeftWhole(project.Path, ConversionWords.LeftFrameworkElsewhere);
            }
            else if (plan is null && choices.LeftOut.Contains(project.Path))
            {
                plans[project.Path] = new ProjectPlan(project.Path);
            }
        }
        if (movable.Count == 0)
        {
            return Of(null, []);
        }
        ProjectHost host = await look.HostOf(movable[0].Model.Folder, cancel).ConfigureAwait(false);
        IReadOnlyList<int> offered = ModernProject.Offered(VersionOrder.Major(host.Version) ?? 0, DateTime.Today);
        if (offered.Count == 0)
        {
            foreach ((ProjectModel model, _) in movable)
            {
                plans.TryAdd(model.Path, ProjectPlan.LeftWhole(model.Path, ConversionWords.LeftSdk(first: ModernProject.Release(ModernProject.First), version: host.Version)));
            }
            return Of(null, []);
        }
        int major = choices.Major is { } chosen && offered.Contains(chosen) ? chosen : offered[0];
        ModernTypes there = ModernTypes.For(major);
        (IReadOnlySet<string> declared, IReadOnlySet<string> components) = await DeclaredAsync(look, there, cancel).ConfigureAwait(false);
        Dictionary<string, Found> each = new(PathNames.Comparer);
        foreach ((ProjectModel model, string text) in movable)
        {
            each[model.Path] = await FoundAsync(look, model, text, major, host.Sdk, new CodeContext(there, [], declared, components), cancel).ConfigureAwait(false);
        }
        foreach (List<string> group in Groups(look, [.. movable.Select(m => m.Model)]))
        {
            Func<string, Words>? stays = Held(look, group, each, major);
            bool proposed = stays is null && group.All(p => !each[p].Notes.Any(n => n.Breaks));
            // Whichever of them it was decided on.
            string decided = group.FirstOrDefault(p => choices.Changes.ContainsKey((p, ModernChange))) ?? group[0];
            bool takes = stays is null && choices.Takes(decided, ModernChange, proposed);
            foreach (string project in group)
            {
                ProjectPlan plan = plans.GetValueOrDefault(project) ?? new ProjectPlan(project);
                plans[project] = await PlanAsync(look, takes ? OnModern(plan) : staying.GetValueOrDefault(project).Stays ?? plan, each[project], group, each, takes, stays?.Invoke(project), major, choices, cancel).ConfigureAwait(false);
            }
        }
        return Of(major, offered);

        SolutionPlan Of(int? moved, IReadOnlyList<int> releases) =>
            new([.. ordered.Select(p => plans.GetValueOrDefault(p.Path) is { } plan ? staying.TryGetValue(p.Path, out (ProjectPlan Stays, ProjectPlan Raised) asked) && ReferenceEquals(plan, asked.Raised) ? asked.Stays : plan : null)
                .OfType<ProjectPlan>()]) { Major = moved, Offered = releases };
    }

    /// <summary>A conversion's plan without what it does for a program staying on .NET Framework alone: a later version of it, its
    /// app.config naming that, and the package its pictures needed.</summary>
    private static ProjectPlan OnModern(ProjectPlan plan) => plan with
    {
        Changes = [.. plan.Changes.Where(c => c.Id is not (ClassicProjects.FrameworkChange or ClassicProjects.RuntimeChange or ClassicConversion.PicturesChange))],
        Writes = [.. plan.Writes.Where(w => w.After is null || PathNames.Same(w.Path, plan.Project))],
    };

    /// <summary>What one project uses that modern .NET hasn't, and what it takes to move.</summary>
    private sealed record Found(string Text, IReadOnlyList<CodeRead> Code, bool Forms, bool Wpf, bool Runs, IReadOnlyList<MovedPackage> Moves, IReadOnlyList<(string Id, string Version)> Added,
        IReadOnlyList<PlannedNote> NotLookedUp, IReadOnlyList<PlannedNote> Notes, IReadOnlyList<MadeItem> Items, int? NamedAgain)
    {
        /// <summary>The text of each file of code that may be written, which its fixes' places are in.</summary>
        public required IReadOnlyDictionary<string, string> Texts { get; init; }

        /// <summary>What every file read for it held, by its hash; null for one that wasn't there.</summary>
        public required IReadOnlyDictionary<string, string?> Read { get; init; }

        /// <summary>What the solution's own code declared.</summary>
        public required CodeContext Solution { get; init; }

        /// <summary>Whether a look would find the same.</summary>
        public bool Holds(SolutionLook look, CodeContext solution) => Solution.Declared.SetEquals(solution.Declared) && Solution.Components.SetEquals(solution.Components)
            && Read.AsParallel().All(file => HashOf(look.Read(file.Key)) == file.Value);
    }

    private static string? HashOf(string? text) => text is null ? null : Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(text.AsSpan())));

    /// <summary>What was found of a project, found again where a file it was read from, or what the solution's code declares, is no longer as
    /// it was then: a program beside Passenger may write the code while the person looks at the step.</summary>
    private async Task<Found> FoundAsync(SolutionLook look, ProjectModel model, string text, int major, string sdk, CodeContext solution, CancellationToken cancel)
    {
        (string, string, int) of = (model.Path, text, major);
        if (found.TryGetValue(of, out Task<Found>? before) && !(await before.ConfigureAwait(false)).Holds(look, solution))
        {
            found.TryRemove(KeyValuePair.Create(of, before));
        }
        return await found.GetOrAdd(of, _ => FindAsync(look, model, text, major, sdk, solution, cancel)).ConfigureAwait(false);
    }

    /// <summary>The names of every type the solution's own code declares, and those of its components.</summary>
    private static async Task<(IReadOnlySet<string> Declared, IReadOnlySet<string> Components)> DeclaredAsync(SolutionLook look, ModernTypes there, CancellationToken cancel)
    {
        ConcurrentBag<DeclaredType> declared = [];
        IEnumerable<(string File, IReadOnlyList<string> Usings)> files = look.All.SelectMany(p => UsingsOf(look, p) is var usings ? CodeOf(p).Select(file => (file, usings)) : []).DistinctBy(each => each.file, PathNames.Comparer);
        await Parallel.ForEachAsync(files, cancel, (each, _) =>
        {
            foreach (DeclaredType type in look.Read(each.File) is { } text ? look.Code.Declared(text, [], each.Usings, there) : [])
            {
                declared.Add(type);
            }
            return ValueTask.CompletedTask;
        }).ConfigureAwait(false);
        return CodeContext.Of(declared);
    }

    private static IEnumerable<string> CodeOf(ProjectModel project) =>
        (project.Evaluated?.Items ?? []).Where(i => i.Type == MSBuildNames.Compile && i.Path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)).Select(i => i.Path);

    /// <summary>What every file of a project uses unsaid: the SDK's own, where the project takes them, and those one of its files says for all.</summary>
    private static IReadOnlyList<string> UsingsOf(SolutionLook look, ProjectModel project) =>
    [
        .. project.Property(MSBuildNames.ImplicitUsings) is not { } given || !(given.Equals("enable", StringComparison.OrdinalIgnoreCase) || given.Equals("true", StringComparison.OrdinalIgnoreCase)) ? []
            : FrameworkNames.UsesWindowsForms(project.DesktopReferences()) ? SdkUsings.Forms : SdkUsings.Every,
        .. CodeOf(project).SelectMany(file => look.Read(file) is { } text ? look.Code.GlobalUsings(text) : []),
    ];

    /// <summary>The projects looked at, each as MSBuild has it: one it hasn't evaluated for the solution is evaluated now, by its own file, and what that references with it.</summary>
    private async Task<IReadOnlyList<ProjectModel>> ReachedAsync(SolutionLook look, CancellationToken cancel)
    {
        List<ProjectModel> reached = [];
        HashSet<string> seen = new(PathNames.Comparer);
        Queue<(ProjectModel Project, bool IsAsked)> left = new(look.Projects.Select(p => (p, true)));
        while (left.TryDequeue(out (ProjectModel Project, bool IsAsked) next))
        {
            if (!seen.Add(next.Project.Path))
            {
                continue;
            }
            ProjectModel project = next.Project;
            if (project.Evaluated is null && project.Exists && look.Read(project.Path) is { } text && Takes(project.Path, text))
            {
                project = await read.GetOrAdd(project.Path, _ => EvaluatedAsync(look, project, cancel)).ConfigureAwait(false);
                foreach (string referenced in project.ProjectReferences)
                {
                    left.Enqueue((look.All.FirstOrDefault(p => PathNames.Same(p.Path, referenced)) ?? ProjectModel.Unevaluated(referenced), false));
                }
            }
            if (next.IsAsked || (look.Read(project.Path) is { } own && Takes(project.Path, own)))
            {
                reached.Add(project);
            }
        }
        return reached;
    }

    private static async Task<ProjectModel> EvaluatedAsync(SolutionLook look, ProjectModel project, CancellationToken cancel)
    {
        ProjectHost host = await look.HostOf(project.Folder, cancel).ConfigureAwait(false);
        EvaluatedProject? evaluated = null;
        await host.EvaluateAsync([project.Path], look.PropertiesOf(project.Path), one => evaluated = one, cancel).ConfigureAwait(false);
        return evaluated is null ? project : ProjectModel.From(project.Path, evaluated);
    }

    /// <summary>The projects that move together or not at all: those that use each other, a program on .NET Framework running no
    /// library of modern .NET.</summary>
    private static List<List<string>> Groups(SolutionLook look, IReadOnlyList<ProjectModel> movable)
    {
        List<List<string>> groups = [];
        foreach (ProjectModel project in movable)
        {
            List<List<string>> joined = [.. groups.Where(g => g.Any(p => References(look, project.Path, p) || References(look, p, project.Path)))];
            groups.RemoveAll(joined.Contains);
            groups.Add([.. joined.SelectMany(g => g), project.Path]);
        }
        List<string> order = [.. movable.Select(m => m.Path)];
        return [.. groups.Select(g => g.OrderBy(order.IndexOf).ToList())];
    }

    private static bool References(SolutionLook look, string project, string other) =>
        look.All.FirstOrDefault(p => PathNames.Same(p.Path, project))?.ProjectReferences.Any(r => PathNames.Same(r, other)) == true;

    /// <summary>Why each project of a group stays on .NET Framework whatever the person chooses: a project one of them uses, or that
    /// uses one, stays (<see cref="StayingProject.Why"/>); or one of them names its framework where only a person knows what to
    /// say instead.</summary>
    private Func<string, Words>? Held(SolutionLook look, List<string> group, Dictionary<string, Found> each, int major)
    {
        List<StayingProject> staying = [];
        foreach (ProjectModel other in look.All.Where(p => !group.Contains(p.Path, PathNames.Comparer) && p.TargetFrameworks.Count > 0))
        {
            // A library of an older .NET serves a newer, so one of those is held only by what uses it; between .NET Framework and .NET neither serves the other.
            bool isFramework = other.TargetFrameworks.All(FrameworkNames.IsNetFramework), isBefore = other.TargetFrameworks.Any(f => FrameworkNames.Major(f) < major);
            foreach (string member in group)
            {
                bool older = IsOlder(ModernProject.From(each[member].Text)!), used = References(look, other.Path, member);
                if (older ? isBefore && used : isFramework && (used || References(look, member, other.Path)))
                {
                    staying.Add(new StayingProject(other.Name, member, used));
                }
            }
        }
        if (staying.Count > 0)
        {
            return project => StayingProject.Why(project, staying, at => look.All.FirstOrDefault(p => PathNames.Same(p.Path, at))?.ProjectReferences ?? []);
        }
        return group.Select(p => (Project: p, Line: each[p].NamedAgain)).FirstOrDefault(p => p.Line is not null) is { Line: { } line } named
            ? _ => ConversionWords.ModernNamedAgain(file: Path.GetFileName(named.Project), line: line) : null;
    }

    private async Task<Found> FindAsync(SolutionLook looked, ProjectModel model, string text, int major, string sdk, CodeContext solution, CancellationToken cancel)
    {
        ConcurrentDictionary<string, string?> read = new(PathNames.Comparer);
        ConcurrentDictionary<string, string> texts = new(PathNames.Comparer);
        SolutionLook look = looked with
        {
            Read = path =>
            {
                string? held = looked.Read(path);
                read[path] = HashOf(held);
                return held;
            },
        };
        MakesAnswer now = await classic.MakesAsync(look, model.Path, Builds, text, cancel).ConfigureAwait(false);
        IReadOnlyList<MadeItem> items = now.Each.Count > 0 ? now.Each[0].Items : [];
        string[] symbols = [.. now.Each.Count > 0 ? now.Each[0].Properties[MSBuildNames.DefineConstants].Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : [],
            .. text.Contains("DisableImplicitFrameworkDefines", StringComparison.Ordinal) ? (string[])[] : ["NET", "NETCOREAPP", $"NET{ModernProject.Said(major)}_0", .. Enumerable.Range(5, major - 4).Select(m => $"NET{ModernProject.Said(m)}_0_OR_GREATER")]];
        ModernTypes there = solution.There;
        bool saysWpf = text.Contains($"<{MSBuildNames.UseWPF}>true", StringComparison.OrdinalIgnoreCase);
        CodeContext context = solution with
        {
            Symbols = symbols, Usings = UsingsOf(look, model),
            Wpf = saysWpf || items.Any(i => i.Type == MSBuildNames.Reference && OfWpf.Contains(i.Include.Split(',', 2)[0].Trim())),
        };
        List<CodeRead> code = [.. items.Where(i => i.Type == MSBuildNames.Compile && i.Path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)).DistinctBy(i => i.Path, PathNames.Comparer)
            .AsParallel().AsOrdered().WithCancellation(cancel).Select(i => look.Read(i.Path) is { } file ? look.Code.Read(i.Path, texts[i.Path] = file, context) : null).OfType<CodeRead>()];
        List<FrameworkUse> uses = [.. code.SelectMany(c => c.Uses)];
        bool forms = text.Contains($"<{MSBuildNames.UseWindowsForms}>true", StringComparison.OrdinalIgnoreCase) || uses.Any(u => u.Place is { Desktop: TypePlace.Forms, Package: null, Hollow: false });
        bool wpf = saysWpf || uses.Any(u => u.Place is { Desktop: TypePlace.Wpf, Package: null });
        if (ModernProject.From(text) is { } from && IsOlder(from))
        {
            (code, uses) = Later(code, uses, from);
            (forms, wpf) = (FrameworkNames.UsesWindowsForms(model.DesktopReferences()), FrameworkNames.UsesWpf(model.DesktopReferences()));
        }
        List<PlannedNote> notes = [];
        IReadOnlyList<(string Id, string Version, int Line)> packages = ModernProject.Packages(text);
        IReadOnlyDictionary<string, string> inFramework = ModernPackages.InFramework(sdk, major, forms || wpf);
        List<MovedPackage> moves = [];
        foreach ((string id, string version, int line) in packages)
        {
            ModernPackages.Outcome outcome = await ModernPackages.OfAsync(id, ByPictures(id, version) && inFramework.ContainsKey(id) ? string.Empty : version, major, inFramework, look.Packages, cancel).ConfigureAwait(false);
            if (outcome.Move is { } move)
            {
                moves.Add(move);
            }
            if (outcome.Note is { } note)
            {
                notes.Add(new PlannedNote(model.Path, line, note) { Named = id });
            }
        }
        // Converted in this same look, the project has been told of it already.
        if (!model.IsClassic && ModernProject.ComReference(text) is var (component, at))
        {
            notes.Add(new PlannedNote(model.Path, at, ConversionWords.ComCarried(component)));
        }
        if (ModernProject.From(text) is { } leaves && IsOlder(leaves))
        {
            notes.AddRange(ContainerImages.Before(major, model.Folder, look.Read));
        }
        List<(string, string)> added = [];
        List<PlannedNote> notLookedUp = [];
        foreach (string id in uses.Where(u => !u.Place.IsIn(forms, wpf)).Select(u => u.Place.Package).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(p => !packages.Any(had => had.Id.Equals(p, StringComparison.OrdinalIgnoreCase))))
        {
            (string version, bool isLookedUp) = ModernPackages.Added(id, major, there, await look.Packages.VersionsAsync(id, cancel).ConfigureAwait(false));
            added.Add((id, version));
            if (!isLookedUp)
            {
                notLookedUp.Add(new PlannedNote(model.Path, 1, ConversionWords.PackageNotLookedUp(package: id, version: version)) { Named = id });
            }
        }
        foreach (CodeRead file in code)
        {
            foreach (FrameworkUse use in file.Uses.Where(u => u.Place.IsGone).DistinctBy(u => (u.Namespace, u.Name)))
            {
                notes.Add(new PlannedNote(file.Path, use.Line, Gone(use)) { Column = use.Column, Named = use.Name, Breaks = true });
            }
            foreach (AbsentUsing gone in file.Usings.Where(u => u.Named && !Brings(u.Namespace) && !file.Uses.Any(use => use.Namespace == u.Namespace)))
            {
                notes.Add(new PlannedNote(file.Path, gone.Line, ConversionWords.NamespaceGone(gone.Namespace)) { Named = gone.Namespace, Breaks = true });
            }
            notes.AddRange(file.Notes.Concat(wpf ? file.Shared : []).DistinctBy(n => (n.Named, n.What.English)).Select(n => new PlannedNote(file.Path, n.Line, n.What) { Column = n.Column, Named = n.Named, Breaks = n.Breaks }));
        }
        // Windows Forms alone checks what its designer saves.
        code = forms ? code : [.. code.Select(c => c with { Fixes = [.. c.Fixes.Where(f => f.Kind != CodeFixes.DesignerSaves)] })];
        // A using of what nothing brings goes where the file takes nothing from it.
        code = [.. code.Select(c => c with { Fixes = [.. c.Fixes, .. c.Usings.Where(u => !u.Named && !Brings(u.Namespace)).Select(u => new CodeFix(CodeFixes.Usings, u.Start, u.Length, string.Empty))] })];
        bool runs = now.Each.Count > 0 && now.Each[0].Properties[MSBuildNames.OutputType] is { } output && output.EndsWith("exe", StringComparison.OrdinalIgnoreCase);
        return new Found(text, code, forms, wpf, runs, moves, added, notLookedUp, notes, items, ModernProject.NamedAgain(text))
        {
            Texts = code.Where(c => c.Fixes.Count > 0 || c.Entry is not null).ToDictionary(c => c.Path, c => texts[c.Path], PathNames.Comparer),
            Read = read, Solution = solution,
        };

        bool Brings(string space) => there.In(space).Values.Any(p => p.IsIn(forms, wpf)
            || (p.Package is { } package && (added.Any(a => a.Item1 == package) || packages.Any(had => had.Id.Equals(package, StringComparison.OrdinalIgnoreCase)))));
    }

    /// <summary>What of a file's reading holds for code that runs on an older .NET: what a later one refuses or has no more, and nothing that .NET Framework alone had otherwise.</summary>
    private static (List<CodeRead> Code, List<FrameworkUse> Uses) Later(List<CodeRead> code, List<FrameworkUse> uses, string from)
    {
        // The last with Windows Forms' first controls, the last in which BinaryFormatter works, and the first that asks how a designer saves a property.
        Version version = FrameworkNames.VersionOf(from)!, controls = new(3, 0), formatter = new(8, 0), asks = new(9, 0);
        return ([.. code.Select(c => c with
        {
            Uses = version > controls ? [] : [.. c.Uses.Where(u => u.Place.IsGone)],
            Notes = version > formatter ? [] : [.. c.Notes.Where(n => n.Breaks)],
            Fixes = version >= asks ? [] : [.. c.Fixes.Where(f => f.Kind == CodeFixes.DesignerSaves)],
            Shared = [], Usings = [], AsksCodePage = false,
        })], version > controls ? [] : [.. uses.Where(u => u.Place.IsGone)]);
    }

    /// <summary>Whether the conversion itself added a package for the pictures .NET Framework's build couldn't make.</summary>
    private static bool ByPictures(string id, string version) => id == ClassicConversion.PicturesPackage && version is ClassicConversion.PicturesVersion or ClassicConversion.PicturesVersionBefore;

    /// <summary>What a type modern .NET hasn't is said to be, with the control that took its place where Windows Forms has one.</summary>
    private static Words Gone(FrameworkUse use) => use.Namespace == "System.Windows.Forms" && Replaced.TryGetValue(use.Name, out string? by)
        ? ConversionWords.TypeReplaced(type: use.Name, by: by) : ConversionWords.TypeGone(use.Name);

    private static readonly Dictionary<string, string> Replaced = new(StringComparer.Ordinal)
    {
        ["DataGrid"] = "DataGridView", ["MainMenu"] = "MenuStrip", ["MenuItem"] = "ToolStripMenuItem", ["ContextMenu"] = "ContextMenuStrip", ["StatusBar"] = "StatusStrip",
        ["StatusBarPanel"] = "ToolStripStatusLabel", ["ToolBar"] = "ToolStrip", ["ToolBarButton"] = "ToolStripButton",
    };

    private async Task<ProjectPlan> PlanAsync(SolutionLook look, ProjectPlan plan, Found of, List<string> group, Dictionary<string, Found> each, bool takes, Words? stays, int major, PlanChoices choices,
        CancellationToken cancel)
    {
        string project = plan.Project;
        int breaks = of.Notes.Count(n => n.Breaks);
        string from = ModernProject.From(of.Text)!;
        bool older = IsOlder(from);
        string target = ModernProject.TargetOf(major, of.Forms || of.Wpf || ModernProject.ComComponent(of.Text) is not null, from);
        Words what = ConversionWords.ModernTarget(framework: ModernProject.Release(major), from: ModernProject.Left(from));
        IReadOnlyList<string> others = [.. group.Where(p => p != project).Select(Path.GetFileNameWithoutExtension).OfType<string>()];
        Words? why = stays ?? (breaks > 0 ? ConversionWords.ModernBreaks(breaks) : others.Count > 0 ? ConversionWords.ModernTogether(others.Count) : null);
        PlannedChange modern = new(ModernChange, what, why, Optional: stays is null, Chosen: takes) { With = group[0] };
        if (stays is not null)
        {
            return plan with { Notes = [.. plan.Notes, .. of.Notes, new PlannedNote(project, 1, ConversionWords.ModernStays(from: ModernProject.Left(from), why: stays))] };
        }
        if (!takes)
        {
            Words? left = plan.Wants is { } wanted ? ConversionWords.LeftEither(version: wanted, framework: ModernProject.Release(major)) : plan.Left;
            return plan with { Left = left, Changes = [.. plan.Changes, modern], Notes = [.. plan.Notes, .. of.Notes] };
        }
        string text = ModernProject.Written(of.Text, target, of.Forms && !older, of.Wpf && !older, of.Moves, of.Added);
        MakesAnswer then = await classic.MakesAsync(look, project, Builds, text, cancel).ConfigureAwait(false);
        ProjectMakes had = new(new Dictionary<string, string>(), of.Items, []);
        string? differs = then.Problem is not null ? null : new[] { MSBuildNames.Compile, MSBuildNames.EmbeddedResource }.Concat(ClassicConversion.OfWpf).FirstOrDefault(type => !ClassicConversion.Alike(had, then.Each[0], type));
        if (then.Problem is not null || differs is not null)
        {
            Words unlike = then.Problem is { } said ? ConversionWords.LeftUnread(Words.Verbatim(said)) : ConversionWords.LeftDiffers(Words.Code(differs!));
            return plan with { Notes = [.. plan.Notes, .. of.Notes, new PlannedNote(project, 1, ConversionWords.ModernStays(from: ModernProject.Left(from), why: unlike))] };
        }
        List<PlannedChange> changes = [.. plan.Changes, modern];
        changes.AddRange(of.Moves.Where(m => m.To is not null || m.Id != ClassicConversion.PicturesPackage).Select(m => m.To is { } to ? new PlannedChange($"package {m.Id}", ConversionWords.PackageRaised(package: m.Id, from: m.From, to: to))
            : new PlannedChange($"package {m.Id}", ConversionWords.PackageGoes(m.Id), ConversionWords.PackageGoesWhy(ModernProject.Release(major)))));
        changes.AddRange(of.Added.Select(a => new PlannedChange($"package {a.Id}", ConversionWords.PicturesPackage(package: a.Id, version: a.Version), ConversionWords.PackageAddedWhy(ModernProject.Release(major)))));
        Dictionary<string, List<CodeFix>> edits = new(PathNames.Comparer);
        foreach (IGrouping<string, (string Path, CodeFix Fix)> kind in of.Code.SelectMany(c => c.Fixes.Select(f => (c.Path, Fix: f))).GroupBy(f => f.Fix.Kind))
        {
(Words said, Words? because) = kind.Key switch
            {
                CodeFixes.Usings => (ConversionWords.FixUsings(kind.Count()), (Words?)null),
                CodeFixes.DesignerSaves => (ConversionWords.FixDesignerSaves(kind.Count()), ConversionWords.FixDesignerSavesWhy(from: ModernProject.Left(from), framework: ModernProject.Release(major))),
                _ => (ConversionWords.FixProcessStart(kind.Count()), ConversionWords.FixProcessStartWhy),
            };
            Offer(kind.Key, said, because, kind);
        }
        // What the program has to say as it begins, for its own code and that of the projects it uses.
        bool asksCodePages = group.Any(p => each[p].Code.Any(c => c.AsksCodePage));
        List<PlannedNote> unplaced = [];
        if (of.Runs && of.Code.Where(c => c.Entry is not null).ToList() is [{ Entry: { } entry } main])
        {
            if (of.Forms && !older)
            {
                Offer(CodeFixes.DefaultFont, ConversionWords.FixDefaultFont, ConversionWords.FixDefaultFontWhy, [(main.Path, Begin(entry, CodeFixes.DefaultFont,
                    "System.Windows.Forms.Application.SetDefaultFont(new System.Drawing.Font(\"Microsoft Sans Serif\", 8.25F));"))]);
            }
            if (asksCodePages)
            {
                Offer(CodeFixes.CodePages, ConversionWords.FixCodePages, ConversionWords.FixCodePagesWhy, [(main.Path, Begin(entry, CodeFixes.CodePages,
                    "System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);"))]);
            }
        }
        else if (of.Runs)
        {
            unplaced.AddRange([.. of.Forms && !older ? [new PlannedNote(project, 1, ConversionWords.NoStartFont)] : (PlannedNote[])[], .. asksCodePages ? [new PlannedNote(project, 1, ConversionWords.NoStartCodePages)] : (PlannedNote[])[]]);
        }
        // Every property is marked as it was taken before; which of them a designer should save is the person's to say.
        List<PlannedNote> done = !choices.Takes(project, CodeFixes.DesignerSaves, true) ? [] : [.. of.Code.Select(c => (c.Path, Marked: c.Fixes.Where(f => f.Kind == CodeFixes.DesignerSaves).ToList())).Where(c => c.Marked.Count > 0)
            .Select(c => new PlannedNote(c.Path, of.Texts[c.Path].AsSpan(0, c.Marked.Min(f => f.Start)).Count('\n') + 1, ConversionWords.DesignerSavesDone(count: c.Marked.Count, from: ModernProject.Left(from), framework: ModernProject.Release(major))) { Named = CodeFixes.DesignerSavesMark })];
        List<PlannedWrite> writes = [.. plan.Writes.Where(w => !PathNames.Same(w.Path, project)),
            new PlannedWrite(project, plan.Writes.FirstOrDefault(w => PathNames.Same(w.Path, project))?.Before ?? of.Text, text)];
        foreach ((string path, List<CodeFix> fixes) in edits)
        {
            writes.Add(PlannedWrite.Fixed(path, of.Texts[path], fixes));
        }
        return plan with { Changes = changes, Notes = [.. plan.Notes, .. of.Notes, .. of.NotLookedUp, .. unplaced], Done = done, Writes = [writes.First(w => PathNames.Same(w.Path, project)), .. writes.Where(w => !PathNames.Same(w.Path, project))], Target = target };

        void Offer(string id, Words said, Words? reason, IEnumerable<(string Path, CodeFix Fix)> of)
        {
            bool chosen = choices.Takes(project, id, true);
            changes.Add(new PlannedChange(id, said, reason, Optional: true, Chosen: chosen));
            foreach ((string path, CodeFix fix) in chosen ? of : [])
            {
                (edits.TryGetValue(path, out List<CodeFix>? had) ? had : edits[path] = []).Add(fix);
            }
        }

        CodeFix Begin((int At, string Indent) entry, string kind, string statement)
        {
            string line = of.Texts[of.Code.First(c => c.Entry is not null).Path].Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
            return new CodeFix(kind, entry.At, 0, statement + line + entry.Indent);
        }
    }
}
