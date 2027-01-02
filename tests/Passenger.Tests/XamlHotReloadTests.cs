using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Debugging;
using Passenger.App.Editors;
using Passenger.App.LiveTree;
using Passenger.App.Run;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Inspector;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>XAML Hot Reload in an Avalonia app, as a person uses it: tests/Debuggees/LiveTreeApp built and launched by Run or
/// Debug, its MainWindow.axaml edited in the editor (a text, a colour, a control added) and saved, and the app's own window,
/// the same object, showing the edit in its live visual tree; an edit the app's XAML compiler refuses said with its line,
/// the app left as it was; a handler added in C# with the button that names it in XAML, applied together, C#'s first; the
/// XAML written on disk while not open, App.axaml's styles and resources, and Run with Hot Reload through the debugger;
/// what the app added in code kept through an edit and a refusal, C# applied beside XAML that failed, two files of one
/// name told apart, and a control in a folder named C#. The app is headless, so nothing shows on the screen. It runs and is debugged through the window, so the
/// tests run alone.</summary>
[Collection(ProcessAlone.Name)]
public sealed class XamlHotReloadTests : IClassFixture<XamlHotReloadTests.LiveTreeProject>
{
    private readonly LiveTreeProject project;

    public XamlHotReloadTests(LiveTreeProject project)
    {
        this.project = project;
        project.Reset();
    }

    private string Folder => PathNames.Canonical(project.Folder);

    private string Xaml => Path.Combine(Folder, "MainWindow.axaml");

    /// <summary>The password box's element, whole, before which the tests add elements.</summary>
    private const string Pin = "<TextBox x:Name=\"Pin\" PasswordChar=\"•\" />";

    /// <summary>XAML Hot Reload of a debugged Avalonia app: its saved XAML shows in its live tree, an edit its compiler
    /// refuses said at its line; C# and XAML saved together apply through the debugger, a handler and the button naming
    /// it together; and C# applied beside XAML that failed is the program's code, a breakpoint on its new line stopping
    /// there.</summary>
    [AvaloniaFact]
    public void A_debugged_avalonia_apps_saved_xaml_and_csharp_apply_together_a_refused_edit_said_at_its_line()
    {
        Flow.Step("a handler added in C# and the button naming it in XAML apply together, and the click reaches the new greeting",
            A_handler_added_in_csharp_and_the_button_naming_it_in_xaml_apply_together_and_the_click_reaches_the_new_greeting);
        Flow.Step("Run with Hot Reload applies an app's C# and XAML saved together through the debugger, not dotnet watch", () =>
        {
            try
            {
                Run_with_hot_reload_applies_an_apps_csharp_and_xaml_saved_together_through_the_debugger_not_dotnet_watch();
            }
            finally
            {
                project.Reset();
            }
        });
        Flow.Step("C# applied beside XAML that failed is the program's code, and a breakpoint on its new line stops there", () =>
        {
            try
            {
                Csharp_applied_beside_xaml_that_failed_is_the_programs_code_and_a_breakpoint_on_its_new_line_stops_there();
            }
            finally
            {
                project.Reset();
            }
        });
        Flow.Step("a debugged app's saved XAML shows in its live tree, and an edit its compiler refuses is said at its line",
            A_debugged_apps_saved_xaml_shows_in_its_live_tree_and_an_edit_its_compiler_refuses_is_said_at_its_line);
    }

    /// <summary>XAML Hot Reload of a running Avalonia app: its saved XAML, and XAML written on disk while not open,
    /// shows in its window, an edit its compiler refuses said at its line; App.axaml's styles and resources reach what
    /// they style; what the app added in code stays through an edit and one that fails; and a file's boxes are its own,
    /// not those of a file of its name elsewhere.</summary>
    [AvaloniaFact]
    public void A_running_avalonia_apps_xaml_saved_or_written_applies_to_its_own_boxes_keeping_what_the_app_added()
    {
        Flow.Step("a running app's saved XAML shows in its window, and an edit its compiler refuses is said at its line", () =>
        {
            try
            {
                A_running_apps_saved_xaml_shows_in_its_window_and_an_edit_its_compiler_refuses_is_said_at_its_line();
            }
            finally
            {
                project.Reset();
            }
        });
        Flow.Step("a running app's XAML written on disk while not open shows in its window", () =>
        {
            try
            {
                A_running_apps_xaml_written_on_disk_while_not_open_shows_in_its_window();
            }
            finally
            {
                project.Reset();
            }
        });
        Flow.Step("a running app's saved App.axaml styles and resources reach what they style", () =>
        {
            try
            {
                A_running_apps_saved_app_axaml_styles_and_resources_reach_what_they_style();
            }
            finally
            {
                project.Reset();
            }
        });
        Flow.Step("what a running app added in code stays through a saved edit and through one that fails as it loads", () =>
        {
            try
            {
                What_a_running_app_added_in_code_stays_through_a_saved_edit_and_through_one_that_fails_as_it_loads();
            }
            finally
            {
                project.Reset();
            }
        });
        Flow.Step("a XAML file's boxes in the running app are its own, not those of a file of its name in another folder",
            A_xaml_files_boxes_in_the_running_app_are_its_own_and_not_those_of_a_file_of_its_name_in_another_folder);
    }

