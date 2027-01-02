using Passenger.Core;
using Passenger.Host;

namespace Passenger.Workspace;

/// <summary>The part of a project's Properties a setting stands in.</summary>
public enum ProjectSettingGroup
{
    Build,
    Code,
    Package,
}

/// <summary>A setting a project's Properties shows: a property of its project file.</summary>
/// <param name="Name">The property's name.</param>
/// <param name="Choices">The values a list offers; none for one typed.</param>
/// <param name="Unset">What the build takes where the evaluation gives the property no value.</param>
public sealed record ProjectSetting([property: IdentifierOf(typeof(MSBuildNames))] [IdentifierOf(typeof(MSBuildNames))] string Name, ProjectSettingGroup Group, IReadOnlyList<string> Choices, string Unset = "")
{
    /// <summary>Whether another setting's default follows this one's value, so that is asked with this one as it stands.</summary>
    public bool LeanedOn { get; init; }

    /// <summary>Whether it names the frameworks the project builds for.</summary>
    public bool IsFramework => Name is MSBuildNames.TargetFramework or MSBuildNames.TargetFrameworks;
}

/// <summary>Why a project's own plain line can't set a setting, so its row only shows it.</summary>
public enum ProjectSettingHeld
{
    /// <summary>A line of the project under a condition sets it.</summary>
    Condition,

    /// <summary>The project's line gives it as more than a value (another property's, several lines, a comment inside).</summary>
    Computed,

    /// <summary>A file read after the project sets it whatever the project says.</summary>
    Later,
}

/// <summary>A place that sets a setting: the file, the line (from 1), the value as the evaluation has it or as written, and the
/// condition the line stands under, null for none.</summary>
public sealed record ProjectSettingPlace(string Path, int Line, string Value, string? Condition);

/// <summary>What a setting of a project is now.</summary>
public sealed record ProjectSettingState(ProjectSetting Setting)
{
    /// <summary>Its value as evaluated, a multi-targeted project's in its first framework, <see cref="ProjectSetting.Unset"/>
    /// where that is none.</summary>
    public required string Value { get; init; }

    /// <summary>The value of the project file's own line under no condition, as evaluated, or as written where the SDK makes
    /// another of it; null where it has none, or none in force.</summary>
    public string? Own { get; init; }

    /// <summary>Whether a line of the project file's own sets it, under a condition or not, in force or not.</summary>
    public bool IsOwn => Own is not null || Held is { Why: not ProjectSettingHeld.Later } || Elsewhere.Count > 0;

    /// <summary>What it is, or would be, without that line; more than one where the project's frameworks differ, each once.</summary>
    public IReadOnlyList<string> Defaults { get; init; } = [];

    /// <summary>The line of a file the project imports that sets it; null where the SDK or a package does, or nothing.</summary>
    public ProjectSettingPlace? Imported { get; init; }

    /// <summary>Why it can't be set here, with where that is said; null where it can.</summary>
    public (ProjectSettingHeld Why, ProjectSettingPlace At)? Held { get; init; }

    /// <summary>The project's lines under a condition that doesn't hold in the build configuration in force.</summary>
    public IReadOnlyList<ProjectSettingPlace> Elsewhere { get; init; } = [];

    /// <summary>Its value in each framework, where a line under a condition gives them different ones.</summary>
    public IReadOnlyList<(string Framework, string Value)> Each { get; init; } = [];
}

/// <summary>A project's settings as read, the frameworks its SDK builds by their aliases, and the project file's text they were
/// read of; or why it did not evaluate.</summary>
public sealed record ProjectSettingsRead(IReadOnlyList<ProjectSettingState> States, IReadOnlyList<string> Frameworks, string Text, string? Problem)
{
    public ProjectSettingState? this[string name] => States.FirstOrDefault(s => s.Setting.Name == name);
}

