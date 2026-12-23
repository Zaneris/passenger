using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Passenger.App.Mcp;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>An agent's code tools on an F# file answer from FsAutoComplete, as a web language's do from its server: the type
/// error a file holds, at its line, and the declaration in the library a call names; a file of a project the server could
/// not load is refused saying so, never answered as clean. No C# language server starts.</summary>
public sealed class McpFSharpTests : McpRig
{
    [Fact]
    public async Task An_agents_diagnostics_and_definition_answer_for_an_FSharp_file_and_say_why_where_its_project_did_not_load()
    {
        string folder = PathNames.Canonical(TestFolders.Create("mcp-fsharp-"));
        await Restore.RunAsync(FSharpShop.Write(folder));
        TestFolders.Write(folder, "App/Program.fs", FSharpShop.Program + "let broken: int = \"text\"\n");
        // A project whose file does not read, in the solution beside the two that load.
        TestFolders.Write(folder, "Broken/Broken.fsproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <ItemGroup>\n    <Compile Include=\"Tool.fs\" />\n  </ItemGroup>\n");
        TestFolders.Write(folder, "Broken/Tool.fs", "module Tool\n\nlet twice x = x * 2\n");
        TestFolders.Write(folder, "Shop.slnx", "<Solution>\n  <Project Path=\"App/App.fsproj\" />\n  <Project Path=\"Lib/Lib.fsproj\" />\n  <Project Path=\"Broken/Broken.fsproj\" />\n</Solution>\n");
        await using McpClient client = await Start(["--mcp", folder], languageServer: false);
        JsonElement error = default;
        await Until(async () => (error = (await Call(client, McpTools.Diagnostics, new() { ["path"] = Path.Combine("App", "Program.fs") })).EnumerateArray()
            .FirstOrDefault(found => found.GetProperty("severity").GetString() == "error")).ValueKind == JsonValueKind.Object, "the type error in Program.fs");
        Assert.Equal(6, error.GetProperty("line").GetInt32());
        Assert.Contains("'string'", error.GetProperty("message").GetString(), StringComparison.Ordinal);

        JsonElement declared = await Call(client, McpTools.Definition, new() { ["path"] = Path.Combine("App", "Program.fs"), ["line"] = 4, ["column"] = 20 });
        JsonElement place = Assert.Single(declared.EnumerateArray());
        Assert.Equal((Path.Combine("Lib", "Pricing.fs"), 6, 9), (place.GetProperty("path").GetString(), place.GetProperty("line").GetInt32(), place.GetProperty("column").GetInt32()));

        // An edit is answered as it stands, by the server's own word that it is done with it, not once a wait for it is given up.
        await Call(client, McpTools.Edit, new() { ["path"] = Path.Combine("App", "Program.fs"), ["oldText"] = "let broken: int = \"text\"", ["newText"] = "let mended = 1\nlet worse: bool = \"text\"" });
        JsonElement[] edited = [.. (await Call(client, McpTools.Diagnostics, new() { ["path"] = Path.Combine("App", "Program.fs") })).EnumerateArray()];
        Assert.Equal([7], edited.Where(found => found.GetProperty("severity").GetString() == "error").Select(found => found.GetProperty("line").GetInt32()));
        Assert.DoesNotContain(edited, found => found.GetProperty("line").GetInt32() == 1);

        CallToolResult unloaded = await Result(client, McpTools.Diagnostics, new() { ["path"] = Path.Combine("Broken", "Tool.fs") });
        Assert.True(unloaded.IsError == true && Text(unloaded).Contains("The F# language server could not load Broken", StringComparison.Ordinal)
            && Text(unloaded).Contains("so it checks none of its files, Tool.fs among them", StringComparison.Ordinal),
            $"diagnostics of a file of a project FsAutoComplete could not load answered: {Text(unloaded)}");
    }
}