    /// <summary>Under Debug, a save of the window's XAML puts the edits into the window as it runs: its greeting's new text,
    /// Delete's new colour and a button added, in the Live Visual Tree under the same window; then an element the XAML names
    /// that Avalonia has not is refused, said with its line in Problems' Hot Reload tab, and the window keeps what it had; and
    /// a property Delete has not, refused in its tag, shows among Delete's failures in the Live Visual Tree and not the
    /// greeting's.</summary>
    private void A_debugged_apps_saved_xaml_shows_in_its_live_tree_and_an_edit_its_compiler_refuses_is_said_at_its_line()
    {
        MainWindow window = project.Open(null, width: 1400, height: 900, languageServer: false);
        try
        {
            Ui.Launched(window, window.DebugAsync(), "the app to build and start under the debugger", TimeSpan.FromMinutes(4));
            Ui.WaitFor(() => window.LiveTree.Rows.Any(r => r.Element.Name == "Delete"),
                $"the Live Visual Tree to show the app's window ({window.LiveApp?.State} {window.LiveApp?.Problem})", TimeSpan.FromMinutes(2));
            LiveApp app = window.LiveApp!;
            long shell = Ui.Await(app.TreeAsync(), "the app's tree").Roots.Single(r => r.Type == "MainWindow").Id;

            Edit(window);
            HotReloadOutcome? before = window.Debugger.LastApplied;
            Ui.Run(window, AppActions.SaveAll);
            HotReloadOutcome applied = Said(window, before);
            Assert.True(applied.Result == HotReloadResult.Applied, $"The saved XAML did not apply: {applied.Said}");
            Assert.Contains("MainWindow.axaml (MainWindow)", applied.Said.English, StringComparison.Ordinal);
            Ui.WaitFor(() => window.LiveTree.Rows.Any(r => r.Element is { Type: "Button", Name: "Added" }), "the Live Visual Tree to show the button added");
            Shows(app, shell);

            // Lines typed above a control and not applied, then applied: choosing it goes to where it is now, both times.
            window.ApplySettings(window.Settings with { XamlWorkspace = true });
            Ui.Settle();
            int button = DeleteLine(window);
            window.EditorArea.CodeEditor.GoTo(new TextPosition(button - 1, window.EditorArea.CodeEditor.Document.Snapshot.GetLine(button - 1).Length));
            Ui.Press(window, "Enter");
            Ui.Press(window, "Enter");
            Assert.Equal(button + 2, DeleteLine(window));
            ChosenGoesToItsXaml(window, "typed above it and not applied");
            before = window.Debugger.LastApplied;
            Ui.Run(window, AppActions.SaveAll);
            HotReloadOutcome moved = Said(window, before);
            Assert.True(moved.Result == HotReloadResult.Applied, $"The lines added above Delete did not apply: {moved.Said}");
            ChosenGoesToItsXaml(window, "added above it and applied");
            window.ApplySettings(window.Settings with { XamlWorkspace = false });
            Ui.Settle();

            Typing.Replace(window, Pin, $"<TextBlok Text=\"typo\" />\n{Pin}");
            before = window.Debugger.LastApplied;
            Ui.Run(window, AppActions.SaveAll);
            HotReloadOutcome refused = Said(window, before);
            Refused(window, refused, window.BottomPanel.Problems.HotReloadProblems);
            Shows(app, shell);
            Assert.True(window.HotReloadWaits?.English.Contains("TextBlok", StringComparison.Ordinal) == true && window.Status?.Contains("TextBlok", StringComparison.Ordinal) != true,
                $"What a save could not bring in waits, the flame saying why, where it says {window.HotReloadWaits} and the status bar {window.Status}");

            // A refused edit in a control's own tag shows among that control's failures in the Live Visual Tree.
            Typing.Replace(window, "<Button x:Name=\"Delete\"", "<Button x:Name=\"Delete\" Fooo=\"1\"");
            before = window.Debugger.LastApplied;
            Ui.Run(window, AppActions.SaveAll);
            HotReloadOutcome unknown = Said(window, before);
            LiveTreeView tree = window.LiveTree;
            tree.Tree.SelectedItem = tree.Rows.First(r => r.Element.Name == "Delete");
            Ui.WaitFor(() => window.LiveDetails.Details?.Name == "Delete" && window.LiveDetails.FailuresShown.Any(f => f.StartsWith("XAML Hot Reload error: ", StringComparison.Ordinal) && f.Contains("Fooo", StringComparison.Ordinal)),
                () => $"Delete's details to show the edit refused in its tag, where they show {string.Join("; ", window.LiveDetails.FailuresShown)} ({unknown.Said})");
            tree.Tree.SelectedItem = tree.Rows.First(r => r.Element.Name == "Greeting");
            Ui.WaitFor(() => window.LiveDetails.Details?.Name == "Greeting", "the greeting's details");
            Assert.True(window.LiveDetails.FailuresShown.Count == 0, $"The greeting, whose tag has no refused edit, shows {string.Join("; ", window.LiveDetails.FailuresShown)}");
        }
        finally
        {
            End(window);
        }
    }

