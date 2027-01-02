using System.Xml.Linq;

namespace Passenger.Workspace;

/// <summary>Every .NET test framework Passenger knows, each one record (<see cref="TestFramework"/>), and what the rest of
/// Passenger asks of them all together. A framework's name, packages, exceptions and run settings are written here alone
/// (TestFrameworkRulesTests), so one more framework is one more record in <see cref="All"/>.</summary>
public static class TestFrameworks
{
    /// <summary>xUnit's attributes that make a method a test, both its lines', its extensions' too: its culture's, STA's,
    /// WPF's, Avalonia's and Xunit.SkippableFact's, which Reqnroll's xUnit v2 code-behind writes.</summary>
    private static readonly string[] XunitTests =
    [
        "Fact", "Theory", "CulturedFact", "CulturedTheory", "StaFact", "StaTheory", "WpfFact", "WpfTheory", "UIFact", "UITheory",
        "AvaloniaFact", "AvaloniaTheory", "SkippableFact", "SkippableTheory",
    ];

    /// <summary>What xUnit's settings, both its lines', say to run one test at a time.</summary>
    private static readonly (string, string)[] XunitOneAtATime = [("ParallelizeTestCollections", "false"), ("MaxParallelThreads", "1")];

    /// <summary>xUnit v2, on VSTest through its adapter.</summary>
    public static TestFramework XunitV2 { get; } = new("xUnit v2")
    {
        Packages = ["xunit", "xunit.core"],
        Adapters = ["xunit.runner.visualstudio"],
        Family = "xunit",
        TestAttributes = XunitTests,
        TraitAttribute = "Trait",
        Section = "xUnit",
        OneAtATime = XunitOneAtATime,
        ProjectTemplate = "xunit",
    };

    /// <summary>xUnit v3, a Testing Platform application of each of its lines, or on VSTest through xUnit's adapter: its
    /// Assert.Skip, SkipUnless and SkipWhen throw to skip, and its explicit option says how explicit tests run.</summary>
    public static TestFramework XunitV3 { get; } = new("xUnit v3")
    {
        Packages = ["xunit.v3", "xunit.v3.core"],
        Adapters =
        [
            "xunit.v3", "xunit.v3.mtp-v1", "xunit.v3.mtp-v2", "xunit.v3.mtp-off", "xunit.v3.core", "xunit.v3.core.mtp-v1", "xunit.v3.core.mtp-v2",
            "xunit.v3.core.mtp-off",
        ],
        Family = "xunit.v3",
        TestAttributes = XunitTests,
        TraitAttribute = "Trait",
        ExplicitArgument = "Explicit",
        ExplicitOption = "Explicit",
        SkipExceptions = ["Xunit.Sdk.SkipException"],
        Section = "xUnit",
        OneAtATime = XunitOneAtATime,
    };

    /// <summary>NUnit, on VSTest through its adapter or on its own runner. Its agent mode (adapter 6.4 on), on wherever a
    /// variable an AI coding agent sets is in the test host's environment, leaves a passing test's words out of its result and
    /// frames out of a failure's stack: every run has it off, so its results are alike whatever Passenger was started in.</summary>
    public static TestFramework NUnit { get; } = new("NUnit")
    {
        Packages = ["NUnit"],
        Adapters = ["NUnit3TestAdapter"],
        OldAdapter = (3, "NUnitTestAdapter"),
        Family = "NUnit",
        TestAttributes = ["Test", "TestCase", "TestCaseSource"],
        NamedCase = ("TestCase", "TestName"),
        CategoryAttributes = ["Category"],
        ExplicitAttribute = "Explicit",
        SkipExceptions = ["NUnit.Framework.InconclusiveException", "NUnit.Framework.IgnoreException", "NUnit.Framework.SuccessException"],
        Section = "NUnit",
        Settings = [("AgentMode", "Off")],
        OneAtATime = [("NumberOfTestWorkers", "0")],
        NumbersStacks = true,
        CaseMethodProperty = "NUnit.MethodName",
        ProjectTemplate = "nunit",
        ItemTemplate = "nunit-test",
    };

    /// <summary>MSTest, on VSTest through its adapter or on its own runner, its STA and UI threads' tests too.</summary>
    public static TestFramework MSTest { get; } = new("MSTest")
    {
        Packages = ["MSTest", "MSTest.TestFramework"],
        Adapters = ["MSTest.TestAdapter", "MSTest"],
        VisualStudios = "Microsoft.VisualStudio.QualityTools.UnitTestFramework",
        Family = "MSTest",
        TestAttributes = ["TestMethod", "DataTestMethod", "STATestMethod", "UITestMethod"],
        CategoryAttributes = ["TestCategory"],
        SkipExceptions = ["Microsoft.VisualStudio.TestTools.UnitTesting.AssertInconclusiveException"],
        Section = "MSTest",
        OneAtATime = [("DisableParallelization", "true"), ("Parallelize/Workers", "1")],
        Sdk = "MSTest.Sdk",
        ProjectTemplate = "mstest",
        ItemTemplate = "mstest-class",
    };

