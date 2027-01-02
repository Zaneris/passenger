using System.Diagnostics;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests;

/// <summary>src/CarriedFolders.targets, by which the App's build on any system fails on a carried folder codesign refuses
/// among a Mac app's code, run as a build runs it: a project of its own importing it, whose files are only named.</summary>
[Collection(Beside.Name)]
public sealed class CarriedFoldersTests
{
    [Fact]
    public async Task A_build_for_any_system_fails_on_a_carried_folder_with_a_dot_in_its_name_but_for_what_only_Windows_loads()
    {
        string folder = TestFolders.Create("carried-");
        try
        {
            string project = TestFolders.Write(folder, "App/App.proj", """
                <Project>
                  <Target Name="GetCopyToOutputDirectoryItems">
                    <ItemGroup>
                      <AllItemsFullPathWithTargetPath Include="server.dll" TargetPath="$(Carried)" />
                    </ItemGroup>
                  </Target>
                  <Import Project="$(CarriedFolders)" />
                </Project>
                """);
            string windowsAlone = Path.Combine("fsautocomplete", "runtimes", "win", "lib", "net8.0", "System.Management.dll");
            string server = Path.Combine("newserver", "runtimes", "win", "lib", "net8.0", "System.Management.dll");
            await Cases.EachAsync<(string Holds, string Carried, string System, bool Builds)>(
            [
                ("a server's file under folders with no dot is carried for a Mac", Path.Combine("roslyn", "BuildHost-netcore", "Microsoft.Build.Locator.dll"), "macos", true),
                ("what only Windows loads is carried for Windows", windowsAlone, "windows", true),
                ("it is refused in a Mac's build", windowsAlone, "macos", false),
                ("and in Linux's", windowsAlone, string.Empty, false),
                ("a new server's dotted folder is refused on Windows too, until it is named as what only Windows loads", server, "windows", false),
            ], async row =>
            {
                MSBuildQuestion question = new(["GetCopyToOutputDirectoryItems"])
                {
                    Given = new Dictionary<string, string>
                    {
                        ["CarriedFolders"] = Path.Combine(Debuggees.Root, "src", "CarriedFolders.targets"), ["Carried"] = row.Carried, ["CommandFor"] = row.System,
                    },
                };
                ProcessStartInfo start = MSBuildQuestions.Command(project, null, new Dictionary<string, string>(), question);
                ChildResult said = await ChildProcesses.RunAsync(start, limit: TimeSpan.FromMinutes(1).Scaled(), cancel: TestContext.Current.CancellationToken);
                string below = Path.GetDirectoryName(row.Carried)!.Replace('\\', '/');
                Assert.True(said.Succeeded == row.Builds && (row.Builds || said.Output.Contains($"{below}/", StringComparison.Ordinal)),
                    $"The build carrying {below} ended with exit {said.ExitCode}, so {(row.Builds ? "Passenger cannot be built with what it needs there"
                    : "a folder codesign takes for a bundle is first found, or not named, while a release is packaged on a Mac")}:\n{said.Output}{said.Error}");
            }, row => row.Holds);
        }
        finally
        {
            TestFolders.Delete(folder);
        }
    }
}
