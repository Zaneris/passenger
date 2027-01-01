using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Passenger.Core;

namespace Passenger.Tests.Forms;

/// <summary>An app with Microsoft's own WebView2 control, by its package (tests/WebView2App), over what stands in for its browser off Windows (src/Passenger.WebView2).</summary>
[AboutMacOS]
[Collection(Beside.Name)]
public sealed partial class WebView2Tests
{
    private static string Folder => Path.Combine(Debugging.Helpers.Debuggees.Root, "tests", "WebView2App");

    private const string AtWebs = " ; B/web.html 'Web' back - ; ";

    /// <summary>What WebKit answers otherwise than Edge: a text the program gave as a page is none that one can go back to.</summary>
    private static readonly Dictionary<string, string> Otherwise = new()
    {
        ["a page"] = "starting app:/one.html NewDocument by the user | source new | loading | title 'One' | read | completed True Unknown 200 ; app:/one.html 'One' - -",
        ["script [location.href,localStorage.kept,document.cookie,document.referrer]"] = "[\"passenger-https://own.example/page.html?again#at\",\"it\",\"mine=1\",\"\"]",
        // Edge knows no such scheme; here the program hears of it as of any page's request, by whose it is, and nobody else does.
        ["origins: the web's page, by our scheme asks 'passenger-'+A+'/left'"] = $"{AtWebs}program GET A/left from B",
        ["origins: the web's page, by our scheme asks 'passenger-'+A+'/left',X"] = $"{AtWebs}program OPTIONS A/left from B",
        ["origins: the web's page, by our scheme asks 'passenger-'+A+'/left',{method:'POST',body:'x',mode:'no-cors'}"] = $"{AtWebs}program POST A/left from B",
        ["origins: the web's page, by our scheme asks 'passenger-'+A+'/left',{method:'DELETE',headers:{Accept:'text/html'}}"] = $"{AtWebs}program OPTIONS A/left from B",
        ["origins: the web's page, by our scheme asks 'passenger-'+A+'/left',{headers:{Accept:'text/html'}}"] = $"{AtWebs}program GET A/left from B",
        ["origins: the web's page shows 'passenger-'+A+'/left'"] = $"{AtWebs}program GET A/left",
        ["origins: a frame of the web's in the program's page"] = "starting A/framing.html NewDocument by the user | source new | loading | title 'Framing' | read | completed True Unknown 200 ; A/framing.html 'Framing' back - ; "
            + "program GET A/framing.html | server GET B/framed.html | program OPTIONS A/left from B",
        ["back"] = "starting app:/one.html BackOrForward by the user | source new | loading | title 'One' | read | completed True Unknown 200 ; app:/one.html 'One' - forward",
        // It has no word for what holds itself, tells a day by its text, and a function in a list or an object not at all; a Mac's then gives nothing of a list, and before macOS 27 nothing of the object.
        ["free: window"] = "{}",
        ["free: new Date(0)"] = Day,
        ["free: ({f(){},a:1,u:undefined,d:new Date(0),n:NaN})"] = OperatingSystem.IsMacOS() && !OperatingSystem.IsMacOSVersionAtLeast(27) ? "{}" : $$"""{"a":1,"d":{{Day}},"n":null}""",
        ["free: [function(){},1]"] = OperatingSystem.IsMacOS() ? "{}" : "[1]",
        ["ruled: window"] = "{}",
        ["ruled: new Date(0)"] = Day,
        ["ruled: ({f(){},a:1,u:undefined,d:new Date(0),n:NaN})"] = OperatingSystem.IsMacOS() && !OperatingSystem.IsMacOSVersionAtLeast(27) ? "{}" : $$"""{"a":1,"d":{{Day}},"n":null}""",
        ["ruled: [function(){},1]"] = OperatingSystem.IsMacOS() ? "{}" : "[1]",
        // Our choice: a page is named by where it is as it speaks, and not by where it was when the program last heard.
        ["claims: it is at another place of its own"] = "source same | message \"moved\" 'moved' from stranger/second.html ; stranger/second.html 'Stranger' back - ; ",
        ["claims: it is at another place of its own, all changed"] = "source same | message \"moved\" 'moved' from stranger/third.html ; stranger/third.html 'Stranger' back - ; ",
        // Edge names it by its address until the new title is there.
        ["claims: it writes itself anew"] = "title 'Anew' | message \"anew\" 'anew' from stranger/next.html ; stranger/next.html 'Anew' back - ; ",
        // Edge's own way to the object breaks where a page changed the language; ours was kept before it could, and the page may call it all the same.
        ["claims: it calls the program's object, all changed"] = "message \"gave 5\" 'gave 5' from stranger/third.html ; stranger/third.html 'Stranger' back - ; ",
        // Our choice: a frame has no chrome.webview at all, whose messages nobody would hear. WebKitGTK doesn't tell which frame opens a dialog, so with another site's in the page nobody is named.
        ["claims: the program's page holds a stranger's in a frame"] = "starting app:/holds.html NewDocument by the user | source new | loading | title 'Holds' | read | dialog Alert 'no view no parent []' | completed True Unknown 200 ; app:/holds.html 'Holds' back - ; "
            + (OperatingSystem.IsMacOS() ? "dialog by stranger/framed.html" : "dialog by "),
        // Edge goes there twice more.
        ["failing: a page led on without end"] = $"{string.Join(" | ", Enumerable.Range(0, 20).Select(at => $"starting https://failing.example/{(at % 2 == 0 ? "circle" : "round")} NewDocument by the user"))} | source new | loading an error | title 'failing.example' | read | completed False RedirectFailed 302 ; https://failing.example/round 'failing.example' back - ; ",
    };


