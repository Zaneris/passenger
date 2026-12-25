using System.Diagnostics;
using System.Runtime.InteropServices;
using Passenger.Core;

namespace Passenger.Tests.Forms;

/// <summary>The registry a Windows Forms app (tests/FormsApp) finds where there is no Windows, from start to start, in a home of the test's.</summary>
[Collection(Beside.Name)]
[AboutMacOS]
public sealed class FormsRegistryTests
{
    [Fact]
    public async Task What_an_app_keeps_in_the_registry_is_there_at_its_next_start_and_what_only_windows_goes_by_is_refused()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has the registry itself");
        string home = PathNames.Canonical(TestFolders.Create("forms-registry-"));
        ChildResult first = await RunAsync("one"), second = await RunAsync("two");
        Assert.Equal(["last was nothing", "now is one", "opens FormsApp.Document", $"on {RuntimeInformation.OSDescription}", "the desktop is refused"], Lines(first));
        Assert.Equal(["last was one", "now is two"], Lines(second)[..2]);
        Assert.Contains(@"Control Panel\Desktop", first.Error, StringComparison.Ordinal);
        Assert.True(first.Error.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length == 2, $"the refusal and the file type that opens nothing are not said once each: {first.Error}");

        // A person's slip in the file costs the app its settings for now, and the person nothing: what was there is beside it, and said.
        string[] files = Directory.GetFiles(home, "*.reg", SearchOption.AllDirectories);
        Assert.Equal(["Classes.reg", "FormsApp.reg"], files.Select(Path.GetFileName).Order(StringComparer.Ordinal));
        string kept = files.Single(file => Path.GetFileName(file) == "FormsApp.reg"), others = files.Single(file => file != kept);
        string mistyped = await File.ReadAllTextAsync(kept, TestContext.Current.CancellationToken) + "a slip\n";
        await File.WriteAllTextAsync(kept, mistyped, TestContext.Current.CancellationToken);
        ChildResult third = await RunAsync("three");
        Assert.Equal("last was nothing", Lines(third)[0]);
        Assert.Contains(Path.GetRelativePath(home, kept), third.Error, StringComparison.Ordinal);
        string aside = Assert.Single(Directory.GetFiles(Path.GetDirectoryName(kept)!), file => file != kept && file != others);
        Assert.Equal(mistyped, await File.ReadAllTextAsync(aside, TestContext.Current.CancellationToken));
        Assert.Equal("last was three", Lines(await RunAsync("four"))[0]);

        Task<ChildResult> RunAsync(string word) => FormsRegistryTests.RunAsync(home, "registry", word);
    }

    /// <summary>The item is the system's own, in the test's home: nothing here is for the session of whoever runs the test.</summary>
    [Fact]
    public async Task Start_with_Windows_is_an_item_of_the_systems_that_the_person_has_the_last_word_on()
    {
        const string Kept = "kept as Forms app: --hidden";
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has the registry itself");
        string home = PathNames.Canonical(TestFolders.Create("forms-login-")), items = OperatingSystem.IsMacOS() ? Path.Combine(home, "Library", "LaunchAgents") : Path.Combine(home, "config", "autostart");
        Assert.Equal([Kept], await AskAsync("on"));
        string item = Assert.Single(Directory.GetFiles(items)), text = await File.ReadAllTextAsync(item, TestContext.Current.CancellationToken);
        Assert.True(text.Contains("FormsApp.dll", StringComparison.Ordinal) && text.Contains("--hidden", StringComparison.Ordinal), $"the item doesn't start the app as it is started here: {text}");

        // The person takes it away, and the app writes its value at each start all the same.
        File.Delete(item);
        Assert.Equal([Kept], await AskAsync("on"));
        Assert.Empty(Directory.GetFiles(items));

        Assert.Equal(["kept as"], await AskAsync("off"));
        Assert.Equal([Kept], await AskAsync("on"));
        Assert.Single(Directory.GetFiles(items));
        Assert.Equal(["refused"], await AskAsync("nowhere"));
        await AskAsync("off");
        Assert.Empty(Directory.GetFiles(items));

        async Task<string[]> AskAsync(string word) => Lines(await RunAsync(home, "login", word));
    }

    private static async Task<ChildResult> RunAsync(string home, params string[] words)
    {
        ProcessStartInfo start = FormsAppRun.Command(words);
        FormsAppRun.AtHome(start, home);
        ChildResult ended = await ChildProcesses.RunAsync(start, cancel: TestContext.Current.CancellationToken);
        Assert.True(ended.ExitCode == 0, $"the app ended with {ended.ExitCode}: {ended.Output}{ended.Error}");
        return ended;
    }

    private static string[] Lines(ChildResult ended) => ended.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
