using System.Text.RegularExpressions;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Passenger.App;
using Passenger.App.Mcp;
using Passenger.Core;
using SkiaSharp;

namespace Passenger.Tests;

/// <summary>An HTML page shown to an agent by naming its file (ui_show), drawn unseen by this machine's Chromium browser: its
/// elements with their places and lines, what is cut off or not served to it, its scripts kept from leading it away; and
/// told by its text alone where no such browser is.</summary>
[Collection(Beside.Name)]
public sealed class McpShowHtmlTests : McpRig
{
    private const string Page = """
        <!doctype html>
        <html>
        <head>
          <link rel="stylesheet" href="look.css">
          <style>@media (prefers-color-scheme: dark) { body { background: #111; color: #eee } }</style>
        </head>
        <body>
          <!-- <p id="none">not here</p> -->
          <h1 id="title">The till</h1>
          <p id="faint" style="color: #ddd">Hard to read</p>
          <div id="room"><button id="pay">Pay for everything now</button></div>
          <input id="key" type="password" value="hunter2secret">
          <img id="lost" src="lost.png" alt="A till">
          <script>
            document.body.insertAdjacentHTML('beforeend', '<p id="made">Made by its script</p>');
            location.href = 'https://example.org/away';
          </script>
        </body>
        </html>
        """;

    [Fact]
    public async Task An_agent_is_shown_a_page_as_a_browser_draws_it_with_its_folders_files_and_never_led_elsewhere()
    {
        Assert.SkipWhen(ChromiumBrowsers.Find(null) is null, "No Chromium browser (Chrome, Edge, Chromium or Brave) is on this machine to draw a page in");
        string folder = Plain("page");
        File.WriteAllText(Path.Combine(folder, "index.html"), Page);
        File.WriteAllText(Path.Combine(folder, "look.css"), "body { margin: 0 }\n#room { width: 60px; height: 20px; overflow: hidden }\n#pay { width: 200px; height: 20px; padding: 0 }\n");
        await using McpClient client = await Start(["--mcp", folder], languageServer: false);

        CallToolResult first = await Result(client, McpTools.UiShow, new() { ["path"] = "index.html" });
        Assert.SkipWhen(ChromiumBrowsers.Find(null) is { } found && Text(first).Contains(ChromiumBrowsers.SandboxRefused(found).English.TrimEnd('.'), StringComparison.Ordinal),
            "This system refuses its Chromium browser a sandbox, so it draws no page");
        CallToolResult light = await Shown(new() { ["path"] = "index.html", ["size"] = "800x600" });
        string said = Text(light);
        Assert.True(Regex.IsMatch(said, @"\btitle h1 ""The till"" 0,[\d.]+ 800x[\d.]+ :9\b") && Regex.IsMatch(said, @"\bpay button ""Pay for everything now"" 0,[\d.]+ 200x20 :11\b")
            && said.Contains("made p \"Made by its script\"", StringComparison.Ordinal), $"A page's heading, its button and what its script made are told as: {said}");
        Assert.DoesNotContain("hunter2secret", said, StringComparison.Ordinal);
        Assert.DoesNotContain("not here", said, StringComparison.Ordinal);
        string[] told = said.Split('\n');
        Assert.True(told.Any(l => l.StartsWith("- pay", StringComparison.Ordinal) && l.Contains("room", StringComparison.Ordinal) && l.Contains("140", StringComparison.Ordinal))
            && told.Any(l => l.StartsWith("- faint", StringComparison.Ordinal) && l.Contains("#dddddd", StringComparison.Ordinal))
            && told.Any(l => l.Contains("lost.png", StringComparison.Ordinal)) && told.Any(l => l.Contains("example.org/away", StringComparison.Ordinal)),
            $"A page with a button cut to 60 of 200, faint words, an image that is not there and a script leaving it is told as: {said}");

        CallToolResult dark = await Shown(new() { ["path"] = "index.html", ["theme"] = "dark" });
        Assert.True(ThemeColours.Luminance(Corner(light)) > 0.9 && ThemeColours.Luminance(Corner(dark)) < 0.1, "A page asked for dark is not drawn in its dark colors");

        async Task<CallToolResult> Shown(Dictionary<string, object?> asked)
        {
            CallToolResult shown = await Result(client, McpTools.UiShow, asked);
            Assert.True(shown.IsError != true && shown.Content.OfType<ImageContentBlock>().Count() == 1, $"The page was not drawn: {Text(shown)}");
            return shown;
        }
    }

    /// <summary>With no browser to draw it, as where the one Settings names is not there, a page is told from its text: each
    /// element at its line under the one it stands in, what a comment or a script holds none of them.</summary>
    [Fact]
    public async Task A_page_is_told_by_its_text_where_nothing_draws_it()
    {
        KeepSettings(new() { ["browser"] = Path.Combine(Path.GetTempPath(), "nowhere", "chrome") });
        string folder = Plain("page");
        File.WriteAllText(Path.Combine(folder, "index.html"), Page);
        await using McpClient client = await Start(["--mcp", folder], languageServer: false);
        CallToolResult told = await Result(client, McpTools.UiShow, new() { ["path"] = "index.html" });
        string said = Text(told);
        Assert.True(told.IsError != true && !told.Content.OfType<ImageContentBlock>().Any(), $"A page nothing draws is answered: {said}");
        string[] lines = said.Split('\n');
        int room = Array.FindIndex(lines, l => l.Trim() == "room div :11");
        Assert.True(lines.Any(l => l.Trim() == "title h1 \"The till\" :9") && room >= 0 && lines[room + 1].Trim() == "pay button \"Pay for everything now\" :11"
            && lines[room + 1].Length - lines[room + 1].TrimStart().Length > lines[room].Length - lines[room].TrimStart().Length, $"The page's elements are told as: {said}");
        Assert.False(said.Contains("not here", StringComparison.Ordinal) || said.Contains("Made by", StringComparison.Ordinal) || said.Contains("hunter2secret", StringComparison.Ordinal), $"What a comment or a script holds is told as an element: {said}");
    }

    private static uint Corner(CallToolResult shown)
    {
        using SKBitmap picture = SKBitmap.Decode(shown.Content.OfType<ImageContentBlock>().Single().DecodedData.ToArray());
        return (uint)picture.GetPixel(picture.Width - 3, 3);
    }
}
