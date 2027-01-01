using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Passenger.App;
using Passenger.App.Docking;
using Passenger.App.Mcp;
using Passenger.Core;
using Passenger.Editor;
using SkiaSharp;

namespace Passenger.Tests;

/// <summary>An agent shown Passenger's own tool windows by name (ui_show): one on the person's screen as it stands there, one
/// that isn't apart from it, nothing of the window's arrangement moving either way and nothing left behind; and in a
/// Passenger of its own the dialog it opened, Settings, which it can close.</summary>
[Collection(ProcessAlone.Name)]
public sealed class McpShowWindowsTests : McpRig
{
    [AvaloniaFact]
    public void An_agent_is_shown_a_tool_window_on_the_screen_or_off_it_and_nothing_the_person_arranged_moves()
    {
        string folder = Plain("windows");
        File.WriteAllText(Path.Combine(folder, "people.csv"), "Name,Password\nAda,abc\n");
        foreach (int file in Enumerable.Range(100, 150))
        {
            File.WriteAllText(Path.Combine(folder, $"file{file}.txt"), string.Empty);
        }
        MainWindow window = AgentsWindow(folder, languageServer: false);
        McpClient? client = null;
        try
        {
            window.OpenFile(Path.Combine(folder, "Notes.txt"));
            window.ShowToolWindow(ToolWindowIds.Explorer);
            Ui.Settle();
            window.EditorArea.CodeEditor.Focus();
            ToolWindow problems = window.DockHost[ToolWindowIds.Problems];
            ToolWindow explorer = window.DockHost[ToolWindowIds.Explorer];
            Assert.True(explorer.IsShown && !problems.IsShown, "The Explorer is not shown, or Problems is, so nothing would tell the two apart");
            string stood = Stands(window);
            client = Await(Waiting.Apart(() => Start(["--mcp-attach", ProcessId])), "the agent attaching");

            CallToolResult shown = Shown("explorer");
            Assert.True(Regex.IsMatch(Text(shown), @"\bRow ""[^""]*Notes\.txt"" \d") && Text(shown).Contains("file249.txt", StringComparison.Ordinal), $"The Explorer's files are told as: {Text(shown)}");
            Assert.Equal(stood, Stands(window));

            // Gone from its top to its end, a list holds its rows from the last up.
            Passenger.App.TreeList tree = window.ExplorerView.GetVisualDescendants().OfType<Passenger.App.TreeList>().Single();
            foreach (int row in (int[])[0, tree.ItemCount - 1])
            {
                tree.ScrollIntoView(row);
                Ui.Settle();
            }
            double[] held = [.. tree.GetVisualDescendants().OfType<ListBoxItem>().Where(r => r.IsVisible).Select(r => r.Bounds.Y)];
            Assert.True(held.Zip(held.Skip(1)).Count(pair => pair.First > pair.Second) > 10, $"The rows are held as they stand, so this tells nothing of their order: {string.Join(", ", held)}");
            string scrolled = Text(Shown("explorer"));
            double[] told = [.. Regex.Matches(scrolled, @"\bRow ""[^""]*file\d+\.txt"" [\d.]+,([\d.]+) ").Select(m => double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture))];
            Assert.True(told.Length > 10 && told.SequenceEqual(told.Order()), $"The Explorer's rows are not told from the top down: {scrolled}");

            // Off the screen: seen as if it were shown, for the look alone.
            List<bool> seen = [];
            problems.PropertyChanged += (_, change) =>
            {
                if (change.PropertyName == nameof(ToolWindow.IsSeen))
                {
                    seen.Add(problems.IsSeen);
                }
            };
            CallToolResult apart = Shown("Problems", ("size", "700x300"), ("theme", "dark"));
            Assert.Equal((1400, 600), PngSize(Picture(apart)));
            Assert.True(ThemeColours.Luminance(Corner(apart)) < 0.2, "A tool window asked for dark is not drawn dark");
            // Its far end is drawn where it is told: a button there is more than its ground.
            Match far = Regex.Matches(Text(apart), @"\b\w+ ""[^""]*"" (\d+)[\d.]*,(\d+)[\d.]* 39x28").Last();
            using (SKBitmap drawn = SKBitmap.Decode(Picture(apart)))
            {
                (int left, int top) = (2 * int.Parse(far.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture), 2 * int.Parse(far.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture));
                Assert.True(left > 700 && Enumerable.Range(left, 70).SelectMany(x => Enumerable.Range(top, 50).Select(y => drawn.GetPixel(x, y))).Distinct().Count() > 3,
                    $"{far.Value} is told at the far end of Problems, and nothing is drawn there");
            }
            Assert.True(seen is [true, false], $"Problems came to be seen and went {seen.Count} times for one look");
            Assert.True(problems.Content.Parent is null && TopLevel.GetTopLevel(problems.Content) is null, "Problems' view was left in what it was drawn in");
            Assert.Equal(stood, Stands(window));

            // The person opens it after: it comes to their window whole.
            window.ShowToolWindow(ToolWindowIds.Problems);
            Ui.Settle();
            Assert.True(TopLevel.GetTopLevel(problems.Content) == window && problems.Content.IsEffectivelyVisible, "Problems doesn't show in the window once an agent looked at it");

            // Passenger speaks the person's language, which a look doesn't change: refused rather than drawn as if it had been.
            Assert.True(Asked("Problems", ("language", "fr")) is { IsError: true } spoken && Text(spoken).Contains("language", StringComparison.Ordinal), "A tool window asked for in French is drawn as it is, unsaid");

            // Its first look would start a shell, and a dialog in this window is the person's.
            CallToolResult terminal = Asked(ToolWindowIds.Terminal);
            Assert.True(terminal.IsError == true && !window.DockHost[ToolWindowIds.Terminal].IsShown, $"A terminal with no tab is answered: {Text(terminal)}");
            Assert.True(Asked("dialog").IsError, "A dialog of the person's window is shown to the agent");
        }
        finally
        {
            if (client is not null)
            {
                Gone(client);
            }
            window.Close();
        }

