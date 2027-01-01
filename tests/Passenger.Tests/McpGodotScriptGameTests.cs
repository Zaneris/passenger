using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Passenger.App.Mcp;
using Passenger.Core;
using Passenger.Dap;

namespace Passenger.Tests;

/// <summary>An agent debugging a Godot game of GDScript alone: ui_tree, refused before it runs, names such a game among
/// those it reaches, and reaches it once it does; a script it edits (and so saves) reloads in the game, which then says the
/// edit's words, and run_hot_reload answers that Godot reloads each script as it is saved, with nothing else to apply, not that
/// Hot Reload is off; a click stopping at a breakpoint is said so at once; a condition holds as the game's own if reads it,
/// and a hit count counts the hits it held on, as every debugger's does. Godot runs headless, its user folders the test's; without a Godot 4 it skips saying why. Debugged, so run alone.</summary>
[Collection(ProcessAlone.Name)]
public sealed class McpGodotScriptGameTests : McpRig
{
    /// <summary>The scene's one node's script: each frame counts, and every tenth says its word and the count.</summary>
    private const string Ticker = "extends Node\n\nvar counter := 0\n\n\nfunc _process(_delta: float) -> void:\n\tcounter += 1\n"
        + "\tif counter % 10 == 0:\n\t\tprint(\"tick \", counter)\n";

    private readonly string folder = PathNames.Canonical(TestFolders.Create("godot-mcp-scripts-"));

    private readonly GodotFound? godot = GodotExecutables.Find(null);

    public McpGodotScriptGameTests()
    {
        Assert.SkipWhen(godot is not { WhyNotScripts: null }, godot is null ? "No Godot was found (GODOT, the PATH, Applications): install Godot 4 to run these tests"
            : $"The Godot found cannot run a Godot 4 game: {godot.WhyNotScripts}");
        File.WriteAllText(Path.Combine(folder, "project.godot"), "; Engine configuration file.\nconfig_version=5\n\n[application]\n\nconfig/name=\"Ticker\"\n"
            + "run/main_scene=\"res://main.tscn\"\nconfig/features=PackedStringArray(\"4.7\")\n");
        File.WriteAllText(Path.Combine(folder, "main.tscn"), "[gd_scene load_steps=2 format=3]\n\n[ext_resource type=\"Script\" path=\"res://ticker.gd\" id=\"1\"]\n\n"
            + "[node name=\"Main\" type=\"Node\"]\nscript = ExtResource(\"1\")\n");
        File.WriteAllText(Path.Combine(folder, "ticker.gd"), Ticker);
        DeleteAtEnd(folder);
        DeleteAtEnd(folder + "-home");
    }

    /// <summary>An agent debugging a GDScript game as one flow, every step needing Godot 4, each in an instance of its
    /// own: a script saved in a debugged game reloading, typing into a label refused and a click stopping at a
    /// breakpoint said so, a conditional breakpoint holding as the game's own if reads it, a hit count counting only
    /// the hits its condition held on, and GUT's tests run as the folder opens.</summary>
    [Fact]
    public async Task An_agent_debugs_a_GDScript_game_its_breakpoints_holding_as_the_game_reads_them_and_saved_scripts_reloading()
    {
        await Flow.StepApartAsync("a script saved in a debugged game of GDScript alone reloads and hot reload says saved scripts reload", () => new McpGodotScriptGameTests(), t => t.A_script_saved_in_a_debugged_game_of_GDScript_alone_reloads_and_hot_reload_says_saved_scripts_reload());
        await Flow.StepApartAsync("typing into a label is refused a click that stops at a breakpoint says so and set next statement says its debugger has none", () => new McpGodotScriptGameTests(), t => t.Typing_into_a_label_is_refused_a_click_that_stops_at_a_breakpoint_says_so_and_set_next_statement_says_its_debugger_has_none());
        await Flow.StepApartAsync("a conditional breakpoint holds as the games own if reads its value", () => new McpGodotScriptGameTests(), t => t.A_conditional_breakpoint_holds_as_the_games_own_if_reads_its_value());
        await Flow.StepApartAsync("a hit count counts the hits its condition held on through an edit of its message logged as every debugger logs it", () => new McpGodotScriptGameTests(), t => t.A_hit_count_counts_the_hits_its_condition_held_on_through_an_edit_of_its_message_logged_as_every_debugger_logs_it());
        await Flow.StepApartAsync("tests run as the folder opens runs a gut test extending the projects own test class", () => new McpGodotScriptGameTests(), t => t.Tests_run_as_the_folder_opens_runs_a_gut_test_extending_the_projects_own_test_class());
    }

