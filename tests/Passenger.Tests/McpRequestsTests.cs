using System.Net.Http;
using System.Text.Json;
using ModelContextProtocol.Client;
using Passenger.App.Mcp;

namespace Passenger.Tests;

/// <summary>An agent reads a running web app's requests and the SQL each issued: its own Passenger (<c>--mcp</c>) runs
/// LiveRequestsTests' shop, and output with requests follows it and says what it served, or that nothing has come yet.</summary>
[Collection(Beside.Name)]
public sealed class McpRequestsTests : McpRig
{
    [Fact]
    public async Task An_agent_reads_the_running_apps_requests_with_their_routes_and_commands()
    {
        using HeldPort port = new();
        string shop = TestFolders.Create("mcprequests-");
        DeleteAtEnd(shop);
        await LiveRequestsTests.WriteShopAsync(shop, port.Port);
        await using McpClient client = await Start(["--mcp", shop]);
        await Call(client, McpTools.RunStart, new() { ["configuration"] = "Shop: http", ["waitSeconds"] = 5 });
        port.LetGo(HeldPort.GateIn(shop));
        try
        {
            // The first ask follows the app, so what it serves from then on is heard.
            string following = (await Call(client, McpTools.RunOutput, new() { ["requests"] = true })).GetString()!;
            Assert.True(following.StartsWith("Following Shop: http (process", StringComparison.Ordinal), $"output with requests did not follow the shop: {following}");
            Assert.True(following.Contains("\nNo request has come yet", StringComparison.Ordinal), $"output with requests, the shop asked nothing yet, gave no word of it: {following}");
            using HttpClient http = new();
            Assert.True(await Waiting.UntilAsync(async () =>
            {
                try
                {
                    return await http.GetStringAsync($"http://127.0.0.1:{port.Port}/orders", TestContext.Current.CancellationToken) == "Ada: 0, Grace: 0, Linus: 0";
                }
                catch (HttpRequestException)
                {
                    return false;
                }
            }, TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken), "The shop never answered its orders");
            string said = string.Empty;
            Assert.True(await Waiting.UntilAsync(async () =>
            {
                said = (await Call(client, McpTools.RunOutput, new() { ["requests"] = true })).GetString()!;
                return said.Split('\n').Any(l => l.StartsWith("GET /orders 200", StringComparison.Ordinal) && l.Contains("->", StringComparison.Ordinal)) && said.Split('\n').Length >= 6;
            }, TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken), $"The agent never read the orders' request and its commands: {said}");
            string request = said.Split('\n').First(l => l.StartsWith("GET /orders 200", StringComparison.Ordinal));
            Assert.Contains("-> GET /orders, lambda (Program.cs:", request, StringComparison.Ordinal);
            Assert.EndsWith(" N+1", request, StringComparison.Ordinal);
            Assert.Equal(3, said.Split('\n').Count(l => l.Contains("run 3 times in this request", StringComparison.Ordinal)));
            Assert.Contains("FROM \"Orders\"", said, StringComparison.Ordinal);

            // A sign-up's command parameters (@p0, @p1…) fill or meet the Password column, so their values read as dots.
            Assert.Equal("signed up", await http.GetStringAsync($"http://127.0.0.1:{port.Port}/sign-up/ada", TestContext.Current.CancellationToken));
            string[] signUp = [];
            Assert.True(await Waiting.UntilAsync(async () =>
            {
                said = (await Call(client, McpTools.RunOutput, new() { ["requests"] = true })).GetString()!;
                string[] lines = said.Split('\n');
                int at = Array.FindIndex(lines, l => l.StartsWith("GET /sign-up/ada 200", StringComparison.Ordinal));
                signUp = at < 0 ? [] : [.. lines.Skip(at + 1).TakeWhile(l => l.StartsWith("  ", StringComparison.Ordinal))];
                return signUp.Length == 3 && signUp.All(l => l.Contains("='", StringComparison.Ordinal));
            }, TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken), $"The agent never read the sign-up's three commands with their parameters: {said}");
            Assert.All(signUp, l => Assert.Contains($"='{Passenger.App.Containers.ContainerSecrets.Masked}'", l, StringComparison.Ordinal));
            Assert.True(!said.Contains("ada-first", StringComparison.Ordinal) && !said.Contains("ada-second", StringComparison.Ordinal),
                $"The agent read a value of the Password column in the clear: {string.Join('\n', signUp)}");
        }
        finally
        {
            await Call(client, McpTools.RunStop);
        }
    }

