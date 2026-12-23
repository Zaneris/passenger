using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests;

/// <summary>src/Cargo.targets' FindCargo, which a build with no cargo in a cargo home asks for the first on the PATH, run
/// as a build runs it: it looks only in the PATH's full paths, in the PATH's order, so an entry that is none (a variable
/// Windows left as written, a folder by its name alone, with its drive alone or without its drive, an entry in quotes)
/// neither ends the build nor has a cargo taken from the project's own folder, and a build with no cargo goes on without
/// one. And what the repository's MSBuild files call, Visual Studio's MSBuild has as well as dotnet's.</summary>
[Collection(Beside.Name)]
public sealed partial class CargoTargetsTests
{
    [Fact]
    public async Task With_no_cargo_home_a_build_takes_the_first_cargo_in_the_PATHs_full_paths_and_goes_on_where_none_holds_one()
    {
        string cargo = OperatingSystem.IsWindows() ? "cargo.exe" : "cargo";
        string folder = TestFolders.Create("cargo-");
        try
        {
            string project = TestFolders.Write(folder, "Crates/Crates.proj", "<Project>\n  <Import Project=\"$(CargoTargets)\" />\n</Project>\n");
            // Where an entry that is no full path would lead from the project's folder, which MSBuild works in.
            TestFolders.Write(folder, $"Crates/bin/{cargo}", string.Empty);
            string home = Directory.CreateDirectory(Path.Combine(folder, "home")).FullName;
            string plain = Directory.CreateDirectory(Path.Combine(folder, "plain")).FullName;
            string first = Path.GetDirectoryName(TestFolders.Write(folder, $"first/{cargo}", string.Empty))!;
            string second = Path.GetDirectoryName(TestFolders.Write(folder, $"second/{cargo}", string.Empty))!;
            // Where the file system tells letter case apart, a later folder named as an earlier one but for its case, with a cargo.
            string twin = Path.Combine(folder, "PLAIN");
            string[] later = Directory.Exists(twin) ? [second] : [Path.GetDirectoryName(TestFolders.Write(folder, $"PLAIN/{cargo}", string.Empty))!, second];
            string root = Path.GetPathRoot(folder)!;
            // On Windows a folder named from its drive alone (C:bin) too, which is the project's bin while MSBuild works there, and one without its drive.
            string[] none = ["bin", "%NVM_HOME%", $"\"{second}\"", .. OperatingSystem.IsWindows() ? [$"{root[..2]}bin", second[2..]] : Array.Empty<string>()];
            await Cases.EachAsync<(string Holds, string[] Entries, string? Found)>(
            [
                ("the first cargo in a full path is taken, past entries that are none", [root, plain, .. none, first, .. later], Path.Combine(first, cargo)),
                ("with cargo in no full path the build has none and goes on", [root, plain, .. none], null),
            ], async row =>
            {
                MSBuildQuestion question = new(["FindCargo"])
                {
                    Properties = ["Cargo"],
                    Given = new Dictionary<string, string>
                    {
                        ["CargoTargets"] = Path.Combine(Debuggees.Root, "src", "Cargo.targets"), ["HOME"] = home, ["USERPROFILE"] = home,
                    },
                };
                ProcessStartInfo start = MSBuildQuestions.Command(project, null, new Dictionary<string, string>(), question);
                start.Environment["PATH"] = string.Join(Path.PathSeparator, row.Entries);
                start.Environment.Remove("CARGO_HOME");
                ChildResult said = await ChildProcesses.RunAsync(start, limit: TimeSpan.FromMinutes(1).Scaled(), cancel: TestContext.Current.CancellationToken);
                Assert.True(said.Succeeded, $"FindCargo ended the build (exit {said.ExitCode}) on a PATH holding entries that are no full path, so a machine without Rust "
                    + $"whose PATH has one (nvm for Windows leaves %NVM_HOME% as written) cannot build Passenger at all:\n{said.Output}{said.Error}");
                string? found = new MSBuildAnswer(said, question.Alone).Property("Cargo");
                Assert.True(row.Found is null ? found is null : found is not null && PathNames.Same(found, row.Found),
                    $"FindCargo took {found ?? "no cargo"} where {row.Found ?? "none"} is the first in the PATH's full paths, so the build "
                    + $"{(row.Found is null ? "runs a program from beside its project, or one no folder of the PATH names" : "carries no recorder though the machine has cargo, or builds with another's")}:\n{said.Output}{said.Error}");
            }, row => row.Holds);
        }
        finally
        {
            TestFolders.Delete(folder);
        }
    }

    /// <summary>Visual Studio's MSBuild runs on the .NET Framework, so a function of .NET's alone in a project, props or
    /// targets file ends its build and its reading of the project (#3472): each static one the repository's files call is
    /// one .NET Standard 2.0 declares, all of which the .NET Framework has, as the reference in dotnet's SDK says.</summary>
    [Fact]
    public async Task Every_static_function_an_MSBuild_file_calls_is_one_the_NET_Framework_has()
    {
        string dotnet = Dotnet.Root();
        string sdk = DotnetInstallation.Read(dotnet).NewestSdk ?? throw new InvalidOperationException($"The tests' .NET in {dotnet} has no SDK");
        CSharpCompilation standard = CSharpCompilation.Create("standard", references: [MetadataReference.CreateFromFile(Path.Combine(dotnet, "sdk", sdk, "ref", "netstandard.dll"))]);
        string[] files = (await TestGit.RunAsync(Debuggees.Root, "ls-files", "-z", "--", "*.props", "*.targets", "*.csproj", "*.proj")).Split('\0', StringSplitOptions.RemoveEmptyEntries);
        List<(string Place, string Type, string Member)> called = [.. files.SelectMany(file => File.ReadLines(Path.Combine(Debuggees.Root, file))
            .SelectMany((line, at) => StaticFunction().Matches(line).Select(m => ($"{file}:{at + 1}", m.Groups[1].Value, m.Groups[2].Value))))];
        Assert.True(called.Any(c => Has(c.Type, c.Member)), "No MSBuild file of the repository's calls a static function of .NET's, so this rule reads none of them");
        string[] missing = [.. called.Where(c => c.Type != "MSBuild" && !Has(c.Type, c.Member)).Select(c => $"{c.Place}: [{c.Type}]::{c.Member}")];
        Assert.True(missing.Length == 0, "Visual Studio cannot build Passenger, nor read the projects these lines are in: its MSBuild runs on the .NET Framework, which has none of "
            + $"these functions. Say it by one .NET Standard 2.0 has:\n{string.Join('\n', missing)}");

        bool Has(string type, string member) => standard.GetTypeByMetadataName(type)?.GetMembers(member).IsEmpty == false;
    }

    [GeneratedRegex(@"\[([A-Za-z][\w.]*)\]::(\w+)")]
    private static partial Regex StaticFunction();
}