    /// <summary>The line of the window's Delete button in the editor's text, from zero.</summary>
    private static int DeleteLine(MainWindow window)
    {
        TextSnapshot text = window.EditorArea.CodeEditor.Document.Snapshot;
        return text.GetPosition(text.ToString().IndexOf("<Button x:Name=\"Delete\"", StringComparison.Ordinal)).Line;
    }

    /// <summary>Delete chosen in the Live Visual Tree puts the caret on its element, and its source link goes there, with lines
    /// <paramref name="added"/> (#4277).</summary>
    private static void ChosenGoesToItsXaml(MainWindow window, string added)
    {
        LiveTreeView tree = window.LiveTree;
        foreach (string name in (string[])["Greeting", "Delete"])
        {
            // The caret's own element, chosen once it has rested, comes before the person's choice.
            Ui.Settle();
            tree.Tree.SelectedItem = tree.Rows.First(r => r.Element.Name == name);
            Ui.WaitFor(() => window.LiveDetails.Details?.Name == name, () => $"{name}'s details, lines {added} (shown: {window.LiveDetails.Details?.Name}; chosen: {(tree.Tree.SelectedItem as LiveTreeRow)?.Element.Name})");
        }
        Ui.Settle();
        int line = DeleteLine(window);
        Assert.True(window.EditorArea.CodeEditor.CaretPosition.Line == line, $"With lines {added}, Delete chosen put the caret on line {window.EditorArea.CodeEditor.CaretPosition.Line + 1}, not {line + 1}");
        window.EditorArea.CodeEditor.GoTo(new TextPosition(0, 0));
        Ui.Click(window.LiveDetails.GoToSource!);
        Assert.True(window.EditorArea.CodeEditor.CaretPosition.Line == line, $"With lines {added}, Delete's source link went to line {window.EditorArea.CodeEditor.CaretPosition.Line + 1}, not {line + 1}");
    }

    /// <summary>Under Run, with no debugger, a save of the window's XAML puts the edits into the running window, said in the
    /// Run window; an edit the app's compiler refuses waits, the flame saying why and Problems listing it at its line.</summary>
    private void A_running_apps_saved_xaml_shows_in_its_window_and_an_edit_its_compiler_refuses_is_said_at_its_line()
    {
        MainWindow window = project.Open(null, width: 1400, height: 900, languageServer: false);
        try
        {
            Ui.Launched(window, window.RunAsync(), "the app to build and start", TimeSpan.FromMinutes(4));
            Ui.WaitFor(() => window.Session.RunApp is { State: LiveAppState.Connected }, $"the app's inspector to say hello ({window.Status})", TimeSpan.FromMinutes(2));
            LiveApp app = window.Session.RunApp!;
            long shell = Ui.Await(app.TreeAsync(), "the app's tree").Roots.Single(r => r.Type == "MainWindow").Id;

            Edit(window);
            // An autosave leaves it waiting; Save, with the file saved already, brings it in.
            Assert.True(window.EditorArea.SaveAll(), "The edited file was not saved");
            Ui.Settle();
            Assert.True(app.Xaml!.Changed && window.HotReloadWaits is not null, $"An autosave brought XAML into the app, or its flame says nothing waits ({window.HotReloadWaits})");
            Ui.Run(window, AppActions.Save);
            Ui.WaitFor(() => RunSays(window, "Hot Reload: XAML changes applied: MainWindow.axaml (MainWindow)"), () => $"the Run window to say the XAML applied ({window.Status})");
            Shows(app, shell);

            Typing.Replace(window, Pin, $"<TextBlok Text=\"typo\" />\n{Pin}");
            Ui.Run(window, AppActions.SaveAll);
            Ui.WaitFor(() => window.HotReloadWaits?.English.Contains("TextBlok", StringComparison.Ordinal) == true, () => $"the flame to say why the edit waits ({window.HotReloadWaits})");
            Assert.DoesNotContain("TextBlok", window.Status ?? string.Empty, StringComparison.Ordinal);
            Refused(window, null, window.BottomPanel.Problems.HotReloadProblems);
            Shows(app, shell);
        }
        finally
        {
            if (window.Runner.IsRunning)
            {
                Ui.Run(window, AppActions.Stop);
                Ui.WaitFor(() => !window.Runner.IsRunning, "the run to end");
            }
            window.Close();
        }
    }

