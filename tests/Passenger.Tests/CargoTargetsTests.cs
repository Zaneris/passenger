using System.Diagnostics;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests;

/// <summary>src/Cargo.targets' FindCargo, which a build with no cargo in a cargo home asks for the first on the PATH, run
/// as a build runs it: it looks only in the PATH's full paths, in the PATH's order, so an entry that is none (a variable
/// Windows left as written, a folder by its name alone or with its drive alone, an entry in quotes) neither ends the
/// build nor has a cargo taken from the project's own folder, and a build with no cargo goes on without one.</summary>
[Collection(Beside.Name)]
public sealed class CargoTargetsTests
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
            // On Windows a folder named from its drive alone (C:bin) too, which is the project's bin while MSBuild works there.
            string[] none = ["bin", "%NVM_HOME%", $"\"{second}\"", .. OperatingSystem.IsWindows() ? [$"{Path.GetPathRoot(folder)![..2]}bin"] : Array.Empty<string>()];
            await Cases.EachAsync<(string Holds, string[] Entries, string? Found)>(
            [
                ("the first cargo in a full path is taken, past entries that are none", [plain, .. none, first, .. later], Path.Combine(first, cargo)),
                ("with cargo in no full path the build has none and goes on", [plain, .. none], null),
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
}