/// <summary>The settings of a project people change: what each is as MSBuild evaluates the project, which file and line says so,
/// and what a change of them would come to, asked before anything is written. The text names only where a line stands; no
/// value is taken from it.</summary>
public static class ProjectSettings
{
    private static readonly string[] Switch = ["enable", "disable"];
    private static readonly string[] Truth = ["true", "false"];
    private static readonly ProjectSetting Framework = new(MSBuildNames.TargetFramework, ProjectSettingGroup.Build, []) { LeanedOn = true };
    private static readonly ProjectSetting Frameworks = Framework with { Name = MSBuildNames.TargetFrameworks };

    /// <summary>The settings after the frameworks', in the order they are shown.</summary>
    private static readonly ProjectSetting[] Rest =
    [
        new(MSBuildNames.OutputType, ProjectSettingGroup.Build, ["Library", "Exe", "WinExe"], "Library") { LeanedOn = true },
        new(MSBuildNames.AssemblyName, ProjectSettingGroup.Build, []) { LeanedOn = true },
        new(MSBuildNames.RootNamespace, ProjectSettingGroup.Build, []),
        new(MSBuildNames.ApplicationIcon, ProjectSettingGroup.Build, []),
        new(MSBuildNames.LangVersion, ProjectSettingGroup.Code, ["latest", "preview"]),
        new(MSBuildNames.Nullable, ProjectSettingGroup.Code, ["enable", "warnings", "annotations", "disable"], "disable"),
        new(MSBuildNames.OptionStrict, ProjectSettingGroup.Code, ["On", "Off"], "Off"),
        new(MSBuildNames.ImplicitUsings, ProjectSettingGroup.Code, Switch, "disable"),
        new(MSBuildNames.AllowUnsafeBlocks, ProjectSettingGroup.Code, Truth, "false"),
        new(MSBuildNames.TreatWarningsAsErrors, ProjectSettingGroup.Code, Truth, "false"),
        new(MSBuildNames.GenerateDocumentationFile, ProjectSettingGroup.Code, Truth, "false"),
        new(MSBuildNames.Version, ProjectSettingGroup.Package, []),
        new(MSBuildNames.Authors, ProjectSettingGroup.Package, []) { LeanedOn = true },
        new(MSBuildNames.Company, ProjectSettingGroup.Package, []),
        new(MSBuildNames.Description, ProjectSettingGroup.Package, []),
        new(MSBuildNames.Copyright, ProjectSettingGroup.Package, []),
        new(MSBuildNames.PackageLicenseExpression, ProjectSettingGroup.Package, []),
        new(MSBuildNames.PackageProjectUrl, ProjectSettingGroup.Package, []),
    ];

    /// <summary>The settings a project of a language has: Visual Basic's and F#'s without those its compiler doesn't take.</summary>
    public static IReadOnlyList<ProjectSetting> Of(string project, bool multiTargeted) =>
        [multiTargeted ? Frameworks : Framework, .. Rest.Where(s => Path.GetExtension(project).ToLowerInvariant() switch
        {
            ".vbproj" => s.Name is not (MSBuildNames.LangVersion or MSBuildNames.Nullable or MSBuildNames.ImplicitUsings or MSBuildNames.AllowUnsafeBlocks),
            ".fsproj" => s.Name is not (MSBuildNames.OptionStrict or MSBuildNames.ImplicitUsings or MSBuildNames.AllowUnsafeBlocks),
            _ => s.Name is not MSBuildNames.OptionStrict,
        })];

