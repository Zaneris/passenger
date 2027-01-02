using Passenger.Core;
using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests.Forms;

/// <summary>What the build of an app with Passenger.WindowsForms tells of the code only Windows runs, in a project that takes every warning for an error.</summary>
[Collection(Beside.Name)]
public sealed class FormsFindingsTests
{
    private const string Code = """
        using System;
        using System.Runtime.InteropServices;
        Native.PassengerAnswersNoSuchFunction(true);
        if (OperatingSystem.IsWindows()) { Native.PassengerAnswersNoSuchFunction(true); }
        static class Native { [DllImport("user32.dll")] public static extern bool PassengerAnswersNoSuchFunction(bool on); }
        """;

    /// <summary>Built to run elsewhere, a call that fails there is a warning at its line and no error; built for Windows, nothing is told.</summary>
    [Fact]
    public async Task A_call_only_Windows_has_is_a_warning_where_the_app_is_to_run_elsewhere_and_never_an_error()
    {
        string folder = Project(items: string.Empty);
        (int ended, string said) = await BuiltAsync(folder, isElsewhere: true);
        Assert.True(ended == 0 && said.Contains("Program.cs(3,1): warning PWF1001", StringComparison.Ordinal) && !said.Contains("Program.cs(4", StringComparison.Ordinal), said);
        (ended, said) = await BuiltAsync(folder, isElsewhere: false);
        Assert.True(ended == 0 && !said.Contains("PWF", StringComparison.Ordinal), said);
    }

    /// <summary>dotnet builds no project with a COMReference and says so naming none: what it names is told beside it.</summary>
    [Fact]
    public async Task A_project_that_references_a_component_is_told_which()
    {
        string folder = Project("<COMReference Include=\"WMPLib\"><Guid>{6bf52a50-394a-11d3-b153-00c04f79faa6}</Guid><VersionMajor>1</VersionMajor><VersionMinor>0</VersionMinor></COMReference>");
        (int ended, string said) = await BuiltAsync(folder, isElsewhere: true);
        Assert.True(ended != 0 && said.Split('\n').Any(line => line.Contains("PWF1004", StringComparison.Ordinal) && line.Contains("WMPLib", StringComparison.Ordinal)), said);
    }

    /// <summary>A package that calls what only Windows has stops no build: it is told once, at the project's line that brings it, and again only once something of it changed.</summary>
    [Fact]
    public async Task A_package_that_calls_what_only_Windows_has_is_told_at_the_line_that_brings_it()
    {
        string folder = Project("<PackageReference Include=\"Test.Locks\" Version=\"1.0.0\" />"), package = PathNames.Canonical(TestFolders.Create("forms-locks-")), feed = Path.Combine(package, "feed");
        File.WriteAllText(Path.Combine(package, "Locks.cs"), "using System.Runtime.InteropServices;\npublic static class Locks { [DllImport(\"user32.dll\")] static extern bool PassengerAnswersNoSuchFunction(bool on); public static void Lock() => PassengerAnswersNoSuchFunction(true); }");
        File.WriteAllText(Path.Combine(package, "Test.Locks.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net11.0</TargetFramework></PropertyGroup></Project>");
        ChildResult packed = await ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["pack", Path.Combine(package, "Test.Locks.csproj"), "-nologo", "-o", feed], package), limit: TimeSpan.FromMinutes(3).Scaled(), cancel: TestContext.Current.CancellationToken);
        Assert.True(packed.ExitCode == 0, packed.Output + packed.Error);
        string[] ways = [$"-p:RestoreSources={feed}", $"-p:RestorePackagesPath={Path.Combine(package, "packages")}"];
        (int ended, string said) = await BuiltAsync(folder, isElsewhere: true, ways);
        int line = Array.FindIndex(File.ReadAllLines(Path.Combine(folder, "App.csproj")), each => each.Contains("Test.Locks", StringComparison.Ordinal)) + 1;
        Assert.True(ended == 0 && said.Contains($"App.csproj({line},", StringComparison.Ordinal) && said.Contains("warning PWF1401", StringComparison.Ordinal) && said.Contains("PassengerAnswersNoSuchFunction", StringComparison.Ordinal), said);
        (ended, said) = await BuiltAsync(folder, isElsewhere: false, ways);
        Assert.True(ended == 0 && !said.Contains("PWF", StringComparison.Ordinal), said);
    }

    private static string Project(string items)
    {
        string folder = PathNames.Canonical(TestFolders.Create("forms-findings-"));
        File.WriteAllText(Path.Combine(folder, "Program.cs"), Code);
        File.WriteAllText(Path.Combine(folder, "nuget.config"), TestRun.Feedless);
        File.WriteAllText(Path.Combine(folder, "App.csproj"), $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <OutputType>Exe</OutputType>
                <TargetFramework>net11.0</TargetFramework>
                <UseAppHost>false</UseAppHost>
                <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
                <PassengerFormsHelpers>{Built("Passenger.WindowsForms")}</PassengerFormsHelpers>
                <PassengerFormsAnswers>{Built("Passenger.Win32")}</PassengerFormsAnswers>
                <PassengerFormsBuild>{Built("Passenger.WindowsForms.Build")}</PassengerFormsBuild>
              </PropertyGroup>
              <ItemGroup>
                <Analyzer Include="{Built("Passenger.WindowsForms.Analyzers")}" />
                {items}
              </ItemGroup>
              <Import Project="{Path.Combine(Debuggees.Root, "src", "Passenger.WindowsForms", "build", "Passenger.WindowsForms.targets")}" />
            </Project>
            """);
        return folder;
    }

    private static string Built(string project) => Path.Combine(Debuggees.Root, "artifacts", "bin", project, Path.GetFileName(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory)), project + ".dll");

    private static async Task<(int Ended, string Said)> BuiltAsync(string folder, bool isElsewhere, params string[] ways)
    {
        ChildResult ran = await ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["build", Path.Combine(folder, "App.csproj"), "-t:Rebuild", "-nologo", "-clp:NoSummary", "-p:RunAnalyzers=true", $"-p:PassengerFormsOffWindows={(isElsewhere ? "true" : "false")}", .. ways], folder), limit: TimeSpan.FromMinutes(3).Scaled(), cancel: TestContext.Current.CancellationToken);
        return (ran.ExitCode, ran.Output + ran.Error);
    }
}
