using System.Buffers.Binary;
using System.Diagnostics;
using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Platform;
using Passenger.App;
using Passenger.App.State;
using Passenger.Core;
using SkiaSharp;

namespace Passenger.Tests;

/// <summary>The command line as a person types it: Passenger's own executable run with arguments, in a folder with a
/// file and a subfolder. A malformed value, or a flag the mode asked for does not take, ends it at once with exit code 2
/// and a line on standard error saying what is wrong, never a silent default or a stack trace. A solution or project it
/// names, as Windows does for one double-clicked, opens in the window as the workspace.</summary>
[AboutMacOS]
public sealed class CommandLineTests : IDisposable
{
    private static readonly string Passenger = Product.Program;

    private readonly string folder = TestFolders.Create("command-line-");
    private readonly string settings = TestFolders.Create("settings-");

    public CommandLineTests()
    {
        File.WriteAllText(Path.Combine(folder, "notes.txt"), "one\ntwo\nthree\n");
        Directory.CreateDirectory(Path.Combine(folder, "sub"));
    }

    public void Dispose()
    {
        TestFolders.Delete(folder);
        TestFolders.Delete(settings);
    }

    /// <summary>Runs independent CLI checks apart in their own instances, up to four at once.</summary>
    private static Task EachApartConcurrentAsync(IEnumerable<(string Name, Func<CommandLineTests, Task> Check)> rows) =>
        Cases.EachConcurrentAsync(4, rows, async row =>
        {
            using CommandLineTests apart = new();
            await row.Check(apart);
        }, row => row.Name);

    private static IEnumerable<(string Name, Func<CommandLineTests, Task> Check)> Rows<T>(string label, IEnumerable<T> items, Func<CommandLineTests, T, Task> check) =>
        items.Select<T, (string Name, Func<CommandLineTests, Task> Check)>(row => ($"{label} ({row})", t => check(t, row)));

    /// <summary>The gate's malformed flags and variables as one table each: each row a value of the wrong form or a
    /// flag its mode does not take, ending Passenger with exit code 2 and the reason before anything starts, every row
    /// run and each that fails named.</summary>
    [Gate]
    [AvaloniaFact]
    public async Task The_gates_malformed_flags_and_variables_hold_as_one_table()
    {
        await EachApartConcurrentAsync(
        [
            .. Rows<(string, string)>("a malformed value or a flag its mode does not take ends Passenger with exit code 2 and the reason",
                [("--screenshot out.png --scroll 400,300", "--scroll takes X,Y,NOTCHES, not '400,300'"), ("--screenshot out.png --scroll 400,300,down", "--scroll takes X,Y,NOTCHES, not '400,300,down'"), ("--screenshot out.png --scale NaN", "--scale takes a number from 0.5 to 8, not 'NaN'"), ("--screenshot out.png --size 400x300", "--size is at least the window's smallest, 960x500, not '400x300'"), ("--screenshot out.png --size 3000x3000 --scale 8", "--size 3000x3000 at --scale 8 is 24000x24000 pixels, more than 16384 a side"), ("--screenshot out.png --crop 0,0,2000,100", "--crop 0,0,2000,100 reaches past the 1600x1000 window"), ("--screenshot out.png --key 1000", "--key takes a keystroke such as cmd+shift+L, not '1000': unknown key '1000'"), ("--screenshot out.png --file Typo.cs", "--file 'Typo.cs' does not exist"), ("--screenshot missing/out.png", "--screenshot 'missing/out.png' would be written to a folder that does not exist"), ("notes.txt --caret +2:1 --screenshot out.png", "--caret takes LINE or LINE:COLUMN from 1, not '+2:1'"), (". notes.txt --screenshot out.png", "'notes.txt' would be a second folder or file after '.'; Passenger opens one, and more files with --file"), ("--screenshot out.png --theme dark --theme light", "--theme is given twice"), ("--screenshot out.png --file-icons default", "unknown flag '--file-icons'"), ("--no-mcp --screenshot out.png", "--no-mcp stops a window listening for agents, and --screenshot's lets in only its own --agent"), ("--screenshot out.png --agent no-agent-by-this-name", "--agent's program 'no-agent-by-this-name' is neither a file nor on the PATH"), ("--mcp --size 1600x1000", "--size is for a --screenshot, and none is asked for"), ("--mcp --mcp-attach", "--mcp starts a Passenger of its own and --mcp-attach joins a running one; give one of them"), ("--mcp-attach . --file notes.txt", "--mcp-attach joins a running Passenger's window and takes only its process id and a folder, not --file"), ("--mcp-attach 99999999999 .", "--mcp-attach takes the process id of a running Passenger, not '99999999999'"), ("--headless --mcp", "--headless is a person's window with nobody at it, a test run's"), (". --new-window", "--new-window opens a window with nothing open, and takes nothing else, not ."), ("--screenshot out.png --language xx", "--language takes en, de, es, fr, hi, it, ja, pa, pt, ru, tr, zh-Hans or a region's tag of one of them, not 'xx'"), ("--screenshot out.png --look sakura", "--look takes passenger, cubicle, high contrast, harbour"), ("--screenshot out.png --scheme relative/../folder::Dusk", "--scheme 'relative/../folder::Dusk' names no source Passenger reads")],
                (t, row) => t.A_malformed_value_or_a_flag_its_mode_does_not_take_ends_Passenger_with_exit_code_2_and_the_reason(row.Item1, row.Item2)),
            .. Rows<(string, string, string)>("a malformed variable ends Passenger with exit code 2 and the reason before anything starts",
                [(global::Passenger.Dap.AdapterEnvironment.EvaluationTimeoutVariable, "3s", Milliseconds), (global::Passenger.App.Mcp.AgentCall.EveryVariable, "-1000", Milliseconds), (global::Passenger.App.Mcp.McpHost.LanguageServerVariable, "no", "off or on"), (global::Passenger.Core.Waits.ScaleVariable, "0", "a number above 0")],
                (t, row) => t.A_malformed_variable_ends_Passenger_with_exit_code_2_and_the_reason_before_anything_starts(row.Item1, row.Item2, row.Item3)),
            .. Rows<(string, string)>("a malformed flag is said in the system's language",
                [("--screenshot out.png --theme dark --theme light", "--theme ist zweimal angegeben"), ("--screenshot out.png --key 1000", "--key erwartet einen Tastenanschlag wie cmd+shift+L, nicht „1000“: unbekannte Taste „1000“"), ("--run", "--run startet eine Ausführungskonfiguration des Ordners")],
                (t, row) => t.A_malformed_flag_is_said_in_the_systems_language(row.Item1, row.Item2)),
        ]);
    }

    /// <summary>The gate's screenshot steps and a double-clicked solution as one flow: a crop and a click at the
    /// window's corner, a click by name or an action by its id, the window buttons, an agent through --mcp-attach, and a
    /// solution or project opened as the workspace.</summary>
    [Gate]
    [AvaloniaFact]
    public async Task The_gates_screenshot_steps_and_a_double_click_hold_as_one_flow()
    {
        await Flow.ApartAllAsync(4, () => new CommandLineTests(),
            ("a screenshot s agent uses the window s tools unasked through mcp attach and one that fails takes no picture", t => t.A_screenshot_s_agent_uses_the_window_s_tools_unasked_through_mcp_attach_and_one_that_fails_takes_no_picture()),
            ("a screenshot with window buttons shows the traffic lights a person sees on macOS and changes nothing elsewhere", t => t.A_screenshot_with_window_buttons_shows_the_traffic_lights_a_person_sees_on_macOS_and_changes_nothing_elsewhere()),
            ("a screenshot step clicks a control by its name or runs an action by its id and a name neither has ends it with exit code 2", t => t.A_screenshot_step_clicks_a_control_by_its_name_or_runs_an_action_by_its_id_and_a_name_neither_has_ends_it_with_exit_code_2()),
            ("a screenshot named with the file before its folder and a click at the corner is taken at its crop, AppKit's own arguments left to AppKit", t => t.A_screenshot_named_with_the_file_before_its_folder_and_a_click_at_the_corner_is_taken_at_its_crop_AppKits_own_arguments_left_to_AppKit()));
        Flow.StepApart<CommandLineTests>("a solution or project given as a double click gives it opens as the workspace and neither as text", t => t.A_solution_or_project_given_as_a_double_click_gives_it_opens_as_the_workspace_and_neither_as_text());
    }

    /// <summary>A caret counted from zero without saying so, Run or Debug with no folder or in a mode with no window, a
    /// worktree named with a path or outside any repository, and a variable of the wrong form or naming no HTTPS address
    /// end Passenger with exit code 2 and the reason, as one flow of tables, every row run and each that fails named.</summary>
    [AvaloniaFact]
    public async Task A_caret_a_run_or_a_variable_given_wrongly_ends_Passenger_with_exit_code_2_saying_why()
    {
        await EachApartConcurrentAsync(
        [
            .. Rows<(string, string)>("a caret counted from zero takes zero based and one without it is refused with exit code 2",
                [("--screenshot out.png --zero-based", "--zero-based says --caret counts its line and column from 0, and no --caret is given"), ("notes.txt --caret 0:0 --screenshot out.png", "--caret takes LINE or LINE:COLUMN from 1, not '0:0'")],
                (t, row) => t.A_caret_counted_from_zero_takes_zero_based_and_one_without_it_is_refused_with_exit_code_2(row.Item1, row.Item2)),
            .. Rows<(string, string)>("Run or debug with no folder before it or in a mode with no window of its own ends Passenger with exit code 2 and the reason",
                [("--run", "--run starts a run configuration of the folder Passenger opens, and none is given: passenger FOLDER --run [NAME], the folder first"), (". --run --debug", "--run and --debug each start a run configuration; give one of them"), ("--mcp . --run", "--mcp does not take --run; its agent starts a configuration with its run"), ("--mcp-attach . --debug", "--mcp-attach joins a running Passenger's window and takes only its process id and a folder, not --debug")],
                (t, row) => t.Run_or_debug_with_no_folder_before_it_or_in_a_mode_with_no_window_of_its_own_ends_Passenger_with_exit_code_2_and_the_reason(row.Item1, row.Item2)),
            .. Rows<(string, string)>("a worktree named with a path or outside any repository ends Passenger with exit code 2 and the reason",
                [("--worktree feature-x .", "--worktree opens a worktree of the repository Passenger is started in, and takes no folder or file, not '.'"), ("--worktree feature-x", "--worktree opens a worktree of the repository Passenger is started in, and '")],
                (t, row) => t.A_malformed_value_or_a_flag_its_mode_does_not_take_ends_Passenger_with_exit_code_2_and_the_reason(row.Item1, row.Item2)),
            .. Rows<(string, string, string)>("a malformed variable of the language server's load, of a typing pause or of the pause before unsaved text is kept ends Passenger with exit code 2 and the reason",
                [(global::Passenger.App.CSharp.CSharpService.SlowLoadVariable, "5m", Milliseconds), (global::Passenger.App.Editors.TypingPauses.Variable, "0", Milliseconds), (global::Passenger.App.History.UnsavedTexts.Variable, "soon", Milliseconds)],
                (t, row) => t.A_malformed_variable_ends_Passenger_with_exit_code_2_and_the_reason_before_anything_starts(row.Item1, row.Item2, row.Item3)),
            .. Rows<(string, string)>("a screenshot's language, theme or picture step given wrongly ends Passenger with exit code 2 and the reason",
                [("--screenshot out.png --set-language xx", "--set-language takes en, de, es, fr, hi, it, ja, pa, pt, ru, tr, zh-Hans or a region's tag of one of them, not 'xx'"), ("--screenshot out.png --wait-for #", "--wait-for "), ("--screenshot out.png --set-theme dusk", "--set-theme takes dark, light or system, not 'dusk'"), ("--screenshot out.png --set-look sakura", "--set-look takes passenger, cubicle, high contrast, harbour"), ("--screenshot out.png --picture missing/first.png", "--picture 'missing/first.png' would be written to a folder that does not exist"), ("--mcp --picture out.png", "--picture is for a --screenshot, and none is asked for")],
                (t, row) => t.A_malformed_value_or_a_flag_its_mode_does_not_take_ends_Passenger_with_exit_code_2_and_the_reason(row.Item1, row.Item2)),
            .. Rows<(string, string)>("a variable naming no https address for a host ends Passenger with exit code 2 and the reason before anything starts",
                [(global::Passenger.App.Updates.ReleaseFeed.Variable, "http://192.0.2.10/repos/Zaneris/passenger/releases")],
                (t, row) => t.A_variable_naming_no_https_address_for_a_host_ends_Passenger_with_exit_code_2_and_the_reason_before_anything_starts(row.Item1, row.Item2)),
        ]);
    }

