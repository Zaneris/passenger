using System.Buffers.Binary;
using System.Globalization;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Passenger.App.Mcp;
using Passenger.App;
using Passenger.App.Settings;
using Passenger.Core;
using Debuggees = Passenger.Tests.Debugging.Helpers.Debuggees;

namespace Passenger.Tests;

/// <summary>The Avalonia app McpAvaloniaAppTests' agents run and drive: tests/Debuggees/AgentApp (a counter's button, a name box that
/// greets on Enter, a password box, a binding and a misspelt one, a drop-down and a list to scroll), written once for the class with a project file on
/// the tests' own Avalonia and restored. Headless, so nothing of it shows on the screen. Its window's tag holds a lone '\r',
/// which XamlIl counts as a line's end and the editor does not, so every place below it the app reports is a line on from
/// the editor's, and an agent is told the editor's.</summary>
public sealed class AgentAppFolder : IAsyncLifetime
{
    public AgentAppFolder()
    {
        Folder = PathNames.Canonical(TestFolders.Create("agentapp-"));
    }

    public ValueTask InitializeAsync() => new(TestFolders.PrepareAsync(async () =>
    {
        AvaloniaApp.Debuggee(Folder, "AgentApp");
        string xaml = Path.Combine(Folder, "MainWindow.axaml");
        File.WriteAllText(xaml, File.ReadAllText(xaml).Replace("Title=\"Agent App\" Width", "Title=\"Agent App\"\r        Width", StringComparison.Ordinal));
        await Restore.RunAsync(Folder);
    }, Folder));

    public string Folder { get; }

    public ValueTask DisposeAsync()
    {
        TestFolders.Delete(Folder);
        return ValueTask.CompletedTask;
    }
}

/// <summary>Agents testing the Avalonia app Passenger runs as a person would: they look at it through the pictures it draws
/// and its visual tree, click, type, press keys and scroll through its window's own input, read its failed bindings, and
/// find Passenger's own controls by name; and the app of the Debug tab they name, of two debugged at once.</summary>
[Collection(ProcessAlone.Name)]
public sealed class McpAvaloniaAppTests : McpRig, IClassFixture<AgentAppFolder>
{
    private readonly string appFolder;

    /// <summary>The fixture each step of a flow takes for an instance of its own.</summary>
    private readonly AgentAppFolder fixture;

    public McpAvaloniaAppTests(AgentAppFolder app)
    {
        fixture = app;
        appFolder = app.Folder;
    }

    /// <summary>An agent's Avalonia app as one flow, sharing one windowless Passenger and build across its four steps:
    /// run, seen, clicked, typed into, scrolled and its failed bindings read, each punctuation key pressed by its
    /// character and held with Ctrl, debugged with a click into a breakpoint and its controls' sources and styles read,
    /// and a step out of a click handler never stopping in Passenger's inspector.</summary>
    [Fact]
    public async Task An_agent_runs_drives_and_debugs_an_Avalonia_app_through_its_inspector_never_stopping_in_Passengers_own()
    {
        await Flow.StepApartAsync("avalonia app run drive debug and step on one session", () => new McpAvaloniaAppTests(fixture), async t =>
        {
            await using McpClient client = await t.Start(["--mcp", t.appFolder], languageServer: false);
            JsonElement built = await t.Call(client, McpTools.ProjectBuild);
            Assert.True(built.GetProperty("succeeded").GetBoolean(), $"The app did not build: {built}");
            Assert.False(built.TryGetProperty("outputTail", out _), $"A build that succeeded was answered with MSBuild's output: {built}");

            await Flow.StepAsync("an agent runs an avalonia app sees it clicks its button types into it scrolls it reads its failed bindings and profiles its frames",
                () => t.An_agent_runs_an_avalonia_app_sees_it_clicks_its_button_types_into_it_scrolls_it_reads_its_failed_bindings_and_profiles_its_frames(client));
            await Flow.StepAsync("an agent presses each punctuation key by its character typing it and held with ctrl the app hears ctrl with that key",
                () => t.An_agent_presses_each_punctuation_key_by_its_character_typing_it_and_held_with_ctrl_the_app_hears_ctrl_with_that_key(client));
            await Flow.StepAsync("an agent debugging an avalonia app clicks into a breakpoint reads a controls sources and styles breaks where a property changes and on a failed binding",
                () => t.An_agent_debugging_an_avalonia_app_clicks_into_a_breakpoint_reads_a_controls_sources_and_styles_breaks_where_a_property_changes_and_on_a_failed_binding(client));
            await Flow.StepAsync("an agent stepping out of a click handler it clicked into is never stopped in passengers inspector",
                () => t.An_agent_stepping_out_of_a_click_handler_it_clicked_into_is_never_stopped_in_passengers_inspector(client));
        });
    }

    /// <summary>An attached agent's Avalonia app as one flow, each step one test's check in an instance of its own:
    /// asked before it first clicks or presses keys in the person's app or Passenger's own, and its app tools reading
    /// the app of the Debug tab it names, the chosen tab's by default.</summary>
    [AvaloniaFact]
    public void An_attached_agent_asks_before_it_drives_the_persons_app_and_reads_the_app_of_the_debug_tab_it_names()
    {
        Flow.StepApart("an agent on the persons window is asked before it first clicks or presses keys in their avalonia app or in passenger", () => new McpAvaloniaAppTests(fixture), t => t.An_agent_on_the_persons_window_is_asked_before_it_first_clicks_or_presses_keys_in_their_avalonia_app_or_in_passenger());
        Flow.StepApart("an agents app tools read the app of the debug tab it names and the chosen tabs by default", () => new McpAvaloniaAppTests(fixture), t => t.An_agents_app_tools_read_the_app_of_the_debug_tab_it_names_and_the_chosen_tabs_by_default());
    }

