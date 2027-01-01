using System.Text.Json;
using ModelContextProtocol.Client;
using Passenger.App.Mcp;
using Passenger.App.Run;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>An agent's publish with native AOT on Windows is asked nothing: it goes on as the project stands, and its answer names the
/// package that would link the app.</summary>
public sealed class McpAotLinkerTests(AotLinkerOfferTests.Hello hello) : McpRig, IClassFixture<AotLinkerOfferTests.Hello>
{
    [Fact]
    public async Task An_agents_publish_with_native_aot_goes_on_unasked_and_is_told_of_the_package()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The package links on Windows, and a publish elsewhere tells of nothing");
        string folder = PathNames.Canonical(hello.Folder), project = Path.Combine(folder, "Hello.csproj"), written = File.ReadAllText(project);
        await using McpClient client = await Start(["--mcp", folder], languageServer: false);
        JsonElement published = await Call(client, McpTools.ProjectBuild, new() { ["publish"] = "Hello", ["profile"] = AotLinkerOfferTests.Profile });
        Assert.Contains(LaunchWords.AotLinkerTold(AotLinkerPackage.Id).English, published.GetProperty("more").GetString(), StringComparison.Ordinal);
        Assert.Equal(written, File.ReadAllText(project));
    }
}