        CallToolResult Shown(string name, params (string Name, object Value)[] how)
        {
            CallToolResult result = Asked(name, how);
            Assert.True(result.IsError != true, $"{name} was not shown: {Text(result)}");
            return result;
        }

        CallToolResult Asked(string name, params (string Name, object Value)[] how) =>
            UnaskedResult(window, client!, McpTools.UiShow, how.Append(("path", name)).ToDictionary(h => h.Item1, h => (object?)h.Item2));
    }

    /// <summary>In a Passenger of its own nobody is asked: Settings comes at the page named for the look and goes after it, and
    /// one a key opened is shown as the dialog in front, which Escape closes.</summary>
    [Fact]
    public async Task An_agent_in_a_Passenger_of_its_own_is_shown_a_page_of_Settings_and_closes_what_it_opened()
    {
        string folder = Plain("settings");
        await using McpClient client = await Start(["--mcp", folder], languageServer: false);
        CallToolResult saving = await Shown("settings Saving");
        Assert.True(saving.IsError != true && Text(saving).Contains("Button ", StringComparison.Ordinal), $"A page of Settings is answered: {Text(saving)}");
        CallToolResult terminal = await Shown("settings Terminal");
        Assert.True(terminal.IsError != true && Text(terminal) != Text(saving), "Two pages of Settings are told alike");
        CallToolResult unknown = await Shown("settings Nowhere");
        Assert.True(unknown.IsError == true && Text(unknown).Contains("Saving", StringComparison.Ordinal), $"A page Settings lacks is answered: {Text(unknown)}");
        CallToolResult dark = await Result(client, McpTools.UiShow, new() { ["path"] = "settings Saving", ["theme"] = "dark", ["size"] = "phone" });
        Assert.True(dark.IsError == true && Text(dark).Contains("theme", StringComparison.Ordinal) && Text(dark).Contains("size", StringComparison.Ordinal), $"Settings asked for dark and on a phone is answered: {Text(dark)}");
        Assert.True((await Shown("dialog")).IsError == true, "Settings stayed open after the look");

        // Find Action's keys are the same on every system, where Settings' own are not.
        await Call(client, McpTools.UiUse, new() { ["action"] = "key", ["keys"] = "primary+shift+A", ["app"] = "ide" });
        Assert.True(await Waiting.UntilAsync(async () => !Text(await Result(client, McpTools.UiTree, new() { ["app"] = "ide", ["filter"] = "ActionPopup" })).StartsWith("Nothing in", StringComparison.Ordinal),
            TimeSpan.FromMinutes(1), Cancel, TimeSpan.FromMilliseconds(100)), "Find Action did not open");
        await Call(client, McpTools.UiUse, new() { ["action"] = "type", ["text"] = ActionTitles.ShowSettings.English.TrimEnd('…'), ["app"] = "ide" });
        await Call(client, McpTools.UiUse, new() { ["action"] = "key", ["keys"] = "Enter", ["app"] = "ide" });
        Assert.True(await Waiting.UntilAsync(async () => (await Shown("dialog")).IsError != true, TimeSpan.FromMinutes(1), Cancel, TimeSpan.FromMilliseconds(100)),
            "The Settings a key opened are not the dialog in front");
        await Call(client, McpTools.UiUse, new() { ["action"] = "key", ["keys"] = "Escape", ["app"] = "ide" });
        Assert.True((await Shown("dialog")).IsError == true, "Escape left Settings open");

        Task<CallToolResult> Shown(string name) => Result(client, McpTools.UiShow, new() { ["path"] = name });
    }

    private static byte[] Picture(CallToolResult shown) => Assert.Single(shown.Content.OfType<ImageContentBlock>()).DecodedData.ToArray();

    private static uint Corner(CallToolResult shown)
    {
        using SKBitmap picture = SKBitmap.Decode(Picture(shown));
        return (uint)picture.GetPixel(picture.Width - 3, picture.Height - 3);
    }

    /// <summary>What the person arranged, which a look must leave: every tool window's place, whether it shows and stands on its
    /// stripe, the tabs, and what has the keys.</summary>
    private static string Stands(MainWindow window) => string.Join('\n',
    [
        .. window.DockHost.Windows.Select(w => $"{w.Id} {w.Anchor} {w.Order} {w.Mode} shown {w.IsShown} on its stripe {w.IsOnStripe}"),
        $"tabs {string.Join(", ", window.EditorArea.TabDocuments.Select(d => d.Path))}",
        $"keys {TopLevel.GetTopLevel(window)?.FocusManager?.GetFocusedElement()?.GetType().Name}",
    ]);
}