    /// <summary>Under Hot Reload the process Run started is dotnet watch's, which serves nothing: the app it started is followed,
    /// and followed again as another process once an edit dotnet watch can't apply has it started again.</summary>
    [Fact]
    public async Task An_app_run_with_Hot_Reload_is_followed_and_followed_on_once_dotnet_watch_starts_it_again()
    {
        using HeldPort port = new();
        string folder = TestFolders.Create("mcprequests-watched-");
        DeleteAtEnd(folder);
        TestFolders.Write(folder, "Items.csproj", TestProjects.Web("<ImplicitUsings>enable</ImplicitUsings>"));
        TestFolders.Write(folder, "Properties/launchSettings.json", $$"""
            { "profiles": { "http": { "commandName": "Project", "applicationUrl": "http://127.0.0.1:{{port.Port}}", "environmentVariables": { {{HeldPort.GateMember(HeldPort.GateIn(folder))}} } } } }
            """);
        TestFolders.Write(folder, "Program.cs", HeldPort.Gated("WebApplication app = WebApplication.Create(args);\napp.MapGet(\"/items/{id:int}\", (int id) => id);\napp.Run();\n") + "\nclass Item;\n");
        await Restore.RunAsync(folder);
        await using McpClient client = await Start(["--mcp", folder], languageServer: false);
        await Call(client, McpTools.RunStart, new() { ["configuration"] = "Items: http", ["waitSeconds"] = 0, ["hotReload"] = true });
        port.LetGo(HeldPort.GateIn(folder));
        try
        {
            string first = await ServedAsync(1, null);
            Assert.True(await Waiting.UntilAsync(async () => (await Call(client, McpTools.RunOutput, new() { ["lines"] = 100000 })).GetString()!.Contains("Waiting for changes", StringComparison.Ordinal),
                TimeSpan.FromMinutes(2), TestContext.Current.CancellationToken), "dotnet watch never watched the app");
            // Another base class is an edit no running program takes.
            await Call(client, McpTools.CodeEdit, new() { ["path"] = "Program.cs", ["oldText"] = "class Item;", ["newText"] = "class Item : Exception;" });
            await ServedAsync(2, first);
        }
        finally
        {
            await Call(client, McpTools.RunStop);
        }

        // The line that says which process is followed, another than the one before, once a request of an item sent to it is listed.
        async Task<string> ServedAsync(int item, string? before)
        {
            using HttpClient http = new();
            string said = string.Empty;
            Assert.True(await Waiting.UntilAsync(async () =>
            {
                said = (await Call(client, McpTools.RunOutput, new() { ["requests"] = true })).GetString()!;
                if (!said.StartsWith("Following Items: http (process", StringComparison.Ordinal) || said.Split('\n')[0] == before)
                {
                    return false;
                }
                try
                {
                    await http.GetStringAsync($"http://127.0.0.1:{port.Port}/items/{item}", TestContext.Current.CancellationToken);
                }
                catch (HttpRequestException)
                {
                    return false;
                }
                return said.Contains($"GET /items/{item} 200", StringComparison.Ordinal);
            }, TimeSpan.FromMinutes(2), TestContext.Current.CancellationToken),
                $"The app dotnet watch runs was not followed{(before is null ? string.Empty : $" once started again, after \"{before}\"")}: {said}\n{(await Call(client, McpTools.RunOutput)).GetString()}");
            return said.Split('\n')[0];
        }
    }
}
