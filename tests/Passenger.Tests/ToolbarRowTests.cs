using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Run;
using Passenger.App.Settings;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.Tests;

/// <summary>The toolbar in a row, as Cubicle has it: under a title bar that keeps the menus, the search, the solution's name
/// and Settings, or in the title bar itself where the system has the menus (macOS); its buttons from the left, those with no
/// room behind More, reached and gone along by the keys, a press leaving the keys in the editor; and the title bar's
/// toolbar as it was once a person asks for that.</summary>
[AboutMacOS]
public sealed class ToolbarRowTests : IDisposable
{
    private readonly string folder = TestFolders.Create("toolbar-row-");

    public void Dispose() => TestFolders.Delete(folder);

    /// <summary>The buttons of the row in their order, by their names, but those only some folders show.</summary>
    private static readonly string[] InOrder =
    [
        "BackButton", "ForwardButton", "NewItemButton", "OpenFileButton", "SaveButton", "SaveAllButton", "UndoButton", "RedoButton",
        "RunConfigButton", "RunButton", "DebugButton", "ProfileButton", "StopButton", "BuildButton", "BranchButton",
    ];

    [AvaloniaFact]
    public void The_toolbar_stands_in_a_row_as_the_theme_or_the_person_has_it()
    {
        Flow.Step("under the title bar with the menus in it the row starts at the left and what has no room is behind More", () => Holding(systemMenus: false, Stands_from_the_left_with_the_rest_behind_More));
        Flow.Step("in the title bar itself where the system has the menus", () => Holding(systemMenus: true, Stands_from_the_left_with_the_rest_behind_More));
        Flow.Step("the keys go along the row and a press on it leaves them in the editor", () => Holding(systemMenus: false, The_keys_go_along_it_and_a_press_leaves_them_in_the_editor));
        Flow.Step("a part gone from any row for want of room takes what it holds from the keys and from a screen reader until it is back", A_part_gone_takes_what_it_holds_from_the_keys_and_from_a_screen_reader);
        Flow.Step("a part narrowed to nothing is passed over by the keys and a screen reader until it has room", A_part_narrowed_to_nothing_is_passed_over_by_the_keys_and_a_screen_reader_until_it_has_room);
        Flow.Step("a container's port is never reached unseen however narrow its row", A_containers_port_is_never_reached_unseen_however_narrow_its_row);
        Flow.Step("the persons own choice puts the toolbar back at the title bars ends as it was", () => Holding(systemMenus: false, The_persons_choice_puts_it_back_as_it_was));
    }

    private void Holding(bool systemMenus, Action<MainWindow> step)
    {
        MainWindow.SystemMenuBar = systemMenus;
        File.WriteAllText(Path.Combine(folder, "Storefront.Administration.csproj"), TestProjects.Console());
        File.WriteAllText(Path.Combine(folder, "Program.cs"), "System.Console.WriteLine(1);\n");
        MainWindow window = Ui.OpenFolder(folder, width: 1700, languageServer: false);
        try
        {
            window.OpenFile("Program.cs");
            Ui.WaitFor(() => window.Configurations.Count > 0, "the project's run configuration");
            step(window);
        }
        finally
        {
            window.ApplySettings(new AppSettings());
            window.Close();
            MainWindow.SystemMenuBar = OperatingSystem.IsMacOS();
        }
    }