    /// <summary>Run, driven and looked at, then profiled until it ends by itself once its window has been drawn
    /// ("--quit-once-drawn"), not for a time that a loaded machine's app may not have drawn in; and an app that draws nothing
    /// says so, its frames' count 0 and why.</summary>
    private async Task An_agent_runs_an_avalonia_app_sees_it_clicks_its_button_types_into_it_scrolls_it_reads_its_failed_bindings_and_profiles_its_frames(McpClient client)
    {
        // The app never ends by itself, so run must come back once its UI is up: an hour's wait would outlast the call's limit.
        JsonElement ran = await Call(client, McpTools.RunStart, new() { ["waitSeconds"] = 3600 });
        Assert.True(ran.GetProperty("stillRunning").GetBoolean(), $"The app ended as it started: {ran}");
        Assert.True(ran.GetProperty("status").GetString()!.Contains("its UI up", StringComparison.Ordinal), $"run came back from an app that never ends saying: {ran}");

        // The app's windows are ui_tree's at depth 0, each saying what it is as one.
        string windows = string.Empty;
        // Its UI is up a moment before its window is the active one.
        await Until(async () =>
        {
            windows = Text(await Call(client, McpTools.UiTree, new() { ["depth"] = 0 }));
            return AppTreeWindows.Of(windows).Any(window => window.Active);
        }, "ui_tree at depth 0 to say the app's window is active");
        AppTreeWindows.Window main = Assert.Single(AppTreeWindows.Of(windows));
        Assert.True((main.Title, main.Width, main.Height, main.Active) == ("Agent App", 480d, 360d, true), $"ui_tree at depth 0 lists the app's window as {main}: {windows}");
        Assert.StartsWith("Avalonia ", AppTreeWindows.App(windows).Framework, StringComparison.Ordinal);

        CallToolResult picture = await Result(client, McpTools.UiShow);
        ImageContentBlock image = Assert.Single(picture.Content.OfType<ImageContentBlock>());
        double scaling = main.Scaling;
        Assert.Equal(((int)(480 * scaling), (int)(360 * scaling)), PngSize(image.DecodedData.ToArray()));
        // A window drawn blank (nothing rendered) is a few hundred bytes of PNG; this one has text and controls.
        Assert.True(image.DecodedData.Length > 4000, $"The app's picture is {image.DecodedData.Length} bytes, as a blank one would be");
        Assert.Contains("pixels a unit", Assert.Single(picture.Content.OfType<TextContentBlock>()).Text, StringComparison.Ordinal);

        string buttons = Text(await Call(client, McpTools.UiTree, new() { ["filter"] = "Button" }));
        Assert.Contains("Button#Count \"Count\"", buttons, StringComparison.Ordinal);
        Assert.Contains("\"Not clicked yet\"", Text(await Call(client, McpTools.UiTree, new() { ["control"] = "#Counter" })), StringComparison.Ordinal);
        string clicked = Text(await Call(client, McpTools.UiUse, new() { ["action"] = "click", ["control"] = "#Count" }));
        Assert.StartsWith("Clicked Button#Count @", clicked, StringComparison.Ordinal);
        Assert.Contains("\"Clicked once\"", Text(await Call(client, McpTools.UiTree, new() { ["control"] = "#Counter" })), StringComparison.Ordinal);
        // By what it says: the button is clicked, not the text inside it.
        await Call(client, McpTools.UiUse, new() { ["action"] = "click", ["control"] = "\"Count\"" });
        Assert.Contains("\"Clicked 2 times\"", Text(await Call(client, McpTools.UiTree, new() { ["control"] = "#Counter" })), StringComparison.Ordinal);

        Assert.Contains("it shows \"Ada\"", Text(await Call(client, McpTools.UiUse, new() { ["action"] = "type", ["control"] = "#NameBox", ["text"] = "Ada" })), StringComparison.Ordinal);
        await Call(client, McpTools.UiUse, new() { ["action"] = "key", ["keys"] = "Enter" });
        Assert.Contains("\"Hello, Ada\"", Text(await Call(client, McpTools.UiTree, new() { ["control"] = "#Greeting" })), StringComparison.Ordinal);
        await A_connection_string_the_app_shows_is_masked_in_its_words_and_painted_over_in_its_picture(client);
        Assert.Contains("it shows \"Grace\"", Text(await Call(client, McpTools.UiUse, new() { ["action"] = "type", ["control"] = "#NameBox", ["text"] = "Grace", ["replace"] = true })), StringComparison.Ordinal);
        // A password box's text, as the box shows it, wherever an agent reads it.
        Assert.DoesNotContain("hunter2", Text(await Call(client, McpTools.UiUse, new() { ["action"] = "type", ["control"] = "#Pin", ["text"] = "hunter2" })), StringComparison.Ordinal);
        JsonElement pin = await Call(client, McpTools.UiElement, new() { ["control"] = "#Pin", ["properties"] = "Text" });
        JsonElement typed = Assert.Single(pin.GetProperty("properties").EnumerateArray(), p => p.GetProperty("name").GetString() == "Text");
        Assert.Equal("\"•••••••\"", typed.GetProperty("value").GetString());
        Assert.DoesNotContain("hunter2", pin.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("hunter2", Text(await Call(client, McpTools.UiTree, new() { ["control"] = "#Pin", ["properties"] = new[] { "Text", "SelectedText" } })), StringComparison.Ordinal);

        await Call(client, McpTools.UiUse, new() { ["action"] = "click", ["control"] = "#Colour" });
        AppTreeWindows.Window popup = Assert.Single(AppTreeWindows.Of(Text(await Call(client, McpTools.UiTree, new() { ["depth"] = 0 }))), w => w.Owner is not null);
        Assert.Equal(("PopupRoot", main.Id), (popup.Type, popup.Owner));
        string picked = Text(await Call(client, McpTools.UiUse, new() { ["action"] = "click", ["control"] = "ComboBoxItem \"Blue\"" }));
        string colour = Text(await Call(client, McpTools.UiTree, new() { ["filter"] = "#Colour" }));
        Assert.True(colour.Contains("ComboBox#Colour \"Blue\"", StringComparison.Ordinal), $"Blue, clicked in the drop-down ({picked}), is not chosen: {colour}");

        CallToolResult hidden = await Result(client, McpTools.UiUse, new() { ["action"] = "click", ["control"] = "\"Item 30\"" });
        Assert.True(hidden.IsError, "A click on an item out of view was sent to whatever is there");
        Assert.Contains("scrolled out of view inside ScrollViewer#List", Text(hidden), StringComparison.Ordinal);
        Assert.Contains("ScrollViewer#List at 0,", Text(await Call(client, McpTools.UiUse, new() { ["action"] = "scroll", ["control"] = "#List", ["dy"] = 3 })), StringComparison.Ordinal);
        string list = Text(await Call(client, McpTools.UiTree, new() { ["control"] = "#List", ["properties"] = new[] { "Offset" } }));
        Assert.DoesNotContain("Offset=0, 0", list, StringComparison.Ordinal);
        Assert.EndsWith("[out of view]", list.Split('\n').Single(l => l.Contains("\"Item 1\"", StringComparison.Ordinal)), StringComparison.Ordinal);

        JsonElement failed = Assert.Single((await Call(client, McpTools.CodeProblems, new() { ["bindings"] = true })).EnumerateArray());
        Assert.Equal(("TextBlock#Caption", "Nmae", "Name"), (failed.GetProperty("control").GetString(), failed.GetProperty("path").GetString(),
            failed.GetProperty("nearest").EnumerateArray().Single().GetString()));
        Assert.Equal(AppXamlPlace("Nmae"), failed.GetProperty("place").GetString());

        Assert.Contains("TextBlock#ProjectName", Text(await Call(client, McpTools.UiTree, new() { ["app"] = "ide", ["filter"] = "#ProjectName" })), StringComparison.Ordinal);

        // The tools say so once the app has ended, a moment after Stop.
        await Call(client, McpTools.RunStop);
        CallToolResult gone = null!;
        await Waiting.UntilAsync(async () => (gone = await Result(client, McpTools.UiTree)).IsError == true, TimeSpan.FromSeconds(10), Cancel, TimeSpan.FromMilliseconds(200));
        Assert.True(gone.IsError, "The tree of an app that has ended was answered");
        Assert.Contains("AgentApp has ended", Text(gone), StringComparison.Ordinal);

        JsonElement undrawn = (await Call(client, McpTools.RunProfile, new() { ["arguments"] = "--quit-at-once" })).GetProperty("frames");
        Assert.True(undrawn.GetProperty("count").GetInt32() == 0 && undrawn.GetProperty("why").GetString() is { Length: > 0 },
            $"The profile of an Avalonia app that drew nothing did not say why it has no frames: {undrawn}");
        JsonElement profiled = await Call(client, McpTools.RunProfile, new() { ["arguments"] = "--quit-once-drawn" });
        JsonElement frames = profiled.GetProperty("frames");
        Assert.True(frames.GetProperty("count").GetInt32() > 0, $"The profile of an Avalonia app has no frames: {frames}");
        string[] places = [.. frames.GetProperty("heaviest").EnumerateArray().Select(c => c.TryGetProperty("xaml", out JsonElement at) ? at.GetString() : null).OfType<string>()];
        Assert.NotEmpty(places);
        Assert.All(places, place => Assert.True(place.StartsWith("MainWindow.axaml:", StringComparison.Ordinal),
            $"A control's XAML place is {place}, not the folder's MainWindow.axaml and a line, as every other path a tool gives"));
        // At the editor's lines, though XamlIl's run one on below the window's lone '\r'.
        string[] lines = File.ReadAllText(Path.Combine(appFolder, "MainWindow.axaml")).Split('\n');
        (string Control, string Place)[] named = [.. frames.GetProperty("heaviest").EnumerateArray()
            .Where(c => c.GetProperty("control").GetString()!.Contains('#', StringComparison.Ordinal) && c.TryGetProperty("xaml", out _))
            .Select(c => (c.GetProperty("control").GetString()!, c.GetProperty("xaml").GetString()!))];
        Assert.NotEmpty(named);
        Assert.All(named, c => Assert.True(lines[int.Parse(c.Place.Split(':')[1], CultureInfo.InvariantCulture) - 1].Contains($"x:Name=\"{c.Control.Split('#')[1]}\"", StringComparison.Ordinal),
            $"{c.Control}'s XAML place is {c.Place}, not its element's line"));
        JsonElement[] types = [.. frames.GetProperty("types").EnumerateArray()];
        Assert.Contains(types, t => t.GetProperty("type").GetString() == "TextBlock" && t.GetProperty("controlCount").GetInt32() >= 4
            && t.GetProperty("controls").EnumerateArray().Any(c => c.GetProperty("control").GetString()!.StartsWith("TextBlock#", StringComparison.Ordinal)));
        Assert.All(types, t => Assert.True(t.GetProperty("measures").GetInt32() + t.GetProperty("arranges").GetInt32() > 0, $"A type with no layout is listed: {t}"));
        JsonElement longest = frames.GetProperty("longest");
        Assert.True(longest.GetProperty("durationMs").GetDouble() == frames.GetProperty("longestMs").GetDouble(),
            $"The longest frame is not the one the frames say: {frames}");
    }

    /// <summary>A secret in a field of the app reaches the agent by none of its tools: not where it is typed, in the tree, in
    /// the field's properties, nor in a picture, where its place is one plain colour; and the picture is whole again without it.</summary>
    private async Task A_connection_string_the_app_shows_is_masked_in_its_words_and_painted_over_in_its_picture(McpClient client)
    {
        const string Kept = "hunter2secret";
        Assert.True(await Colours() > 1, "The name box is drawn as one plain colour before it shows a secret, so its picture can't show it painted over");
        string typed = Text(await Call(client, McpTools.UiUse, new() { ["action"] = "type", ["control"] = "#NameBox", ["text"] = $"Server=db;Password={Kept}", ["replace"] = true }));
        string tree = Text(await Call(client, McpTools.UiTree, new() { ["templates"] = true, ["properties"] = new[] { "Text" } }));
        string details = Text(await Call(client, McpTools.UiElement, new() { ["control"] = "#NameBox" }));
        Assert.All([typed, tree, details], said =>
        {
            Assert.Contains("Server=db", said, StringComparison.Ordinal);
            Assert.DoesNotContain(Kept, said, StringComparison.Ordinal);
        });
        Assert.Equal(1, await Colours());
        await Call(client, McpTools.UiUse, new() { ["action"] = "type", ["control"] = "#NameBox", ["text"] = "Ada", ["replace"] = true });
        Assert.True(await Colours() > 1, "The name box is still painted over once it shows no secret");

        async Task<int> Colours()
        {
            CallToolResult picture = await Result(client, McpTools.UiShow, new() { ["element"] = "#NameBox" });
            using SkiaSharp.SKBitmap drawn = SkiaSharp.SKBitmap.Decode(Assert.Single(picture.Content.OfType<ImageContentBlock>()).DecodedData.ToArray());
            return drawn.Pixels.Distinct().Count();
        }
    }

    /// <summary>An agent presses each key a US keyboard types other than a letter or digit by the character it types, as the
    /// keymap and a screenshot's --key read one: into the app's text box each types its character, a shifted one Shift's, and
    /// held with Ctrl the app hears Ctrl with the key that character is on, ctrl+/ the slash key.</summary>
    private async Task An_agent_presses_each_punctuation_key_by_its_character_typing_it_and_held_with_ctrl_the_app_hears_ctrl_with_that_key(McpClient client)
    {
        JsonElement ran = await Call(client, McpTools.RunStart, new() { ["waitSeconds"] = 3600 });
        Assert.True(ran.GetProperty("stillRunning").GetBoolean(), $"The app ended as it started: {ran}");

        const string Typed = "/;'[]\\=`,.-?:\"{}|+~<>_";
        string pressed = Text(await Call(client, McpTools.UiUse, new() { ["action"] = "key", ["control"] = "#NameBox", ["keys"] = string.Join(' ', Typed.Select(c => c.ToString())) }));
        Assert.True(pressed.Contains($"it shows \"{Typed}\"", StringComparison.Ordinal), $"The punctuation keys pressed by their characters typed something else: {pressed}");

        (string Key, string Physical)[] keys = [("/", "Slash"), (";", "Semicolon"), ("'", "Quote"), ("[", "BracketLeft"), ("]", "BracketRight"),
            ("\\", "Backslash"), ("=", "Equal"), ("`", "Backquote"), (",", "Comma"), (".", "Period"), ("-", "Minus")];
        string held = Text(await Call(client, McpTools.UiUse, new() { ["action"] = "key", ["control"] = "#NameBox", ["keys"] = string.Join(' ', keys.Select(k => "ctrl+" + k.Key)) }));
        string heard = Text(await Call(client, McpTools.UiTree, new() { ["control"] = "#Greeting" }));
        string expected = "Pressed " + string.Join(' ', keys.Select(k => "Control+" + k.Physical));
        Assert.True(heard.Contains($"\"{expected}\"", StringComparison.Ordinal), $"Ctrl with each punctuation key ({held}) reached the app as other keys: {heard}");
        await Call(client, McpTools.RunStop);
    }

    /// <summary>What the Live Visual Tree and the editor give a person debugging the app, given an agent: debug_start back
    /// once the app's UI is up; a click into a breakpoint told at once where it stopped; a button's properties with where each
    /// value came from and its styles with why each applies or not; Break When Value Changes on the counter's text, which a
    /// click stops where the code-behind sets it; the binding values the window's XAML shows at that stop; and, debugged again,
    /// a failed binding stopping it with XAML Binding Errors on, and running on with it off.</summary>
    private async Task An_agent_debugging_an_avalonia_app_clicks_into_a_breakpoint_reads_a_controls_sources_and_styles_breaks_where_a_property_changes_and_on_a_failed_binding(McpClient client)
    {
        // The app never stops by itself, so debug_start must come back once its UI is up: an hour's wait would outlast the call's limit.
        JsonElement started = await Call(client, McpTools.DebugStart, new() { ["waitSeconds"] = 3600 });
        Assert.True(started.GetProperty("status").GetString()!.Contains("its UI up", StringComparison.Ordinal), $"debug_start came back from an app that never stops saying: {started}");
        Assert.Single(AppTreeWindows.Of(Text(await Call(client, McpTools.UiTree, new() { ["depth"] = 0 }))));

        // Set while the app runs; the click must say where it stopped, as the paused app cannot say what the click did.
        int counted = Debuggees.Line("AgentApp", "MainWindow.axaml.cs", "clicks++;");
        await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "MainWindow.axaml.cs", ["line"] = counted });
        string clicked = Text(await Call(client, McpTools.UiUse, new() { ["action"] = "click", ["control"] = "#Count" }));
        Assert.Contains($"and that paused the program (breakpoint) at MainWindow.axaml.cs:{counted}:", clicked, StringComparison.Ordinal);
        JsonElement stopped = await Call(client, McpTools.DebugState);
        Assert.Equal("paused", stopped.GetProperty("state").GetString());
        string[] frames = [.. stopped.GetProperty("frames").EnumerateArray().Select(f => f.GetString()!)];
        Assert.True(frames[0].Contains($"MainWindow.axaml.cs:{counted}", StringComparison.Ordinal) && frames.Length < 8
            && frames.Any(f => f.Contains(" frames of ", StringComparison.Ordinal) && f.Contains("Avalonia.", StringComparison.Ordinal)),
            $"The stop's frames, for an agent:\n{string.Join('\n', frames)}");
        await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "MainWindow.axaml.cs", ["line"] = counted, ["remove"] = true });
        await Call(client, McpTools.DebugStep, new() { ["kind"] = "continue", ["waitSeconds"] = 1 });
        Assert.Contains("\"Clicked once\"", Text(await Call(client, McpTools.UiTree, new() { ["control"] = "#Counter" })), StringComparison.Ordinal);

        JsonElement button = await Call(client, McpTools.UiElement, new() { ["control"] = "#Count" });
        Assert.Equal("Button", button.GetProperty("type").GetString());
        Assert.Equal(AppXamlPlace("Button x:Name=\"Count\""), button.GetProperty("xaml").GetString());
        JsonElement content = Assert.Single(button.GetProperty("properties").EnumerateArray(), p => p.GetProperty("name").GetString() == "Content");
        Assert.Equal(("\"Count\"", "Local"), (content.GetProperty("value").GetString(), content.GetProperty("source").GetString()));
        JsonElement[] styles = [.. button.GetProperty("styles").EnumerateArray()];
        Assert.True(styles.Any(s => s.GetProperty("applies").GetBoolean()) && styles.Any(s => !s.GetProperty("applies").GetBoolean()
            && s.GetProperty("whyNot").GetString() == "`:pressed` is not active on it"), $"The button's styles do not say which apply and why not: {button.GetProperty("styles")}");
        Assert.DoesNotContain(button.GetProperty("properties").EnumerateArray(), p => p.GetProperty("source").GetString() == "Default");

        JsonElement watched = Assert.Single((await Call(client, McpTools.DebugBreakpoint, new() { ["control"] = "#Counter", ["property"] = "Text" })).EnumerateArray());
        Assert.Equal("Text on TextBlock#Counter", watched.GetProperty("property").GetString());
        Assert.True((await Call(client, McpTools.UiElement, new() { ["control"] = "#Counter", ["properties"] = "Text" })).GetProperty("properties").EnumerateArray()
            .Any(p => p.GetProperty("name").GetString() == "Text" && p.TryGetProperty("breakpoint", out JsonElement marked) && marked.GetBoolean()),
            "The counter's details do not mark its watched text");
        // What a call doesn't name of it stays as it was (#4178).
        Dictionary<string, object?> counter = new() { ["control"] = watched.GetProperty("control").GetString(), ["property"] = "Text" };
        await Call(client, McpTools.DebugBreakpoint, new(counter) { ["hitCondition"] = ">=50", ["logMessage"] = "traced", ["suspend"] = false });
        foreach (bool enabled in (bool[])[false, true])
        {
            JsonElement turned = Assert.Single((await Call(client, McpTools.DebugBreakpoint, new(counter) { ["enabled"] = enabled })).EnumerateArray());
            Assert.Equal((enabled, ">=50", "traced", false), (turned.GetProperty("enabled").GetBoolean(), turned.GetProperty("hitCondition").GetString(), turned.GetProperty("logMessage").GetString(), turned.GetProperty("suspend").GetBoolean()));
        }
        await Call(client, McpTools.DebugBreakpoint, new(counter) { ["hitCondition"] = string.Empty, ["logMessage"] = string.Empty, ["suspend"] = true });
        clicked = Text(await Call(client, McpTools.UiUse, new() { ["action"] = "click", ["control"] = "#Count" }));
        Assert.True(clicked.Contains("and that paused the program", StringComparison.Ordinal) && clicked.Contains($"at MainWindow.axaml.cs:{counted + 1}:", StringComparison.Ordinal),
            $"The click did not stop where the code-behind sets the watched text: {clicked}");

        await Call(client, McpTools.IdeOpen, new() { ["path"] = "MainWindow.axaml" });
        JsonElement stop = await Call(client, McpTools.DebugState);
        string[] values = stop.TryGetProperty("bindingValues", out JsonElement shown) ? [.. shown.EnumerateArray().Select(v => v.GetString()!)] : [];
        string caption = string.Join(':', AppXamlPlace("x:Name=\"Caption\"").Split(':')[..2]);
        string who = string.Join(':', AppXamlPlace("x:Name=\"Who\"").Split(':')[..2]);
        Assert.True(values.Contains($"{who}: Text: \"Ada\"") && values.Any(v => v.StartsWith($"{caption}: Text: binding failed at Nmae: ", StringComparison.Ordinal)),
            $"The binding values at the stop are not those the editor shows: {stop}");

        // By the breakpoint's own id for its element, since the paused app answers no query.
        await Call(client, McpTools.DebugBreakpoint, new(counter) { ["remove"] = true });
        Assert.DoesNotContain((await Call(client, McpTools.DebugState, new() { ["of"] = "breakpoints" })).EnumerateArray(), b => b.TryGetProperty("property", out _));
        await Call(client, McpTools.DebugStep, new() { ["kind"] = "continue", ["waitSeconds"] = 1 });
        Assert.Contains("\"Clicked 2 times\"", Text(await Call(client, McpTools.UiTree, new() { ["control"] = "#Counter" })), StringComparison.Ordinal);
        await Call(client, McpTools.RunStop);

        JsonElement on = Assert.Single((await Call(client, McpTools.DebugBreakpoint, new() { ["bindingErrors"] = true })).EnumerateArray(), b => b.TryGetProperty("bindingErrors", out _));
        Assert.True(on.GetProperty("enabled").GetBoolean(), $"XAML Binding Errors is not on: {on}");
        JsonElement failed = await Call(client, McpTools.DebugStart);
        Assert.True(failed.GetProperty("state").GetString() == "paused"
            && failed.GetProperty("locals").EnumerateArray().Any(l => l.GetProperty("name").GetString() == "$bindingError" && l.GetProperty("value").GetString()!.Contains("Nmae", StringComparison.Ordinal)),
            $"The misspelt binding did not stop the app with XAML Binding Errors on: {failed}");
        // At the editor's line, which XamlIl's runs one past below the window's lone '\r'.
        int reference = failed.GetProperty("locals").EnumerateArray().First(l => l.GetProperty("name").GetString() == "$bindingError").GetProperty("reference").GetInt32();
        JsonElement xaml = Assert.Single((await Call(client, McpTools.DebugState, new() { ["reference"] = reference })).EnumerateArray(), m => m.GetProperty("name").GetString() == "Xaml");
        Assert.Equal($"\"{AppXamlPlace("TextBlock x:Name=\"Caption\"")}\"", xaml.GetProperty("value").GetString());
        JsonElement off = Assert.Single((await Call(client, McpTools.DebugBreakpoint, new() { ["bindingErrors"] = true, ["remove"] = true })).EnumerateArray(), b => b.TryGetProperty("bindingErrors", out _));
        Assert.False(off.GetProperty("enabled").GetBoolean(), $"XAML Binding Errors is still on: {off}");
        Assert.Equal("running", (await Call(client, McpTools.DebugStep, new() { ["kind"] = "continue", ["waitSeconds"] = 2 })).GetProperty("state").GetString());
        await Call(client, McpTools.RunStop);
    }

    /// <summary>An agent stopped in the app's click handler by its breakpoint steps over, deletes the breakpoint and steps on
    /// out of the handler: the app runs on, the click's handling done, never stopped in Passenger's inspector, whose code made
    /// the click and which is never the app's own code to Just My Code (#1891), nor at its next click, which the window's
    /// loop, managed code with the app's Main below it, hands the handler as it did the first (#1899).</summary>
    private async Task An_agent_stepping_out_of_a_click_handler_it_clicked_into_is_never_stopped_in_passengers_inspector(McpClient client)
    {
        JsonElement started = await Call(client, McpTools.DebugStart, new() { ["waitSeconds"] = 3600 });
        Assert.True(started.GetProperty("status").GetString()!.Contains("its UI up", StringComparison.Ordinal), $"debug_start came back from an app that never stops saying: {started}");
        int counted = Debuggees.Line("AgentApp", "MainWindow.axaml.cs", "clicks++;");
        await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "MainWindow.axaml.cs", ["line"] = counted });
        string clicked = Text(await Call(client, McpTools.UiUse, new() { ["action"] = "click", ["control"] = "#Count" }));
        Assert.Contains($"and that paused the program (breakpoint) at MainWindow.axaml.cs:{counted}:", clicked, StringComparison.Ordinal);
        JsonElement stepped = await Call(client, McpTools.DebugStep);
        Assert.StartsWith($"MainWindow.axaml.cs:{counted + 1}:", stepped.GetProperty("location").GetString(), StringComparison.Ordinal);
        await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "MainWindow.axaml.cs", ["line"] = counted, ["remove"] = true });

        // To the handler's closing brace, then out of it.
        stepped = await Call(client, McpTools.DebugStep);
        Assert.StartsWith($"MainWindow.axaml.cs:{counted + 2}:", stepped.GetProperty("location").GetString(), StringComparison.Ordinal);
        stepped = await Call(client, McpTools.DebugStep, new() { ["waitSeconds"] = 2 });
        Assert.True(stepped.GetProperty("state").GetString() == "running", $"The step out of the click handler stopped the app again: {stepped}\n{StepsLogged()}");
        Assert.Contains("\"Clicked once\"", Text(await Call(client, McpTools.UiTree, new() { ["control"] = "#Counter" })), StringComparison.Ordinal);
        string again = Text(await Call(client, McpTools.UiUse, new() { ["action"] = "click", ["control"] = "#Count" }));
        Assert.True(!again.Contains("paused", StringComparison.Ordinal), $"The next click paused the app in the handler stepped off before: {again}\n{StepsLogged()}");
        Assert.Contains("\"Clicked 2 times\"", Text(await Call(client, McpTools.UiTree, new() { ["control"] = "#Counter" })), StringComparison.Ordinal);
        await Call(client, McpTools.RunStop);
    }

    /// <summary>The engine's log from the last step it was asked for on: what its steppers did.</summary>
    private string StepsLogged()
    {
        string log = Ui.Shared(EngineLog);
        return $"The engine's log from the last step on:\n{log[Math.Max(0, log.LastIndexOf("StepOver on thread", StringComparison.Ordinal))..]}";
    }

    /// <summary>On the person's window an agent asks before its first click or key in their app, and apart before its first
    /// in Passenger itself, which the app's Allow for This Session never covers; once allowed both still never answers the
    /// questions Passenger asks the person for it, nor reaches Settings; the window,
    /// closed, goes at once, held by nothing the inspector of Passenger's own windows started in the agent's call (#1445).
    /// Passenger's own windows are inspected once a process, so this is the run's one test of them in the test process itself.</summary>
    private void An_agent_on_the_persons_window_is_asked_before_it_first_clicks_or_presses_keys_in_their_avalonia_app_or_in_passenger()
    {
        WeakReference<MainWindow> weak = AskedAndAnswered();
        // Avalonia's tooltip service keeps the last control it showed a tip over (the agent clicked one) until the pointer moves on.
        Window elsewhere = new() { Width = 200, Height = 100 };
        elsewhere.Show();
        elsewhere.MouseMove(new Avalonia.Point(50, 50));
        Ui.Settle();
        elsewhere.Close();
        Ui.Collected(weak, "the window an agent inspected Passenger's own windows in to be let go once closed: held by the inspection the agent's call "
            + "started, which lasts the process, that window would be kept for as long as the process ran", TimeSpan.FromSeconds(30));
    }

    /// <summary>The test's window, an agent's clicks and keys asked of the person and answered, then closed: held only weakly here.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private WeakReference<MainWindow> AskedAndAnswered()
    {
        MainWindow window = AgentsWindow(appFolder, languageServer: false);
        McpClient? client = null;
        SettingsDialog? shown = null;
        try
        {
            Ui.Launched(window, window.RunAsync(), "the app to build and start", TimeSpan.FromMinutes(4));
            client = Await(Waiting.Apart(() => Start(["--mcp-attach", ProcessId])), "the agent attaching");
            McpClient agent = client;

            Assert.Contains("Button#Count", Text(Await(Waiting.Apart(() => Call(agent, McpTools.UiTree, new() { ["filter"] = "#Count" })), "the app's tree")), StringComparison.Ordinal);
            Assert.Empty(Questions(window));

            Task<JsonElement> clicking = Waiting.Apart(() => Call(agent, McpTools.UiUse, new() { ["action"] = "click", ["control"] = "#Count" }));
            Window asked = Question(window, "the question for the agent's click");
            Assert.Equal(WantsTo(McpTools.UiUse, "click"), asked.Title);
            Press(asked, McpWords.AllowUntilClose.English);
            Assert.StartsWith("Clicked Button#Count", Text(Await(clicking, "the click")), StringComparison.Ordinal);
            Assert.Contains("\"Clicked once\"", Text(Await(Waiting.Apart(() => Call(agent, McpTools.UiTree, new() { ["control"] = "#Counter" })), "the counter")), StringComparison.Ordinal);

            TextBlock project = window.FindControl<TextBlock>("ProjectName")!;
            // The tree names an element by its type, #name, any .classes, then its text.
            Assert.Matches($"TextBlock#ProjectName(\\.[\\w-]+)* \"{System.Text.RegularExpressions.Regex.Escape(project.Text!)}\"",
                Text(Await(Waiting.Apart(() => Call(agent, McpTools.UiTree, new() { ["app"] = "ide", ["filter"] = "#ProjectName" })), "Passenger's tree")));
            // Input to Passenger's own windows is asked apart from the app's, which the session allows.
            Task<JsonElement> clickingOwn = Waiting.Apart(() => Call(agent, McpTools.UiUse, new() { ["action"] = "click", ["app"] = "ide", ["control"] = "#RunConfigButton" }));
            Window own = Question(window, "the question for the agent's click in Passenger's windows");
            Assert.True(own.Title == WantsTo(McpTools.UiUse, "click") && Texts(own).Contains(McpWords.InOwnWindows.English),
                $"The question for the agent's click in Passenger's windows said: {string.Join(" | ", Texts(own))}");
            Press(own, McpWords.AllowUntilClose.English);
            Await(clickingOwn, "the click on Passenger's run configurations");
            Dictionary<string, object?> menu = new() { ["app"] = "ide", ["filter"] = "MenuItem \"AgentApp\"" };
            Assert.Contains("MenuItem \"AgentApp\"", Text(Await(Waiting.Apart(() => Call(agent, McpTools.UiTree, menu)), "the run configurations' menu")), StringComparison.Ordinal);
            // Its keys are another kind of the tool's work, asked about by themselves.
            Task<CallToolResult> escaping = Waiting.Apart(() => Result(agent, McpTools.UiUse, new() { ["action"] = "key", ["app"] = "ide", ["keys"] = "Escape" }));
            Window keys = Question(window, "the question for the agent's keys");
            Assert.Equal(WantsTo(McpTools.UiUse, "key"), keys.Title);
            Press(keys, McpWords.AllowUntilClose.English);
            string escaped = Text(Await(escaping, "Escape in the menu"));
            string after = Text(Await(Waiting.Apart(() => Call(agent, McpTools.UiTree, menu)), "the menu closed"));
            Assert.True(after.StartsWith("Nothing in Passenger matches", StringComparison.Ordinal), $"Escape ({escaped}) left the menu open: {after}");

            Task<CallToolResult> building = Waiting.Apart(() => Result(agent, McpTools.ProjectBuild));
            Window question = Question(window, "the question for the agent's build");
            CallToolResult clicked = Await(Waiting.Apart(() => Result(agent, McpTools.UiUse,
                new() { ["action"] = "click", ["app"] = "ide", ["window"] = nameof(AgentToolDialog), ["control"] = $"Button \"{McpWords.AllowOnce.English}\"" })),
                "the agent's click on the question's Allow Once");
            Assert.True(clicked.IsError == true && Text(clicked).Contains("only they answer it", StringComparison.Ordinal),
                $"The agent's click on the question its own build waits on was answered: {Text(clicked)}");
            CallToolResult entered = Await(Waiting.Apart(() => Result(agent, McpTools.UiUse, new() { ["action"] = "key", ["app"] = "ide", ["window"] = nameof(AgentToolDialog), ["keys"] = "Enter" })),
                "the agent's Enter in the question");
            Assert.True(entered.IsError == true && Text(entered).Contains("only they answer it", StringComparison.Ordinal),
                $"The agent's Enter in the question its own build waits on was answered: {Text(entered)}");
            Assert.True(question.IsVisible && !building.IsCompleted, "The question the agent's build waits on was answered by the agent's own input");
            Press(question, "Deny");
            Assert.Contains($"did not allow {McpTools.ProjectBuild}", Text(Await(building, "the build the person denied")), StringComparison.Ordinal);

            shown = window.ShowSettings();
            Ui.Settle();
            CallToolResult set = Await(Waiting.Apart(() => Result(agent, McpTools.UiUse, new() { ["action"] = "click", ["app"] = "ide", ["window"] = "SettingsDialog", ["x"] = 20, ["y"] = 20 })),
                "the agent's click in Settings");
            Assert.True(set.IsError == true && Text(set).Contains("Settings is the person's alone", StringComparison.Ordinal),
                $"The agent's click in Settings was answered: {Text(set)}");
        }
        finally
        {
            shown?.Close();
            if (client is { } going)
            {
                Gone(going);
            }
            window.Runner.Stop();
            WaitFor(() => !window.Runner.IsRunning, "the app stopped");
            window.Close();
        }
        Ui.Settle();
        return new WeakReference<MainWindow>(window);
    }

    /// <summary>Where some text begins in the app's window XAML as a tool names a place: "MainWindow.axaml:line:column", from
    /// one, as the editor counts lines (at each '\n' alone).</summary>
    private string AppXamlPlace(string find)
    {
        string text = File.ReadAllText(Path.Combine(appFolder, "MainWindow.axaml"));
        int at = text.IndexOf(find, StringComparison.Ordinal);
        return $"MainWindow.axaml:{text.AsSpan(0, at).Count('\n') + 1}:{at - text.LastIndexOf('\n', at)}";
    }

    /// <summary>An agent on a window debugging two Avalonia apps at once (<see cref="DebuggedAppsTests"/>' pair): its app tools act
    /// on the app of the Debug tab it names, by the name debug_state lists, else on the chosen tab's; the failed bindings it
    /// reads name the program each failed in.</summary>
    private void An_agents_app_tools_read_the_app_of_the_debug_tab_it_names_and_the_chosen_tabs_by_default()
    {
        string apps = TestFolders.Create("apps-");
        DeleteAtEnd(apps);
        Restore.Run(DebuggedAppsTests.WriteTo(apps));
        MainWindow window = AgentsWindow(apps, languageServer: false);
        DebuggedAppsTests.Debug(window, "BindingErrorsApp", "Caption");
        DebuggedAppsTests.Debug(window, "LiveTreeApp", "Delete");
        McpClient client = Await(Waiting.Apart(() => Start(["--mcp-attach", ProcessId])), "the agent attaching");
        try
        {
            string chosen = Text(Unasked(window, client, McpTools.UiTree));
            Assert.True(chosen.Contains("Delete", StringComparison.Ordinal) && !chosen.Contains("Caption", StringComparison.Ordinal),
                $"The agent's ui_tree naming no app was not the chosen tab's, LiveTreeApp's: {chosen}");
            string named = Text(Unasked(window, client, McpTools.UiTree, new() { ["app"] = "BindingErrorsApp" }));
            Assert.True(named.Contains("Caption", StringComparison.Ordinal) && !named.Contains("Delete", StringComparison.Ordinal),
                $"The agent's ui_tree naming BindingErrorsApp was not that app's: {named}");
            JsonElement failures = Unasked(window, client, McpTools.CodeProblems, new() { ["bindings"] = true });
            Assert.True(failures.EnumerateArray().Any(f => f.GetProperty("app").GetString() == "BindingErrorsApp" && f.GetProperty("path").GetString() == "Nmae"),
                $"The first app's failed binding was not listed under its name: {failures}");
            Assert.StartsWith("Stopped", Unasked(window, client, McpTools.RunStop).GetString());
            WaitFor(() => !window.Debugger.IsDebugging, "both apps to end");
        }
        finally
        {
            Gone(client);
            window.Close();
        }
    }
}