    /// <summary>TUnit, a Testing Platform application.</summary>
    public static TestFramework TUnit { get; } = new("TUnit")
    {
        Adapters = ["TUnit", "TUnit.Engine"],
        Family = "TUnit",
        TestAttributes = ["Test"],
        CategoryAttributes = ["Category"],
        ExplicitAttribute = "Explicit",
        SkipExceptions = ["TUnit.Core.Exceptions.SkipTestException", "TUnit.Core.Exceptions.InconclusiveTestException"],
    };

    /// <summary>Fixie, whose runner finds a project's tests by convention, on VSTest through its adapter.</summary>
    public static TestFramework Fixie { get; } = new("Fixie")
    {
        Family = "Fixie",
        FoundByRunnerAlone = true,
    };

    /// <summary>GdUnit4, a Godot C# game's tests on VSTest through its adapter, which starts Godot for those needing the engine.</summary>
    public static TestFramework GdUnit4 { get; } = new("GdUnit4")
    {
        Packages = ["gdUnit4.api"],
        Adapters = ["gdUnit4.test.adapter"],
        Family = "gdUnit4",
        TestAttributes = ["TestCase"],
        Section = "GdUnit4",
    };

    /// <summary>GoDotTest, a Godot C# game's tests, run inside the game; its name is the framework its tests are told as found by.</summary>
    public static TestFramework GoDotTest { get; } = new("GoDotTest")
    {
        Packages = ["Chickensoft.GoDotTest"],
        Family = "Chickensoft.GoDotTest",
        TestAttributes = ["Test"],
    };

    /// <summary>The Unity Test Framework, a Unity project's tests on Unity's NUnit, run in its editor, its coroutine tests by
    /// an attribute of its own; its name is the framework its tests are told as found by.</summary>
    public static TestFramework UnityTestFramework { get; } = new("Unity Test Framework")
    {
        TestAttributes = ["UnityTest"],
    };

    /// <summary>Every framework, in the order New Project leads its test projects' templates with.</summary>
    public static IReadOnlyList<TestFramework> All { get; } = [XunitV2, XunitV3, NUnit, MSTest, TUnit, Fixie, GdUnit4, GoDotTest, UnityTestFramework];

    /// <summary>The packages that make a project one of tests whatever its framework: VSTest's test SDK and the Testing
    /// Platform's build package.</summary>
    private static readonly string[] RunnerPackages = ["Microsoft.NET.Test.Sdk", "Microsoft.Testing.Platform.MSBuild"];

    /// <summary>The packages that make a project one VSTest or the Testing Platform runs tests in: the runners' own and every
    /// framework's adapters (<see cref="TestFramework.Adapters"/>).</summary>
    public static IReadOnlySet<string> TestPackages { get; } = new HashSet<string>([.. RunnerPackages, .. All.SelectMany(f => f.Adapters), .. All.Select(f => f.OldAdapter?.Package).OfType<string>()], StringComparer.OrdinalIgnoreCase);

    /// <summary>Every framework's own packages (<see cref="TestFramework.Packages"/>).</summary>
    public static IReadOnlySet<string> OwnPackages { get; } = new HashSet<string>(All.SelectMany(f => f.Packages), StringComparer.OrdinalIgnoreCase);

    /// <summary>Every framework's test attributes (<see cref="TestFramework.TestAttributes"/>).</summary>
    public static IReadOnlySet<string> TestAttributes { get; } = new HashSet<string>(All.SelectMany(f => f.TestAttributes), StringComparer.Ordinal);

    /// <summary>Every framework's trait attribute (<see cref="TestFramework.TraitAttribute"/>).</summary>
    public static IReadOnlySet<string> TraitAttributes { get; } = new HashSet<string>(All.Select(f => f.TraitAttribute).OfType<string>(), StringComparer.Ordinal);

    /// <summary>Every framework's category attributes (<see cref="TestFramework.CategoryAttributes"/>) as written.</summary>
    public static IReadOnlySet<string> CategoryAttributes { get; } = new HashSet<string>(All.SelectMany(f => f.CategoryAttributes), StringComparer.Ordinal);

    /// <summary>The traits that are categories, by name in any case: those of every framework's category attributes.</summary>
    public static IReadOnlySet<string> Categories { get; } = new HashSet<string>(CategoryAttributes, StringComparer.OrdinalIgnoreCase);