    /// <summary>Under Run, the window's XAML written on disk while it is not open (another editor's save) reaches the running
    /// window as a save in the editor does, from the text the app's build read: its greeting's text, Delete's colour and a
    /// button added, in the window it had; the file never opened.</summary>
    private void A_running_apps_xaml_written_on_disk_while_not_open_shows_in_its_window()
    {
        MainWindow window = project.Open(null, width: 1400, height: 900, languageServer: false);
        try
        {
            Ui.Launched(window, window.RunAsync(), "the app to build and start", TimeSpan.FromMinutes(4));
            Ui.WaitFor(() => window.Session.RunApp is { State: LiveAppState.Connected }, $"the app's inspector to say hello ({window.Status})", TimeSpan.FromMinutes(2));
            LiveApp app = window.Session.RunApp!;
            long shell = Ui.Await(app.TreeAsync(), "the app's tree").Roots.Single(r => r.Type == "MainWindow").Id;
            Assert.DoesNotContain(window.EditorArea.Documents, d => PathNames.Same(d.Path, Xaml));

            File.WriteAllText(Xaml, File.ReadAllText(Xaml).Replace("Text=\"Hello\"", "Text=\"Howdy\"", StringComparison.Ordinal)
                .Replace("Background=\"Orange\"", "Background=\"SeaGreen\"", StringComparison.Ordinal)
                .Replace(Pin, $"<Button x:Name=\"Added\" Content=\"Added\" />\n{Pin}", StringComparison.Ordinal));
            Ui.WaitFor(() => RunSays(window, "Hot Reload: XAML changes applied: MainWindow.axaml (MainWindow)"),
                () => $"the Run window to say the XAML written on disk applied ({window.Status})", TimeSpan.FromMinutes(1));
            Shows(app, shell);
            Assert.DoesNotContain(window.EditorArea.Documents, d => PathNames.Same(d.Path, Xaml));
        }
        finally
        {
            if (window.Runner.IsRunning)
            {
                Ui.Run(window, AppActions.Stop);
                Ui.WaitFor(() => !window.Runner.IsRunning, "the run to end");
            }
            window.Close();
        }
    }