    /// <summary>An agent's input into a GDScript game as one flow, every step needing Godot 4, each in an instance of
    /// its own: input aimed at a second window going to it, keys reaching the main window past a second one holding the
    /// focus, keys aimed past an exclusive window said to have gone to it, punctuation typed by its characters and
    /// heard with Ctrl, and ui_tree running no script's getter.</summary>
    [Fact]
    public async Task An_agents_input_reaches_the_GDScript_games_window_it_aims_at_and_its_tree_runs_no_script_getter()
    {
        await Flow.StepApartAsync("input aimed at a second window goes to it by control and by a point of the window named", () => new McpGodotScriptGameTests(), t => t.Input_aimed_at_a_second_window_goes_to_it_by_control_and_by_a_point_of_the_window_named());
        await Flow.StepApartAsync("keys aimed at the main window reach it past a second window holding the focus", () => new McpGodotScriptGameTests(), t => t.Keys_aimed_at_the_main_window_reach_it_past_a_second_window_holding_the_focus());
        await Flow.StepApartAsync("keys aimed past an exclusive window are said to have gone to it", () => new McpGodotScriptGameTests(), t => t.Keys_aimed_past_an_exclusive_window_are_said_to_have_gone_to_it());
        await Flow.StepApartAsync("punctuation keys pressed by their characters type them into a games text box and with ctrl are heard by their keys", () => new McpGodotScriptGameTests(), t => t.Punctuation_keys_pressed_by_their_characters_type_them_into_a_games_text_box_and_with_ctrl_are_heard_by_their_keys());
        await Flow.StepApartAsync("app tree runs no getter of a script and keeps its text and app details says what it ran", () => new McpGodotScriptGameTests(), t => t.App_tree_runs_no_getter_of_a_script_and_keeps_its_text_and_app_details_says_what_it_ran());
    }

    private async Task A_script_saved_in_a_debugged_game_of_GDScript_alone_reloads_and_hot_reload_says_saved_scripts_reload()
    {
        await using McpClient client = await Start(["--mcp", folder], languageServer: false,
            environment: new() { [Passenger.App.Godot.GodotUserFolders.HomeVariable] = folder + "-home" });
        CallToolResult none = await Result(client, McpTools.UiTree);
        Assert.True(none.IsError == true && Text(none).Contains("a Godot 4 game in C# or GDScript", StringComparison.Ordinal),
            $"ui_tree with no game running did not name a game of GDScript among those it reaches: {Text(none)}");
        await Call(client, McpTools.DebugStart, new() { ["configuration"] = "Ticker", ["waitSeconds"] = 60 });
        await Until(async () => Text(await Call(client, McpTools.RunOutput)).Contains("tick 20", StringComparison.Ordinal), "the game to say its word");
        Assert.Contains("#Main", Text(await Call(client, McpTools.UiTree, new() { ["depth"] = 1 })), StringComparison.Ordinal);

        await Call(client, McpTools.CodeEdit, new() { ["path"] = "ticker.gd", ["oldText"] = "print(\"tick \", counter)", ["newText"] = "print(\"edited \", counter)" });
        await Until(async () => Text(await Call(client, McpTools.RunOutput)).Contains("edited ", StringComparison.Ordinal), "the game to say the saved edit's words");

        JsonElement reload = await Call(client, McpTools.RunHotReload);
        string said = reload.GetProperty("said").GetString()!;
        Assert.True(reload.GetProperty("result").GetString() == "nothingToApply" && said.Contains("as it is saved", StringComparison.Ordinal)
            && !said.Contains("Hot Reload when debugging off", StringComparison.Ordinal),
            $"run_hot_reload on a game whose saved script had reloaded did not say that saved scripts reload: {reload}");
        await Call(client, McpTools.RunStop);
    }

    /// <summary>Waits until the game's scene tree holds a node (<paramref name="node"/>, its id's end), <paramref name="what"/>
    /// saying what it is; a game that ended first never shows it, and fails the test at once with what it wrote.</summary>
    private async Task ShowsAsync(McpClient client, string node, string what)
    {
        await Until(async () =>
        {
            if (await Result(client, McpTools.UiTree) is { IsError: not true } tree)
            {
                return Text(tree).Contains(node, StringComparison.Ordinal);
            }
            JsonElement debugged = await Call(client, McpTools.DebugState);
            // No state is given once the session is over.
            Assert.True(debugged.TryGetProperty("state", out JsonElement state) && state.ValueKind == JsonValueKind.String,
                $"The game ended before it showed {what}: {debugged}. It wrote: {Text(await Result(client, McpTools.RunOutput))}");
            return false;
        }, what);
    }