    /// <summary>Every framework's explicit attribute (<see cref="TestFramework.ExplicitAttribute"/>).</summary>
    public static IReadOnlySet<string> ExplicitAttributes { get; } = new HashSet<string>(All.Select(f => f.ExplicitAttribute).OfType<string>(), StringComparer.Ordinal);

    /// <summary>Every framework's explicit argument (<see cref="TestFramework.ExplicitArgument"/>).</summary>
    public static IReadOnlySet<string> ExplicitArguments { get; } = new HashSet<string>(All.Select(f => f.ExplicitArgument).OfType<string>(), StringComparer.Ordinal);

    /// <summary>Every framework's attribute naming a case and its argument giving the name (<see cref="TestFramework.NamedCase"/>).</summary>
    public static IReadOnlyList<(string Attribute, string Argument)> NamedCases { get; } = [.. All.Select(f => f.NamedCase).OfType<(string, string)>().Distinct()];

    /// <summary>Every framework's exceptions ending a test as no failure (<see cref="TestFramework.SkipExceptions"/>): Any
    /// exception passes over them in every debugged program, a desktop's or a device's test host alike, so a debugged run stops
    /// at a test's own exception, a failed assertion and a breakpoint, never at a skip; a breakpoint on one's type stops at it.</summary>
    public static IReadOnlyList<string> SkipExceptions { get; } = [.. All.SelectMany(f => f.SkipExceptions).Distinct(StringComparer.Ordinal)];

    /// <summary>Every framework's test case property naming a case's method (<see cref="TestFramework.CaseMethodProperty"/>).</summary>
    public static IReadOnlySet<string> CaseMethodProperties { get; } = new HashSet<string>(All.Select(f => f.CaseMethodProperty).OfType<string>(), StringComparer.Ordinal);

    /// <summary>Every framework's SDK (<see cref="TestFramework.Sdk"/>), in its order.</summary>
    public static IReadOnlyList<string> Sdks { get; } = [.. All.Select(f => f.Sdk).OfType<string>()];

    /// <summary>Every framework's test project template (<see cref="TestFramework.ProjectTemplate"/>), in its order.</summary>
    public static IReadOnlyList<string> ProjectTemplates { get; } = [.. All.Select(f => f.ProjectTemplate).OfType<string>()];

    /// <summary>Whether a framework's adapter numbers its failures' stacks (<see cref="TestFramework.NumbersStacks"/>).</summary>
    public static bool NumbersStacks { get; } = All.Any(f => f.NumbersStacks);

    /// <summary>The kind ProjectTypeGuids names Visual Studio's own test projects by.</summary>
    public const string ProjectKind = "{3AC096D0-A1C2-E12C-1390-A8335801FDAB}";

    /// <summary>The first of a list of packages that is a framework's own, with its framework; null where it holds none.</summary>
    public static (TestFramework Framework, Host.ClassicPackage Package)? Listed(IReadOnlyList<Host.ClassicPackage> packages) =>
        packages.SelectMany(p => All.Where(f => f.Packages.Contains(p.Id, StringComparer.OrdinalIgnoreCase)).Select(f => ((TestFramework, Host.ClassicPackage)?)(f, p))).FirstOrDefault();

    /// <summary>Whether a package is of a framework whose tests its code marks with attributes, so a project referencing it
    /// lists them before its runner runs.</summary>
    public static bool MarksTests(string package) => All.Any(f => !f.FoundByRunnerAlone && f.InFamily(package));

    /// <summary>Has run settings give each framework's section what every run gives it (<see cref="TestFramework.Settings"/>),
    /// where they say nothing of it themselves.</summary>
    public static void Give(XElement settings) => Write(settings, f => f.Settings, over: false);

    /// <summary>Has run settings ask each framework to run its tests one at a time (<see cref="TestFramework.OneAtATime"/>).</summary>
    public static void OneAtATimeIn(XElement settings) => Write(settings, f => f.OneAtATime, over: true);

    /// <summary>Writes what each framework's settings of a kind say into its section of run settings, over what they say
    /// there, or only where they say nothing.</summary>
    private static void Write(XElement settings, Func<TestFramework, IReadOnlyList<(string Path, string Value)>> of, bool over)
    {
        foreach (TestFramework framework in All.Where(f => f.Section is not null))
        {
            foreach ((string path, string value) in of(framework))
            {
                string[] names = path.Split('/');
                XElement parent = names[..^1].Aggregate(Child(settings, framework.Section!), Child);
                if (over || parent.Element(names[^1]) is null)
                {
                    parent.SetElementValue(names[^1], value);
                }
            }
        }
    }

    /// <summary>An element's child of a name, added where it has none.</summary>
    private static XElement Child(XElement parent, string name)
    {
        if (parent.Element(name) is not { } child)
        {
            parent.Add(child = new XElement(name));
        }
        return child;
    }
}