    /// <summary>Under Run, App.axaml's styles and resources edited and saved reach the running app: the title style's size,
    /// and its colour from a resource added, on the greeting it styles.</summary>
    private void A_running_apps_saved_app_axaml_styles_and_resources_reach_what_they_style()
    {
        MainWindow window = project.Open(null, width: 1400, height: 900, languageServer: false);
        try
        {
            Ui.Launched(window, window.RunAsync(), "the app to build and start", TimeSpan.FromMinutes(4));
            Ui.WaitFor(() => window.Session.RunApp is { State: LiveAppState.Connected }, $"the app's inspector to say hello ({window.Status})", TimeSpan.FromMinutes(2));
            LiveApp app = window.Session.RunApp!;
            Assert.Equal("20", Greeting(app).GetValueOrDefault("FontSize"));

            window.OpenFile(Path.Combine(Folder, "App.axaml"));
            Typing.Replace(window, "<Setter Property=\"FontSize\" Value=\"20\" />",
                "<Setter Property=\"FontSize\" Value=\"30\" />\n            <Setter Property=\"Foreground\" Value=\"{DynamicResource TitleBrush}\" />");
            Typing.Replace(window, "    <Application.Styles>", "    <Application.Resources>\n        <SolidColorBrush x:Key=\"TitleBrush\" Color=\"#FF8000\" />\n    </Application.Resources>\n    <Application.Styles>");
            Ui.Run(window, AppActions.SaveAll);
            Ui.WaitFor(() => RunSays(window, "Hot Reload: XAML changes applied: App.axaml"), () => $"the Run window to say App.axaml applied ({window.Status})");
            IReadOnlyDictionary<string, string> styled = new Dictionary<string, string>();
            Ui.WaitFor(() => (styled = Greeting(app)).GetValueOrDefault("FontSize") == "30",
                () => $"the greeting to take the title style's new size ({string.Join(", ", styled.Select(v => $"{v.Key}={v.Value}"))})");
            Assert.Contains("FF8000", styled.GetValueOrDefault("Foreground") ?? string.Empty, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            if (window.Runner.IsRunning)
            {
                Ui.Run(window, AppActions.Stop);
                Ui.WaitFor(() => !window.Runner.IsRunning, "the run to end");
            }
            window.Close();
        }
    }

    /// <summary>The greeting's size and colour as the running app has them.</summary>
    private static IReadOnlyDictionary<string, string> Greeting(LiveApp app) =>
        Find(Ui.Await(app.AgentTreeAsync(["FontSize", "Foreground"]), "the app's tree").Roots, "Greeting")?.Values ?? new Dictionary<string, string>();

    /// <summary>A handler added in C# and a button added in XAML that names it, applied together by Apply Hot Reload Changes:
    /// C#'s first, so the button finds the handler; a click on the new button runs it, and what it does to the greeting
    /// through its x:Name field shows on the greeting the XAML made again.</summary>
    private void A_handler_added_in_csharp_and_the_button_naming_it_in_xaml_apply_together_and_the_click_reaches_the_new_greeting()
    {
        MainWindow window = project.Open(null, width: 1400, height: 900);
        try
        {
            Ui.Launched(window, window.DebugAsync(), "the app to build and start under the debugger", TimeSpan.FromMinutes(4));
            Ui.WaitFor(() => window.LiveApp is { State: LiveAppState.Connected }, $"the app's inspector to say hello ({window.Status})", TimeSpan.FromMinutes(2));
            LiveApp app = window.LiveApp!;

            window.OpenFile(Path.Combine(Folder, "MainWindow.axaml.cs"));
            Typing.Replace(window, "public MainWindow() => InitializeComponent();",
                "public MainWindow() => InitializeComponent();\n\npublic void OnAdded(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Greeting.Text = \"Clicked\";");
            window.OpenFile(Xaml);
            Typing.Replace(window, Pin, $"<Button x:Name=\"Added\" Content=\"Added\" Click=\"OnAdded\" />\n{Pin}");
            HotReloadOutcome? before = window.Debugger.LastApplied;
            Ui.Run(window, AppActions.ApplyHotReloadChanges);
            HotReloadOutcome applied = Said(window, before);
            Assert.True(applied.Result == HotReloadResult.Applied, $"The C# and XAML edits did not apply together: {applied.Said}");
            Assert.True(applied.Said.English.IndexOf("C# changes applied", StringComparison.Ordinal) is int code and >= 0
                && applied.Said.English.IndexOf("XAML changes applied", StringComparison.Ordinal) > code, $"C#'s apply was not said first: {applied.Said}");

            Element added = Find(Ui.Await(app.TreeAsync(), "the app's tree").Roots, "Added") ?? throw new InvalidOperationException("The app has no button Added");
            Ui.Await(app.InputAsync(new InputAction(InputKinds.Click) { Element = added.Id }), "the click on the button added");
            Ui.WaitFor(() => Text(app, "Greeting") == "Clicked", () => $"the click to set the greeting through its field ({Text(app, "Greeting")})");
        }
        finally
        {
            End(window);
        }
    }

    /// <summary>Under Run with Hot Reload, an Avalonia app runs held at its start and attached to quietly for its C#, never under
    /// dotnet watch, whose app carries no inspector: a handler added in C# and the button naming it in XAML, saved, apply
    /// together, C#'s first, said in the Run window, and a click on the new button runs the handler.</summary>
    private void Run_with_hot_reload_applies_an_apps_csharp_and_xaml_saved_together_through_the_debugger_not_dotnet_watch()
    {
        MainWindow window = project.Open(null, width: 1400, height: 900);
        window.ApplySettings(window.Settings with { HotReload = true });
        try
        {
            Ui.Launched(window, window.RunAsync(), "the app to build and start with Hot Reload", TimeSpan.FromMinutes(4));
            Ui.WaitFor(() => window.Session.RunApp is { State: LiveAppState.Connected } && window.Debugger.Running.Count == 1,
                () => $"the app's inspector to say hello and the debugger to attach for Hot Reload ({window.Status})", TimeSpan.FromMinutes(2));
            Assert.False(window.Debugger.IsDebugging, "Run with Hot Reload showed a debugging session");
            LiveApp app = window.Session.RunApp!;

            window.OpenFile(Path.Combine(Folder, "MainWindow.axaml.cs"));
            Typing.Replace(window, "public MainWindow() => InitializeComponent();",
                "public MainWindow() => InitializeComponent();\n\npublic void OnAdded(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Greeting.Text = \"Clicked\";");
            window.OpenFile(Xaml);
            Typing.Replace(window, Pin, $"<Button x:Name=\"Added\" Content=\"Added\" Click=\"OnAdded\" />\n{Pin}");
            Ui.Run(window, AppActions.SaveAll);
            Ui.WaitFor(() => RunSays(window, "XAML changes applied: MainWindow.axaml (MainWindow)"), () => $"the Run window to say the XAML applied ({window.Status})",
                TimeSpan.FromMinutes(1));
            Assert.DoesNotContain("dotnet watch", Run(window), StringComparison.Ordinal);

            Element added = Find(Ui.Await(app.TreeAsync(), "the app's tree").Roots, "Added") ?? throw new InvalidOperationException("The app has no button Added");
            Ui.Await(app.InputAsync(new InputAction(InputKinds.Click) { Element = added.Id }), "the click on the button added");
            Ui.WaitFor(() => Text(app, "Greeting") == "Clicked", () => $"the click to run the handler added in C# ({Text(app, "Greeting")}; {Run(window)})");
        }
        finally
        {
            if (window.Runner.IsRunning)
            {
                Ui.Run(window, AppActions.Stop);
                Ui.WaitFor(() => !window.Runner.IsRunning, "the run to end");
            }
            window.Close();
        }
    }

    /// <summary>What the app added itself, in code, stays through a saved edit and through an edit that fails as it loads: the
    /// resources added before and after its window's XAML loaded, with the XAML's look-ups of them, a merged dictionary, a
    /// style, a template, a key binding, a class, and the one handler the root's XAML names.</summary>
    private void What_a_running_app_added_in_code_stays_through_a_saved_edit_and_through_one_that_fails_as_it_loads()
    {
        File.WriteAllText(Path.Combine(Folder, "MainWindow.axaml.cs"), Adding);
        File.WriteAllText(Xaml, File.ReadAllText(Xaml).Replace("x:Class=\"LiveTreeApp.MainWindow\"", "x:Class=\"LiveTreeApp.MainWindow\" DataContextChanged=\"OnContext\"", StringComparison.Ordinal)
            .Replace(Pin, $"<TextBlock x:Name=\"Early\" Text=\"{{StaticResource Early}}\" />\n<TextBlock x:Name=\"Coded\" Text=\"{{DynamicResource Coded}}\" />\n"
                + $"<TextBlock x:Name=\"Merged\" Text=\"{{DynamicResource Merged}}\" />\n<TextBlock x:Name=\"Counts\" />\n{Pin}", StringComparison.Ordinal));
        MainWindow window = project.Open(null, width: 1400, height: 900, languageServer: false);
        try
        {
            Ui.Launched(window, window.RunAsync(), "the app to build and start", TimeSpan.FromMinutes(4));
            Ui.WaitFor(() => window.Session.RunApp is { State: LiveAppState.Connected }, $"the app's inspector to say hello ({window.Status})", TimeSpan.FromMinutes(2));
            LiveApp app = window.Session.RunApp!;
            HoldsWhatItAdded(app);

            Edit(window);
            Ui.Run(window, AppActions.SaveAll);
            Ui.WaitFor(() => RunSays(window, "Hot Reload: XAML changes applied: MainWindow.axaml (MainWindow)"), () => $"the Run window to say the XAML applied ({window.Status})");
            HoldsWhatItAdded(app);

            Typing.Replace(window, "    <Window.Styles>", "    <Window.Resources>\n        <SolidColorBrush x:Key=\"Twice\" Color=\"Red\" />\n"
                + "        <SolidColorBrush x:Key=\"Twice\" Color=\"Blue\" />\n    </Window.Resources>\n    <Window.Styles>");
            Ui.Run(window, AppActions.SaveAll);
            Ui.WaitFor(() => window.HotReloadWaits?.English.Contains("same key", StringComparison.Ordinal) == true, () => $"the flame to say the resources' key is written twice ({window.HotReloadWaits})");
            HoldsWhatItAdded(app);
        }
        finally
        {
            if (window.Runner.IsRunning)
            {
                Ui.Run(window, AppActions.Stop);
                Ui.WaitFor(() => !window.Runner.IsRunning, "the run to end");
            }
            window.Close();
        }
    }

    /// <summary>The window's code for <see cref="What_a_running_app_added_in_code_stays_through_a_saved_edit_and_through_one_that_fails_as_it_loads"/>:
    /// what it adds, and how much of each it holds, said as the app runs.</summary>
    private const string Adding = """
        using System;
        using Avalonia.Controls;
        using Avalonia.Controls.Templates;
        using Avalonia.Input;
        using Avalonia.Styling;
        using Avalonia.Threading;

        namespace LiveTreeApp;

        public partial class MainWindow : Window
        {
            private int told;
            private int beats;

            public MainWindow()
            {
                Resources["Early"] = "Early resource";
                InitializeComponent();
                Resources["Coded"] = "Coded resource";
                Resources.MergedDictionaries.Add(new ResourceDictionary { ["Merged"] = "Merged resource" });
                Styles.Add(new Style(x => x.OfType<TextBlock>().Name("Greeting").Class("title")) { Setters = { new Setter(TextBlock.FontSizeProperty, 31d) } });
                DataTemplates.Add(new FuncDataTemplate<int>((_, _) => new TextBlock()));
                KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.F9) });
                Classes.Add("coded");
                DispatcherTimer.Run(() =>
                {
                    int before = told;
                    DataContext = new object();
                    Counts.Text = $"{Styles.Count} styles, {DataTemplates.Count} templates, {KeyBindings.Count} keys, {Resources.Count} resources, "
                        + $"{Resources.MergedDictionaries.Count} merged, {told - before} handlers, beat {++beats}";
                    return true;
                }, TimeSpan.FromMilliseconds(50));
            }

            private void OnContext(object? sender, EventArgs e) => told++;
        }

        """;

    /// <summary>The app holds all it added and no more than it should: <see cref="Adding"/>'s, beside the one style its XAML writes.</summary>
    private static void HoldsWhatItAdded(LiveApp app)
    {
        const string Held = "2 styles, 1 templates, 1 keys, 2 resources, 1 merged, 1 handlers, beat ";
        string? seen = Text(app, "Counts");
        Ui.WaitFor(() => Text(app, "Counts") is { } said && said != seen && said.StartsWith(Held, StringComparison.Ordinal),
            () => $"the app, at its next beat, to hold what it added: {Held} ({Text(app, "Counts")})");
        Assert.Equal("Early resource", Text(app, "Early"));
        Assert.Equal("Coded resource", Text(app, "Coded"));
        Assert.Equal("Merged resource", Text(app, "Merged"));
        Assert.Equal("31", Greeting(app).GetValueOrDefault("FontSize"));
        Assert.Contains("coded", Ui.Await(app.TreeAsync(), "the app's tree").Roots.Single(r => r.Type == "MainWindow").Classes);
    }

    /// <summary>C# applied beside XAML the app's compiler refuses: what comes of it is the XAML's error, but the program runs the
    /// new C#, so the file's lines are the program's from then, and a breakpoint on the line the edit added stops there with
    /// its new local.</summary>
    private void Csharp_applied_beside_xaml_that_failed_is_the_programs_code_and_a_breakpoint_on_its_new_line_stops_there()
    {
        string code = PathNames.Canonical(project.Rewrite("MainWindow.axaml.cs", Beating));
        MainWindow window = project.Open(null, width: 1400, height: 900);
        try
        {
            Ui.Launched(window, window.DebugAsync(), "the app to build and start under the debugger", TimeSpan.FromMinutes(4));
            Ui.WaitFor(() => window.LiveApp is { State: LiveAppState.Connected }, $"the app's inspector to say hello ({window.Status})", TimeSpan.FromMinutes(2));

            window.OpenFile(code);
            Typing.Replace(window, "beats++;", "beats++;\n        int twice = beats * 2;\n        beats = twice - beats;");
            window.OpenFile(Xaml);
            Typing.Replace(window, Pin, $"<TextBlok Text=\"typo\" />\n{Pin}");
            HotReloadOutcome? before = window.Debugger.LastApplied;
            Ui.Run(window, AppActions.ApplyHotReloadChanges);
            HotReloadOutcome applied = Said(window, before);
            Assert.True(applied.Result == HotReloadResult.Errors, $"The misspelt element was not refused as an error: {applied.Said}");
            Assert.Contains("C# changes applied", applied.Said.English, StringComparison.Ordinal);

            window.OpenFile(code);
            CodeEditor editor = window.EditorArea.CodeEditor;
            int added = Array.FindIndex(window.EditorArea.Active!.Text.Snapshot.ToString().Split('\n'), l => l.Contains("beats = twice", StringComparison.Ordinal));
            editor.GoTo(new TextPosition(added, 8));
            Ui.Run(window, AppActions.ToggleBreakpoint);
            Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Paused && window.Debugger.Stop is not null, "the app to stop at the breakpoint on the line C# added");
            Ui.Settle();
            Assert.Contains(new LineMark(added, LineMarkKind.ExecutionPoint), editor.LineMarks);
            Ui.WaitFor(() => window.BottomPanel.Debug.Tree.Rows.Any(r => r.Name == "twice"), "the added local in Variables");
        }
        finally
        {
            End(window);
        }
    }