    /// <summary>A scene of a button whose script counts each press.</summary>
    private const string Presses = "extends Node2D\n\nvar count := 0\n\nfunc _ready() -> void:\n\t$Button.pressed.connect(_on_pressed)\n\n"
        + "func _on_pressed() -> void:\n\tcount += 1\n\tprint(\"pressed \", count)\n";

    /// <summary>Typing into a node that takes no focus (a Label) is refused saying so, never typed into whatever has the
    /// focus; a click whose handler stops at a breakpoint is said at once as the game stopped under the debugger, never
    /// waited out and refused as a game paused, and debug_state says the stop; Set Next Statement, which Godot's GDScript
    /// debugger cannot do, is refused saying so, never in the protocol's words.</summary>
    private async Task Typing_into_a_label_is_refused_a_click_that_stops_at_a_breakpoint_says_so_and_set_next_statement_says_its_debugger_has_none()
    {
        File.WriteAllText(Path.Combine(folder, "main.tscn"), "[gd_scene load_steps=2 format=3]\n\n[ext_resource type=\"Script\" path=\"res://press.gd\" id=\"1\"]\n\n"
            + "[node name=\"Main\" type=\"Node2D\"]\nscript = ExtResource(\"1\")\n\n[node name=\"Button\" type=\"Button\" parent=\".\"]\n"
            + "offset_right = 120.0\noffset_bottom = 40.0\ntext = \"Press\"\n\n[node name=\"Label\" type=\"Label\" parent=\".\"]\noffset_top = 50.0\ntext = \"Count\"\n");
        File.WriteAllText(Path.Combine(folder, "press.gd"), Presses);
        await using McpClient client = await Start(["--mcp", folder], languageServer: false,
            environment: new() { [Passenger.App.Godot.GodotUserFolders.HomeVariable] = folder + "-home" });
        await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "press.gd", ["line"] = 9 });
        await Call(client, McpTools.DebugStart, new() { ["configuration"] = "Ticker", ["waitSeconds"] = 10 });
        await ShowsAsync(client, "#Button", "the game's button");

        CallToolResult unfocused = await Result(client, McpTools.UiUse, new() { ["action"] = "type", ["control"] = "#Label", ["text"] = "typed" });
        Assert.True(unfocused.IsError == true && Text(unfocused).Contains("Label Label takes no focus, so nothing typed would reach it", StringComparison.Ordinal),
            $"Typing into a label, which takes no focus, answered: {Text(unfocused)}");

        CallToolResult clicked = await Result(client, McpTools.UiUse, new() { ["action"] = "click", ["control"] = "#Button" });
        Assert.True(clicked.IsError == true && Text(clicked).Contains("stopped under the debugger before it answered", StringComparison.Ordinal),
            $"A click whose handler stopped at a breakpoint answered: {Text(clicked)}");
        Assert.Equal("press.gd:9:1", (await Call(client, McpTools.DebugState)).GetProperty("location").GetString());
        CallToolResult next = await Result(client, McpTools.DebugStep, new() { ["kind"] = "jump", ["path"] = "press.gd", ["line"] = 10 });
        Assert.True(next.IsError == true && Text(next).Contains(Passenger.App.Refusals.NoNextStatement.English, StringComparison.Ordinal),
            $"Set Next Statement in a game's GDScript answered: {Text(next)}");
        await Call(client, McpTools.RunStop);
    }

    /// <summary>A text box in the main window, and at the same place in a second window, in which a button says its press.</summary>
    private const string TwoWindows = "[gd_scene load_steps=2 format=3]\n\n[ext_resource type=\"Script\" path=\"res://second.gd\" id=\"1\"]\n\n"
        + "[node name=\"Main\" type=\"Control\"]\nscript = ExtResource(\"1\")\nlayout_mode = 3\nanchors_preset = 0\noffset_right = 1000.0\noffset_bottom = 600.0\n\n"
        + "[node name=\"Field\" type=\"LineEdit\" parent=\".\"]\nlayout_mode = 0\noffset_left = 10.0\noffset_top = 60.0\noffset_right = 210.0\noffset_bottom = 90.0\n\n"
        + "[node name=\"Second\" type=\"Window\" parent=\".\"]\ntitle = \"Second\"\nposition = Vector2i(200, 100)\nsize = Vector2i(300, 200)\n\n"
        + "[node name=\"Inner\" type=\"LineEdit\" parent=\"Second\"]\noffset_left = 10.0\noffset_top = 60.0\noffset_right = 210.0\noffset_bottom = 90.0\n\n"
        + "[node name=\"Press\" type=\"Button\" parent=\"Second\"]\noffset_left = 10.0\noffset_top = 100.0\noffset_right = 110.0\noffset_bottom = 130.0\ntext = \"Press\"\n";

    /// <summary>Input aimed at a second window goes to it: a click on its text box, which sits where the main window's does, and
    /// typing land there, the pointer rests on its button pressing nothing, a click at a point of the window named presses what is there, and the main window takes input again
    /// once aimed at. Godot runs headless, whose windows are embedded in the main one.</summary>
    private async Task Input_aimed_at_a_second_window_goes_to_it_by_control_and_by_a_point_of_the_window_named()
    {
        File.WriteAllText(Path.Combine(folder, "main.tscn"), TwoWindows);
        File.WriteAllText(Path.Combine(folder, "second.gd"), "extends Control\n\nfunc _ready() -> void:\n\t$Second/Press.pressed.connect(func() -> void: print(\"pressed in second\"))\n"
            + "\t$Second/Press.gui_input.connect(_over)\n\n"
            + "func _over(event: InputEvent) -> void:\n\tif event is InputEventMouseMotion:\n\t\tprint(\"moved in second\")\n");
        await using McpClient client = await Start(["--mcp", folder], languageServer: false,
            environment: new() { [Passenger.App.Godot.GodotUserFolders.HomeVariable] = folder + "-home" });
        await Call(client, McpTools.DebugStart, new() { ["configuration"] = "Ticker", ["waitSeconds"] = 10 });
        await ShowsAsync(client, "#Inner", "the game's second window");

        string clicked = Text(await Call(client, McpTools.UiUse, new() { ["action"] = "click", ["control"] = "#Inner" }));
        Assert.True(clicked.Contains("LineEdit#Inner @", StringComparison.Ordinal) && clicked.Contains("has the focus", StringComparison.Ordinal) && !clicked.Contains("#Field", StringComparison.Ordinal),
            $"A click on the second window's text box answered: {clicked}");
        Assert.Contains("it shows \"Ada\"", Text(await Call(client, McpTools.UiUse, new() { ["action"] = "type", ["control"] = "#Inner", ["text"] = "Ada" })), StringComparison.Ordinal);

        // With no click the pointer alone goes there: the game hears it move and no press.
        string rested = Text(await Call(client, McpTools.UiUse, new() { ["action"] = "click", ["control"] = "#Press", ["count"] = 0 }));
        Assert.Contains("Button#Press @", rested, StringComparison.Ordinal);
        await Until(async () => Text(await Call(client, McpTools.RunOutput)).Contains("moved in second", StringComparison.Ordinal), $"the game to hear the pointer over the button ({rested})");
        Assert.DoesNotContain("pressed in second", Text(await Call(client, McpTools.RunOutput)), StringComparison.Ordinal);

        string pressed = Text(await Call(client, McpTools.UiUse, new() { ["action"] = "click", ["window"] = "#Second", ["x"] = 50, ["y"] = 115 }));
        Assert.Contains("Button#Press @", pressed, StringComparison.Ordinal);
        await Until(async () => Text(await Call(client, McpTools.RunOutput)).Contains("pressed in second", StringComparison.Ordinal), $"the game to hear the button pressed ({pressed})");

        string back = Text(await Call(client, McpTools.UiUse, new() { ["action"] = "click", ["control"] = "#Field" }));
        Assert.Contains("LineEdit#Field @", back, StringComparison.Ordinal);
        Assert.Contains("it shows \"Grace\"", Text(await Call(client, McpTools.UiUse, new() { ["action"] = "type", ["control"] = "#Field", ["text"] = "Grace" })), StringComparison.Ordinal);
        string shown = Text(await Call(client, McpTools.UiTree, new() { ["window"] = "#Second" }));
        Assert.True(shown.Contains("LineEdit#Inner \"Ada\"", StringComparison.Ordinal) && !shown.Contains("#Field", StringComparison.Ordinal), $"The second window's tree, named, reads:\n{shown}");

        CallToolResult none = await Result(client, McpTools.UiUse, new() { ["action"] = "click", ["window"] = "#Nowhere", ["x"] = 1, ["y"] = 1 });
        Assert.True(none.IsError == true && Text(none).Contains("No window of", StringComparison.Ordinal), $"A window no one named answered: {Text(none)}");
        await Call(client, McpTools.RunStop);
    }

    /// <summary>Keys aimed at the main window's text box reach it though a second window holds the focus, which they take from it
    /// with nothing of the game hearing a press, where they went to that window as the answer named the text box; keys aimed at
    /// nothing stay with the window holding the focus.</summary>
    private async Task Keys_aimed_at_the_main_window_reach_it_past_a_second_window_holding_the_focus()
    {
        File.WriteAllText(Path.Combine(folder, "main.tscn"), TwoWindows);
        File.WriteAllText(Path.Combine(folder, "second.gd"), "extends Control\n\nfunc _input(event: InputEvent) -> void:\n\tif event is InputEventMouseButton and event.position.x < 0:\n"
            + "\t\tprint(\"the game heard a press\")\n");
        await using McpClient client = await Start(["--mcp", folder], languageServer: false,
            environment: new() { [Passenger.App.Godot.GodotUserFolders.HomeVariable] = folder + "-home" });
        await Call(client, McpTools.DebugStart, new() { ["configuration"] = "Ticker", ["waitSeconds"] = 10 });
        await ShowsAsync(client, "#Inner", "the game's second window");

        await Call(client, McpTools.UiUse, new() { ["action"] = "click", ["control"] = "#Inner" });
        Assert.Contains("it shows \"Ada\"", Text(await Call(client, McpTools.UiUse, new() { ["action"] = "type", ["text"] = "Ada" })), StringComparison.Ordinal);
        string typed = Text(await Call(client, McpTools.UiUse, new() { ["action"] = "type", ["control"] = "#Field", ["text"] = "Grace" }));
        Assert.True(typed.Contains("into LineEdit#Field @", StringComparison.Ordinal) && typed.Contains("it shows \"Grace\"", StringComparison.Ordinal), $"Typing aimed at the main window answered: {typed}");
        string shown = Text(await Call(client, McpTools.UiTree, new() { ["window"] = "#Second" }));
        Assert.True(shown.Contains("LineEdit#Inner \"Ada\"", StringComparison.Ordinal), $"The keys reached the second window as well, whose tree reads:\n{shown}");
        Assert.DoesNotContain("the game heard a press", Text(await Call(client, McpTools.RunOutput)), StringComparison.Ordinal);
        await Call(client, McpTools.RunStop);
    }

    /// <summary>An exclusive window keeps every key until it closes, for a person as for an agent: keys aimed at the main window go
    /// to it, and the answer says so, where it named the control they missed.</summary>
    private async Task Keys_aimed_past_an_exclusive_window_are_said_to_have_gone_to_it()
    {
        File.WriteAllText(Path.Combine(folder, "main.tscn"), TwoWindows.Replace("type=\"Window\" parent=\".\"", "type=\"AcceptDialog\" parent=\".\"", StringComparison.Ordinal));
        File.WriteAllText(Path.Combine(folder, "second.gd"), "extends Control\n\nfunc _ready() -> void:\n\t$Second.popup_centered.call_deferred()\n");
        await using McpClient client = await Start(["--mcp", folder], languageServer: false,
            environment: new() { [Passenger.App.Godot.GodotUserFolders.HomeVariable] = folder + "-home" });
        await Call(client, McpTools.DebugStart, new() { ["configuration"] = "Ticker", ["waitSeconds"] = 10 });
        await ShowsAsync(client, "#Inner", "the game's dialog");

        string typed = Text(await Call(client, McpTools.UiUse, new() { ["action"] = "type", ["control"] = "#Field", ["text"] = "Grace" }));
        Assert.True(typed.Contains(", not LineEdit#Field @", StringComparison.Ordinal) && typed.Contains("is exclusive, so it takes every key until it closes", StringComparison.Ordinal),
            $"Typing aimed past the dialog answered: {typed}");
        await Call(client, McpTools.RunStop);
    }

    /// <summary>Punctuation keys an agent presses by the characters they type reach the game as a US keyboard gives them to
    /// Godot: each typed into its text box, a shifted one its Shift's character, and held with Ctrl heard by the key's own
    /// code whatever Shift holds, ctrl+/ as Ctrl with the slash key and ctrl+plus as Ctrl and Shift with the equal sign's,
    /// typing nothing.</summary>
    private async Task Punctuation_keys_pressed_by_their_characters_type_them_into_a_games_text_box_and_with_ctrl_are_heard_by_their_keys()
    {
        File.WriteAllText(Path.Combine(folder, "main.tscn"), TwoWindows);
        File.WriteAllText(Path.Combine(folder, "second.gd"), "extends Control\n\nfunc _input(event: InputEvent) -> void:\n\tvar key := event as InputEventKey\n"
            + "\tif key != null and key.pressed and key.ctrl_pressed:\n"
            + "\t\tprint(\"heard ctrl+%s%s typing %d\" % [\"shift+\" if key.shift_pressed else \"\", OS.get_keycode_string(key.keycode), key.unicode])\n");
        await using McpClient client = await Start(["--mcp", folder], languageServer: false,
            environment: new() { [Passenger.App.Godot.GodotUserFolders.HomeVariable] = folder + "-home" });
        await Call(client, McpTools.DebugStart, new() { ["configuration"] = "Ticker", ["waitSeconds"] = 10 });
        await ShowsAsync(client, "#Field", "the game's text box");

        const string Typed = "/?+=[}`~\\|";
        string pressed = Text(await Call(client, McpTools.UiUse, new() { ["action"] = "key", ["control"] = "#Field", ["keys"] = string.Join(' ', Typed.Select(c => c.ToString())) }));
        Assert.True(pressed.Contains($"it shows \"{Typed}\"", StringComparison.Ordinal), $"The punctuation keys pressed by their characters typed something else: {pressed}");
        string held = Text(await Call(client, McpTools.UiUse, new() { ["action"] = "key", ["control"] = "#Field", ["keys"] = "ctrl+/ ctrl+plus" }));
        await Until(async () => Text(await Call(client, McpTools.RunOutput)) is var said && said.Contains("heard ctrl+Slash typing 0", StringComparison.Ordinal)
            && said.Contains("heard ctrl+shift+Equal typing 0", StringComparison.Ordinal), $"the game to hear ctrl+/ and ctrl+plus by their keys ({held})");
        await Call(client, McpTools.RunStop);
    }

    /// <summary>A control whose script names a <c>text</c>, <c>disabled</c> and <c>editable</c> of its own, each read counted:
    /// its getter, its <c>_get</c>, and a plain <c>note</c>.</summary>
    private const string Counting = "extends Control\n\nvar getter_reads := 0\nvar get_reads := 0\nvar text := \"stored\":\n\tget:\n\t\tgetter_reads += 1\n\t\treturn \"by getter\"\n"
        + "var disabled := true\nvar editable := \"not a flag\"\nvar note := \"plain note\"\n\n\nfunc _get(_property: StringName) -> Variant:\n\tget_reads += 1\n\treturn null\n";

    /// <summary>ui_tree reads what a node's class holds past its script, and a GDScript's own text as stored: looking at
    /// the tree, named properties among it, runs no getter and no <c>_get</c>, which ui_element, reading through Godot's
    /// own inspection, runs and says it did.</summary>
    private async Task App_tree_runs_no_getter_of_a_script_and_keeps_its_text_and_app_details_says_what_it_ran()
    {
        File.WriteAllText(Path.Combine(folder, "main.tscn"), "[gd_scene load_steps=2 format=3]\n\n[ext_resource type=\"Script\" path=\"res://counting.gd\" id=\"1\"]\n\n"
            + "[node name=\"Main\" type=\"Control\"]\nscript = ExtResource(\"1\")\n\n[node name=\"Press\" type=\"Button\" parent=\".\"]\noffset_right = 120.0\noffset_bottom = 40.0\n"
            + "text = \"Press\"\ndisabled = true\n");
        File.WriteAllText(Path.Combine(folder, "counting.gd"), Counting);
        await using McpClient client = await Start(["--mcp", folder], languageServer: false,
            environment: new() { [Passenger.App.Godot.GodotUserFolders.HomeVariable] = folder + "-home" });
        await Call(client, McpTools.RunStart, new() { ["configuration"] = "Ticker", ["arguments"] = "--headless", ["waitSeconds"] = 10 });
        await ShowsAsync(client, "#Press", "the game's button");

        string looked = Text(await Call(client, McpTools.UiTree, new() { ["properties"] = new[] { "note", "text", "custom_minimum_size" } }));
        Assert.Contains("#Main \"stored\"", looked, StringComparison.Ordinal);
        Assert.Contains("[disabled]", looked.Split('\n').First(l => l.Contains("#Main", StringComparison.Ordinal)), StringComparison.Ordinal);
        Assert.Contains("note=plain note", looked, StringComparison.Ordinal);
        Assert.Contains("custom_minimum_size=(0, 0)", looked, StringComparison.Ordinal);
        Assert.Contains("#Press \"Press\"", looked, StringComparison.Ordinal);
        string members = Text(await Call(client, McpTools.UiElement, new() { ["control"] = "#Main", ["members"] = true }));
        Assert.True(members.Contains("\"name\":\"getter_reads\",\"line\":3,\"value\":\"0\"", StringComparison.Ordinal)
            && members.Contains("\"name\":\"get_reads\",\"line\":4,\"value\":\"0\"", StringComparison.Ordinal),
            $"Looking at the tree ran the game's code, so that looking changed it: {members}");

        JsonElement details = await Call(client, McpTools.UiElement, new() { ["control"] = "#Main" });
        Assert.Contains("text and _get ran as this was read", details.GetProperty("ran").GetString(), StringComparison.Ordinal);
        await Call(client, McpTools.RunStop);
    }

    /// <summary>Members false to a game's <c>if</c> though no plain reading of the value says so, each a line's condition, then
    /// a member true.</summary>
    private const string Truths = "extends Node\n\nvar empty_list := []\nvar empty_map := {}\nvar zero_vector := Vector2.ZERO\nvar empty_name := &\"\"\n"
        + "var plain_basis := Basis()\nvar black := Color()\nvar no_call := Callable()\nvar some_list := [0]\n\n\nfunc _process(_delta: float) -> void:\n"
        + "\tvar first := 1\n\tvar second := 2\n\tvar third := 3\n\tvar fourth := 4\n\tvar fifth := 5\n\tvar sixth := 6\n\tvar seventh := 7\n\tvar last := 8\n";

    /// <summary>A conditional breakpoint holds as the game's own <c>if</c> reads its value: each line whose condition is a
    /// value Godot takes for false lets the game go on, and the game stops at the one Godot takes for true.</summary>
    private async Task A_conditional_breakpoint_holds_as_the_games_own_if_reads_its_value()
    {
        File.WriteAllText(Path.Combine(folder, "ticker.gd"), Truths);
        await using McpClient client = await Start(["--mcp", folder], languageServer: false,
            environment: new() { [Passenger.App.Godot.GodotUserFolders.HomeVariable] = folder + "-home" });
        string[] lines = Truths.Split('\n');
        string[] conditions = ["empty_list", "empty_map", "zero_vector", "empty_name", "plain_basis", "black", "no_call", "some_list"];
        string[] statements = ["var first", "var second", "var third", "var fourth", "var fifth", "var sixth", "var seventh", "var last"];
        foreach ((string condition, string statement) in conditions.Zip(statements))
        {
            int line = Array.FindIndex(lines, l => l.Contains(statement, StringComparison.Ordinal)) + 1;
            await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "ticker.gd", ["line"] = line, ["condition"] = condition });
        }
        await Call(client, McpTools.DebugStart, new() { ["configuration"] = "Ticker", ["arguments"] = "--headless", ["waitSeconds"] = 60 });
        int stopped = Array.FindIndex(lines, l => l.Contains("var last", StringComparison.Ordinal)) + 1;
        JsonElement state = await Call(client, McpTools.DebugState);
        Assert.True(state.GetProperty("location").GetString() == $"ticker.gd:{stopped}:1",
            $"The game stopped at {state.GetProperty("location")}, where every condition before line {stopped} is false to the game's own if: {state}");
        await Call(client, McpTools.RunStop);
    }

    /// <summary>A loop run once, in the first frame (in _ready the game's tree is still being set up), whose every turn adds
    /// its number, the thirteenth pausing at a line of its own, and its end said; and a name.</summary>
    private const string Loop = "extends Node\n\nvar total := 0\nvar looped := false\nvar who := \"Ada\"\n\n\nfunc _process(_delta: float) -> void:\n\tif looped:\n\t\treturn\n"
        + "\tlooped = true\n\tfor i in 30:\n\t\ttotal += i\n\t\tif i == 12:\n\t\t\ttotal += 0\n\tprint(\"done \", total)\n";

    /// <summary>A hit count counts only hits whose condition held, through an edit of its message: i &gt; 10 and ==4 stop the
    /// game at i 14, as every debugger counts (the managed debugger's and the browser's tests stop alike); one that neither
    /// stops nor logs says where it was reached. The edited message logs \{ and \} as braces, a string quoted unless ,nq and
    /// an int, 64 bits, in hexadecimal under ,h, as every debugger does; one writing {{ is refused saying how to write a brace.</summary>
    private async Task A_hit_count_counts_the_hits_its_condition_held_on_through_an_edit_of_its_message_logged_as_every_debugger_logs_it()
    {
        File.WriteAllText(Path.Combine(folder, "ticker.gd"), Loop);
        await using McpClient client = await Start(["--mcp", folder], languageServer: false,
            environment: new() { [Passenger.App.Godot.GodotUserFolders.HomeVariable] = folder + "-home" });
        string[] lines = Loop.Split('\n');
        int counted = Array.FindIndex(lines, l => l.Contains("total += i", StringComparison.Ordinal)) + 1;
        int paused = Array.FindIndex(lines, l => l.Contains("total += 0", StringComparison.Ordinal)) + 1;
        int done = Array.FindIndex(lines, l => l.Contains("print(\"done", StringComparison.Ordinal)) + 1;
        Dictionary<string, object?> counting = new() { ["path"] = "ticker.gd", ["line"] = counted, ["condition"] = "i > 10", ["hitCondition"] = "==4", ["logMessage"] = "first {i}" };
        await Call(client, McpTools.DebugBreakpoint, counting);
        await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "ticker.gd", ["line"] = paused });
        await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "ticker.gd", ["line"] = done, ["suspend"] = false });
        await Call(client, McpTools.DebugStart, new() { ["configuration"] = "Ticker", ["arguments"] = "--headless", ["waitSeconds"] = 60 });
        Assert.Equal($"ticker.gd:{paused}:1", (await Call(client, McpTools.DebugState)).GetProperty("location").GetString());

        await Call(client, McpTools.DebugBreakpoint, new(counting) { ["logMessage"] = "second \\{{i}\\} {who} {who,nq} {i,h}" });
        JsonElement doubled = (await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "ticker.gd", ["line"] = paused, ["logMessage"] = "{{i}}" }))
            .EnumerateArray().Single(b => b.GetProperty("line").GetInt32() == paused);
        string? refused = doubled.TryGetProperty("message", out JsonElement message) ? message.GetString() : null;
        Assert.True(refused == DisplayFormat.Misread("{{i}}")?.English, $"The tracepoint writing a brace as {{{{ was taken, to log what it was not meant to, or refused saying something else: {doubled}");
        await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "ticker.gd", ["line"] = paused, ["remove"] = true });
        await Call(client, McpTools.DebugStep, new() { ["kind"] = "continue", ["waitSeconds"] = 30 });
        string location = (await Call(client, McpTools.DebugState)).GetProperty("location").GetString()!;
        string i = (await Call(client, McpTools.DebugEvaluate, new() { ["expression"] = "i" })).GetProperty("value").GetString()!;
        Assert.True((location, i) == ($"ticker.gd:{counted}:1", "14"),
            $"The breakpoint counting where i > 10 stopped at {location} with i {i}, not on its fourth such hit at line {counted} with i 14");
        await Call(client, McpTools.DebugStep, new() { ["kind"] = "continue", ["waitSeconds"] = 5 });
        string said = string.Empty;
        await Until(async () => (said = Text(await Call(client, McpTools.RunOutput, new() { ["of"] = "debug" }))).Contains("done ", StringComparison.Ordinal), "the game to say the loop's end");
        // The logged line is said with its tracepoint's place after it, as every debugger's is.
        Assert.True(said.Contains("second {14} \"Ada\" Ada 0x000000000000000e" + Passenger.App.ToolWindows.ConsoleSink.PlaceApart + $"ticker.gd:{counted}\n", StringComparison.Ordinal) && !said.Contains("first 1", StringComparison.Ordinal)
            && said.Contains($"Breakpoint reached at ticker.gd:{done}", StringComparison.Ordinal),
            $"The game's console did not say the edited message at the stop, then where the breakpoint that neither stops nor logs was reached: {said}");
        await Call(client, McpTools.RunStop);
    }

    /// <summary>test_run asked as the folder opens waits for the tests its code declares: a GUT test in a script extending the
    /// project's own test class, known only once that class has been read, runs and passes (GUT the stand-in of
    /// <see cref="GodotGutTests"/>).</summary>
    private async Task Tests_run_as_the_folder_opens_runs_a_gut_test_extending_the_projects_own_test_class()
    {
        string gut = PathNames.Canonical(TestFolders.Create("godot-mcp-gut-"));
        DeleteAtEnd(gut);
        TestFolders.Write(gut, "project.godot", "config_version=5\n\n[application]\n\nconfig/name=\"Spinner\"\nconfig/features=PackedStringArray(\"4.7\")\n");
        GodotGutTests.WriteGut(gut);
        TestFolders.Write(gut, "test/tools/spin_tester.gd", "class_name SpinTester\nextends GutTest\n\n\nfunc spun():\n\treturn 2\n");
        TestFolders.Write(gut, "test/test_named.gd", "extends SpinTester\n\n\nfunc test_by_name():\n\tassert_eq(spun(), 2, \"spun twice\")\n");
        await using McpClient client = await Start(["--mcp", gut], languageServer: false,
            environment: new() { [Passenger.App.Godot.GodotUserFolders.HomeVariable] = folder + "-home" });
        JsonElement ran = await Call(client, McpTools.TestRun, new() { ["filter"] = "test_by_name" });
        Assert.True(ran.GetProperty("summary").GetString()?.StartsWith("Tests passed: 1, failed: 0 of 1", StringComparison.Ordinal) == true,
            $"test_run as the folder opened did not run the GUT test extending the project's own test class: {ran}");
    }
}
