using Avalonia.Headless.XUnit;
using System.Diagnostics;
using Passenger.App;
using Passenger.App.Settings;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>A folder's tools as mise answers for it, through a stand-in for mise: refused (nowhere while the folder names
/// tools, a config above it not trusted, mise's own trust), the banner says so in those words; answered, the folder's dotnet
/// is mise's and a program Passenger starts there takes the environment, with nothing said.</summary>
public sealed class MiseTests : IAsyncDisposable
{
    private readonly string folder = PathNames.Canonical(TestFolders.Create("mise-"));

    public async ValueTask DisposeAsync()
    {
        Mise.Asker = null;
        Mise.Forget();
        Dotnet.ForgetSdks();
        await ProjectHosts.EndUnderAsync(folder);
        TestFolders.Delete(folder);
    }

    [AvaloniaFact]
    public async Task A_folders_tools_are_mises_as_mise_answers_for_it()
    {
        await Flow.StepApartAsync<MiseTests>("mise nowhere, though the folder names tools: the banner says so, naming the file", t =>
        {
            t.Nowhere();
            return Task.CompletedTask;
        });
        await Flow.StepApartAsync<MiseTests>("a config above the folder in one not trusted: said, naming it", t =>
        {
            t.Untrusted();
            return Task.CompletedTask;
        });
        await Flow.StepApartAsync<MiseTests>("mise's own trust refused: said with the fix", t =>
        {
            t.MiseTrust();
            return Task.CompletedTask;
        });
        await Flow.StepApartAsync<MiseTests>("answered: the folder's dotnet is mise's and a program started there takes its environment, nothing said", t => t.Answered());
    }

    private void Nowhere()
    {
        string config = Path.Combine(folder, "mise.toml");
        File.WriteAllText(config, "[tools]\ndotnet = \"11.0.100\"\n");
        Mise.Asker = _ => Task.FromResult(MiseAnswer.None(MiseProblem.NotFound, null));
        MainWindow window = Ui.OpenFolder(folder);
        try
        {
            Ui.WaitFor(() => window.DotnetSaid is not null, () => $"the banner to say mise is nowhere: {window.DotnetSaid}", TimeSpan.FromSeconds(30));
            Assert.True(window.DotnetSaid!.StartsWith($"mise is not found on the PATH Passenger reads, though {PathNames.Shown(config, folder)} names tools for this folder", StringComparison.Ordinal),
                $"The banner said: {window.DotnetSaid}");
            Assert.Contains(SettingsDialog.PlaceOfPage(SettingsDialog.MisePage), window.DotnetSaid);
        }
        finally
        {
            window.Close();
        }
    }

    private void Untrusted()
    {
        string above = Path.Combine(TestRun.Root, "above", "mise.toml");
        Mise.Asker = _ => Task.FromResult(MiseAnswer.None(MiseProblem.Untrusted, above));
        MainWindow window = Ui.OpenFolder(folder);
        try
        {
            Ui.WaitFor(() => window.DotnetSaid is not null, () => $"the banner to say a config above is not trusted: {window.DotnetSaid}", TimeSpan.FromSeconds(30));
            Assert.True(window.DotnetSaid!.StartsWith($"mise reads {PathNames.Shown(above, folder)}, which lies in a folder Passenger does not trust: trust {PathNames.Shown(Path.GetDirectoryName(above)!, folder)} in Settings' Trusted Folders, or move the file out of mise's chain", StringComparison.Ordinal),
                $"The banner said: {window.DotnetSaid}");
        }
        finally
        {
            window.Close();
        }
    }

    private void MiseTrust()
    {
        string config = Path.Combine(folder, "mise.toml");
        Mise.Asker = _ => Task.FromResult(MiseAnswer.None(MiseProblem.MiseTrust, config) with { Said = "mise ERROR Config files in /x/mise.toml are not trusted." });
        MainWindow window = Ui.OpenFolder(folder);
        try
        {
            Ui.WaitFor(() => window.DotnetSaid is not null, () => $"the banner to say mise's own trust was refused: {window.DotnetSaid}", TimeSpan.FromSeconds(30));
            Assert.True(window.DotnetSaid!.StartsWith($"mise does not trust {PathNames.Shown(config, folder)}, so it answers without the config's [env]: have mise trust it, with mise trust {config}", StringComparison.Ordinal),
                $"The banner said: {window.DotnetSaid}");
        }
        finally
        {
            window.Close();
        }
    }

    private async Task Answered()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "a link to dotnet needs Developer Mode on Windows");
        // A link to the machine's own dotnet in a folder of mise's PATH: mise's dotnet, found first, its installation the machine's.
        string bin = Directory.CreateDirectory(Path.Combine(folder, "installs", "dotnet")).FullName;
        File.CreateSymbolicLink(Path.Combine(bin, Dotnet.HostName), Path.Combine(Dotnet.Root(), Dotnet.HostName));
        string java = Path.Combine(folder, "java");
        string path = bin + Path.PathSeparator + (Environment.GetEnvironmentVariable("PATH") ?? string.Empty);
        MiseAnswer answered = MiseAnswer.Answered(new MiseVariables(new Dictionary<string, string> { [RuntimeVariables.Root] = Dotnet.Root(), ["JAVA_HOME"] = java, ["PATH"] = path },
            new Dictionary<string, string> { ["JAVA_HOME"] = Path.Combine(folder, "mise.toml") }, new HashSet<string> { RuntimeVariables.Root }), [Path.Combine(folder, "mise.toml")]);
        Mise.Asker = _ => Task.FromResult(answered);
        MainWindow window = Ui.OpenFolder(folder);
        try
        {
            Ui.WaitFor(() => Dotnet.Find(folder) is { Place: DotnetPlace.Mise }, () => $"the folder's dotnet to be mise's: {Dotnet.Find(folder)}; kept: {Mise.KeptFor(folder)}; session: {window.Session.Mise?.Answer}; used: {Mise.Used}", TimeSpan.FromSeconds(30));
            Assert.Equal(PathNames.Canonical(Dotnet.Root()), Dotnet.Find(folder)!.Root);
            ProcessStartInfo started = ChildProcesses.Command("env", [], Path.Combine(folder, "src", "project"));
            Assert.Equal(java, started.Environment["JAVA_HOME"]);
            Assert.StartsWith(bin, started.Environment["PATH"], StringComparison.Ordinal);
            Ui.Settle();
            Assert.True(window.DotnetSaid is null, $"With mise answering and nothing lacking, the banner said: {window.DotnetSaid}");
            // Off, what was kept is let go of and the folder takes today's dotnet.
            Mise.Used = false;
            Assert.NotEqual(DotnetPlace.Mise, Dotnet.Find(folder)?.Place);
            Assert.DoesNotContain(bin, ChildProcesses.Command("env", [], folder).Environment["PATH"] ?? string.Empty, StringComparison.Ordinal);
        }
        finally
        {
            Mise.Used = true;
            window.Close();
        }
    }
}