    private static void Stands_from_the_left_with_the_rest_behind_More(MainWindow window)
    {
        window.ApplySettings(window.Settings with { Look = SourcedTheme.BuiltIn("Cubicle") });
        Ui.Settle();
        Border bar = Named<Border>(window, "Toolbar");
        Border row = Named<Border>(window, "ToolRow");
        Assert.True(window.ToolbarInRow && row.IsEffectivelyVisible != MainWindow.SystemMenuBar,
            $"Cubicle's toolbar stands {(window.ToolbarInRow ? "in a row" : "at the title bar's ends")}, a row of its own {(row.IsEffectivelyVisible ? "shown" : "hidden")} with the system's menus {MainWindow.SystemMenuBar}");
        Border held = MainWindow.SystemMenuBar ? bar : row;
        Button[] shown = [.. InOrder.Select(name => Button(window, name)).Where(b => b.IsVisible)];
        Assert.True(shown.All(b => held.IsVisualAncestorOf(b)) && shown.Length >= InOrder.Length - 1, $"The row holds only {string.Join(", ", shown.Where(held.IsVisualAncestorOf).Select(b => b.Name))}");
        Assert.True(shown.Zip(shown.Skip(1)).All(p => Placed(window, p.First).Right <= Placed(window, p.Second).Left + 0.5) && window.ToolsGone.Count == 0,
            $"At {window.Width} wide the row's buttons stand {string.Join(", ", shown.Select(b => $"{b.Name} at {Placed(window, b)}"))}, {window.ToolsGone.Count} of them behind More");
        Assert.True(Placed(window, shown[0]).Left < 110, $"The row starts at {Placed(window, shown[0]).Left}, not at the window's left");
        if (OperatingSystem.IsMacOS() && MainWindow.SystemMenuBar)
        {
            // In full screen the traffic lights are gone, and the row starts where they stood.
            window.WindowState = WindowState.FullScreen;
            Ui.Settle();
            Assert.True(Placed(window, shown[0]).Left < 30, $"In full screen the row starts at {Placed(window, shown[0]).Left}, past the room of traffic lights that are not there");
            window.WindowState = WindowState.Normal;
            Ui.Settle();
        }
        foreach (string kept in (string[])["SearchButton", "ProjectButton", "SettingsButton"])
        {
            Assert.True(bar.IsVisualAncestorOf(Button(window, kept)) && Button(window, kept).IsEffectivelyVisible, $"The title bar does not keep {kept}");
        }
        foreach (Border along in (Border[])[bar, row])
        {
            Button[] stops = [.. along.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.Focusable && KeyboardNavigation.GetIsTabStop(b) && b.Bounds.Width > 0 && b.Opacity > 0)];
            Assert.True(stops.Zip(stops.Skip(1)).All(p => Placed(window, p.First).Left < Placed(window, p.Second).Left),
                $"Tab goes along {along.Name} by {string.Join(", ", stops.Select(b => $"{b.Name} at {Placed(window, b).Left:0}"))}, not from the left as it reads");
        }
        Assert.Empty(HeardFaults.Of(window, "Cubicle's window"));
        string? run = AutomationProperties.GetName(Button(window, "RunConfigButton"));
        string? build = AutomationProperties.GetName(Button(window, "BuildConfigButton"));
        Assert.True(run?.Contains(window.Configuration!.Name, StringComparison.Ordinal) == true && build?.Contains(window.FindControl<TextBlock>("BuildConfigName")!.Text!, StringComparison.Ordinal) == true,
            $"A screen reader hears the run configuration's box as '{run}' and the build configuration's as '{build}', not what is chosen in each");

        window.Width = MainWindow.SmallestWidth;
        Ui.Settle();
        Button more = Button(window, "MoreToolsButton");
        Control[] gone = [.. window.ToolsGone.OfType<Button>().Where(b => b.IsVisible)];
        Button[] left = [.. window.GetVisualDescendants().OfType<Button>().Where(b => (bar.IsVisualAncestorOf(b) || row.IsVisualAncestorOf(b)) && b.IsEffectivelyVisible && b.Bounds.Width > 0 && b.Opacity > 0)];
        Assert.True(left.All(b => Placed(window, b).Left >= 0 && Placed(window, b).Right <= window.Width + 0.5) && gone.Length > 0 == more.Opacity > 0,
            $"At {window.Width} wide {string.Join(", ", left.Where(b => Placed(window, b).Right > window.Width + 0.5).Select(b => b.Name))} stand past the window's edge, with {gone.Length} behind More {(more.Opacity > 0 ? "shown" : "hidden")}");
        Run_and_what_it_runs_stay_in_every_carried_language(window);
        What_comes_with_a_run_moves_nothing(window);
        Assert.True(Room(window, bar) >= 40, $"At {window.Width} wide the title bar leaves {Room(window, bar)} to take hold of the window by");
        Assert.Empty(HeardFaults.Of(window, $"Cubicle's window at {window.Width} wide"));
        Hears_each_button_where_it_shows(window, gone, more);
        if (gone.Length > 0)
        {
            Ui.Click(more);
            ContextMenu? menu = window.GetVisualDescendants().OfType<ContextMenu>().FirstOrDefault(m => m.IsOpen);
            Assert.True(menu?.Items.Count == gone.Length, $"More lists {menu?.Items.Count} of the {gone.Length} buttons with no room");
            menu?.Close();
        }
    }

