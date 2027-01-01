using System.Text.Json;
using ModelContextProtocol.Client;
using Passenger.App.Mcp;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>An agent's code tools on a Visual Basic file answer from the C# language server, which carries Roslyn's Visual
/// Basic: the type error a file holds, at its line, and the declaration in the library a call names; and Hot Reload applies
/// an edit to a Visual Basic method of the program it debugs.</summary>
[Collection(Alone.Name)]
public sealed class McpVisualBasicTests : McpRig
{
    [Fact]
    public async Task An_agents_code_tools_and_Hot_Reload_answer_for_Visual_Basic()
    {
        await Flow.StepApartAsync("an agents diagnostics and definition answer for a Visual Basic file", () => new McpVisualBasicTests(),
            t => t.An_agents_diagnostics_and_definition_answer_for_a_Visual_Basic_file());
        await Flow.StepApartAsync("an agents Hot Reload applies an edit to a Visual Basic method", () => new McpVisualBasicTests(),
            t => t.An_agents_Hot_Reload_applies_an_edit_to_a_Visual_Basic_method());
    }

    private async Task An_agents_diagnostics_and_definition_answer_for_a_Visual_Basic_file()
    {
        string folder = PathNames.Canonical(TestFolders.Create("mcp-vb-"));
        await Restore.RunAsync(VisualBasicShop.Write(folder));
        TestFolders.Write(folder, "App/Program.vb", VisualBasicShop.Program.Replace("    End Sub", "        Dim broken As Date = 42\n    End Sub", StringComparison.Ordinal));
        await using McpClient client = await Start(["--mcp", folder]);
        JsonElement error = default;
        await Until(async () => (error = (await Call(client, McpTools.CodeProblems, new() { ["path"] = Path.Combine("App", "Program.vb") })).EnumerateArray()
            .FirstOrDefault(found => found.GetProperty("severity").GetString() == "error")).ValueKind == JsonValueKind.Object, "the type error in Program.vb");
        Assert.Equal(8, error.GetProperty("line").GetInt32());
        Assert.Contains("'Date'", error.GetProperty("message").GetString(), StringComparison.Ordinal);

        JsonElement declared = await Call(client, McpTools.CodeDefinition, new() { ["path"] = Path.Combine("App", "Program.vb"), ["line"] = 6, ["column"] = 40 });
        JsonElement place = Assert.Single(declared.EnumerateArray());
        Assert.Equal((Path.Combine("Shop", "Pricing.vb"), 2, 28), (place.GetProperty("path").GetString(), place.GetProperty("line").GetInt32(), place.GetProperty("column").GetInt32()));
    }

    /// <summary>Paused before the program calls the library's function, an edit to the function's body is applied, and the
    /// call the program makes then runs the code as edited.</summary>
    private async Task An_agents_Hot_Reload_applies_an_edit_to_a_Visual_Basic_method()
    {
        string folder = PathNames.Canonical(TestFolders.Create("mcp-vb-reload-"));
        await Restore.RunAsync(VisualBasicShop.Write(folder));
        TestFolders.Write(folder, "App/Program.vb", """
            Imports Shop

            Module Program
                Sub Main(args As String())
                    Dim total As Decimal = 0
                    For turn = 1 To 2
                        total += Pricing.Total({1D, 2D})
                    Next
                    Console.WriteLine(total)
                End Sub
            End Module

            """);
        string program = Path.Combine("App", "Program.vb");
        await using McpClient client = await Start(["--mcp", folder]);
        await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = program, ["line"] = 7 });
        JsonElement stopped = await Call(client, McpTools.DebugStart);
        Assert.True(stopped.GetProperty("location").GetString()!.StartsWith($"{program}:7:", StringComparison.Ordinal) && Local(stopped, "total") == "0",
            $"The program did not stop before its first call: {stopped}");

        await Call(client, McpTools.CodeEdit, new() { ["path"] = Path.Combine("Shop", "Pricing.vb"), ["oldText"] = "Return sum", ["newText"] = "Return sum + 10" });
        JsonElement applied = await Call(client, McpTools.RunHotReload);
        Assert.True(applied.GetProperty("result").GetString() == "applied" && applied.GetProperty("methods").GetInt32() == 1
            && applied.GetProperty("files").EnumerateArray().Select(f => f.GetString()).SequenceEqual([Path.Combine("Shop", "Pricing.vb")]) && !applied.GetProperty("restartNeeded").GetBoolean(),
            $"The edit to Total's body was not applied: {applied}");
        Assert.Equal("13", Local(await Call(client, McpTools.DebugStep, new() { ["kind"] = "continue" }), "total"));
        await Call(client, McpTools.RunStop);
    }
}
