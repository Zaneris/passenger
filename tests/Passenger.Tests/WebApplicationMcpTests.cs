using System.Text.Json;
using ModelContextProtocol.Client;
using Passenger.App.Mcp;
using Passenger.App.Run;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>An agent's runs of an ASP.NET app on .NET Framework, which its web server serves until it is stopped.</summary>
public sealed class WebApplicationMcpTests : McpRig
{
    /// <summary>run and debug_start answer once the app is served, naming its address, rather than after the whole wait.</summary>
    [Fact]
    public async Task On_windows_an_agents_run_and_debugging_of_a_web_application_answer_with_its_address_once_it_is_served()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), ".NET Framework runs only on Windows");
        Assert.SkipWhen(IisExpress.Found(null) is null, "IIS Express is not installed");
        (int shop, int site) = (WebAddress.FreeLoopbackPort(), WebAddress.FreeLoopbackPort());
        string folder = WebApplicationTests.Solution(shop, site);
        await using McpClient client = await Start(["--mcp", Path.Combine(folder, "Web.sln")], languageServer: false);
        foreach (string start in (string[])[McpTools.RunStart, McpTools.DebugStart])
        {
            JsonElement served = await Call(client, start, new() { ["configuration"] = "Shop", ["waitSeconds"] = 60 });
            Assert.Contains($"http://localhost:{shop}/", served.GetProperty("status").GetString(), StringComparison.Ordinal);
            await Result(client, McpTools.RunStop);
        }
    }
}