    private const string Day = "\"1970-01-01T00:00:00.000Z\"";

    /// <summary>In a web view of the system's: its events in their order, what scripts give and what the program and the page send each other.</summary>
    [Fact]
    public async Task An_apps_WebView2_does_as_on_Windows()
    {
        await using FormsAppRun run = await StartAsync(TestFolders.Create("forms-home-"));
        List<string> said = [];
        // Each is waited for by itself: all of them take longer than a program is given to say one thing.
        foreach (string begins in new[] { "own: a page", "own: kept", "cookies: set", "cookies: led", "own: a second", "origins: a page of the program", "origins: the program's page asks B+'/program'", "origins: a page of the web", "origins: the web's page, by", "origins: a frame of the program", "claims: a stranger", "claims: another page", "claims: after the storm", "failing: a page led on ten", "failing: asks for a name", "failing: a page that is there", "messages off", "ends" })
        {
            said.Add(await run.SaysAsync(begins, said));
        }
        Dictionary<string, string> here = Read(said);
        Dictionary<string, string> there = Read(File.ReadLines(Path.Combine(Folder, "Told.txt")));
        Assert.True(here.Keys.All(there.ContainsKey), $"the app said what it did not on Windows: {string.Join("; ", here.Where(each => !there.ContainsKey(each.Key)))}");
        string[] differ = [.. there.Where(told => InOrder(here.GetValueOrDefault(told.Key)) != InOrder(Otherwise.GetValueOrDefault(told.Key, OfWebKit(told.Key, told.Value))))
            .Select(told => $"{told.Key}\n  Windows: {told.Value}\n  here:    {here.GetValueOrDefault(told.Key, "(not answered)")}")];
        Assert.True(differ.Length == 0, $"{differ.Length} answers are not Windows', nor those listed as WebKit's:\n{string.Join('\n', differ)}");
    }

    /// <summary>A page the program answers for itself has at the next start what it kept (localStorage, and a cookie with an end), as one of the web's has.</summary>
    [Fact]
    public async Task What_a_page_of_the_programs_own_keeps_is_there_at_the_next_start()
    {
        string home = TestFolders.Create("forms-home-");
        List<string> had = [];
        for (int start = 0; start < 2; start++)
        {
            await using FormsAppRun run = await StartAsync(home, "kept");
            had.Add((await run.SaysAsync("script [localStorage")).Split(" = ")[^1]);
            await run.SaysAsync("ends");
        }
        Assert.True(had is ["[\"nothing\",\"\"]", "[\"it\",\"still=1\"]"], $"the page found {string.Join(", then ", had)}, so what it keeps is lost as the program ends");
    }

    private static async Task<FormsAppRun> StartAsync(string home, params string[] arguments)
    {
        bool isMac = OperatingSystem.IsMacOS() && TestRun.OnRunner;
        Assert.SkipUnless(isMac || (OperatingSystem.IsLinux() && NativeLibrary.TryLoad("libwebkit2gtk-4.1.so.0", out _)), "Needs a web view of the system's, on a runner's screen or an X server of the test's");
        string app = FormsAppRun.Built("WebView2App");
        Assert.SkipUnless(File.Exists(app), "tests/WebView2App isn't built here, as its package isn't restored");
        FormsAppRun? run = isMac ? await FormsAppRun.OnScreenOfAsync(app, PathNames.Canonical(home), arguments) : await FormsAppRun.StartAsync(seen: true, PathNames.Canonical(home), arguments, app: app);
        Assert.SkipWhen(run is null, "Xvfb is not installed, so no X server draws to memory here");
        return run;
    }

    /// <summary>The parts of a page in one order: a web view asks for a style sheet and a picture at once, and either comes first.</summary>
    private static string? InOrder(string? told)
    {
        const string Asked = "no filter ";
        return told?.Split(Asked) is { Length: > 1 } parts ? $"{parts[0]}{Asked}{string.Join(Asked, parts[1..].Select(part => part.TrimEnd(' ', '|')).Order(StringComparer.Ordinal))}" : told;
    }

    /// <summary>What Edge answered as WebKit has it, for a page the program answers for itself: by its own scheme there and asked for with no picture for a tab. A page
    /// that can't be reached is not tried again, and why isn't told.</summary>
    private static string OfWebKit(string question, string told)
    {
        static bool IsOfAddress(string question) => question.Contains("location", StringComparison.Ordinal) || question.Contains("baseURI", StringComparison.Ordinal) || question.EndsWith(".src", StringComparison.Ordinal);

        const string Site = "https://own.example", TabPicture = " | no filter https://own.example/favicon.ico | Other Document GET https://own.example/favicon.ico had False";
        return question.StartsWith("script ", StringComparison.Ordinal) ? !IsOfAddress(question) ? told : told.Replace(Site, "passenger-" + Site, StringComparison.Ordinal)
            : Lost().Replace(told, "completed False Unknown 0").Replace(TabPicture, string.Empty, StringComparison.Ordinal);
    }

    [GeneratedRegex(@"completed False \w+ 0 \| starting \S+ Reload \| completed False ConnectionAborted 0", RegexOptions.CultureInvariant)]
    private static partial Regex Lost();

    /// <summary>What was said to each question, one that is asked again by how often it was.</summary>
    private static Dictionary<string, string> Read(IEnumerable<string> lines) =>
        lines.Where(line => line.Contains(" = ", StringComparison.Ordinal)).Select(line => line.Split(" = ", 2)).GroupBy(parts => parts[0])
            .SelectMany(asked => asked.Select((parts, at) => (Question: at == 0 ? asked.Key : $"{asked.Key}, {at + 1}", Answer: parts[1]))).ToDictionary(each => each.Question, each => each.Answer);
}
