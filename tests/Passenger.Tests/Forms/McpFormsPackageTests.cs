using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Passenger.App.Mcp;
using Passenger.Core;

namespace Passenger.Tests.Forms;

/// <summary>An agent's own Passenger with a Windows Forms app off Windows (#3536): told of the package it lacks, it puts it in by its tools,
/// then runs, uses, edits and debugs the app where nobody sees it.</summary>
[Collection(ProcessAlone.Name)]
public sealed class McpFormsPackageTests : McpRig
{
    [Fact]
    public async Task An_agent_gives_a_windows_forms_app_its_package_and_runs_edits_and_debugs_it_unseen()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "on Windows an app needs no package, and its windows would open on the desktop");
        string folder = PathNames.Canonical(TestFolders.Create("forms-agent-")), app = Path.Combine(folder, "App");
        string version = await FormsPackage.PackAsync(folder);
        Directory.CreateDirectory(app);
        // Built for Windows by its own word, which stays there, as many apps' projects say.
        string project = Path.Combine(app, "App.csproj");
        await File.WriteAllTextAsync(project, FormsPackage.Project(version, FormsPackage.Framework, "<RuntimeIdentifier>win-x64</RuntimeIdentifier>", "<ProjectReference Include=\"../Controls/Controls.csproj\" />")
            .Replace($"    <PackageReference Include=\"{FormsPackage.Id}\" Version=\"{version}\" Condition=\"'$(Without)' != 'true'\" />\n", string.Empty, StringComparison.Ordinal), TestContext.Current.CancellationToken);
        // A library of controls beside it, which says nothing of other systems either.
        string library = Path.Combine(folder, "Controls", "Controls.csproj");
        Directory.CreateDirectory(Path.GetDirectoryName(library)!);
        await File.WriteAllTextAsync(library, $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>{FormsPackage.Framework}</TargetFramework>
                <UseWindowsForms>true</UseWindowsForms>
                <ImplicitUsings>enable</ImplicitUsings>
              </PropertyGroup>
            </Project>
            """, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(folder, "Controls", "Badge.cs"), "namespace Controls;\n\npublic class Badge : Label\n{\n    public Badge() => Text = \"from the library\";\n}\n", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(app, "Program.cs"), """
            namespace App;

            internal static class Program
            {
                [STAThread]
                private static void Main() => Application.Run(new Counter());
            }

            public sealed class Counter : Form
            {
                private readonly Button press = new() { Text = "Press", Name = "press" };

                public Counter()
                {
                    press.Click += (_, _) => Text = Said();
                    Controls.Add(press);
                    Controls.Add(new global::Controls.Badge());
                }

                private static string Said() => "Pressed";
            }
            """, TestContext.Current.CancellationToken);
        await using McpClient client = await Start(["--mcp", folder]);

        CallToolResult refused = await Result(client, McpTools.RunStart, new() { ["hotReload"] = true });
        Assert.True(refused.IsError == true && Text(refused).Contains(FormsPackage.Id, StringComparison.Ordinal), $"Run of an app without the package names no package: {Text(refused)}");
        await Call(client, McpTools.NugetInstall, new() { ["id"] = FormsPackage.Id, ["version"] = version, ["project"] = "App" });
        Assert.Contains("<EnableWindowsTargeting>true</EnableWindowsTargeting>", await File.ReadAllTextAsync(library, TestContext.Current.CancellationToken), StringComparison.Ordinal);
        string given = await File.ReadAllTextAsync(project, TestContext.Current.CancellationToken);
        JsonElement ran = await Call(client, McpTools.RunStart, new() { ["hotReload"] = true, ["waitSeconds"] = 3600 });
        Assert.True(ran.GetProperty("stillRunning").GetBoolean(), $"The app did not come up where nobody sees it: {ran}");
        string shown = await Pressed(client);
        Assert.Contains("\"Pressed\"", shown, StringComparison.Ordinal);
        Assert.Contains("\"from the library\"", shown, StringComparison.Ordinal);

        // Two calls the package answers in place of .NET's: an edited method's go there too.
        await Call(client, McpTools.CodeEdit, new() { ["path"] = "App/Program.cs", ["oldText"] = "=> \"Pressed\";", ["newText"] = "=> $\"Now {Environment.NewLine.Length} {System.IO.Path.GetFileName(@\"C:\\Data\\list.txt\")}\";" });
        JsonElement reloaded = await Call(client, McpTools.RunHotReload);
        Assert.True(reloaded.GetProperty("result").GetString() == "applied", $"The edit was not applied to the app: {reloaded}");
        Assert.Contains("\"Now 2 list.txt\"", await Pressed(client), StringComparison.Ordinal);
        await Call(client, McpTools.RunStop);

        await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "App/Program.cs", ["line"] = 20 });
        await Call(client, McpTools.DebugStart, new() { ["waitSeconds"] = 3600 });
        await Result(client, McpTools.UiUse, new() { ["action"] = "click", ["control"] = "#press" });
        // The click may be answered before the program has come to the line.
        string state = string.Empty;
        await Waiting.UntilAsync(async () => (state = Text(await Call(client, McpTools.DebugState))).Contains("Said", StringComparison.Ordinal), TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken);
        Assert.True(state.Contains("Said", StringComparison.Ordinal), $"The click did not stop the program in the method it calls: {state}");
        await Call(client, McpTools.RunStop);
        Assert.Equal(given, await File.ReadAllTextAsync(project, TestContext.Current.CancellationToken));
    }

    /// <summary>What the app's window shows once its button was pressed.</summary>
    private async Task<string> Pressed(McpClient client)
    {
        await Call(client, McpTools.UiUse, new() { ["action"] = "click", ["control"] = "#press" });
        return Text(await Call(client, McpTools.UiTree));
    }
}
