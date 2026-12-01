using System.Diagnostics;
using Passenger.Core;
using Passenger.Host;
using Passenger.Workspace;

namespace Passenger.App.Testing;

/// <summary>A run of a Unity project's tests asked of the Unity Editor open on it (the project Unity generated for their test
/// assembly, the mode they run in, their full names), each test case's end handed to <paramref name="ended"/> as the editor
/// tells it, under the debugger where <paramref name="debug"/>: null once the run has ended, else why it could not run.</summary>
public delegate Task<Words?> UnityTestRun(string project, string mode, IReadOnlyList<string> names, Action<UnityTestEnded> ended, bool debug, CancellationToken cancel);

/// <summary>A test case's end as the Unity Test Framework tells it: its full name, its status, why it failed, its stack,
/// what it wrote and how long it took.</summary>
public sealed record UnityTestEnded(string Name, string Status, string Message, string Stack, string Output, double Seconds);

/// <summary>The Unity Test Framework's tests of a Unity project, run by Passenger's package in the project's editor: those of
/// each project Unity generated for a test assembly (<see cref="ProjectModel.IsUnityTests"/>), found from its code as NUnit's
/// are, a coroutine's [UnityTest] too, never built by Passenger, as Unity compiles them; run in Edit Mode for an assembly
/// of the editor's alone, else in Play Mode.</summary>
public static class UnityTestRuns
{
    /// <summary>The test framework a Unity test is told as having been found by, which <see cref="UnityTestRunner"/> runs.</summary>
    public const string Framework = "Unity Test Framework";

    /// <summary>The Test Framework's mode of tests the editor runs as it is.</summary>
    public const string EditMode = "EditMode";

    /// <summary>The Test Framework's mode of tests run in Play mode.</summary>
    public const string PlayMode = "PlayMode";

    /// <summary>The symbol Unity defines in an assembly compiled for its editor alone.</summary>
    private const string EditorOnly = "UNITY_EDITOR_ONLY_COMPILATION";

    /// <summary>The platform an assembly of the editor's alone includes.</summary>
    private const string Editor = "Editor";

    /// <summary>The mode a project's tests run in: Edit Mode for an assembly of the editor's alone, else Play Mode. A project
    /// of Unity's MSBuild mode says its platforms itself, which counts first: its symbols come from what Unity generates
    /// beside it, written after the project.</summary>
    public static string ModeOf(ProjectModel project) =>
        project.Property(CarriedProperties.UnityPlatformInclude) is { } platforms ? platforms.Trim() == Editor ? EditMode : PlayMode
        : project.Evaluated?.Symbols.Any(s => s.Symbols.Contains(EditorOnly, StringComparer.Ordinal)) == true ? EditMode : PlayMode;

    /// <summary>A test case's state as the framework says its status.</summary>
    public static TestState StateOf(string status) => status switch
    {
        "Passed" => TestState.Passed,
        "Failed" => TestState.Failed,
        _ => TestState.Skipped,
    };
}

/// <summary>The Unity Test Framework's tests (<see cref="UnityTestRuns"/>) run by the Unity Editor open on their project,
/// through Passenger's package linked to the window (<paramref name="run"/>): each project's chosen tests by their full
/// names in its mode, a test case's outcome told as the editor tells it, landing on the test of the code it is (a case of
/// one by its method's); under the debugger, the editor attached to first. Found from the code, never from a build.</summary>
public sealed class UnityTestRunner(UnityTestRun? run, Func<string, ProjectModel?> projects) : ITestRunner
{
    public bool IsUsable => true;

    public void Dispose()
    {
    }

    /// <summary>Unity's tests are found from the code, never from a build.</summary>
    public Task<FoundTests> DiscoverAsync(IReadOnlyList<TestAssembly> assemblies, Action<Words>? log = null, CancellationToken cancel = default) =>
        Task.FromResult(FoundTests.All([]));

    /// <summary>Runs each project's tests in one run of its editor, a project at a time.</summary>
    public async Task<RunSummary> RunAsync(IReadOnlyList<TestItem> tests, Action<IReadOnlyList<TestOutcome>> outcomes, Action<Words>? log = null,
        ITestDebugLauncher? debugger = null, IReadOnlyDictionary<string, string>? environment = null, GodotStart? godot = null, CoverageRun? coverage = null, CancellationToken cancel = default)
    {
        coverage?.Missed("Unity's tests run in the Unity Editor, which coverage does not reach");
        long began = Stopwatch.GetTimestamp();
        List<TestOutcome> told = [];
        Words? refused = null;
        foreach (IGrouping<string, TestItem> project in tests.GroupBy(t => t.Project, StringComparer.Ordinal))
        {
            string mode = projects(project.Key) is { } model ? UnityTestRuns.ModeOf(model) : UnityTestRuns.EditMode;
            List<TestItem> chosen = [.. project];
            refused = run is null ? TestingWords.UnityTestsUnrun : await run(project.Key, mode, [.. chosen.Select(t => t.FullyQualifiedName).Distinct(StringComparer.Ordinal)], ended =>
            {
                TestOutcome outcome = Outcome(project.Key, chosen, ended);
                told.Add(outcome);
                outcomes([outcome]);
            }, debugger is not null, cancel);
            if (refused is not null || cancel.IsCancellationRequested)
            {
                break;
            }
        }
        return new RunSummary(Stopwatch.GetElapsedTime(began), cancel.IsCancellationRequested, refused is not null, refused) { Outcomes = told };
    }

    /// <summary>A test case's end as the test of the code it is: by its full name, else a case of a method by its method's
    /// (its own name the row's), else a test of the run's own.</summary>
    private static TestOutcome Outcome(string project, IReadOnlyList<TestItem> chosen, UnityTestEnded ended)
    {
        int open = ended.Name.IndexOf('(', StringComparison.Ordinal);
        string method = open < 0 ? ended.Name : ended.Name[..open];
        TestItem test = chosen.FirstOrDefault(t => t.FullyQualifiedName == ended.Name) ?? chosen.FirstOrDefault(t => t.FullyQualifiedName == method)
            ?? new TestItem(project, method, method[(method.LastIndexOf('.') + 1)..]) { Framework = UnityTestRuns.Framework };
        return new TestOutcome(test, UnityTestRuns.StateOf(ended.Status), TimeSpan.FromSeconds(ended.Seconds))
        {
            DisplayName = open < 0 ? null : ended.Name[(ended.Name.LastIndexOf('.', open) + 1)..],
            Message = ended.Message.Length > 0 ? ended.Message : null,
            StackTrace = ended.Stack.Length > 0 ? ended.Stack : null,
            Output = ended.Output.Length > 0 ? ended.Output : null,
        };
    }
}