    /// <summary>The window's code for <see cref="Csharp_applied_beside_xaml_that_failed_is_the_programs_code_and_a_breakpoint_on_its_new_line_stops_there"/>:
    /// a method the app calls as it runs, whatever the test's windows do.</summary>
    private const string Beating = """
        using System;
        using Avalonia.Controls;
        using Avalonia.Threading;

        namespace LiveTreeApp;

        public partial class MainWindow : Window
        {
            private int beats;

            public MainWindow()
            {
                InitializeComponent();
                DispatcherTimer.Run(Beat, TimeSpan.FromMilliseconds(50));
            }

            private bool Beat()
            {
                beats++;
                return true;
            }
        }

        """;

    /// <summary>Two files of one name in two folders, whose elements stand at the same lines and columns, are asked of apart:
    /// each answers its own elements' boxes, and not the other's.</summary>
    private void A_xaml_files_boxes_in_the_running_app_are_its_own_and_not_those_of_a_file_of_its_name_in_another_folder()
    {
        foreach ((string inside, string shows) in new[] { ("A", "First"), ("B", "Second") })
        {
            Directory.CreateDirectory(Path.Combine(Folder, inside));
            File.WriteAllText(Path.Combine(Folder, inside, "Card.axaml"), $"""
                <UserControl xmlns="https://github.com/avaloniaui"
                             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                             x:Class="LiveTreeApp.{inside}.Card">
                    <TextBlock Text="{shows}" Height="40" />
                </UserControl>

                """);
            File.WriteAllText(Path.Combine(Folder, inside, "Card.axaml.cs"), $$"""
                using Avalonia.Controls;

                namespace LiveTreeApp.{{inside}};

                public partial class Card : UserControl
                {
                    public Card() => InitializeComponent();
                }

                """);
        }
        File.WriteAllText(Xaml, File.ReadAllText(Xaml).Replace("x:Class=\"LiveTreeApp.MainWindow\"",
            "xmlns:a=\"using:LiveTreeApp.A\" xmlns:b=\"using:LiveTreeApp.B\" x:Class=\"LiveTreeApp.MainWindow\"", StringComparison.Ordinal)
            .Replace(Pin, $"<a:Card />\n<b:Card />\n{Pin}", StringComparison.Ordinal));
        MainWindow window = project.Open(null, width: 1400, height: 900, languageServer: false);
        try
        {
            Ui.Launched(window, window.RunAsync(), "the app to build and start", TimeSpan.FromMinutes(4));
            Ui.WaitFor(() => window.Session.RunApp is { State: LiveAppState.Connected }, $"the app's inspector to say hello ({window.Status})", TimeSpan.FromMinutes(2));
            LiveApp app = window.Session.RunApp!;
            IReadOnlyList<PlacedBox> first = [];
            IReadOnlyList<PlacedBox> second = [];
            Ui.WaitFor(() =>
            {
                first = Ui.Await(app.PlacedAsync(Path.Combine(Folder, "A", "Card.axaml")), "where the first card shows");
                second = Ui.Await(app.PlacedAsync(Path.Combine(Folder, "B", "Card.axaml")), "where the second card shows");
                return first.Count > 0 && second.Count > 0;
            }, "the app to show both cards");
            Assert.Empty(first.Select(p => p.Box).Intersect(second.Select(p => p.Box)));
        }
        finally
        {
            if (window.Runner.IsRunning)
            {
                Ui.Run(window, AppActions.Stop);
                Ui.WaitFor(() => !window.Runner.IsRunning, "the run to end");
            }
            window.Close();
        }
    }