    /// <summary>The project's settings as an evaluation of <paramref name="text"/>, in the project file's place, has them.</summary>
    /// <param name="given">The global properties a build gives the project.</param>
    public static async Task<ProjectSettingsRead> ReadAsync(ProjectHost host, string project, string text, IReadOnlyDictionary<string, string> given, CancellationToken cancel = default)
    {
        ProjectInsight insight = await host.InspectAsync(project, given, new Dictionary<string, string>(StringComparer.Ordinal) { [project] = text }, cancel).ConfigureAwait(false);
        if (!insight.Evaluated)
        {
            return new ProjectSettingsRead([], [], text, insight.Diagnostics.FirstOrDefault(d => d.Error)?.Message ?? string.Empty);
        }
        Dictionary<string, InsightProperty> properties = insight.Properties.DistinctBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(p => p.Name, StringComparer.OrdinalIgnoreCase);
        IReadOnlyList<string> targets = FrameworksIn(properties.GetValueOrDefault(MSBuildNames.TargetFrameworks)?.Value);
        IReadOnlyList<ProjectSetting> settings = Of(project, targets.Count > 0);
        Asked asked = new(host, project, given, [.. settings.Select(s => s.Name)], cancel);
        MakesAnswer now = await asked.OfAsync(text, targets).ConfigureAwait(false);
        if (now.Problem is { } problem)
        {
            return new ProjectSettingsRead([], [], text, problem);
        }
        ILookup<string, PropertyLine> lines = ProjectEdits.PropertyLines(text, [.. settings.Select(s => s.Name)]).ToLookup(l => l.Name);
        List<ProjectSettingState> states = [.. settings.Select(s => StateOf(s, lines[s.Name], Set(s), now, targets, project))];
        IReadOnlyDictionary<string, IReadOnlyList<string>> defaults = await DefaultsAsync(asked, text, targets, states).ConfigureAwait(false);
        HashSet<string> later = await LaterAsync(asked, text, targets, states).ConfigureAwait(false);
        return new ProjectSettingsRead([.. states.Select(s => s with
        {
            Defaults = defaults.GetValueOrDefault(s.Setting.Name, s.Defaults),
            Held = later.Contains(s.Setting.Name) ? (ProjectSettingHeld.Later, s.Imported!) : s.Held,
        })], [.. insight.Frameworks.Select(f => f.Alias)], text, null);

        // The places that set a property, the one in force first, each with whether it is the SDK's or a package's.
        IReadOnlyList<(string Path, int Line, bool Installed)> Set(ProjectSetting setting) =>
            [.. (properties.GetValueOrDefault(setting.Name)?.Set ?? []).Select(p => (Path: PathNames.Canonical(insight.Files[p.File]), p.Line))
                .Select(p => (p.Path, p.Line, insight.Installed.Any(root => PathNames.IsUnder(p.Path, PathNames.Canonical(root)))))];
    }

    /// <summary>What the changes would come to: each setting that would not have the value given it, with the one it would have,
    /// or why the project would not evaluate.</summary>
    public static async Task<(IReadOnlyDictionary<string, string> Otherwise, string? Problem)> CheckAsync(ProjectHost host, string project, string changed, IReadOnlyDictionary<string, string> given,
        IReadOnlyList<PropertyChange> changes, CancellationToken cancel = default)
    {
        Asked asked = new(host, project, given, [.. changes.Select(c => c.Name).Append(MSBuildNames.TargetFrameworks).Distinct()], cancel);
        MakesAnswer whole = await asked.OfAsync(changed, []).ConfigureAwait(false);
        if (whole.Problem is null && FrameworksIn(whole.Each[0].Properties[MSBuildNames.TargetFrameworks]) is { Count: > 0 } targets)
        {
            whole = await asked.OfAsync(changed, targets).ConfigureAwait(false);
        }
        Dictionary<string, string> otherwise = new(StringComparer.Ordinal);
        foreach ((string name, string? value) in whole.Problem is null ? changes : [])
        {
            if (value is not null && whole.Each.Select(e => e.Properties[name]).FirstOrDefault(v => !Same(Separated(name, v), Separated(name, value))) is { } other)
            {
                otherwise[name] = other.Trim();
            }
        }
        return (otherwise, whole.Problem);
    }

