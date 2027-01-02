namespace Passenger.Workspace;

/// <summary>A .NET test framework as Passenger knows it, each way frameworks differ a member of it: what a project references
/// for its tests, how its code marks them, what its runs are given, and how its runner names and tells what ran. Every
/// part reads these off the framework's record (<see cref="TestFrameworks"/>), so one more framework is one more record.</summary>
public sealed record TestFramework(string Name)
{
    /// <summary>Its own packages: a project referencing one holds tests, adapter or not.</summary>
    public IReadOnlyList<string> Packages { get; init; } = [];

    /// <summary>The packages that make a project one VSTest or the Testing Platform runs its tests in: its VSTest adapter's,
    /// or those making the project a Testing Platform application.</summary>
    public IReadOnlyList<string> Adapters { get; init; } = [];

    /// <summary>The adapter's package of its versions below <c>Below</c>, which <see cref="Adapters"/> don't run; null where
    /// they run every one.</summary>
    public (int Below, string Package)? OldAdapter { get; init; }

    /// <summary>The assembly its versions from before it came as a package are, which only Visual Studio brings; null for none.</summary>
    public string? VisualStudios { get; init; }

    /// <summary>What the names of its packages and its extensions' begin with; null for one that comes in none.</summary>
    public string? Family { get; init; }

    /// <summary>Whether its runner finds its tests by convention alone, its code marking none with an attribute.</summary>
    public bool FoundByRunnerAlone { get; init; }

    /// <summary>The attributes that make a method a test, as written less "Attribute".</summary>
    public IReadOnlyList<string> TestAttributes { get; init; } = [];

    /// <summary>The attribute giving a test a case, and its named argument giving the case a name of its own, which a runner
    /// names the case by in place of its method's; null for none.</summary>
    public (string Attribute, string Argument)? NamedCase { get; init; }

    /// <summary>The attribute giving a test a trait by its name and value; null for none.</summary>
    public string? TraitAttribute { get; init; }

    /// <summary>The attributes giving a test a category, each a trait by the attribute's name, so the traits by those names
    /// are categories.</summary>
    public IReadOnlyList<string> CategoryAttributes { get; init; } = [];

    /// <summary>The attribute marking a test, or every test of a class, explicit; null for none.</summary>
    public string? ExplicitAttribute { get; init; }

    /// <summary>The named argument of a test attribute that marks its test explicit where it is true; null for none.</summary>
    public string? ExplicitArgument { get; init; }

    /// <summary>Its option, in its <see cref="Section"/>, for how a project's explicit tests run beside the rest; null for none.</summary>
    public string? ExplicitOption { get; init; }

    /// <summary>The exceptions it throws to end a test with an outcome that is no failure (skipped, inconclusive, ignored,
    /// passed early), each named as the debugger names an exception's type.</summary>
    public IReadOnlyList<string> SkipExceptions { get; init; } = [];

    /// <summary>Its element of run settings, which is its section of a Testing Platform configuration too; null for none.</summary>
    public string? Section { get; init; }

    /// <summary>What every run's settings give its <see cref="Section"/> where they say nothing of it: each by its path below
    /// the section ('/' between its names) and its value.</summary>
    public IReadOnlyList<(string Path, string Value)> Settings { get; init; } = [];

    /// <summary>What a run's settings set in its <see cref="Section"/>, over whatever they say, so its tests run one at a time.</summary>
    public IReadOnlyList<(string Path, string Value)> OneAtATime { get; init; } = [];

    /// <summary>Whether its adapter writes a failure's stack again after each assertion's number ("1) "), which a failure's
    /// stack as shown says once.</summary>
    public bool NumbersStacks { get; init; }

    /// <summary>The test case property its VSTest adapter names a case's method by, where the case's name may say another;
    /// null for none.</summary>
    public string? CaseMethodProperty { get; init; }

    /// <summary>The MSBuild SDK, from NuGet, that makes a project one of its test projects; null for none.</summary>
    public string? Sdk { get; init; }

    /// <summary>The short name of dotnet new's template of a test project of it; null for none.</summary>
    public string? ProjectTemplate { get; init; }

    /// <summary>The short name of dotnet new's template of a test class of it, which a project of it offers first; null for none.</summary>
    public string? ItemTemplate { get; init; }

    /// <summary>Whether a package is of its family (<see cref="Family"/>).</summary>
    public bool InFamily(string package) => Family is { } family && package.StartsWith(family, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether a project references a package of its family.</summary>
    public bool IsOf(ProjectModel project) => project.PackageNames.Any(InFamily);

    /// <summary>Whether a project references one of its own packages.</summary>
    public bool References(ProjectModel project) => project.PackageNames.Any(p => Packages.Contains(p, StringComparer.OrdinalIgnoreCase));

    /// <summary>The package of the adapter that runs the tests of a version of it.</summary>
    public string? AdapterOf(string version) => OldAdapter is { } old && int.TryParse(version.Split('.')[0], out int major) && major < old.Below ? old.Package : Adapters.FirstOrDefault();
}