    /// <summary>What the Run window says.</summary>
    private static string Run(MainWindow window)
    {
        window.BottomPanel.Run.Flush();
        return window.BottomPanel.Run.Document.Snapshot.ToString();
    }

    /// <summary>The window's XAML edited as a person types: the greeting's text, Delete's colour, and a button added.</summary>
    private void Edit(MainWindow window)
    {
        window.OpenFile(Xaml);
        Typing.Replace(window, "Text=\"Hello\"", "Text=\"Howdy\"");
        Typing.Replace(window, "Background=\"Orange\"", "Background=\"SeaGreen\"");
        Typing.Replace(window, Pin, $"<Button x:Name=\"Added\" Content=\"Added\" />\n{Pin}");
    }

    /// <summary>The app shows the edits in the window it had: the same window, the greeting's text, Delete's colour, the
    /// button added.</summary>
    private static void Shows(LiveApp app, long shell)
    {
        Element root = Ui.Await(app.AgentTreeAsync(["Background"]), "the app's tree").Roots.Single(r => r.Type == "MainWindow");
        Assert.True(root.Id == shell, "The app's window is another than the one it had: the XAML made a new window rather than the one shown again");
        Assert.Equal("Howdy", Find([root], "Greeting")?.Text);
        Assert.Equal("SeaGreen", Find([root], "Delete")?.Values?.GetValueOrDefault("Background"));
        Assert.NotNull(Find([root], "Added"));
    }

