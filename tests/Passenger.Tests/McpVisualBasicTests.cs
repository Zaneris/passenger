using System.Text.Json;
using ModelContextProtocol.Client;
using Passenger.App.Mcp;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>An agent's code tools on a Visual Basic file answer from the C# language server, which carries Roslyn's Visual
/// Basic: the type error a file holds, at its line, and the declaration in the library a call names.</summary>
public sealed class McpVisualBasicTests : McpRig
{
    [Fact]
    public async Task An_agents_diagnostics_and_definition_answer_for_a_Visual_Basic_file()
    {
        string folder = PathNames.Canonical(TestFolders.Create("mcp-vb-"));
        await Restore.RunAsync(VisualBasicShop.Write(folder));
        TestFolders.Write(folder, "App/Program.vb", VisualBasicShop.Program.Replace("    End Sub", "        Dim broken As Date = 42\n    End Sub", StringComparison.Ordinal));
        await using McpClient client = await Start(["--mcp", folder]);
        JsonElement error = default;
        await Until(async () => (error = (await Call(client, McpTools.Diagnostics, new() { ["path"] = Path.Combine("App", "Program.vb") })).EnumerateArray()
            .FirstOrDefault(found => found.GetProperty("severity").GetString() == "error")).ValueKind == JsonValueKind.Object, "the type error in Program.vb");
        Assert.Equal(8, error.GetProperty("line").GetInt32());
        Assert.Contains("'Date'", error.GetProperty("message").GetString(), StringComparison.Ordinal);

        JsonElement declared = await Call(client, McpTools.Definition, new() { ["path"] = Path.Combine("App", "Program.vb"), ["line"] = 6, ["column"] = 40 });
        JsonElement place = Assert.Single(declared.EnumerateArray());
        Assert.Equal((Path.Combine("Shop", "Pricing.vb"), 2, 28), (place.GetProperty("path").GetString(), place.GetProperty("line").GetInt32(), place.GetProperty("column").GetInt32()));
    }
}
