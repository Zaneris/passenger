using System.Text.Json;
using ModelContextProtocol.Client;
using Passenger.App.Mcp;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>An agent's code tools on an F# file answer from FsAutoComplete, as a web language's do from its server: the type
/// error a file holds, at its line, and the declaration in the library a call names. No C# language server starts.</summary>
public sealed class McpFSharpTests : McpRig
{
    [Fact]
    public async Task An_agents_diagnostics_and_definition_answer_for_an_FSharp_file()
    {
        string folder = PathNames.Canonical(TestFolders.Create("mcp-fsharp-"));
        await Restore.RunAsync(FSharpShop.Write(folder));
        TestFolders.Write(folder, "App/Program.fs", FSharpShop.Program + "let broken: int = \"text\"\n");
        await using McpClient client = await Start(["--mcp", folder], languageServer: false);
        JsonElement error = default;
        await Until(async () => (error = (await Call(client, McpTools.Diagnostics, new() { ["path"] = Path.Combine("App", "Program.fs") })).EnumerateArray()
            .FirstOrDefault(found => found.GetProperty("severity").GetString() == "error")).ValueKind == JsonValueKind.Object, "the type error in Program.fs");
        Assert.Equal(6, error.GetProperty("line").GetInt32());
        Assert.Contains("'string'", error.GetProperty("message").GetString(), StringComparison.Ordinal);

        JsonElement declared = await Call(client, McpTools.Definition, new() { ["path"] = Path.Combine("App", "Program.fs"), ["line"] = 4, ["column"] = 20 });
        JsonElement place = Assert.Single(declared.EnumerateArray());
        Assert.Equal((Path.Combine("Lib", "Pricing.fs"), 6, 9), (place.GetProperty("path").GetString(), place.GetProperty("line").GetInt32(), place.GetProperty("column").GetInt32()));
    }
}
