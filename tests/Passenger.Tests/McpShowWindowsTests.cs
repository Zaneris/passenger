using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Passenger.App;
using Passenger.App.Docking;
using Passenger.App.Mcp;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;
using SkiaSharp;

namespace Passenger.Tests;

/// <summary>An agent shown Passenger's own tool windows by name (ui_show): one on the person's screen as it stands there, one
/// that isn't apart from it, nothing of the window's arrangement moving either way and nothing left behind; and in a
/// Passenger of its own the dialog it opened, Settings, which it can close.</summary>
[Collection(ProcessAlone.Name)]
public sealed class McpShowWindowsTests(RestoredFolders folders) : McpRig(folders), IClassFixture<RestoredFolders>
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

            // On their screen it is seen at the page they have it at, and turned to no other.
            stood = Stands(window);
            ToggleButton[] pages = [.. problems.HeaderTools!.GetVisualDescendants().Prepend(problems.HeaderTools).OfType<IChoices>().First().Toggles];
            ToggleButton chosen = Assert.Single(pages, p => p.IsChecked == true);
            string build = ToolWindowWords.BuildTab.English;
            Assert.True(Asked($"problems {build}") is { IsError: true } theirs && Text(theirs).Contains(build, StringComparison.Ordinal) && chosen.IsChecked == true,
                "Problems, on the person's screen, was turned to another page for a look");
            Assert.Equal(stood, Stands(window));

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

        // A page of a tool window is turned to for the look, and back after it.
        (string file, string build) = (ToolWindowWords.FileTab.English, ToolWindowWords.BuildTab.English);
        CallToolResult built = await Shown($"problems {build}");
        Assert.True(built.IsError != true && IsOn(built, build) && !IsOn(built, file), $"Problems' page {build} is answered: {Text(built)}");
        CallToolResult after = await Shown("problems");
        Assert.True(IsOn(after, file) && !IsOn(after, build), $"Problems stays at a page an agent looked at: {Text(after)}");
        CallToolResult without = await Shown("problems nowhere");
        Assert.True(without.IsError == true && Text(without).Contains(build, StringComparison.Ordinal), $"A page Problems lacks is answered: {Text(without)}");
        // What no tool window or page is named is answered with what shows it.
        CallToolResult timeline = await Shown("timeline");
        string why = Text(timeline);
        bool runs = why.Contains(AppActions.ShowDebugTimeline, StringComparison.Ordinal);
        CallToolResult run = await Result(client, McpTools.IdeAction, new() { ["action"] = AppActions.ShowDebugTimeline });
        Assert.True(timeline.IsError == true && why.Contains("Timeline", StringComparison.Ordinal) && runs == (run.IsError != true), $"The debugger's Timeline, asked for alone, is answered: {why}; its action, run: {Text(run)}");
        // A query's plan can't be drawn for an agent, and the tool named for it instead is one that tells it.
        CallToolResult plan = await Shown("explain plan");
        Assert.True(plan.IsError == true && Text(plan).Contains(McpTools.DatabaseRead, StringComparison.Ordinal) && !Text(plan).Contains(McpTools.IdeAction, StringComparison.Ordinal), $"A query's plan is answered: {Text(plan)}");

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

        static bool IsOn(CallToolResult shown, string page) => Text(shown).Split('\n').Any(line => line.Contains($"\"{page}\"", StringComparison.Ordinal) && line.EndsWith("[on]", StringComparison.Ordinal));

        Task<CallToolResult> Shown(string name) => Result(client, McpTools.UiShow, new() { ["path"] = name });
    }

    /// <summary>A program's metrics are read only while their page is seen, so a look at it, a page within the Run window's Telemetry, waits
    /// for the first of them, and the window is at its console again after it.</summary>
    [Fact]
    public async Task An_agents_look_at_a_programs_metrics_waits_for_the_first_of_them()
    {
        await TakeFolderAsync();
        (_, string helper) = SnapshotSum();
        ResetSum("""
            using System.Diagnostics.Metrics;

            Meter shop = new("Shop");
            Counter<int> sold = shop.CreateCounter<int>("shop.sold");
            while (true)
            {
                sold.Add(1);
                Thread.Sleep(50);
            }
            """, helper);
        await using McpClient client = await Start(["--mcp", Folder], languageServer: false);
        JsonElement ran = await Call(client, McpTools.RunStart, new() { ["waitSeconds"] = 2 });
        Assert.True(ran.GetProperty("stillRunning").GetBoolean(), $"The program that counts what is sold ended: {ran}");
        string console = ToolWindowWords.ConsoleTab.English;
        CallToolResult seen = await Result(client, McpTools.UiShow, new() { ["path"] = $"run {ToolWindowWords.TelemetryTab.English} {Passenger.App.Telemetry.TelemetryWords.Metrics.English}", ["picture"] = false });
        Assert.True(seen.IsError != true && Text(seen).Contains("shop.sold", StringComparison.Ordinal), $"The program's metrics are shown an agent as: {Text(seen)}");
        Assert.Matches($@"""{console}"" .*\[on\]", Text(await Result(client, McpTools.UiShow, new() { ["path"] = "run", ["picture"] = false })));
        await Call(client, McpTools.RunStop);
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