    /// <summary>A screenshot wears the look named, types a key as the character it makes, runs an action by its id, opens
    /// on the settings kept where its state is named, ends where a crop reaches past a dialog, writes no file its steps
    /// type into but one a step saves, and pictures its one window in another language or theme as a start in it draws
    /// it, as one flow, each step the check one test made in an instance of its own.</summary>
    [AvaloniaFact]
    public async Task A_screenshot_wears_its_look_types_its_keys_on_the_settings_kept_and_writes_only_what_it_saves()
    {
        await Flow.ApartAllAsync(4, () => new CommandLineTests(),
            ("a screenshot's picture after a theme change is the one a window started in it draws", t => t.A_screenshots_picture_after_a_theme_change_is_the_one_a_window_started_in_it_draws()),
            ("a screenshot writes no file its steps type into but one a step saves and says so and leaves no state of its own behind", t => t.A_screenshot_writes_no_file_its_steps_type_into_but_one_a_step_saves_and_says_so_and_leaves_no_state_of_its_own_behind()),
            ("a screenshot's wheel turned down shows what stands further on and turned back what was shown", t => t.A_screenshots_wheel_turned_down_shows_what_stands_further_on_and_turned_back_what_was_shown()),
            ("a screenshot's picture in another language is the one a window started in it draws", t => t.A_screenshots_picture_in_another_language_is_the_one_a_window_started_in_it_draws()),
            ("a screenshot waits for what its steps bring and one that never comes ends it keeping the window as it stood", t => t.A_screenshot_waits_for_what_its_steps_bring_and_one_that_never_comes_ends_it_keeping_the_window_as_it_stood()),
            ("a screenshot opens on the settings kept where its state is named and its keys type shifted characters", t => t.A_screenshot_opens_on_the_settings_kept_where_its_state_is_named_and_its_keys_type_shifted_characters()),
            ("a screenshot step runs an action by its id and an id no action has ends it with exit code 2 naming the nearest", t => t.A_screenshot_step_runs_an_action_by_its_id_and_an_id_no_action_has_ends_it_with_exit_code_2_naming_the_nearest()),
            ("a screenshot s key takes a key as the character it types so meta comma opens settings", t => t.A_screenshot_s_key_takes_a_key_as_the_character_it_types_so_meta_comma_opens_settings()),
            ("a crop reaching past the dialog the steps left in front ends the screenshot with exit code 2 saying so", t => t.A_crop_reaching_past_the_dialog_the_steps_left_in_front_ends_the_screenshot_with_exit_code_2_saying_so()),
            ("look names a theme Passenger carries by its word and a screenshot wears it", t => t.Look_names_a_theme_Passenger_carries_by_its_word_and_a_screenshot_wears_it()));
    }

    /// <summary>A start failing before its log is set up leaves why in the log folder and the next start says it once,
    /// a relative state folder is named from where Passenger started or ends the start saying why, and a portable copy's
    /// is its data folder, as one flow, each step the check one test made in an instance of its own.</summary>
    [AvaloniaFact]
    public async Task A_start_that_fails_says_why_once_and_a_relative_state_folder_is_where_it_started()
    {
        await Flow.ApartAllAsync(3, () => new CommandLineTests(),
            ("a portable copy keeps its state in its data folder and writes nothing outside it but the temporary folder", t => t.A_portable_copy_keeps_its_state_in_its_data_folder_and_writes_nothing_outside_it_but_the_temporary_folder()),
            ("a start failing before its log is set up leaves why in the log once and the next start says it once", t => t.A_start_failing_before_its_log_is_set_up_leaves_why_in_the_log_once_and_the_next_start_says_it_once()),
            ("a relative state folder is named from where Passenger started and one that cannot be made ends the start saying so", t => t.A_relative_state_folder_is_named_from_where_Passenger_started_and_one_that_cannot_be_made_ends_the_start_saying_so()));
    }

    private async Task A_malformed_value_or_a_flag_its_mode_does_not_take_ends_Passenger_with_exit_code_2_and_the_reason(string arguments, string reason)
    {
        (int code, string error) = await Run(arguments);

        Assert.True(code == 2 && error.StartsWith($"passenger: {reason}", StringComparison.Ordinal),
            $"'passenger {arguments}' was to be refused with exit code 2 saying \"{reason}\"; it exited {code} and wrote:\n{error}");
    }

    /// <summary>Before any window Passenger speaks the system's language on the command line, as a program there does, the
    /// value and the reason a refusal names inside its words said in it too.</summary>
    private async Task A_malformed_flag_is_said_in_the_systems_language(string arguments, string reason)
    {
        (int code, string error) = await Run(arguments.Split(' '), settings, new Dictionary<string, string> { [global::Passenger.Core.SystemLanguages.Variable] = "de-DE" });

        Assert.True(code == 2 && error.StartsWith($"passenger: {reason}", StringComparison.Ordinal),
            $"'passenger {arguments}' on a German system was to be refused with exit code 2 saying \"{reason}\" in German; it exited {code} and wrote:\n{error}");
    }

    private async Task A_caret_counted_from_zero_takes_zero_based_and_one_without_it_is_refused_with_exit_code_2(string arguments, string reason)
    {
        (int code, string error) = await Run(arguments);

        Assert.True(code == 2 && error.StartsWith($"passenger: {reason}", StringComparison.Ordinal),
            $"'passenger {arguments}' was to be refused with exit code 2 saying \"{reason}\"; it exited {code} and wrote:\n{error}");
    }

    /// <summary>A run configuration started from the command line needs the folder it is of, given first, and a mode with a
    /// window to run it in: refused at once otherwise, before any folder opens.</summary>
    private async Task Run_or_debug_with_no_folder_before_it_or_in_a_mode_with_no_window_of_its_own_ends_Passenger_with_exit_code_2_and_the_reason(string arguments, string reason)
    {
        (int code, string error) = await Run(arguments);

        Assert.True(code == 2 && error.StartsWith($"passenger: {reason}", StringComparison.Ordinal),
            $"'passenger {arguments}' was to be refused with exit code 2 saying \"{reason}\"; it exited {code} and wrote:\n{error}");
    }

    private const string Milliseconds = "a whole number of milliseconds above 0";

    /// <summary>A variable the IDE or its debug adapter reads is checked as Passenger starts, before any window or
    /// server, so a malformed one ends it at once rather than failing every Debug later.</summary>
    private async Task A_malformed_variable_ends_Passenger_with_exit_code_2_and_the_reason_before_anything_starts(string variable, string value, string takes)
    {
        (int code, string error) = await Run(["--mcp", "."], settings, new Dictionary<string, string> { [variable] = value });

        string reason = $"passenger: {variable} takes {takes}, not '{value}'";
        Assert.True(code == 2 && error.StartsWith(reason, StringComparison.Ordinal),
            $"Passenger with {variable}={value} was to be refused with exit code 2 saying \"{reason}\"; it exited {code} and wrote:\n{error}");
    }

    /// <summary>A variable naming a stand-in for a host Passenger asks is checked as Passenger starts: an address that is
    /// no URL, or plain http to another machine, ends it at once rather than failing when the host is first asked.</summary>
    private async Task A_variable_naming_no_https_address_for_a_host_ends_Passenger_with_exit_code_2_and_the_reason_before_anything_starts(string variable, string value)
    {
        (int code, string error) = await Run(["--mcp", "."], settings, new Dictionary<string, string> { [variable] = value });

        string reason = $"passenger: {variable} takes the https address (http on this machine) ";
        Assert.True(code == 2 && error.StartsWith(reason, StringComparison.Ordinal) && error.Contains($", not '{value}'", StringComparison.Ordinal),
            $"Passenger with {variable}={value} was to be refused with exit code 2 saying \"{reason}…, not '{value}'\"; it exited {code} and wrote:\n{error}");
    }