    /// <summary>Whoever hears the window or goes along it by Tab meets More in place of the buttons behind it, and each of
    /// them again, and no More, once the row has room for all.</summary>
    private static void Hears_each_button_where_it_shows(MainWindow window, Control[] gone, Button more)
    {
        double narrow = window.Width;
        foreach ((double width, bool behind) in ((double, bool)[])[(narrow, gone.Length > 0), (1700, false), (narrow, gone.Length > 0)])
        {
            window.Width = width;
            Ui.Settle();
            HashSet<Control> heard = [.. AccessibilityTests.Walk(ControlAutomationPeer.CreatePeerForElement(window)).OfType<ControlAutomationPeer>().Select(p => p.Owner)];
            Control[] wrong = [.. gone.Where(b => heard.Contains(b) == behind || KeyboardNavigation.GetIsTabStop(b) == behind), .. heard.Contains(more) != behind || KeyboardNavigation.GetIsTabStop(more) != behind ? [more] : (Control[])[]];
            Assert.True(wrong.Length == 0, $"At {width} wide, {string.Join(", ", gone.Select(b => b.Name))} {(behind ? "behind More" : "shown")}, a screen reader and Tab meet or miss {string.Join(", ", wrong.Select(b => b.Name))} against what shows");
        }
    }

    /// <summary>However long Run's word is in a language, Run, Debug, Stop, the configuration built, its words whole, and the
    /// one run stay in the narrowest window's row, other buttons gone behind More first.</summary>
    private static void Run_and_what_it_runs_stay_in_every_carried_language(MainWindow window)
    {
        Button built = Button(window, "BuildConfigButton");
        Ui.WaitFor(() => built.IsVisible, "the project's build configurations");
        List<string> wrong = [];
        try
        {
            foreach (UiLanguage language in LanguageSetting.Carried.Select(c => UiLanguage.Of(c.Name, LanguageSetting.Carried)!).Prepend(UiLanguage.English))
            {
                UiLanguage.Put(language);
                Ui.Settle();
                string[] gone = [.. ((string[])["RunButton", "DebugButton", "StopButton", "BuildConfigButton", "RunConfigButton"]).Where(name => window.ToolsGone.Contains(Button(window, name)))];
                TextBlock words = window.FindControl<TextBlock>("BuildConfigName")!;
                bool pair = window.ToolsGone.Contains(Button(window, "UndoButton")) == window.ToolsGone.Contains(Button(window, "RedoButton"));
                if (!pair || gone.Length > 0 || words.TextLayout.TextLines.Any(line => line.HasCollapsed) || Placed(window, Button(window, "SettingsButton")).Right > window.Width + 0.5)
                {
                    wrong.Add($"in {language.Tag} {(gone.Length > 0 ? $"{string.Join(", ", gone)} went behind More" : "all stay")}, '{words.Text}' {built.Bounds.Width:0} wide, Undo and Redo {(pair ? "together" : "one without the other")}");
                }
            }
        }
        finally
        {
            UiLanguage.Put(LanguageSetting.InForce(null));
            Ui.Settle();
        }
        Assert.True(wrong.Count == 0, $"At {window.Width} wide the row does not say what Run runs: {string.Join("; ", wrong)}");
    }

    /// <summary>Hot Reload's button and Pause come and go, as programs start and end, in any order, and Run turning to Rerun,
    /// at any width, in the row and on the title bar: every other button stands where it stood, each of the two as well, so a
    /// pointer that pressed Debug is on Debug still, never on Profile (#3632). In the row they are the last, Hot Reload's shown
    /// nowhere rather than move one where there is no room; Pause's room is kept, as both's are on the title bar.</summary>
    private static void What_comes_with_a_run_moves_nothing(MainWindow window)
    {
        AppSettings stood = window.Settings;
        What_comes_with_a_run_moves_nothing(window, last: true);
        window.ApplySettings(stood with { Toolbar = ToolbarPlace.TitleBar });
        What_comes_with_a_run_moves_nothing(window, last: false);
        window.ApplySettings(stood);
        Ui.Settle();
    }

