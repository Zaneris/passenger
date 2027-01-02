using System.Runtime.InteropServices;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>What the suite needs of the machine beyond the SDK that built it (README.md, Building), looked for once: each
/// thing missing is told before the first test, with what to do, as a diagnostic message, which dotnet test, an IDE's run
/// and <c>just test</c> show (<see cref="Tell"/>), so a failure for want of it is no riddle. And the .NET the run's own
/// programs take: the one these tests run on, wherever it lies.</summary>
internal static class MachineNeeds
{
    /// <summary>What begins each line told, by which <c>tools/test-run.py</c> shows it once for all its processes.</summary>
    public const string Told = "This machine: ";

    /// <summary>The installation whose runtime runs these tests, its runtime's folder three below it.</summary>
    public static string Installation { get; } = Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", ".."));

    /// <summary>Has every program the run starts find the .NET these tests run on where nothing names another: a test starts
    /// Passenger and other programs by their apphosts, which look only where a variable or the system says, and shells run
    /// the dotnet of their PATH. Before anything is started.</summary>
    public static void Begin()
    {
        string own = RuntimeVariables.RootFor(RuntimeInformation.ProcessArchitecture.ToString());
        string dotnet = Path.Combine(Installation, Dotnet.HostName);
        if (!File.Exists(dotnet))
        {
            return;
        }
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(own)) && string.IsNullOrEmpty(Environment.GetEnvironmentVariable(RuntimeVariables.Root)))
        {
            Environment.SetEnvironmentVariable(own, Installation);
        }
        if (Programs.OnPath(Dotnet.HostName) is not { } found || PathNames.Canonical(found) != PathNames.Canonical(dotnet))
        {
            Environment.SetEnvironmentVariable("PATH", Programs.FirstOnPath(Environment.GetEnvironmentVariable("PATH") ?? string.Empty, Installation));
        }
    }

    /// <summary>What the machine lacks, each a line of its own that says what goes without it and what to do; nothing on a
    /// machine that has it all.</summary>
    public static IReadOnlyList<string> Lacking(string installation, Func<string, bool> runs)
    {
        List<string> lacking = [];
        if (WithoutTestedDotnet(installation) is { } without)
        {
            lacking.Add($"{without}. Most tests that build, run or debug a program fail or skip for want of it: have that SDK in the same folder, or run the tests with the dotnet of a folder that holds both.");
        }
        if (!runs("git"))
        {
            lacking.Add("no git is on the PATH: the tests of Git's features fail without it.");
        }
        if (!runs("node"))
        {
            lacking.Add("no Node.js (node) is on the PATH: the web languages' tests skip without it.");
        }
        if (!runs("docker") && !runs("podman"))
        {
            lacking.Add("no container engine (docker, podman) is on the PATH: the container tests skip without one.");
        }
        return lacking;
    }

    /// <summary>Why no program of <see cref="TestProjects.Framework"/> runs on an installation, or null where one does.</summary>
    private static string? WithoutTestedDotnet(string installation)
    {
        string needs = TestProjects.Framework["net".Length..];
        return DotnetInstallation.Read(installation).Runtimes.Any(runtime => DotnetInstallation.Serves(runtime, needs)) ? null
            : $"the .NET these tests run on, in {installation}, holds no .NET {needs} beside its own, which the programs the tests debug and most projects they write run on";
    }

    /// <summary>Skips a test, saying why, that runs a program of <see cref="TestProjects.Framework"/> on a machine without that
    /// .NET, where the program would only fail to start; on a CI runner, set up with it, it fails instead.</summary>
    public static void TestedDotnet()
    {
        if (Without.Value is { } without)
        {
            Assert.True(!TestRun.OnRunner, $"{without}. A CI runner is set up with it (.github/actions/dotnet)");
            Assert.Skip(without);
        }
    }

    private static readonly Lazy<string?> Without = new(() => WithoutTestedDotnet(Installation));

    /// <summary>Tells what the machine lacks, as the run's fixture is made, before its first test.</summary>
    public static void Tell()
    {
        foreach (string lack in Lacking(Installation, program => Programs.Command(program) is not null))
        {
            TestContext.Current.SendDiagnosticMessage(Told + lack);
        }
    }
}