    /// <summary>On macOS a key of AppKit's argument domain and its value (<c>-AppleLanguages (de)</c>, as <c>open --args</c>
    /// gives it) is AppKit's, never a flag Passenger refuses.</summary>
    private async Task A_screenshot_named_with_the_file_before_its_folder_and_a_click_at_the_corner_is_taken_at_its_crop_AppKits_own_arguments_left_to_AppKit()
    {
        string appKit = OperatingSystem.IsMacOS() ? "-AppleLanguages (de) " : string.Empty;
        (int code, string error) = await Run($"{appKit}--file notes.txt . --caret 2:3 --click 0,0 --size 960x500 --scale 1 --crop 0,0,400,250 --screenshot out.png --theme light");

        Assert.True(code == 0, $"The screenshot was not taken{(appKit.Length > 0 ? ", so a Mac's own per-app language refuses Passenger's start" : string.Empty)}: exit code {code}\n{error}");
        // A PNG's width and height are the IHDR chunk's first words, big-endian, after the signature and the chunk's head.
        byte[] png = await File.ReadAllBytesAsync(Path.Combine(folder, "out.png"), TestContext.Current.CancellationToken);
        Assert.Equal((400, 250), (BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16)), BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20))));
    }

    /// <summary>A theme Passenger carries is named on the command line by its own word, as Passenger's own is, and a
    /// screenshot wears it.</summary>
    private async Task Look_names_a_theme_Passenger_carries_by_its_word_and_a_screenshot_wears_it()
    {
        Assert.Equal(new NamedTheme(SourcedTheme.BuiltIn("Cubicle")), LaunchOptions.Parse(["--look", "cubicle", "--screenshot", "out.png"]).Look);

        (int code, string error) = await Run(". --look cubicle --size 960x500 --scale 1 --screenshot cubicle.png");
        Assert.True(code == 0 && File.Exists(Path.Combine(folder, "cubicle.png")), $"The screenshot in Cubicle was not taken: exit code {code}\n{error}");
    }

    private async Task A_screenshot_step_clicks_a_control_by_its_name_or_runs_an_action_by_its_id_and_a_name_neither_has_ends_it_with_exit_code_2()
    {
        (int code, string error) = await Run(". --click-name RunConfigButton --size 960x500 --scale 1 --screenshot out.png");
        Assert.True(code == 0 && File.Exists(Path.Combine(folder, "out.png")), $"The screenshot after a click on RunConfigButton was not taken: exit code {code}\n{error}");

        (code, error) = await Run(". --click-name Nothing --screenshot nothing.png");
        Assert.True(code == 2 && error.Contains("screenshot: --click-name Nothing: no control named Nothing is shown in the window", StringComparison.Ordinal)
            && !File.Exists(Path.Combine(folder, "nothing.png")),
            $"A click on a name no control has was to end the screenshot with exit code 2 saying so; it exited {code} and wrote:\n{error}");

        // An action's id no shown control has runs the action: Settings, whose search for IntelliJ shows its Keymap choice to click.
        (code, error) = await Run([".", "--click-name", AppActions.ShowSettings, "--type", "IntelliJ", "--click-name", "KeymapChoice", "--size", "1600x1000", "--scale", "1",
            "--screenshot", "settings.png"], settings);
        Assert.True(code == 0 && File.Exists(Path.Combine(folder, "settings.png")),
            $"--click-name {AppActions.ShowSettings} was to open Settings as its keys do; the run exited {code} and wrote:\n{error}");

        (code, error) = await Run($". --click-name {AppActions.Rename} --screenshot renamed.png");
        Assert.True(code == 2 && error.Contains($"screenshot: --click-name {AppActions.Rename}: ", StringComparison.Ordinal) && !File.Exists(Path.Combine(folder, "renamed.png")),
            $"--click-name of an action that cannot run with no file open was to end the screenshot with exit code 2 saying why; it exited {code} and wrote:\n{error}");
    }

    /// <summary>A screenshot's picture is of the dialog its steps left in front, so a crop that fits the main window but
    /// reaches past that dialog ends it with exit code 2, saying so, and writes no picture.</summary>
    private async Task A_crop_reaching_past_the_dialog_the_steps_left_in_front_ends_the_screenshot_with_exit_code_2_saying_so()
    {
        string settingsKey = OperatingSystem.IsMacOS() ? "meta+comma" : "ctrl+alt+s";
        (int code, string error) = await Run($". --key {settingsKey} --size 1600x1000 --scale 1 --crop 0,950,800,40 --screenshot cut.png");
        Assert.True(code == 2 && error.Contains("screenshot: --crop 0,950,800,40 reaches past the", StringComparison.Ordinal)
            && error.Contains("window the steps left in front (Settings)", StringComparison.Ordinal) && !File.Exists(Path.Combine(folder, "cut.png")),
            $"A crop past the Settings dialog in front was to end the screenshot with exit code 2 saying so; it exited {code} and wrote:\n{error}");
    }

    /// <summary>A screenshot's --click-name given an action's id no control shown is named by runs the action as Find Action
    /// does, the steps after it going to what it opened: Settings, whose search for IntelliJ shows its Keymap choice to
    /// click. An id no action has ends the screenshot with exit code 2 naming the nearest ids, and takes no picture.</summary>
    private async Task A_screenshot_step_runs_an_action_by_its_id_and_an_id_no_action_has_ends_it_with_exit_code_2_naming_the_nearest()
    {
        (int code, string error) = await Run([".", "--click-name", AppActions.ShowSettings, "--type", "IntelliJ", "--click-name", "KeymapChoice", "--size", "1600x1000", "--scale", "1",
            "--screenshot", "settings.png"], settings);
        Assert.True(code == 0 && File.Exists(Path.Combine(folder, "settings.png")),
            $"--click-name {AppActions.ShowSettings} was to open Settings, whose search for IntelliJ shows its Keymap choice to click; the run exited {code} and wrote:\n{error}");

        string misspelt = AppActions.ShowSettings.Remove(AppActions.ShowSettings.Length - 2, 1);
        (code, error) = await Run([".", "--click-name", misspelt, "--screenshot", "nothing.png"], settings);
        Assert.True(code == 2 && error.Contains(AppActions.ShowSettings, StringComparison.Ordinal) && !File.Exists(Path.Combine(folder, "nothing.png")),
            $"--click-name {misspelt}, an id no action has, was to end the screenshot with exit code 2 naming {AppActions.ShowSettings} among the nearest ids; it exited {code} and wrote:\n{error}");
    }

    /// <summary>A screenshot's --wait-for goes on once an element shows, or none does, once words an editor shows do, and once the
    /// window stands still; one naming what never comes ends the screenshot with exit code 1 saying which, its picture of the window as it
    /// stood kept, rather than picturing a step's work half done.</summary>
    private async Task A_screenshot_waits_for_what_its_steps_bring_and_one_that_never_comes_ends_it_keeping_the_window_as_it_stood()
    {
        File.WriteAllText(Path.Combine(folder, "plan.md"), "# Plan\n\nWater the two benches.\n");
        (int code, string error) = await Run([".", "--file", "plan.md", "--wait-for", "\"the two benches\"", "--wait-for", "no #KeymapChoice", "--click-name", AppActions.ShowSettings, "--type", "IntelliJ", "--wait-for", "#KeymapChoice",
            "--wait-for", "still", "--size", "1600x1000", "--scale", "1", "--screenshot", "settings.png"], settings);
        Assert.True(code == 0 && File.Exists(Path.Combine(folder, "settings.png")),
            $"The file's words, Settings' Keymap choice and the window standing still were each to be waited for and come; the run exited {code} and wrote:\n{error}");

        (code, error) = await Run([".", "--wait-for", "#KeymapChoice", "--screenshot", "never.png"], settings, new Dictionary<string, string> { [Waits.ScaleVariable] = "0.02" });
        Assert.True(code == 1 && error.Contains("--wait-for #KeymapChoice", StringComparison.Ordinal) && File.Exists(Path.Combine(folder, "never.png")),
            $"With Settings never opened, its Keymap choice was to end the screenshot with exit code 1 naming it, the window as it stood kept; it exited {code} and wrote:\n{error}");
    }

    /// <summary>A screenshot's --key takes a key a US keyboard types as that character, as the keymap's own keys are read:
    /// meta+, is Settings in the Mac's keymap (ctrl+, in VS Code's elsewhere, Visual Studio's having no such key there), and
    /// the steps after it go to Settings, whose search for IntelliJ shows its Keymap choice to click.</summary>
    private async Task A_screenshot_s_key_takes_a_key_as_the_character_it_types_so_meta_comma_opens_settings()
    {
        string state = TestFolders.Create("comma-state-");
        try
        {
            string settingsKey = "meta+,";
            if (!CommandKey.IsCmd)
            {
                settingsKey = "ctrl+,";
                await File.WriteAllTextAsync(Path.Combine(state, StateStore.SettingsFile), new System.Text.Json.Nodes.JsonObject
                {
                    ["version"] = global::Passenger.App.Settings.AppSettings.Upgrades.Count,
                    ["keymap"] = nameof(global::Passenger.Editor.KeymapPreset.VSCode),
                }.ToJsonString(), TestContext.Current.CancellationToken);
            }
            (int code, string error) = await Run([".", "--key", settingsKey, "--type", "IntelliJ", "--click-name", "KeymapChoice", "--size", "1600x1000", "--scale", "1",
                "--screenshot", "settings.png"], state);
            Assert.True(code == 0 && File.Exists(Path.Combine(folder, "settings.png")),
                $"--key {settingsKey} was to open Settings, whose search for IntelliJ shows its Keymap choice to click; the run exited {code} and wrote:\n{error}");
        }
        finally
        {
            TestFolders.Delete(state);
        }
    }

    /// <summary>A screenshot's pictures along the way are of its one window as the steps before each left it: one taken in
    /// German after a start in English is the picture a window started in German draws, the first the start's own, as the
    /// site's pictures in each language are taken from one setup of each scene. Both runs show no caret blink, so the two
    /// differ at most in a few pixels of an edge laid out again (a box's border, an icon's), where a word left unsaid or a
    /// row laid out otherwise would differ in hundreds.</summary>
    private async Task A_screenshots_picture_in_another_language_is_the_one_a_window_started_in_it_draws()
    {
        Dictionary<string, string> still = new() { [global::Passenger.App.SystemMotion.Variable] = "full,blink=none" };
        // Apart from the folder, whose Explorer would list them.
        string pictures = TestFolders.Create("pictures-"), state = TestFolders.Create("settings-");
        try
        {
            string first = Path.Combine(pictures, "first.png"), switched = Path.Combine(pictures, "switched.png"), started = Path.Combine(pictures, "started.png");
            (int code, string error) = await Run([".", "--size", "960x500", "--scale", "1", "--theme", "dark", "--window-buttons", "--picture", first, "--set-language", "de",
                "--screenshot", switched], settings, still);
            Assert.True(code == 0 && File.Exists(first) && File.Exists(switched), $"The screenshot's picture along the way and its last were not both taken: exit code {code}\n{error}");
            (code, error) = await Run([".", "--size", "960x500", "--scale", "1", "--theme", "dark", "--language", "de", "--window-buttons", "--screenshot", started], state, still);
            Assert.True(code == 0, $"The screenshot started in German was not taken: exit code {code}\n{error}");
            Assert.True(Differing(first, switched) > EdgePixels, "The picture before --set-language de was the one after it, so the window never followed the step");
            int differing = Differing(switched, started);
            Assert.True(differing <= EdgePixels,
                $"The picture after --set-language de differs from a window started in German in {differing} pixels, so a site picture taken from one setup in each language would not be what a person reading Passenger in that language sees");
        }
        finally
        {
            TestFolders.Delete(pictures);
            TestFolders.Delete(state);
        }
    }

    /// <summary>--scroll turns the wheel over a point in a screenshot run, down for notches above 0 and up below (#3582).</summary>
    private async Task A_screenshots_wheel_turned_down_shows_what_stands_further_on_and_turned_back_what_was_shown()
    {
        Dictionary<string, string> still = new() { [global::Passenger.App.SystemMotion.Variable] = "full,blink=none" };
        string pictures = TestFolders.Create("pictures-");
        try
        {
            File.WriteAllText(Path.Combine(folder, "long.txt"), string.Join('\n', Enumerable.Range(1, 200).Select(i => $"line {i} of two hundred")));
            string top = Path.Combine(pictures, "top.png"), down = Path.Combine(pictures, "down.png"), back = Path.Combine(pictures, "back.png");
            (int code, string error) = await Run(["long.txt", "--size", "960x500", "--scale", "1", "--theme", "dark", "--hover", "700,300", "--picture", top,
                "--scroll", "700,300,12", "--wait-for", "still", "--picture", down, "--scroll", "700,300,-12", "--wait-for", "still", "--screenshot", back], settings, still);
            Assert.True(code == 0, $"The screenshot with its wheel turned was not taken: exit code {code}\n{error}");
            Assert.True(Differing(top, down) > EdgePixels, "The wheel turned 12 notches down over a file of 200 lines left the picture as it was");
            Assert.True(Differing(top, back) <= EdgePixels, $"The wheel turned back differs from the first picture in {Differing(top, back)} pixels");
        }
        finally
        {
            TestFolders.Delete(pictures);
        }
    }

    /// <summary>A theme put in force in a window as it stands reaches every colour it shows and every place that follows the
    /// theme, as a person on the system's dark or light sees it change at sunset: breadcrumbs drawn in the dark turned
    /// light, Find in Files opened in the dark turned light, then another theme fetched as it is put in force, each picture
    /// the one a window started in that theme draws but for a few pixels of an edge drawn again. A kind's badge or muted
    /// words keeping the colour they were made in, or the popup moved by the change, differ in hundreds.</summary>
    private async Task A_screenshots_picture_after_a_theme_change_is_the_one_a_window_started_in_it_draws()
    {
        Dictionary<string, string> still = new() { [global::Passenger.App.SystemMotion.Variable] = "full,blink=none" };
        // Headings the breadcrumbs mark with a kind's badge, and words Find in Files finds, listing each file muted.
        File.WriteAllText(Path.Combine(folder, "plan.md"), "# Plan\n\n## Two weeks\n\nWater the two benches.\n");
        string[] opened = [".", "--size", "960x500", "--scale", "1", "--file", "plan.md", "--caret", "5:3"];
        string[] found = ["--key", OperatingSystem.IsMacOS() ? "meta+shift+F" : "control+shift+F", "--type", "two"];
        // Apart from the folder, whose Explorer would list them.
        string pictures = TestFolders.Create("pictures-"), light = TestFolders.Create("settings-"), other = TestFolders.Create("settings-");
        try
        {
            string Picture(string name) => Path.Combine(pictures, name + ".png");
            (int code, string error) = await Run([.. opened, "--theme", "dark", "--look", "passenger", "--picture", Picture("dark"), "--set-theme", "light",
                "--picture", Picture("switched-light"), "--set-theme", "dark", .. found, "--set-theme", "light", "--picture", Picture("switched-popup"), "--key", "escape",
                "--set-look", "harbour", "--screenshot", Picture("switched-look")], settings, still);
            Assert.True(code == 0 && File.Exists(Picture("switched-look")), $"The screenshot switching dark to light and to Harbour was not taken: exit code {code}\n{error}");
            (code, error) = await Run([.. opened, "--theme", "light", "--look", "passenger", "--picture", Picture("started-light"), .. found,
                "--screenshot", Picture("started-popup")], light, still);
            Assert.True(code == 0, $"The screenshot started in light was not taken: exit code {code}\n{error}");
            (code, error) = await Run([.. opened, "--theme", "light", "--look", "harbour", .. found, "--key", "escape", "--screenshot", Picture("started-look")], other, still);
            Assert.True(code == 0, $"The screenshot started in Harbour was not taken: exit code {code}\n{error}");
            Assert.True(Differing(Picture("dark"), Picture("switched-light")) > EdgePixels, "The picture before --set-theme light was the one after it, so the window never followed the step");
            (string Switched, string Started, string What)[] pairs = [("switched-light", "started-light", "the breadcrumbs drawn in the dark"),
                ("switched-popup", "started-popup", "Find in Files opened in the dark"), ("switched-look", "started-look", "the breadcrumbs as Harbour came")];
            foreach ((string switched, string started, string what) in pairs)
            {
                int differing = Differing(Picture(switched), Picture(started));
                Assert.True(differing <= EdgePixels,
                    $"The window switched differs from one started in its theme in {differing} pixels with {what}, so a person whose theme changes sees colours or places of the theme before ({switched}.png against {started}.png in {pictures})");
            }
        }
        finally
        {
            TestFolders.Delete(pictures);
            TestFolders.Delete(light);
            TestFolders.Delete(other);
        }
    }

    /// <summary>The most pixels a window's picture differs in from another of the same window drawn otherwise in the same
    /// state, a few of an edge laid out or drawn again (a box's border, an icon's).</summary>
    private const int EdgePixels = 64;

    /// <summary>How many pixels two pictures differ in, every one where their sizes differ.</summary>
    private static int Differing(string one, string other)
    {
        using SKBitmap first = SKBitmap.Decode(one);
        using SKBitmap second = SKBitmap.Decode(other);
        return first.Width == second.Width && first.Height == second.Height ? first.Pixels.Zip(second.Pixels).Count(pair => pair.First != pair.Second) : first.Pixels.Length;
    }

    /// <summary>The headless capture has none of the system's chrome, so on macOS the traffic lights are missing unless
    /// --window-buttons draws them, where macOS puts them on the merged bar, at any scale. Windows and Linux draw the bar's
    /// own buttons, so there the flag changes nothing. The places and colours are AppKit's own drawing of an active Dark
    /// Aqua window made as Avalonia makes Passenger's, measured in points from its top-left and in sRGB.</summary>
    private async Task A_screenshot_with_window_buttons_shows_the_traffic_lights_a_person_sees_on_macOS_and_changes_nothing_elsewhere()
    {
        (string Name, Point At, SKColor Centre)[] buttons =
        [
            ("close", new Point(16, 16), new SKColor(0xF3, 0x5B, 0x50)),
            ("minimise", new Point(39, 16), new SKColor(0xFD, 0xBE, 0x00)),
            ("zoom", new Point(62, 16), new SKColor(0x26, 0xC0, 0x00)),
        ];
        (int code, string error) = await Run(". --size 960x500 --scale 1 --crop 0,0,80,40 --theme dark --screenshot plain.png");
        Assert.True(code == 0, $"The screenshot without the window's buttons was not taken: exit code {code}\n{error}");
        using SKBitmap plain = SKBitmap.Decode(Path.Combine(folder, "plain.png"));
        foreach (int scale in (int[])[1, 2])
        {
            (code, error) = await Run($". --size 960x500 --scale {scale} --crop 0,0,80,40 --theme dark --window-buttons --screenshot buttons.png");
            Assert.True(code == 0, $"The screenshot with the window's buttons at scale {scale} was not taken: exit code {code}\n{error}");
            using SKBitmap shot = SKBitmap.Decode(Path.Combine(folder, "buttons.png"));
            if (!OperatingSystem.IsMacOS())
            {
                Assert.True(shot.Pixels.SequenceEqual(plain.Pixels), "On Windows and Linux the bar draws its own window buttons, yet --window-buttons changed the picture");
                return;
            }
            foreach ((string name, Point at, SKColor centre) in buttons)
            {
                SKColor seen = shot.GetPixel((int)(at.X * scale), (int)(at.Y * scale));
                Assert.True(Near(seen, centre),
                    $"At scale {scale} the {name} button's centre was to be macOS's {centre}, as a person sees it on an active window; the picture has {seen} there");
                SKColor without = plain.GetPixel((int)at.X, (int)at.Y);
                Assert.False(Near(without, centre), $"Without --window-buttons the {name} button's place was to be the bar's, as the headless capture draws no system chrome; it has {without}");
            }
        }

        static bool Near(SKColor a, SKColor b) => Math.Abs(a.Red - b.Red) <= 24 && Math.Abs(a.Green - b.Green) <= 24 && Math.Abs(a.Blue - b.Blue) <= 24;
    }

    /// <summary>--agent runs an agent during the capture, which joins the window as an agent joins a person's, through
    /// passenger --mcp-attach: here a shell script (PowerShell's on Windows) making one call at a time over JSON lines, as
    /// an agent's MCP client does. Typing into the editor is a tool a person's window asks about; nobody is at a capture,
    /// so it is used unasked, and the picture is taken once the agent has ended. An agent that fails ends the capture with
    /// exit code 2 and no picture.</summary>
    private async Task A_screenshot_s_agent_uses_the_window_s_tools_unasked_through_mcp_attach_and_one_that_fails_takes_no_picture()
    {
        string agent = TestFolders.Create("agent-");
        string state = TestFolders.Create("agent-state-");
        const string Initialize = """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"test","version":"1"}}}""";
        const string Initialized = """{"jsonrpc":"2.0","method":"notifications/initialized"}""";
        const string Type = """{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"ui_use","arguments":{"action":"type","app":"ide","control":"CodeEditor","text":"agent "}}}""";
        const string Read = """{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"code_read","arguments":{"path":"notes.txt","from":2,"to":2}}}""";
        string answers = Path.Combine(agent, "answers.txt");
        string command;
        if (OperatingSystem.IsWindows())
        {
            string script = Path.Combine(agent, "agent.ps1");
            await File.WriteAllTextAsync(script, $$"""
                $start = New-Object System.Diagnostics.ProcessStartInfo $env:PASSENGER, "--mcp-attach $env:PASSENGER_PID"
                $start.UseShellExecute = $false
                $start.RedirectStandardInput = $true
                $start.RedirectStandardOutput = $true
                $server = [System.Diagnostics.Process]::Start($start)
                function Ask($line, $id) {
                    $server.StandardInput.WriteLine($line)
                    do { $answer = $server.StandardOutput.ReadLine() } until ($answer -match ('"id":' + $id))
                    $answer
                }
                $answers = @(Ask '{{Initialize}}' 1)
                $server.StandardInput.WriteLine('{{Initialized}}')
                $answers += Ask '{{Type}}' 2
                $answers += Ask '{{Read}}' 3
                $server.StandardInput.Close()
                $server.WaitForExit()
                Set-Content -Path '{{answers}}' -Value $answers
                """, TestContext.Current.CancellationToken);
            command = $"powershell -NoProfile -ExecutionPolicy Bypass -File \"{script}\"";
        }
        else
        {
            string script = Path.Combine(agent, "agent.sh");
            await File.WriteAllTextAsync(script, $$"""
                cd '{{agent}}'
                mkfifo calls
                "$PASSENGER" --mcp-attach "$PASSENGER_PID" < calls > answers.txt &
                exec 3> calls
                answered() { until grep -q "\"id\":$1" answers.txt; do sleep 0.1; done; }
                echo '{{Initialize}}' >&3
                answered 1
                echo '{{Initialized}}' >&3
                echo '{{Type}}' >&3
                answered 2
                echo '{{Read}}' >&3
                answered 3
                exec 3>&-
                wait
                """, TestContext.Current.CancellationToken);
            command = $"sh \"{script}\"";
        }

        try
        {
            (int code, string error) = await Run(["notes.txt", "--caret", "2:1", "--agent", command, "--size", "960x500", "--scale", "1", "--screenshot", "out.png"], state);

            string answered = File.Exists(answers) ? await File.ReadAllTextAsync(answers, TestContext.Current.CancellationToken) : "(no answers)";
            Assert.True(code == 0 && File.Exists(Path.Combine(folder, "out.png")), $"The screenshot after its agent was not taken: exit code {code}\n{error}\nThe agent's answers:\n{answered}");
            Assert.True(answered.Contains("agent two", StringComparison.Ordinal) && !answered.Contains("\"isError\":true", StringComparison.Ordinal),
                $"The agent's ui_use was to be used unasked in the capture's window, its code_read then reading line 2 as \"agent two\"; it was answered:\n{answered}");

            string fails = OperatingSystem.IsWindows() ? "powershell -NoProfile -Command exit 3" : "sh -c \"exit 3\"";
            (code, error) = await Run([".", "--agent", fails, "--screenshot", "failed.png"], state);
            Assert.True(code == 2 && error.Contains($"screenshot: --agent '{fails}' ended with exit code 3", StringComparison.Ordinal) && !File.Exists(Path.Combine(folder, "failed.png")),
                $"An agent that failed was to end the screenshot with exit code 2 saying so, and take no picture; it exited {code} and wrote:\n{error}");
        }
        finally
        {
            // The window's socket's folder, named for its state, is outside it.
            TestFolders.Delete(global::Passenger.App.Mcp.McpHost.SocketFolderFor(state));
        }
    }

    /// <summary>A screenshot's --key presses a key as a keyboard does, the character it types with it: Shift+4 types "$" in
    /// the editor. Run where PASSENGER_SETTINGS names a folder whose settings.json turns Vim mode on, the window opens on
    /// those settings, so the same Shift+4 is Vim's "$", to the line's end, where x deletes the line's last letter.</summary>
    private async Task A_screenshot_opens_on_the_settings_kept_where_its_state_is_named_and_its_keys_type_shifted_characters()
    {
        string save = OperatingSystem.IsMacOS() ? "meta+S" : "control+S";
        string notes = Path.Combine(folder, "notes.txt");
        (int code, string error) = await Run(["notes.txt", "--caret", "1:1", "--key", "shift+4", "--key", save, "--size", "960x500", "--scale", "1", "--screenshot", "out.png"], settings);
        string typed = await File.ReadAllTextAsync(notes, TestContext.Current.CancellationToken);
        Assert.True(code == 0 && typed == "$one\ntwo\nthree\n", $"--key shift+4 was to type $ before \"one\", saved; the run exited {code} ({error}) and the file holds:\n{typed}");

        await File.WriteAllTextAsync(notes, "one\ntwo\nthree\n", TestContext.Current.CancellationToken);
        string state = TestFolders.Create("vim-state-");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(state, StateStore.SettingsFile),
                new System.Text.Json.Nodes.JsonObject { ["version"] = global::Passenger.App.Settings.AppSettings.Upgrades.Count, ["vimMode"] = true }.ToJsonString(), TestContext.Current.CancellationToken);
            (code, error) = await Run(["notes.txt", "--caret", "1:1", "--key", "shift+4", "--key", "x", "--key", save, "--size", "960x500", "--scale", "1", "--screenshot", "out.png"], state);
            string edited = await File.ReadAllTextAsync(notes, TestContext.Current.CancellationToken);
            Assert.True(code == 0 && edited == "on\ntwo\nthree\n",
                $"With Vim mode on in the named state's settings.json, $ then x were to delete the first line's last letter; the run exited {code} ({error}) and the file holds:\n{edited}");
        }
        finally
        {
            TestFolders.Delete(state);
        }
    }

    /// <summary>A screenshot only looks: what its steps type stays in the editor, never written to the file, even when
    /// another program (here its --agent) writes the file meanwhile and the File Cache Conflict question takes the Escape
    /// and Enter typed after; File, Save typed as a step writes it, and the run says on standard error that it did. One
    /// whose state no variable names keeps it in the temporary folder it is given, which it leaves as it found it.</summary>
    private async Task A_screenshot_writes_no_file_its_steps_type_into_but_one_a_step_saves_and_says_so_and_leaves_no_state_of_its_own_behind()
    {
        string notes = Path.Combine(folder, "notes.txt");
        string agent = TestFolders.Create("disk-writer-");
        string state = TestFolders.Create("disk-writer-state-");
        // Short, as the run's own is, for the runtime's socket in it.
        string given = Directory.CreateDirectory(Path.Combine(TestRun.Temporary, $"shot-{Guid.NewGuid():N}"[..13])).FullName;
        string command;
        if (OperatingSystem.IsWindows())
        {
            string script = Path.Combine(agent, "write.ps1");
            await File.WriteAllTextAsync(script, "[System.IO.File]::WriteAllText((Join-Path (Get-Location) 'notes.txt'), \"disk`n\")", TestContext.Current.CancellationToken);
            command = $"powershell -NoProfile -ExecutionPolicy Bypass -File \"{script}\"";
        }
        else
        {
            string script = Path.Combine(agent, "write.sh");
            await File.WriteAllTextAsync(script, "printf 'disk\\n' > notes.txt\n", TestContext.Current.CancellationToken);
            command = $"sh \"{script}\"";
        }
        try
        {
            (int code, string error) = await Run(["notes.txt", "--caret", "1:1", "--type", "typed ", "--key", "shift+4", "--agent", command, "--wait", "3000",
                "--key", "escape", "--key", "enter", "--type", "more", "--size", "960x500", "--scale", "1", "--screenshot", "out.png"], state);
            string held = await File.ReadAllTextAsync(notes, TestContext.Current.CancellationToken);
            Assert.True(code == 0 && held == "disk\n" && !error.Contains("screenshot: wrote", StringComparison.Ordinal),
                $"What the steps typed was to stay out of notes.txt, which holds what the agent wrote; the run exited {code} ({error}) and the file holds:\n{held}");

            string save = OperatingSystem.IsMacOS() ? "meta+S" : "control+S";
            (code, error) = await Run(["notes.txt", "--caret", "1:1", "--type", "saved ", "--key", save, "--size", "960x500", "--scale", "1", "--screenshot", "out.png"], state,
                environment: OperatingSystem.IsWindows() ? new Dictionary<string, string> { ["TMP"] = given, ["TEMP"] = given } : new Dictionary<string, string> { ["TMPDIR"] = given },
                unset: [StateStore.Variable]);
            string saved = await File.ReadAllTextAsync(notes, TestContext.Current.CancellationToken);
            Assert.True(code == 0 && saved == "saved disk\n" && error.Contains("screenshot: wrote notes.txt", StringComparison.Ordinal),
                $"File, Save as a step was to write what was typed and say so; the run exited {code} ({error}) and the file holds:\n{saved}");
            // On Windows a log a server of the screenshot's still holds keeps its state there a while; NuGet's scratch every restore shares stays.
            string scratch = Path.GetFileName(NuGetScratch.In(given, OperatingSystem.IsLinux(), Environment.UserName));
            string[] left = [];
            // The watchdog's work, once the screenshot and its children have gone, may still be under way.
            await Waiting.UntilAsync(() => (left = OperatingSystem.IsWindows() ? [] : [.. Directory.EnumerateFileSystemEntries(given, "*", SearchOption.AllDirectories)
                .Select(entry => Path.GetRelativePath(given, entry)).Where(entry => entry.Split(Path.DirectorySeparatorChar)[0] != scratch)]).Length == 0,
                TimeSpan.FromSeconds(10).Scaled(), TestContext.Current.CancellationToken, TimeSpan.FromMilliseconds(250));
            Assert.True(left.Length == 0, $"A screenshot with no state named left {string.Join(", ", left.Take(20))} in the temporary folder it was given, a folder for every screenshot taken");
        }
        finally
        {
            TestFolders.Delete(agent);
            TestFolders.Delete(state);
            TestFolders.Delete(given);
            TestFolders.Delete(global::Passenger.App.Mcp.McpHost.SocketFolderFor(state));
        }
    }

    /// <summary>A login shell whose profile traces itself and then fails, as one may where Passenger starts from the Finder
    /// or the Dock with no terminal: the log's line saying why its environment was not read quotes what it printed with
    /// the secrets it exported masked, so a log attached to an issue holds none.</summary>
    [Fact]
    public async Task A_login_shell_that_fails_is_logged_with_the_secrets_its_profile_printed_masked()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Windows gives a program the user's whole environment, so no login shell is read there");
            return;
        }
        const string Token = "ghp_PassengerTraced0123456789";
        const string Key = "PassengerTracedAwsSecret0123";
        string shell = Path.Combine(folder, "traced-shell");
        await File.WriteAllTextAsync(shell, $"""
            #!/bin/sh
            echo "+/home/someone/.zprofile:3> export GITHUB_TOKEN={Token}" >&2
            echo "+/home/someone/.zprofile:4> export AWS_SECRET_ACCESS_KEY={Key}" >&2
            exit 1
            """, TestContext.Current.CancellationToken);
        File.SetUnixFileMode(shell, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        string state = TestFolders.Create("shell-state-");

        // Started with no terminal, as from the Finder: only then is the login shell read.
        (int code, string error) = await Run([".", "--size", "960x500", "--scale", "1", "--screenshot", "out.png"], state,
            new Dictionary<string, string> { ["SHELL"] = shell }, unset: ["TERM"]);
        Assert.True(code == 0, $"The screenshot with the failing login shell was not taken: exit code {code}\n{error}");
        string log = await File.ReadAllTextAsync(Path.Combine(state, "logs", "passenger.log"), TestContext.Current.CancellationToken);
        string? unread = log.Split('\n').FirstOrDefault(l => l.Contains("The login shell's environment was not read", StringComparison.Ordinal));
        Assert.True(unread?.Contains($"{shell} -l -i: it ended with exit code 1", StringComparison.Ordinal) == true,
            $"The log does not say the login shell's environment was not read for its exit code 1:\n{log}");
        string masked = global::Passenger.App.Containers.ContainerSecrets.Masked;
        Assert.True(!log.Contains(Token, StringComparison.Ordinal) && !log.Contains(Key, StringComparison.Ordinal)
            && unread.Contains($"GITHUB_TOKEN={masked}", StringComparison.Ordinal) && unread.Contains($"AWS_SECRET_ACCESS_KEY={masked}", StringComparison.Ordinal),
            $"The log quotes the secrets the profile printed, for anyone the log is sent to:\n{unread}");
    }

    private void A_solution_or_project_given_as_a_double_click_gives_it_opens_as_the_workspace_and_neither_as_text()
    {
        // Two solutions, so the folder alone would open Alpha: only the one named makes Zebra the workspace.
        File.WriteAllText(Path.Combine(folder, "Alpha.slnx"), "<Solution />\n");
        string zebra = Path.Combine(folder, "Zebra.slnx");
        File.WriteAllText(zebra, "<Solution />\n");
        string project = Path.Combine(folder, "sub", "Tool.csproj");
        File.WriteAllText(project, "<Project Sdk=\"Microsoft.NET.Sdk\" />\n");
        MainWindow window = new() { Width = 1200, Height = 800, Autosaves = false, StartsLanguageServer = false };
        window.Show();

        window.Start(LaunchOptions.Parse([zebra]));
        Ui.Settle();
        Assert.True(window.Solution?.Path == PathNames.Canonical(zebra) && window.EditorArea.Active is null,
            $"Zebra.slnx, as Windows opens it, was to be the workspace with no file open; the solution is {window.Solution?.Path} and the editor shows {window.EditorArea.Active?.Path}");

        window.Start(LaunchOptions.Parse([project]));
        Ui.Settle();
        Assert.True(window.Folder == PathNames.Canonical(Path.GetDirectoryName(project)!) && window.WorkspaceModel?.ProjectFile == PathNames.Canonical(project)
            && window.EditorArea.Active is null,
            $"Tool.csproj was to open its folder with it as the workspace and no file open; the folder is {window.Folder}, the workspace is " +
            $"{window.WorkspaceModel?.OpenedAs} and the editor shows {window.EditorArea.Active?.Path}");
        window.Close();
    }

    /// <summary>A Linux short of fonts or of a display: one whose fontconfig lists none starts in the fonts Passenger carries,
    /// saying why; on one whose fontconfig lists a Latin face alone, a language written in another script (Passenger carries
    /// no font for one) can't be chosen, saying why and what adds a font; and a start that can reach no X display ends
    /// saying so. Each run's fontconfig and display are the test's own.</summary>
    [AvaloniaFact]
    public async Task On_a_Linux_short_of_fonts_or_of_a_display_a_start_says_what_it_lacks_and_what_gives_it()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "fontconfig gives the fonts, and the environment a window's display, on Linux alone");
        await Flow.ApartAllAsync(3, () => new CommandLineTests(),
            ("a language no installed font draws is greyed in Settings and refused on the command line and to an agent, and one kept gives way",
                t => t.A_language_no_installed_font_draws_is_greyed_in_Settings_and_refused_on_the_command_line_and_to_an_agent_and_one_kept_gives_way()),
            ("a start where fontconfig lists no font draws in the carried fonts and says why naming fc-cache",
                t => t.A_start_where_fontconfig_lists_no_font_draws_in_the_carried_fonts_and_says_why_naming_fc_cache()),
            ("a start that can reach no display ends saying what it looked for and what gives it one, and keeps no crash",
                t => t.A_start_that_can_reach_no_display_ends_saying_what_it_looked_for_and_what_gives_it_one_and_keeps_no_crash()));
    }

    /// <summary>A person's start that can reach no X display ends before Avalonia is set up with exit code 2, saying on
    /// standard error, in the system's language, and in the log what it looked for and what gives it a display: DISPLAY not
    /// set, not set in a Wayland session (which gives X through Xwayland), or naming a server that is not there. Avalonia's
    /// X11 platform ended such a start on an exception, kept as a crash the next start said; none is kept.</summary>
    private async Task A_start_that_can_reach_no_display_ends_saying_what_it_looked_for_and_what_gives_it_one_and_keeps_no_crash()
    {
        const string Lacking = "Passenger has no display to open its window on, as ";
        const string FromSession = ": start it from your desktop session, or over SSH with X forwarding (ssh -X)";
        (string? Display, string? Wayland, string? Language, string Said)[] rows =
        [
            (null, null, null, $"{Lacking}DISPLAY is not set{FromSession}"),
            (null, "wayland-7", null, $"{Lacking}DISPLAY is not set: it draws through X11, which a Wayland session gives through Xwayland, so install or enable Xwayland and start Passenger again"),
            (":987", null, null, $"{Lacking}the X server that DISPLAY names, ':987', did not answer or refused the connection{FromSession}"),
            (null, null, "de-DE", "Passenger hat kein Display, auf dem es sein Fenster öffnen kann, da DISPLAY nicht gesetzt ist: starte Passenger aus deiner Desktop-Sitzung"),
        ];
        string state = TestFolders.Create("no-display-");
        try
        {
            foreach ((string? display, string? wayland, string? language, string said) in rows)
            {
                // A person's own start, which the run's launches are not: no window opens, as no display is reached.
                Dictionary<string, string> environment = language is null ? [] : new() { [SystemLanguages.Variable] = language };
                List<string> unset = [global::Passenger.App.Mcp.McpProxy.StartVariable];
                foreach ((string variable, string? value) in new[] { (NoDisplay.X11, display), (NoDisplay.Wayland, wayland) })
                {
                    if (value is null)
                    {
                        unset.Add(variable);
                    }
                    else
                    {
                        environment[variable] = value;
                    }
                }
                (int code, string error) = await Run(["."], state, environment, unset);

                string given = $"DISPLAY {(display is null ? "not set" : $"naming {display}, where no X server is")}{(wayland is null ? string.Empty : " in a Wayland session")}";
                Assert.True(code == 2 && error.StartsWith($"passenger: {said}", StringComparison.Ordinal) && !error.Contains("Unhandled exception", StringComparison.Ordinal),
                    $"A start with {given} was to end with exit code 2 saying \"{said}\", where Avalonia's X11 platform threw; it exited {code} and wrote:\n{error}");
            }
            Assert.False(File.Exists(Path.Combine(state, "logs", CrashFile.Name)), "A start that could reach no display kept a crash, which the person's next start says Passenger ended on");
            string log = await File.ReadAllTextAsync(Path.Combine(state, "logs", "passenger.log"), TestContext.Current.CancellationToken);
            Assert.True(log.Contains($"Launch: {rows[0].Said}", StringComparison.Ordinal),
                $"A start from a menu shows nobody its standard error, and the log does not say why it opened no window:\n{log}");
        }
        finally
        {
            TestFolders.Delete(state);
            TestFolders.Delete(global::Passenger.App.Mcp.McpHost.SocketFolderFor(state));
        }
    }

    /// <summary>On a Linux whose fontconfig lists no font (none installed, or its cache out of date), Passenger starts drawing
    /// in the fonts it carries and says why on standard error and in the log, naming fc-cache -f, where Avalonia's font
    /// manager ended it at once.</summary>
    private async Task A_start_where_fontconfig_lists_no_font_draws_in_the_carried_fonts_and_says_why_naming_fc_cache()
    {
        string fonts = TestFolders.Create("no-fonts-");
        try
        {
            (int code, string error) = await Run(["notes.txt", "--size", "960x500", "--scale", "1", "--screenshot", "out.png"], settings,
                new Dictionary<string, string> { ["FONTCONFIG_FILE"] = await FontconfigAsync(fonts) });

            Assert.True(code == 0 && File.Exists(Path.Combine(folder, "out.png")),
                $"With fontconfig listing no font, Passenger did not start: it exited {code}, saying: {error}");
            Assert.True(error.Contains($"passenger: {NoSystemFont.Said}", StringComparison.Ordinal),
                $"With fontconfig listing no font, Passenger did not say why on standard error: {error}");
            string log = await File.ReadAllTextAsync(Path.Combine(settings, "logs", "passenger.log"), TestContext.Current.CancellationToken);
            Assert.True(log.Contains($"Fonts: {NoSystemFont.Said}", StringComparison.Ordinal), "With fontconfig listing no font, Passenger's log did not say why");
            Assert.Contains("fc-cache -f", NoSystemFont.Said, StringComparison.Ordinal);
        }
        finally
        {
            TestFolders.Delete(fonts);
        }
    }

    /// <summary>With fontconfig listing the carried Inter alone, --language refuses Chinese, Japanese, Hindi and Punjabi as
    /// a malformed flag is refused, saying why and naming the package of the system's distribution (on Debian and Ubuntu
    /// fonts-noto-cjk for Chinese and Japanese, fonts-noto-core for Hindi's Devanagari and Punjabi's Gurmukhi). A Chinese
    /// kept in settings.json gives way to English, said once in the log; Settings' Language row greys Simplified Chinese and
    /// the others, each named in English alone with why in its tip, and an agent's change to Hindi is refused in those words.</summary>
    private async Task A_language_no_installed_font_draws_is_greyed_in_Settings_and_refused_on_the_command_line_and_to_an_agent_and_one_kept_gives_way()
    {
        string fonts = TestFolders.Create("latin-fonts-");
        string state = TestFolders.Create("undrawn-state-");
        string agent = TestFolders.Create("undrawn-agent-");
        try
        {
            string latin = Directory.CreateDirectory(Path.Combine(fonts, "fonts")).FullName;
            await using (Stream inter = AssetLoader.Open(new Uri("avares://Passenger/Fonts/Inter-Regular.ttf")))
            await using (FileStream copy = File.Create(Path.Combine(latin, "Inter-Regular.ttf")))
            {
                await inter.CopyToAsync(copy, TestContext.Current.CancellationToken);
            }
            Dictionary<string, string> environment = new() { ["FONTCONFIG_FILE"] = await FontconfigAsync(fonts) };
            string release = File.Exists("/etc/os-release") ? await File.ReadAllTextAsync("/etc/os-release", TestContext.Current.CancellationToken) : string.Empty;
            bool debian = release.Split('\n').Any(l => l is "ID=ubuntu" or "ID=debian" or "ID_LIKE=debian");
            (string Tag, string Name, string Package)[] undrawn = [("zh-Hans", "Simplified Chinese", "fonts-noto-cjk"), ("ja", "Japanese", "fonts-noto-cjk"), ("hi", "Hindi", "fonts-noto-core"), ("pa", "Punjabi", "fonts-noto-core")];
            await Cases.EachConcurrentAsync(2, undrawn, async row =>
            {
                (string tag, string name, string package) = row;
                string checkState = TestFolders.Create("undrawn-refused-");
                try
                {
                    (int code, string error) = await Run(["notes.txt", "--language", tag, "--size", "960x500", "--scale", "1", "--screenshot", $"{tag}.png"], checkState, environment);
                    string? refused = error.Split('\n').FirstOrDefault(l => l.StartsWith($"passenger: --language {tag}: No installed font draws {name}: install one", StringComparison.Ordinal));
                    Assert.True(code == 2 && refused is not null && !File.Exists(Path.Combine(folder, $"{tag}.png")),
                        $"--language {tag}, which no installed font draws, was to be refused as a malformed flag is, saying why; it exited {code}, saying: {error}");
                    Assert.True(!debian || refused.EndsWith($"as with sudo apt install {package}, then start Passenger again", StringComparison.Ordinal),
                        $"On a Debian or Ubuntu the words were to name {package}, the package of {name}'s fonts: {refused}");
                }
                finally
                {
                    TestFolders.Delete(checkState);
                }
            }, row => row.Tag);

            // Kept from before, with Visual Studio Code's keys, whose Ctrl+, opens Settings, searched for its Language row.
            await File.WriteAllTextAsync(Path.Combine(state, StateStore.SettingsFile), new System.Text.Json.Nodes.JsonObject
            {
                ["version"] = global::Passenger.App.Settings.AppSettings.Upgrades.Count,
                ["keymap"] = nameof(global::Passenger.Editor.KeymapPreset.VSCode),
                ["displayLanguage"] = "zh-Hans",
            }.ToJsonString(), TestContext.Current.CancellationToken);
            const string Initialize = """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"test","version":"1"}}}""";
            const string Initialized = """{"jsonrpc":"2.0","method":"notifications/initialized"}""";
            const string Choices = """{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"ui_tree","arguments":{"app":"ide","filter":"ComboBoxItem","properties":["ToolTip.Tip"]}}}""";
            const string Hindi = """{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"ide_set","arguments":{"changes":{"displayLanguage":"hi"}}}}""";
            string answers = Path.Combine(agent, "answers.txt");
            string script = Path.Combine(agent, "agent.sh");
            await File.WriteAllTextAsync(script, $$"""
                cd '{{agent}}'
                mkfifo calls
                "$PASSENGER" --mcp-attach "$PASSENGER_PID" < calls > answers.txt &
                exec 3> calls
                answered() { until grep -q "\"id\":$1" answers.txt; do sleep 0.1; done; }
                echo '{{Initialize}}' >&3
                answered 1
                echo '{{Initialized}}' >&3
                echo '{{Choices}}' >&3
                answered 2
                echo '{{Hindi}}' >&3
                answered 3
                exec 3>&-
                wait
                """, TestContext.Current.CancellationToken);
            (int shown, string shot) = await Run(["notes.txt", "--key", "ctrl+,", "--type", "Language", "--click-name", "LanguageChoice", "--agent", $"sh \"{script}\"",
                "--size", "1600x1000", "--scale", "1", "--screenshot", "settings.png"], state, environment);
            string answered = File.Exists(answers) ? await File.ReadAllTextAsync(answers, TestContext.Current.CancellationToken) : "(no answers)";
            Assert.True(shown == 0, $"A window keeping Chinese was to open, in English, on Settings' Language row for its agent; it exited {shown}, saying: {shot}\nThe agent's answers:\n{answered}");
            Dictionary<int, (string Text, bool Error)> said = [];
            foreach (string line in answered.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                using System.Text.Json.JsonDocument answer = System.Text.Json.JsonDocument.Parse(line);
                if (JsonMembers.Number(answer.RootElement, "id") is int id && JsonMembers.Object(answer.RootElement, "result") is { } result)
                {
                    said[id] = (string.Concat(JsonMembers.Items(result, "content").Select(c => JsonMembers.Text(c, "text"))), JsonMembers.Bool(result, "isError") == true);
                }
            }
            string[] choices = said.TryGetValue(2, out (string Text, bool Error) tree) ? tree.Text.Split('\n') : [];
            foreach ((string tag, string name, _) in undrawn)
            {
                // Named in the window's language alone, as its own name would draw as boxes.
                string? choice = choices.FirstOrDefault(c => c.Contains($"\"{name}\"", StringComparison.Ordinal));
                Assert.True(choice is not null && choice.Contains("[disabled]", StringComparison.Ordinal)
                    && choice.Contains($"{{ToolTip.Tip=\"No installed font draws {name}: install one", StringComparison.Ordinal),
                    $"Settings' Language row was to grey {name} ({tag}), named in English alone, its tip saying why; its choices are:\n{string.Join('\n', choices)}");
            }
            Assert.True(choices.Any(c => c.Contains("\"Deutsch\"", StringComparison.Ordinal) && !c.Contains("[disabled]", StringComparison.Ordinal)),
                $"Settings' Language row, in English, was to offer German by its own name, which Inter draws; its choices are:\n{string.Join('\n', choices)}");
            Assert.True(said.TryGetValue(3, out (string Text, bool Error) set) && set.Error
                && set.Text.Contains("No installed font draws Hindi: install one", StringComparison.Ordinal),
                $"An agent's change of the language to Hindi was to be refused in the words Settings' tip says; it was answered:\n{answered}");
            string log = await File.ReadAllTextAsync(Path.Combine(state, "logs", "passenger.log"), TestContext.Current.CancellationToken);
            int told = log.Split('\n').Count(l => l.Contains("Settings: No installed font draws Simplified Chinese, so Passenger is in English: install one", StringComparison.Ordinal));
            Assert.True(told == 1, $"The Chinese kept was to give way to English, said once; the log says it {told} times:\n{log}");
        }
        finally
        {
            TestFolders.Delete(fonts);
            TestFolders.Delete(state);
            TestFolders.Delete(agent);
            TestFolders.Delete(global::Passenger.App.Mcp.McpHost.SocketFolderFor(state));
        }
    }

    /// <summary>A fontconfig of the test's own, its one folder of fonts <c>fonts</c> in <paramref name="under"/>.</summary>
    private static async Task<string> FontconfigAsync(string under)
    {
        string configuration = Path.Combine(under, "fonts.conf");
        await File.WriteAllTextAsync(configuration, $"""
            <?xml version="1.0"?>
            <!DOCTYPE fontconfig SYSTEM "urn:fontconfig:fonts.dtd">
            <fontconfig><dir>{Directory.CreateDirectory(Path.Combine(under, "fonts")).FullName}</dir><cachedir>{Path.Combine(under, "cache")}</cachedir></fontconfig>
            """, TestContext.Current.CancellationToken);
        return configuration;
    }

    /// <summary>A start that fails before its log is set up, made to throw in App.Initialize as a font or a theme read may,
    /// still ends as the runtime ends it, saying why on standard error, and keeps the exception in the log folder's
    /// crash.log and in the log; the next start lists it among the IDE's errors, its red mark shown for a click, and removes
    /// the file, logging it no second time, and the start after says nothing more of it.</summary>
    private async Task A_start_failing_before_its_log_is_set_up_leaves_why_in_the_log_once_and_the_next_start_says_it_once()
    {
        const string Failure = "a stand-in for a font that would not load";
        string crash = Path.Combine(settings, "logs", CrashFile.Name);
        string thrown = $"System.InvalidOperationException: {Failure}";
        int Logged() => File.Exists(Path.Combine(settings, "logs", "passenger.log"))
            ? File.ReadAllText(Path.Combine(settings, "logs", "passenger.log")).Split(thrown).Length - 1 : 0;
        string[] look = ["notes.txt", "--click-name", "ErrorsButton", "--size", "960x500", "--scale", "1", "--screenshot", "out.png"];

        (int code, string error) = await Run(["notes.txt", "--size", "960x500", "--scale", "1", "--screenshot", "out.png"], settings,
            new Dictionary<string, string> { [global::Passenger.App.App.FailVariable] = Failure });

        Assert.True(code is not (0 or 2) && error.Contains($"System.InvalidOperationException: {Failure}", StringComparison.Ordinal),
            $"A start made to throw in App.Initialize was to end as the runtime ends one, saying why; it exited {code} and wrote:\n{error}");
        Assert.True(File.Exists(crash), $"The start that failed before its log was set up left nothing in {Path.GetDirectoryName(crash)}");
        string kept = await File.ReadAllTextAsync(crash, TestContext.Current.CancellationToken);
        Assert.True(kept.Contains($"System.InvalidOperationException: {Failure}", StringComparison.Ordinal) && kept.Contains("App.Initialize", StringComparison.Ordinal),
            $"{CrashFile.Name} does not keep the exception the start ended on, thrown in App.Initialize:\n{kept}");
        Assert.True(Logged() == 1, $"The start that failed kept why in the log {Logged()} times, where the log has a crash once from the run it ended");

        (code, error) = await Run(look, settings);
        Assert.True(code == 0, $"The start after the failed one did not show the IDE's errors' mark for a click: it exited {code}, saying: {error}");
        Assert.False(File.Exists(crash), $"The start that said the crash left {CrashFile.Name} to say it again");
        Assert.True(Logged() == 1, $"The start that said the crash left it {Logged()} times in the log, which keeps it once, from the run it ended");

        (code, error) = await Run(look, settings);
        Assert.True(code == 2 && error.Contains("no control named ErrorsButton is shown in the window", StringComparison.Ordinal),
            $"The start after the one that said the crash still showed an IDE error: it exited {code}, saying: {error}");
    }

    /// <summary>Passenger started in the folder it opens, as a terminal in a repository starts it, works in the person's home
    /// once its command line is read, so a program started by its bare name (Avalonia's xdg-open) is never one the folder
    /// holds; a screenshot named from where it was started is still written there.</summary>
    [Fact]
    public async Task Started_in_the_folder_it_opens_Passenger_works_in_the_persons_home_once_its_command_line_is_read()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows tells another process's working folder only from inside its memory");
        string home = PathNames.Canonical(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        ProcessStartInfo start = ChildProcesses.Command(Passenger, ["--mcp", "."], folder);
        start.Environment[StateStore.Variable] = settings;
        start.RedirectStandardInput = true;
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        using Process passenger = ChildProcesses.Start(start);
        Task heard = ChildProcesses.Hear(passenger, _ => { }, _ => { });
        try
        {
            string? working = null;
            bool moved = await Waiting.UntilAsync(async () => (working = await WorkingFolderAsync(passenger.Id)) is { } now && PathNames.Same(now, home),
                TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken, TimeSpan.FromMilliseconds(100));
            Assert.True(moved, $"Passenger started in {folder} works in {working ?? "a folder lsof did not tell"}, not the home folder {home}");
        }
        finally
        {
            passenger.StandardInput.Close();
            if (!await Waiting.Within(passenger.WaitForExitAsync(TestContext.Current.CancellationToken), TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken))
            {
                ChildProcesses.Kill(passenger);
            }
            await heard;
        }

        ChildResult said = await ChildProcesses.RunAsync(ChildProcesses.Command(Passenger, [LaunchOptions.VersionFlag], folder), cancel: TestContext.Current.CancellationToken);
        Assert.True(said.Succeeded && said.Output.Trim() == $"Passenger {Product.Named}", $"Asked for its version, Passenger did not say it whole and end: {said.Output}{said.Error}");

        (int code, string error) = await Run(". --size 960x500 --scale 1 --screenshot out.png");
        Assert.True(code == 0 && File.Exists(Path.Combine(folder, "out.png")), $"The screenshot named from the folder it was started in was not written there: exit code {code}\n{error}");
    }

    /// <summary>A state folder PASSENGER_SETTINGS names by a relative path is the one it names from the folder Passenger was
    /// started in, not from the home folder it works in once its command line is read; one that cannot be made ends the
    /// start saying so, as a malformed value does, never with a crash.</summary>
    private async Task A_relative_state_folder_is_named_from_where_Passenger_started_and_one_that_cannot_be_made_ends_the_start_saying_so()
    {
        string[] screenshot = [".", "--size", "960x500", "--scale", "1", "--screenshot", "out.png"];
        (int code, string error) = await Run(screenshot, "kept-here");
        Assert.True(code == 0 && Directory.Exists(Path.Combine(folder, "kept-here", "logs")),
            $"PASSENGER_SETTINGS=kept-here, started in {folder}, did not keep the state there: exit code {code}\n{error}");

        File.WriteAllText(Path.Combine(folder, "a-file"), "not a folder\n");
        (code, error) = await Run(screenshot, Path.Combine("a-file", "state"));
        Assert.True(code == 2 && error.Contains($"{Path.Combine(PathNames.Canonical(folder), "a-file", "state")}, which {StateStore.Variable} names, could not be made", StringComparison.Ordinal)
            && !error.Contains("Unhandled exception", StringComparison.Ordinal),
            $"A state folder that cannot be made, inside a file, did not end the start saying so: exit code {code}\n{error}");
    }

    /// <summary>A copy with a data folder beside its executable keeps its state there (its log, its folder's documents) and
    /// writes nothing in the person's own folders: run as a person's window from a fresh folder, its HOME a fresh one of
    /// its own, that home stays empty, and on Windows, whose folders follow no variable, the local application data's
    /// Passenger gains nothing. A data folder that is a file ends the start saying why, as a malformed flag does.</summary>
    private async Task A_portable_copy_keeps_its_state_in_its_data_folder_and_writes_nothing_outside_it_but_the_temporary_folder()
    {
        string copy = PortableCopy(Path.Combine(folder, "Passenger"));
        string program = Path.Combine(copy, Path.GetFileName(Passenger));
        string data = Directory.CreateDirectory(Path.Combine(copy, ThisCopy.DataName)).FullName;
        string home = Directory.CreateDirectory(Path.Combine(folder, "home")).FullName;
        string opened = Directory.CreateDirectory(Path.Combine(folder, "opened")).FullName;
        string installed = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Passenger");
        HashSet<string> before = Entries(installed);
        Dictionary<string, string> apart = new() { ["HOME"] = home };
        string[] unset = [StateStore.Variable, XdgFolders.ConfigVariable, XdgFolders.DataVariable, XdgFolders.CacheVariable];

        ProcessStartInfo start = ChildProcesses.Command(program, ["--headless", opened], folder, apart);
        foreach (string variable in unset)
        {
            start.Environment.Remove(variable);
        }
        start.RedirectStandardInput = true;
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        using Process passenger = ChildProcesses.Start(start);
        List<string> said = [];
        Task heard = ChildProcesses.Hear(passenger, _ => { }, line =>
        {
            lock (said)
            {
                said.Add(line);
            }
        });
        string log = Path.Combine(data, "logs", "passenger.log");
        try
        {
            bool opening = await Waiting.UntilAsync(() => File.Exists(log) && Ui.Shared(log).Contains($"Opened {PathNames.Canonical(opened)}", StringComparison.Ordinal),
                TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken, TimeSpan.FromMilliseconds(100));
            Assert.True(opening, $"A portable copy did not open {opened} keeping its log in {log}: {(File.Exists(log) ? Ui.Shared(log) : "there is none")}\n{string.Join('\n', said)}");
        }
        finally
        {
            passenger.StandardInput.Close();
            if (!await Waiting.Within(passenger.WaitForExitAsync(TestContext.Current.CancellationToken), TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken))
            {
                ChildProcesses.Kill(passenger);
            }
            await heard;
        }

        Assert.True(Directory.EnumerateDirectories(Path.Combine(data, "workspaces")).Any(),
            $"A portable copy kept no folder's documents in {data}: {string.Join(", ", Directory.EnumerateFileSystemEntries(data))}");
        string[] written = [.. Directory.EnumerateFileSystemEntries(home, "*", SearchOption.AllDirectories)];
        Assert.True(written.Length == 0, $"A portable copy wrote in the person's home: {string.Join(", ", written)}");
        string[] gained = [.. Entries(installed).Except(before)];
        Assert.True(gained.Length == 0, $"A portable copy wrote in the local application data's state, {installed}: {string.Join(", ", gained)}");

        Directory.Delete(data, recursive: true);
        File.WriteAllText(data, "not a folder\n");
        (int code, string error) = await Run([".", "--size", "960x500", "--scale", "1", "--screenshot", "out.png"], settings, unset: [StateStore.Variable], program: program);
        // The copy says its data by its own real path, where the test's folder may be reached through a link (macOS's /var).
        string? named = error.StartsWith("passenger: ", StringComparison.Ordinal) && error.IndexOf(" is no folder", StringComparison.Ordinal) is > 0 and int end
            ? error["passenger: ".Length..end] : null;
        Assert.True(code == 2 && named is not null && PathNames.SameFile(named, data),
            $"A data file beside a copy did not end its start saying so, as a malformed flag does: exit code {code}\n{error}");
    }

    /// <summary>What a start needs of the tests' Passenger copied into <paramref name="copy"/>: the files beside it, the
    /// folders of its natives for this system and Roslyn's compiler, which it takes from the server's folder, without symbols;
    /// none of the servers, debugger or previewers it starts later.</summary>
    private static string PortableCopy(string copy)
    {
        string from = Path.GetDirectoryName(Passenger)!;
        string system = OperatingSystem.IsWindows() ? "win" : OperatingSystem.IsMacOS() ? "osx" : "linux";
        IEnumerable<string> natives = Directory.Exists(Path.Combine(from, "runtimes"))
            ? Directory.EnumerateDirectories(Path.Combine(from, "runtimes")).Where(each => Path.GetFileName(each).StartsWith(system, StringComparison.Ordinal))
            : [];
        string[] beside = [.. ((string[])["amd64", "arm64", "x86", "bin"]).Select(name => Path.Combine(from, name)).Where(Directory.Exists)];
        IEnumerable<string> compiler = Directory.EnumerateFiles(Path.Combine(from, "roslyn"), "Microsoft.CodeAnalysis*.dll")
            .Where(each => Path.GetFileNameWithoutExtension(each) is "Microsoft.CodeAnalysis" or "Microsoft.CodeAnalysis.CSharp");
        foreach (string file in Directory.EnumerateFiles(from).Concat(compiler).Concat(beside.Concat(natives).SelectMany(each => Directory.EnumerateFiles(each, "*", SearchOption.AllDirectories))))
        {
            if (file.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            string to = Path.Combine(copy, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(file, to);
        }
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(Path.Combine(copy, Path.GetFileName(Passenger)), File.GetUnixFileMode(Passenger));
        }
        return copy;
    }

    /// <summary>Every file and folder under a folder, by path; none where it is not there.</summary>
    private static HashSet<string> Entries(string folder) =>
        Directory.Exists(folder) ? [.. Directory.EnumerateFileSystemEntries(folder, "*", SearchOption.AllDirectories)] : [];

    /// <summary>The folder a process works in, as the system tells it: Linux's /proc link, macOS's lsof.</summary>
    private static async Task<string?> WorkingFolderAsync(int process)
    {
        if (OperatingSystem.IsLinux())
        {
            return Directory.ResolveLinkTarget($"/proc/{process}/cwd", returnFinalTarget: false)?.FullName;
        }
        ChildResult told = await ChildProcesses.RunAsync(ChildProcesses.Command("/usr/sbin/lsof", ["-a", "-p", process.ToString(System.Globalization.CultureInfo.InvariantCulture), "-d", "cwd", "-Fn"]),
            limit: TimeSpan.FromSeconds(30), cancel: TestContext.Current.CancellationToken);
        return told.Output.Split('\n').FirstOrDefault(line => line.StartsWith('n'))?[1..] is { Length: > 0 } named ? PathNames.Canonical(named) : null;
    }

    /// <summary>Passenger run in the test's folder with the arguments split at spaces and nothing on standard input, its
    /// exit code and what it wrote to standard error; one still running after two minutes was not refused.</summary>
    private Task<(int Code, string Error)> Run(string arguments) => Run(arguments.Split(' '), settings);

    /// <summary>Passenger (or another copy's <paramref name="program"/>) run in the test's folder with these arguments and
    /// its state in a folder of their own, with these variables in its environment over the run's, and those unset taken
    /// out of it.</summary>
    private async Task<(int Code, string Error)> Run(IReadOnlyList<string> arguments, string state, IReadOnlyDictionary<string, string>? environment = null,
        IReadOnlyList<string>? unset = null, string? program = null)
    {
        ProcessStartInfo start = new(program ?? Passenger)
        {
            WorkingDirectory = folder,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            // As Passenger writes them on every system, whatever code page this process's console has.
            StandardOutputEncoding = System.Text.Encoding.UTF8,
            StandardErrorEncoding = System.Text.Encoding.UTF8,
        };
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }
        start.Environment[StateStore.Variable] = state;
        foreach ((string variable, string value) in environment ?? new Dictionary<string, string>())
        {
            start.Environment[variable] = value;
        }
        foreach (string variable in unset ?? [])
        {
            start.Environment.Remove(variable);
        }
        using Process process = Process.Start(start)!;
        process.StandardInput.Close();
        Task<string> output = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        Task<string> error = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        limit.CancelAfter(TimeSpan.FromMinutes(2));
        try
        {
            await process.WaitForExitAsync(limit.Token);
        }
        catch (OperationCanceledException)
        {
            // Not the runtime's tree kill of this process's own child, which can hang it (ChildProcesses.Kill says why).
            global::Passenger.Core.ChildProcesses.Kill(process);
            Assert.Fail($"'passenger {string.Join(' ', arguments)}' was still running after two minutes rather than refused");
        }
        await output;
        return (process.ExitCode, (await error).Trim());
    }
}