    private static void What_comes_with_a_run_moves_nothing(MainWindow window, bool last)
    {
        (Button reload, Button pause, Button run) = (Button(window, "HotReloadButton"), Button(window, "PauseButton"), Button(window, "RunButton"));
        string[] before = ["ProjectButton", "BranchButton", "BackButton", "ForwardButton", "BuildConfigButton", "RunConfigButton", "RunButton", "DebugButton", "ProfileButton", "StopButton",
            "BuildButton", "SearchButton", "SettingsButton"];
        List<string> moved = [];
        foreach (double width in (double[])[MainWindow.SmallestWidth, 1040, 1120, 1200, 1280, 1360, 1440, 1520, 1600, 1700])
        {
            window.Width = width;
            Ui.Settle();
            Rect[] stood = [.. before.Select(name => Placed(window, Button(window, name)))];
            Dictionary<Button, Rect> came = [];
            foreach ((bool reloads, bool pauses, bool runs) in (ReadOnlySpan<(bool, bool, bool)>)[(true, false, true), (true, true, true), (false, true, false), (true, true, false), (false, false, false)])
            {
                (reload.IsVisible, pause.IsVisible) = (reloads, pauses);
                ActionButtons.Shows(run, ProgramButton.Start(AppActions.RunProgram, runs ? Passenger.Core.Words.Verbatim("Storefront.Administration") : null), window.Actions);
                Ui.Settle();
                string when = $"at {width} wide with {(reloads ? "Hot Reload's button" : "no Hot Reload")}, {(pauses ? "Pause" : "no Pause")} and {(runs ? "Rerun" : "Run")}";
                moved.AddRange(before.Where((name, i) => Placed(window, Button(window, name)) != stood[i]).Select(name => $"{name} {when}"));
                foreach (Button each in ((Button[])[reload, pause]).Where(b => b.IsVisible && b.Opacity == 1))
                {
                    Rect own = Placed(window, each);
                    if (own != (came.TryGetValue(each, out Rect at) ? at : came[each] = own) || own.Width <= 0 || (last ? own.Left < Placed(window, Button(window, "BranchButton")).Right : own.Right > Placed(window, Button(window, "BuildButton")).Left))
                    {
                        moved.Add($"{each.Name} at {own} {when}, not {(last ? "after the branch" : "before Build")} or not where it came");
                    }
                }
                if (pauses && pause.Opacity < 1 || reloads && reload.Opacity < 1 && (!last || width == 1700))
                {
                    moved.Add($"{(pauses && pause.Opacity < 1 ? "Pause" : "Hot Reload's button")} is out of sight {when}");
                }
            }
        }
        window.Width = MainWindow.SmallestWidth;
        Ui.Settle();
        Assert.True(moved.Count == 0, $"As what comes with a run came and went: {string.Join("; ", moved)}");
    }

    private static void The_keys_go_along_it_and_a_press_leaves_them_in_the_editor(MainWindow window)
    {
        window.ApplySettings(window.Settings with { Toolbar = ToolbarPlace.Row });
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.Focus();
        string before = editor.Document!.Snapshot.ToString();
        Ui.Settle();
        (Button undo, Button redo) = (Button(window, "UndoButton"), Button(window, "RedoButton"));
        Assert.True(!undo.IsEnabled && !redo.IsEnabled && window.Actions[EditorActions.Undo]!.WhyNot(window.Actions.Context()) is not null,
            $"In a file nobody changed Undo is {(undo.IsEnabled ? "offered" : "greyed")} and Redo {(redo.IsEnabled ? "offered" : "greyed")} on the toolbar");
        Ui.Type(window, "X", "x");
        Assert.True(undo.IsEnabled && !redo.IsEnabled, $"With one change made Undo is {(undo.IsEnabled ? "offered" : "greyed")} and Redo {(redo.IsEnabled ? "offered" : "greyed")}");
        Button save = Button(window, "SaveButton");
        Assert.True(save.IsEnabled, "Save is greyed with the file shown changed");
        Ui.Click(Button(window, "UndoButton"));
        Assert.True(editor.Document.Snapshot.ToString() == before && editor.IsKeyboardFocusWithin,
            $"Undo on the toolbar left the text {(editor.Document.Snapshot.ToString() == before ? "as it was" : "changed")} and the keys {(editor.IsKeyboardFocusWithin ? "in the editor" : "elsewhere")}");
        Ui.Settle();
        Assert.True(!undo.IsEnabled && redo.IsEnabled, $"With the one change taken back Undo is {(undo.IsEnabled ? "offered" : "greyed")} and Redo {(redo.IsEnabled ? "offered" : "greyed")}");

        // Words the file holds none of, so no match moves the caret and only the field's own change is heard.
        Ui.Press(window, Ui.Shortcut(AppActions.Find));
        TextBox field = Assert.IsAssignableFrom<TextBox>(Focused(window));
        TypedText.Set(field, string.Empty);
        Ui.Settle();
        Assert.True(!undo.IsEnabled && !redo.IsEnabled, $"In a field nobody typed in Undo is {(undo.IsEnabled ? "offered" : "greyed")} and Redo {(redo.IsEnabled ? "offered" : "greyed")}");
        Ui.Type(window, "Q", "q");
        Assert.True(undo.IsEnabled, "Undo stays greyed on the toolbar as a field is typed in, though it takes that typing back");
        TypedText.Set(field, "qqq");
        Ui.Settle();
        Assert.True(!field.CanUndo && !undo.IsEnabled, $"With other text given to the field it has {(field.CanUndo ? "typing" : "nothing")} to take back and Undo is {(undo.IsEnabled ? "offered" : "greyed")}");
        Ui.Press(window, "ESCAPE");

        Button(window, "SettingsButton").Focus(NavigationMethod.Tab);
        window.Actions.Run(AppActions.NextRegion);
        Ui.Settle();
        Assert.True(Focused(window) is { } entered && Named<Border>(window, "ToolRow").IsVisualAncestorOf(entered), $"Next Region from the title bar gave the keys to {Focused(window)?.Name}, not to the toolbar's row under it");
        Button first = Button(window, "NewItemButton");
        first.Focus(NavigationMethod.Tab);
        Ui.Press(window, "RIGHT");
        Assert.True(Focused(window) == Button(window, "OpenFileButton"), $"Right from New Item gave the keys to {Focused(window)?.Name}");
        Ui.Press(window, "LEFT");
        Ui.Press(window, "LEFT");
        Assert.True(Focused(window) is Button { Name: not null } round && round != first && Named<Border>(window, "ToolRow").IsVisualAncestorOf(round), $"Left from New Item gave the keys to {Focused(window)?.Name}, off the row");
    }

    private static void A_part_gone_takes_what_it_holds_from_the_keys_and_from_a_screen_reader()
    {
        TextBox filter = new() { Width = 200, [AutomationProperties.NameProperty] = "Filter" };
        Border slot = new() { Child = filter };
        ShrinkingRow.SetGoesWhole(slot, true);
        Button first = new() { Width = 80, Content = "Refresh" };
        Button more = new() { Width = 40, Content = "More" };
        Window window = new() { Width = 500, Height = 100, Content = new ShrinkingRow { Lister = more, Children = { first, slot } } };
        window.Show();
        try
        {
            foreach ((double width, Control next) in ((double, Control)[])[(500, filter), (200, more), (500, filter)])
            {
                window.Width = width;
                Ui.Settle();
                first.Focus(NavigationMethod.Tab);
                Ui.Press(window, "TAB");
                Assert.True(window.FocusManager?.GetFocusedElement() == next, $"In a window {width} wide Tab from the row's first button came to {window.FocusManager?.GetFocusedElement()}, not to {(next == more ? "More" : "the filter shown")}");
                Assert.Empty(HeardFaults.Of(window, $"A row {width} wide"));
                Assert.True(AccessibilityTests.Walk(ControlAutomationPeer.CreatePeerForElement(window)).OfType<ControlAutomationPeer>().Any(p => p.Owner == next), $"A screen reader never meets {next} in a row {width} wide, which shows it");
            }
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A container's port, say, whose row has no room left for it (#3796).</summary>
    private static void A_part_narrowed_to_nothing_is_passed_over_by_the_keys_and_a_screen_reader_until_it_has_room()
    {
        Button name = new() { Width = 80, Content = "Name" };
        ShrinkingRow.SetKeepsWidth(name, true);
        Button port = new() { Content = "5432", MinWidth = 0, Padding = default, BorderThickness = default };
        Button below = new() { Width = 40, Content = "Below" };
        Window window = new() { Width = 500, Height = 100, Content = new StackPanel { Children = { new ShrinkingRow { Children = { name, port } }, below } } };
        window.Show();
        try
        {
            foreach ((double width, Control next) in ((double, Control)[])[(500, port), (80, below), (500, port)])
            {
                window.Width = width;
                Ui.Settle();
                name.Focus(NavigationMethod.Tab);
                Ui.Press(window, "TAB");
                Assert.True(window.FocusManager?.GetFocusedElement() == next, $"In a row {width} wide, its last part {port.Bounds.Width} wide, Tab from the first came to {(window.FocusManager?.GetFocusedElement() as Button)?.Content}");
                Assert.Empty(HeardFaults.Of(window, $"A row {width} wide"));
            }
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A container's row, its port in a row within its right part's, whose margins outlast it (#3796).</summary>
    private static void A_containers_port_is_never_reached_unseen_however_narrow_its_row()
    {
        Passenger.App.ToolWindows.RunRowView row = new(() => { }, _ => { }, "containerPort");
        row.Show(new Passenger.App.ToolWindows.RunRow(0, Passenger.Core.Words.Verbatim("database"))
        {
            State = Passenger.App.ToolWindows.RunState.Running,
            Links = [new("5432→5432", new Uri("http://localhost:5432"))],
            Trailing = Passenger.Core.Words.Verbatim("Up 2 minutes"),
        });
        Window window = new() { Width = 200, Height = 100, Content = row };
        window.Show();
        try
        {
            Button port = row.GetVisualDescendants().OfType<Button>().First(b => b.Name == "containerPort");
            List<double> widths = [];
            for (double width = 120; width > 24; width -= 2)
            {
                window.Width = width;
                Ui.Settle();
                widths.Add(port.Bounds.Width);
                Assert.Empty(HeardFaults.Of(window, $"A container's row {width} wide, its port {port.Bounds.Width} wide,"));
            }
            Assert.True(widths[0] > 0 && widths[^1] <= 0, $"The port was never narrowed to nothing: {string.Join(", ", widths)}");
        }
        finally
        {
            window.Close();
        }
    }

    private static void The_persons_choice_puts_it_back_as_it_was(MainWindow window)
    {
        window.Width = 1100;
        Ui.Settle();
        (string?, Rect)[] was = Places(window);
        window.ApplySettings(window.Settings with { Toolbar = ToolbarPlace.Row });
        window.Width = MainWindow.SmallestWidth;
        Ui.Settle();
        Assert.True(window.ToolbarInRow, "The person's row was not laid");
        window.Width = 1100;
        window.ApplySettings(window.Settings with { Toolbar = null });
        Ui.Settle();
        (string?, Rect)[] now = Places(window);
        Assert.True(!window.ToolbarInRow && now.SequenceEqual(was), $"The title bar's toolbar came back as {string.Join(", ", now)}, where it stood {string.Join(", ", was)}");
        window.ApplySettings(window.Settings with { Look = SourcedTheme.BuiltIn("Cubicle"), Toolbar = ToolbarPlace.TitleBar });
        Ui.Settle();
        Assert.False(window.ToolbarInRow, "Cubicle's row stands where the person has the toolbar at the title bar's ends");

        static (string?, Rect)[] Places(MainWindow window) =>
            [.. Named<Border>(window, "Toolbar").GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.Opacity > 0).Select(b => (b.Name, Placed(window, b)))];
    }

    /// <summary>The widest stretch of the title bar with nothing on it, which moves the window.</summary>
    private static double Room(MainWindow window, Border bar)
    {
        Rect[] taken = [.. bar.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.Opacity > 0 && b.Bounds.Width > 0).Select(b => Placed(window, b)).OrderBy(r => r.Left)];
        return taken.Zip(taken.Skip(1)).Select(p => p.Second.Left - p.First.Right).DefaultIfEmpty(0).Max();
    }

    private static Control? Focused(MainWindow window) => window.FocusManager?.GetFocusedElement() as Control;

    private static Button Button(MainWindow window, string name) => window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == name);

    private static T Named<T>(MainWindow window, string name) where T : Control => window.FindControl<T>(name)!;

    private static Rect Placed(MainWindow window, Control control) => new(control.TranslatePoint(default, window) ?? default, control.Bounds.Size);
}