    /// <summary>The refused edit said at the editor's line of the element Avalonia has not, the outcome (when the debugger
    /// said it) an error that applied nothing.</summary>
    private void Refused(MainWindow window, HotReloadOutcome? outcome, IReadOnlyList<Problem>? problems)
    {
        if (outcome is not null)
        {
            Assert.True(outcome.Result == HotReloadResult.Errors, $"The misspelt element was not refused as an error: {outcome.Said}");
        }
        int line = Array.FindIndex(File.ReadAllLines(Xaml), l => l.Contains("TextBlok", StringComparison.Ordinal));
        Problem problem = Assert.Single(problems ?? [], p => p.Severity == ProblemSeverity.Error);
        Assert.Equal((Xaml, line), (problem.Path, problem.Position.Line));
        Assert.Contains("TextBlok", problem.Message, StringComparison.Ordinal);
    }

    private static HotReloadOutcome Said(MainWindow window, HotReloadOutcome? before)
    {
        Ui.WaitFor(() => window.Debugger.LastApplied is { } now && now != before, () => $"Hot Reload to say what the XAML came to ({window.Status})");
        return window.Debugger.LastApplied!;
    }

    private static bool RunSays(MainWindow window, string words)
    {
        OutputView run = window.BottomPanel.Run;
        run.Flush();
        return run.Document.Snapshot.ToString().Contains(words, StringComparison.Ordinal);
    }

    private static string? Text(LiveApp app, string name) => Find(Ui.Await(app.AgentTreeAsync([]), "the app's tree").Roots, name)?.Text;

    private static Element? Find(IEnumerable<Element> elements, string name) =>
        elements.Select(e => e.Name == name ? e : Find(e.Children, name)).FirstOrDefault(e => e is not null);

    private static void End(MainWindow window)
    {
        if (window.Debugger.IsDebugging)
        {
            Ui.Run(window, AppActions.Stop);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
        }
        window.Close();
    }

    /// <summary>tests/Debuggees/LiveTreeApp in a folder of its own, restored once for the class's tests.</summary>
    public sealed class LiveTreeProject : SharedProject
    {
        public LiveTreeProject()
            : base("xamlreload-")
        {
            AvaloniaApp.Debuggee(Folder, "LiveTreeApp");
            // The first build makes bin, which a reset would take for a file the test added: made now, the folder stays as reset.
            Directory.CreateDirectory(PathOf("bin"));
        }

        public override ValueTask InitializeAsync() => new(PrepareAsync(byRealPath: true));
    }
}
