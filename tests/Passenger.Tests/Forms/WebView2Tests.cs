using System.Runtime.InteropServices;
using Passenger.Core;

namespace Passenger.Tests.Forms;

/// <summary>An app with Microsoft's own WebView2 control, by its package (tests/WebView2App), over what stands in for its browser off Windows (src/Passenger.WebView2).</summary>
[AboutMacOS]
[Collection(Beside.Name)]
public sealed class WebView2Tests
{
    private static string Folder => Path.Combine(Debugging.Helpers.Debuggees.Root, "tests", "WebView2App");

    /// <summary>What WebKit answers otherwise than Edge: a text the program gave as a page is none that one can go back to.</summary>
    private static readonly Dictionary<string, string> Otherwise = new()
    {
        ["a page"] = "starting app:/one.html NewDocument by the user | source new | loading | title 'One' | read | completed True Unknown 200 ; app:/one.html 'One' - -",
        ["back"] = "starting app:/one.html BackOrForward by the user | source new | loading | title 'One' | read | completed True Unknown 200 ; app:/one.html 'One' - forward",
    };

    /// <summary>In a web view of the system's: its events in their order, what scripts give and what the program and the page send each other.</summary>
    [Fact]
    public async Task An_apps_WebView2_does_as_on_Windows()
    {
        bool isMac = OperatingSystem.IsMacOS() && TestRun.OnRunner;
        Assert.SkipUnless(isMac || (OperatingSystem.IsLinux() && NativeLibrary.TryLoad("libwebkit2gtk-4.1.so.0", out _)), "Needs a web view of the system's, on a runner's screen or an X server of the test's");
        string app = FormsAppRun.Built("WebView2App");
        Assert.SkipUnless(File.Exists(app), "tests/WebView2App isn't built here, as its package isn't restored");
        await using FormsAppRun? run = isMac ? await FormsAppRun.OnScreenOfAsync(app) : await FormsAppRun.StartAsync(seen: true, home: null, [], app: app);
        Assert.SkipWhen(run is null, "Xvfb is not installed, so no X server draws to memory here");
        List<string> said = [];
        await run.SaysAsync("ends", said);
        Dictionary<string, string> here = Read(said);
        Dictionary<string, string> there = Read(File.ReadLines(Path.Combine(Folder, "Told.txt")));
        Assert.True(here.Keys.All(there.ContainsKey), $"the app said what it did not on Windows: {string.Join("; ", here.Where(each => !there.ContainsKey(each.Key)))}");
        string[] differ = [.. there.Where(told => here.GetValueOrDefault(told.Key) != Otherwise.GetValueOrDefault(told.Key, told.Value))
            .Select(told => $"{told.Key}\n  Windows: {told.Value}\n  here:    {here.GetValueOrDefault(told.Key, "(not answered)")}")];
        Assert.True(differ.Length == 0, $"{differ.Length} answers are not Windows', nor those listed as WebKit's:\n{string.Join('\n', differ)}");
    }

    /// <summary>What was said to each question, one that is asked again by how often it was.</summary>
    private static Dictionary<string, string> Read(IEnumerable<string> lines) =>
        lines.Where(line => line.Contains(" = ", StringComparison.Ordinal)).Select(line => line.Split(" = ", 2)).GroupBy(parts => parts[0])
            .SelectMany(asked => asked.Select((parts, at) => (Question: at == 0 ? asked.Key : $"{asked.Key}, {at + 1}", Answer: parts[1]))).ToDictionary(each => each.Question, each => each.Answer);
}