    /// <summary>The frameworks a project's row offers: its own in their order, then those the SDK builds whose runtime is installed
    /// (<paramref name="runtimes"/>, by version), newest first, each for every platform the project's own name.</summary>
    public static IReadOnlyList<string> Offered(IReadOnlyList<string> own, IReadOnlyList<string> known, IReadOnlyList<string> runtimes)
    {
        HashSet<string> installed = [.. runtimes.Select(r => string.Join('.', r.Split('.', '-').Take(2)))];
        string[] platforms = [.. own.Select(f => f.IndexOf('-', StringComparison.Ordinal) is var at and > 0 ? f[at..] : string.Empty).DefaultIfEmpty(string.Empty).Distinct(StringComparer.OrdinalIgnoreCase)];
        IEnumerable<string> built = known.Where(f => f.StartsWith("net", StringComparison.OrdinalIgnoreCase) && installed.Contains(f[3..])).OrderByDescending(f => Version.Parse(f[3..]));
        return [.. own.Concat(built.SelectMany(f => platforms.Select(p => f + p))).Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>The frameworks a TargetFrameworks value names, each once.</summary>
    public static IReadOnlyList<string> FrameworksIn(string? value) =>
        value is null ? [] : [.. value.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.OrdinalIgnoreCase)];

    /// <summary>A value to compare: a file's with '/' between its folders, as MSBuild may give a path off Windows.</summary>
    private static string Separated(string name, string value) => name == MSBuildNames.ApplicationIcon ? value.Replace('\\', '/') : value;

    private static bool Same(string evaluated, string value) => evaluated.Trim().Equals(value.Trim(), StringComparison.OrdinalIgnoreCase);

    private static ProjectSettingState StateOf(ProjectSetting setting, IEnumerable<PropertyLine> written, IReadOnlyList<(string Path, int Line, bool Installed)> set, MakesAnswer now, IReadOnlyList<string> targets,
        string project)
    {
        PropertyLine[] lines = [.. written];
        string[] values = [.. now.Each.Select(e => Or(e.Properties[setting.Name], setting))];
        string value = values[0];
        bool differ = values.Distinct(StringComparer.OrdinalIgnoreCase).Skip(1).Any();
        // What the SDK makes of the project's own line (Exe, an app of WPF's WinExe) leaves that line the one to change.
        (string Path, int Line, bool Installed)? last = set.SkipWhile(p => p.Installed && lines.Length > 0).Select(p => ((string, int, bool)?)p).FirstOrDefault() ?? (set.Count > 0 ? set[0] : null);
        PropertyLine? force = last is { } by && PathNames.Same(by.Path, project) ? lines.FirstOrDefault(l => l.Line == by.Line) : null;
        ProjectSettingPlace At(PropertyLine l) => new(project, l.Line, l.Value, l.Condition);
        ProjectSettingState state = new(setting)
        {
            Value = value,
            Defaults = [.. values.Distinct(StringComparer.OrdinalIgnoreCase)],
            Each = differ && lines.Any(l => l.Condition is not null) ? [.. targets.Zip(values)] : [],
            Elsewhere = [.. lines.Where(l => l.Condition is not null && !set.Any(p => p.Line == l.Line && PathNames.Same(p.Path, project))).Select(At)],
        };
        if (state.Each.Count > 0)
        {
            return state with { Held = (ProjectSettingHeld.Condition, At(force is { Condition: not null } ? force : lines.First(l => l.Condition is not null))), Elsewhere = [] };
        }
        if (force is not null)
        {
            string own = set[0].Installed ? force.Value : value;
            return force.Condition is not null ? state with { Held = (ProjectSettingHeld.Condition, At(force)) }
                : !force.Plain ? state with { Held = (ProjectSettingHeld.Computed, At(force)) }
                : state with { Own = own.Length == 0 && (setting.IsFramework || setting.Choices.Count > 0) ? null : own };
        }
        if (last is not { Installed: false } from)
        {
            return state;
        }
        ProjectSettingPlace imported = new(from.Path, from.Line, value, null);
        // The project's own line is among those that set it, and another file's came after it.
        return state with { Imported = imported, Held = lines.Any(l => l.Condition is null) ? (ProjectSettingHeld.Later, imported) : null };
    }

    private static string Or(string evaluated, ProjectSetting setting) => evaluated.Trim() is { Length: > 0 } value ? value : setting.Unset;

    /// <summary>What each setting the project sets by a line of its own would be without it: those no other default follows asked
    /// together, each other one alone.</summary>
    private static async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> DefaultsAsync(Asked asked, string text, IReadOnlyList<string> targets, IReadOnlyList<ProjectSettingState> states)
    {
        Dictionary<string, IReadOnlyList<string>> defaults = new(StringComparer.Ordinal);
        ProjectSetting[] own = [.. states.Where(s => s.Own is not null).Select(s => s.Setting)];
        foreach (ProjectSetting[] without in (IEnumerable<ProjectSetting[]>)[[.. own.Where(s => !s.LeanedOn)], .. own.Where(s => s.LeanedOn).Select(s => (ProjectSetting[])[s])])
        {
            if (without.Length == 0 || ProjectEdits.WithProperties(text, asked.Project, [.. without.Select(s => new PropertyChange(s.Name, null))]).Text is not { } bare)
            {
                continue;
            }
            MakesAnswer answer = await asked.OfAsync(bare, without[0].IsFramework ? [] : targets).ConfigureAwait(false);
            foreach (ProjectSetting setting in without)
            {
                defaults[setting.Name] = answer.Problem is null ? [.. answer.Each.Select(e => Or(e.Properties[setting.Name], setting)).Distinct(StringComparer.OrdinalIgnoreCase)] : [];
            }
        }
        return defaults;
    }

    /// <summary>The settings an imported file sets whatever the project says: those that stay as they are with a line of the
    /// project's own setting another value.</summary>
    private static async Task<HashSet<string>> LaterAsync(Asked asked, string text, IReadOnlyList<string> targets, IReadOnlyList<ProjectSettingState> states)
    {
        PropertyChange[] trial = [.. states.Where(s => s is { Imported: not null, Held: null }).Select(s => new PropertyChange(s.Setting.Name, Another(s)))];
        if (trial.Length == 0 || ProjectEdits.WithProperties(text, asked.Project, trial).Text is not { } tried)
        {
            return [];
        }
        MakesAnswer answer = await asked.OfAsync(tried, trial.Any(t => t.Name == MSBuildNames.TargetFrameworks) ? [] : targets).ConfigureAwait(false);
        return answer.Problem is not null ? [] : [.. trial.Where(t => !Same(answer.Each[0].Properties[t.Name], t.Value!)
            && Same(Or(answer.Each[0].Properties[t.Name], states.First(s => s.Setting.Name == t.Name).Setting), states.First(s => s.Setting.Name == t.Name).Value)).Select(t => t.Name)];
    }

    /// <summary>A value of a setting's kind other than the one it has.</summary>
    private static string Another(ProjectSettingState state) =>
        state.Setting.IsFramework ? (Same(state.Value, "net10.0") ? "net9.0" : "net10.0")
        : state.Setting.Choices is [{ } first, .., { } last] ? (Same(state.Value, first) ? last : first)
        : state.Value + "1";

    /// <summary>One project's evaluations of a text for some properties, in each of its frameworks or as a whole.</summary>
    private sealed record Asked(ProjectHost Host, string Project, IReadOnlyDictionary<string, string> Given, IReadOnlyList<string> Names, CancellationToken Cancel)
    {
        public Task<MakesAnswer> OfAsync(string text, IReadOnlyList<string> frameworks) => Host.MakesAsync(new MakesParams(Project, text,
            frameworks.Count == 0 ? [Given] : [.. frameworks.Select(f => (IReadOnlyDictionary<string, string>)new Dictionary<string, string>(Given, StringComparer.OrdinalIgnoreCase) { [MSBuildNames.TargetFramework] = f })],
            Names, []), Cancel);
    }
}
