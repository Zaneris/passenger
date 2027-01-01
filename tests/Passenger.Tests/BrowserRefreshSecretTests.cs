using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using Avalonia.Headless.XUnit;
using Passenger.App.Debugging;
using Passenger.App.Run;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>Before .NET 11 a page connects to Passenger itself, at a port any program of the machine reaches: an update's code
/// goes only to one that proved itself by the secret it encrypted with the key the app served it.</summary>
public sealed class BrowserRefreshSecretTests
{
    [AvaloniaFact]
    public void An_updates_code_goes_only_to_a_page_that_gave_its_secret_and_any_page_is_refreshed()
    {
        string folder = TestFolders.Create("browser-secret-");
        // An SDK whose middleware, as 10's, has the page connect to Passenger; no more of it is read here.
        string middleware = Path.Combine(Directory.CreateDirectory(Path.Combine(folder, "sdk", "DotnetTools", "dotnet-watch")).FullName, "Microsoft.AspNetCore.Watch.BrowserRefresh.dll");
        File.WriteAllBytes(middleware, Encoding.Unicode.GetBytes(AspNetCoreVariables.AutoReloadEndpoint));
        LaunchPlan asked = new()
        {
            Name = "Shop", Program = "Shop", WorkingDirectory = folder, Project = Path.Combine(folder, "Shop.csproj"), RunsOn = "net10.0",
            Web = new WebBuild(Path.Combine(folder, "sdk"), folder, new Dictionary<string, string>()),
        };
        (BrowserRefresh? made, LaunchPlan plan, Words? said) = Ui.Await(BrowserRefresh.ForAsync(asked), "the browser refresh");
        using BrowserRefresh refresh = made ?? throw new InvalidOperationException($"No browser refresh was made: {said?.English}");
        Uri address = new(plan.Environment[AspNetCoreVariables.AutoReloadEndpoint]);
        string key = plan.Environment[AspNetCoreVariables.AutoReloadKey];
        List<string> console = [];
        refresh.Says = (line, _) => console.Add(line.English);
        RefreshClient Page(string? proof) => Ui.Await(Waiting.Apart(() => RefreshClient.ToPassengerAsync(address, proof)), "a page to connect");
        void Refreshed(RefreshClient page) => Ui.WaitFor(() =>
        {
            refresh.Updated();
            return page.Heard("RefreshBrowser", null);
        }, "a page to be refreshed");
        bool Sent(RefreshClient page) => page.Heard("ApplyManagedCodeUpdates", null);
        BrowserTook Applied() => Ui.Await(refresh.ApplyAsync([new BrowserDelta(Guid.NewGuid(), [1], [2], [3], [])]), "an update to be answered");

        using RSA other = RSA.Create(2048);
        Assert.Throws<WebSocketException>(() => Page(RefreshClient.Proof(Convert.ToBase64String(other.ExportSubjectPublicKeyInfo()), RandomNumberGenerator.GetBytes(32))));

        RefreshClient proved = Page(RefreshClient.Proof(key, RandomNumberGenerator.GetBytes(32)));
        RefreshClient unproved = Page(null);
        Refreshed(proved);
        Refreshed(unproved);
        Assert.Equal(new BrowserTook(1, null), Applied());
        Ui.WaitFor(() => console.Count > 0, "the console to say that an update doesn't reach the page with no secret");
        Assert.True(Sent(proved), $"The page that gave its secret was sent no code; it heard:\n{proved.Said}");

        Ui.Await(proved.DisposeAsync().AsTask(), "the page to close");
        BrowserTook alone = Applied();
        Assert.True(alone is { Pages: 0, Refused: not null }, "An update no page took is called taken");
        RefreshClient later = Page(null);
        Refreshed(later);
        int refreshed = unproved.Said.Split('\n').Length;
        refresh.Updated();
        Ui.WaitFor(() => unproved.Said.Split('\n').Length > refreshed, "the page with no secret to be refreshed after the updates");
        Assert.False(Sent(unproved) || Sent(later), "The person's code was sent to a connection that proved nothing, which any program of the machine can make");
        Ui.Settle();
        Assert.Equal([DebuggingWords.PageTakesNoCode.English], console);
        Ui.Await(unproved.DisposeAsync().AsTask(), "the page to close");
        Ui.Await(later.DisposeAsync().AsTask(), "the page to close");
    }
}
