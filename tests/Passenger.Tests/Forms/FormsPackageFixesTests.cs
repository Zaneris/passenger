using System.Text.Json;
using System.Xml.Linq;
using ModelContextProtocol.Client;
using Passenger.App.Mcp;
using Passenger.Core;
using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests.Forms;

/// <summary>What the package's analyzers tell in an app that has it from a package source alone, and the change they offer there, as an editor has both: Passenger's server
/// loads them as any package's.</summary>
[Collection(Beside.Name)]
public sealed class FormsPackageFixesTests : McpRig
{
    [Fact]
    public async Task A_call_only_Windows_has_is_told_and_changed_in_an_app_that_has_the_package()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "for Windows such a call is only a suggestion, and none is needed");
        string folder = PathNames.Canonical(TestFolders.Create("forms-fixes-")), program = Path.Combine(folder, "Program.cs");
        DeleteAtEnd(folder);
        string version = await FormsPackage.PackAsync(folder);
        File.WriteAllText(Path.Combine(folder, "App.csproj"), FormsPackage.Project(version, FormsPackage.Framework, string.Empty, string.Empty));
        File.WriteAllText(program, """
            using System.Runtime.InteropServices;

            internal static class Program
            {
                [DllImport("kernel32.dll")]
                private static extern nint CreateRemoteThread(nint program);

                private static void Main()
                {
                    CreateRemoteThread(0);
                    Application.Run(new Form());
                }
            }

            """);
        await Restore.RunAsync(Path.Combine(folder, "App.csproj"));
        await using McpClient client = await Start(["--mcp", folder]);
        JsonElement[] told = [.. (await Call(client, McpTools.Diagnostics, new() { ["path"] = "Program.cs" })).EnumerateArray()];
        Assert.Contains(told, each => each.GetProperty("code").GetString() == "PWF1001" && each.GetProperty("line").GetInt32() == 10);

        Dictionary<string, object?> place = new() { ["path"] = "Program.cs", ["line"] = 10, ["column"] = 9 };
        string title = XDocument.Load(Path.Combine(Debuggees.Root, "src", "Passenger.WindowsForms.Fixes", "Titles.resx")).Root!.Elements("data")
            .Single(each => each.Attribute("name")?.Value == "Statement").Element("value")!.Value;
        string[] offered = [.. (await Call(client, McpTools.CodeActions, place)).EnumerateArray().Select(each => each.GetString()!)];
        Assert.Contains(offered, each => each.StartsWith(title, StringComparison.Ordinal));
        await Call(client, McpTools.ApplyCodeAction, new(place) { ["title"] = title });
        Assert.Contains("if (OperatingSystem.IsWindows())", File.ReadAllText(program), StringComparison.Ordinal);
    }
}
