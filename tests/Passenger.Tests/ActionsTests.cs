using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Editors;
using Passenger.App.Navigation;
using Passenger.App.Settings;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>The window's actions as a person finds and runs them: every one Find Action lists runs where it was asked
/// for or says why it cannot, and the shortcuts a window's menus and popups show are the ones its own keys run.</summary>
[AboutMacOS]
public sealed class ActionsTests : IDisposable
{
    /// <summary>What Find Action lists but this test leaves alone: the IDE's end, the system's file and folder pickers, Finder
    /// (Explorer) opened on the log, and Find Action itself, which the test chooses each of the others from.</summary>
    private static readonly string[] LeftAlone = [AppActions.Exit, AppActions.OpenSolution, AppActions.OpenFolder, AppActions.OpenFile, AppActions.ShowLog, AppActions.FindAction];

    private readonly string folder = TestFolders.Create("actions-");

    public void Dispose() => TestFolders.Delete(folder);

    /// <summary>Every action Find Action lists runs where it was asked for or says why not, a shortcut kept under a
    /// former id runs the action it is now, and menus and popups show the keys that run each, as one flow.</summary>
    [AvaloniaFact]
    public void Every_action_runs_where_it_is_asked_for_and_menus_show_the_keys_that_run_it()
    {
        Flow.StepApart<ActionsTests>("every action Find Action lists runs where it was asked for or says why it cannot", t => t.Every_action_Find_Action_lists_runs_where_it_was_asked_for_or_says_why_it_cannot());

        MainWindow shared = Ui.OpenFolder(folder, languageServer: false, engine: new Passenger.App.Containers.ContainerEngine(cli: Path.Combine(folder, "no-docker")));
        AppSettings defaults = shared.Settings;
        try
        {
            Flow.Step("a shortcut kept under a service actions former id runs the one action it is now",
                () => A_shortcut_kept_under_a_service_actions_former_id_runs_the_one_action_it_is_now(shared, defaults));
            Flow.Step("the quit is named as the system names it and found in Find Action by Quit and by Exit",
                () => The_quit_is_named_as_the_system_names_it_and_found_in_Find_Action_by_Quit_and_by_Exit(shared));
            Flow.Step("a key in Find Action allocates in German what it does in English",
                () => A_key_in_Find_Action_allocates_in_German_what_it_does_in_English(shared));
            Flow.Step("Find Action finds a French title typed without its accents and lists German titles in German order",
                () => Find_Action_finds_a_French_title_typed_without_its_accents_and_lists_German_titles_in_German_order(shared));
            Flow.Step("an action Find Action greys says why in its rows tip and so does a configuration Run Anything greys",
                () => An_action_Find_Action_greys_says_why_in_its_rows_tip_and_so_does_a_configuration_Run_Anything_greys(shared));
            Flow.Step("a windows branch menu and breakpoint popup show the shortcuts its own keys run",
                () => A_windows_branch_menu_and_breakpoint_popup_show_the_shortcuts_its_own_keys_run(shared, defaults));
            Flow.StepApart<ActionsTests>("no breakpoint is set in a file no program stops in", t => t.No_breakpoint_is_set_in_a_file_no_program_stops_in());
            Flow.StepApart<ActionsTests>("a breakpoints popup opens under its line or over it and never across it", t => t.A_breakpoints_popup_opens_under_its_line_or_over_it_and_never_across_it());
        }
        finally
        {
            UiLanguage.Put(UiLanguage.English);
            shared.ApplySettings(defaults);
            shared.Close();
        }
    }

    /// <summary>Find Action matches what is typed ignoring accents, as a person typing French on a keyboard without them
    /// does, finds a tool window by its tabs' names in the language in force (the Git window by its Log), and with nothing
    /// typed lists what can run before what is greyed, each in the order the person's language sorts it, German's "Ä"
    /// beside "A", never after "Z".</summary>
    private static void Find_Action_finds_a_French_title_typed_without_its_accents_and_lists_German_titles_in_German_order(MainWindow window)
    {
        try
        {
            ActionPopup popup = FindAction(window);
            popup.Query = "log";
            Ui.Settle();
            Assert.True(popup.Rows.Any(a => a.Id == AppActions.ShowGit),
                $"Find Action, given \"log\", lists [{string.Join(", ", popup.Rows.Take(5).Select(a => a.Title.Shown))}] but not the Git window, whose tab is Log");
            Ui.Press(window, "ESCAPE");

            UiLanguage.Put(UiLanguage.Of("fr", LanguageSetting.Carried)!);
            popup = FindAction(window);
            popup.Query = Passenger.App.ToolWindows.ToolWindowWords.GitLogTab.Shown;
            Ui.Settle();
            Assert.True(popup.Rows.Any(a => a.Id == AppActions.ShowGit),
                $"Find Action in French, given the Git window's Log tab's name \"{popup.Query}\", lists [{string.Join(", ", popup.Rows.Take(5).Select(a => a.Title.Shown))}] but not the Git window");
            Ui.Press(window, "ESCAPE");
            popup = FindAction(window);
            popup.Query = "deboguer";
            Ui.Settle();
            Assert.True(popup.Rows.Any(a => a.Id == AppActions.Debug),
                $"Find Action in French, given \"deboguer\", lists [{string.Join(", ", popup.Rows.Take(5).Select(a => a.Title.Shown))}] but not Debug, titled \"{window.Actions[AppActions.Debug]!.Title.Shown}\"");
            Ui.Press(window, "ESCAPE");

            UiLanguage.Put(UiLanguage.Of("de", LanguageSetting.Carried)!);
            StringComparer german = Collation.Shown;
            ActionContext here = window.Actions.Context();
            popup = FindAction(window);
            // The actions run last come first, then what can run by group and title, then those greyed so.
            IdeAction[] listed = [.. popup.Rows.Where(a => !a.KeepsMenuOrder && !window.RecentActions.Contains(a.Id))];
            Ui.Press(window, "ESCAPE");
            int greyed = Array.FindIndex(listed, a => !a.CanRun(here));
            Assert.True(greyed > 0 && listed.Skip(greyed).All(a => !a.CanRun(here)),
                $"Find Action with nothing typed lists [{string.Join(", ", listed.Take(3).Select(a => a.Title.Shown))}] first, an action that can run after a greyed one: what can run comes first");
            (string, string)[] misplaced = [.. listed.Zip(listed.Skip(1)).Where(p => p.First.Group.Shown == p.Second.Group.Shown && p.First.CanRun(here) == p.Second.CanRun(here))
                .Where(p => german.Compare(p.First.Title.Shown, p.Second.Title.Shown) > 0).Select(p => (p.First.Title.Shown, p.Second.Title.Shown))];
            Assert.True(misplaced.Length == 0, $"Find Action in German lists titles out of German order: {string.Join("; ", misplaced.Select(m => $"\"{m.Item1}\" before \"{m.Item2}\""))}");
            Assert.True(listed.GroupBy(a => a.Group.Shown).Any(g => g.SkipWhile(a => !a.Title.Shown.StartsWith('Ä')).Skip(1).Any(a => a.Title.Shown[0] is >= 'B' and <= 'Z')),
                "No group in German lists a title beginning with Ä before one beginning with a later letter, as German sorts it beside A: Find Action puts it after Z");
        }
        finally
        {
            UiLanguage.Put(UiLanguage.English);
            Ui.Settle();
        }
    }

    /// <summary>Find Action matches each key against every action's names as said once for the language in force, so a
    /// language whose words come from its resources pays no more at a key than English, whose words are written.</summary>
    private static void A_key_in_Find_Action_allocates_in_German_what_it_does_in_English(MainWindow window)
    {
        long english = FindAllocates(window);
        UiLanguage.Put(UiLanguage.Of("de", Passenger.App.Settings.LanguageSetting.Carried)!);
        try
        {
            long german = FindAllocates(window);
            Assert.True(german < english * 2 + 16_384,
                $"A key in Find Action allocated {german} bytes in German against {english} in English: every key says each action's title and group again, which a person feels as a lag while typing");
        }
        finally
        {
            UiLanguage.Put(UiLanguage.English);
            Ui.Settle();
        }
    }

    /// <summary>The least the window's thread allocates for a key's match in Find Action over a few rounds, the language's
    /// names said once first.</summary>
    private static long FindAllocates(MainWindow window)
    {
        window.Actions.Find("debu");
        long least = long.MaxValue;
        for (int round = 0; round < 5; round++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            window.Actions.Find("debu");
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        return least;
    }

    /// <summary>Also: no key is bound to an action Find Action leaves out, every action is titled by words of its own (a
    /// resource's, keyed by its name in AppActions or EditorActions, never another action's), and what ran last is offered
    /// first next time where it can still run, else what can, what could not run taking no place from it.</summary>
    private void Every_action_Find_Action_lists_runs_where_it_was_asked_for_or_says_why_it_cannot()
    {
        File.WriteAllText(Path.Combine(folder, "One.cs"), "class One\n{\n    int Two() => 2;\n}\n");
        // Every action may run here, Prune and Remove among them: on an engine of no program, never the machine's own.
        MainWindow window = Ui.OpenFolder(folder, languageServer: false, engine: new Passenger.App.Containers.ContainerEngine(cli: Path.Combine(folder, "no-docker")));
        window.OpenFile("One.cs");
        Ui.Settle();
        List<string> ran = [];
        window.Actions.Running += (_, running) => ran.Add(running.Action.Id);
        try
        {
            IReadOnlyList<IdeAction> listed = FindAction(window).Rows;
            Ui.Press(window, "ESCAPE");
            string[] unlisted = [.. window.Actions.Keymap.Actions.Where(id => listed.All(a => a.Id != id))];
            Assert.True(unlisted.Length == 0, $"Keys are bound to actions Find Action does not list, and run nothing: {string.Join(", ", unlisted)}");
            Dictionary<string, string> named = typeof(AppActions).GetFields().Concat(typeof(EditorActions).GetFields())
                .Where(f => f.IsLiteral && f.FieldType == typeof(string)).ToDictionary(f => f.Name, f => (string)f.GetRawConstantValue()!, StringComparer.Ordinal);
            // A tool window's own action may be titled by the window's name, ToolWindowTitles' words.
            string[] mistitled = [.. listed.Where(a => window.DockHost.Windows.All(w => w.Action != a.Id || w.Title != a.Title)
                    && (a.Title.IsVerbatim || named.TryGetValue(a.Title.Key, out string? of) && of != a.Id))
                .Select(a => a.Title.IsVerbatim ? $"{a.Id} ('{a.Title.English}', words written in the code)" : $"{a.Id} ('{a.Title.English}', {named[a.Title.Key]}'s title)")];
            Assert.True(mistitled.Length == 0, $"Actions a translation never reaches, or titled by another action's words, which a translation of one changes in both: {string.Join(", ", mistitled)}");
            // The View menu's tool window actions, whichever part of the window declares each.
            string[] misgrouped = [.. listed.Where(a => a.Menus.Any(m => m is { Path: "View", Group: 3 }) && a.Group.English != "Tool Windows").Select(a => $"{a.Title.English} ({a.Group.English})")];
            Assert.True(misgrouped.Length == 0, $"Find Action lists tool window actions apart from their neighbors in the View menu, under Tool Windows: {string.Join(", ", misgrouped)}");

            IdeAction first = listed[0];
            IdeAction? previous = null;
            foreach (IdeAction action in listed.Where(a => !LeftAlone.Contains(a.Id)))
            {
                ActionContext here = window.Actions.Context();
                string? why = window.Actions.WhyNot(action.Id, here)?.Shown;
                // What ran last and can no longer run here (Close All but Pinned, its tabs gone) stands among the greyed.
                bool firstRuns = first.CanRun(here);
                ActionPopup popup = FindAction(window);
                Assert.True(firstRuns ? popup.Rows[0].Id == first.Id : popup.Rows[0].CanRun(here), (previous is null || previous == first
                    ? $"{first.Title} ({first.Id}) ran from Find Action but is not offered first the next time"
                    : $"{previous.Title} ({previous.Id}) could not run, yet Find Action offers {popup.Rows[0].Title} first rather than {first.Title}, run last")
                    + $": it offers {popup.Rows[0].Title} ({popup.Rows[0].Id}) first; {Said(window)}");
                popup.Query = action.Title.English;
                Ui.Settle();
                int row = popup.Rows.ToList().FindIndex(a => a.Id == action.Id);
                Assert.True(row >= 0, $"Find Action lists {action.Id} by its title, '{action.Title}', with nothing typed, but not once it is typed");
                for (int down = 0; down < row; down++)
                {
                    Ui.Press(window, "DOWN");
                }
                string before = $"before Enter, {(window.Popup == popup ? $"Find Action had {popup.Selected?.Id ?? "no row"} chosen" : $"Find Action was gone, {window.Popup?.GetType().Name ?? "no popup"} open")}";
                ran.Clear();
                Ui.Press(window, "ENTER");
                if (why is null)
                {
                    Assert.True(ran.Contains(action.Id), $"{action.Title} ({action.Id}) was chosen in Find Action, which ran "
                        + $"{(ran.Count == 0 ? "nothing" : string.Join(", ", ran))}; {before}; {Said(window)}");
                    first = action;
                }
                else
                {
                    Assert.False(string.IsNullOrWhiteSpace(why), $"{action.Id} cannot run, and gives no reason");
                    Assert.True(window.Status == why, $"{action.Title} ({action.Id}) cannot run here because '{why}', but the status bar says '{window.Status}'");
                }
                previous = action;
                foreach (Window opened in window.OwnedWindows.ToList())
                {
                    opened.Close();
                }
                window.OpenContextMenu?.Close();
                Ui.Settle();
            }
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A shortcut a person kept under a service action's former id (one the Containers or Aspire window gave
    /// Debug) runs Debug Service, which says why it cannot act here, and an agent's ide_action naming a former id
    /// reaches the same action.</summary>
    private static void A_shortcut_kept_under_a_service_actions_former_id_runs_the_one_action_it_is_now(MainWindow window, AppSettings defaults)
    {
        string keys = OperatingSystem.IsMacOS() ? "meta alt shift K" : "control alt shift K";
        window.ApplySettings(window.Settings with { Shortcuts = new() { ["app.aspire.debug"] = [keys] } });
        try
        {
            IReadOnlyList<Shortcut> bound = window.Actions.Keymap.ShortcutsFor(AppActions.ServiceDebug);
            Assert.True(bound.Count == 1 && bound[0].First.Notation() == Shortcut.Parse(keys).First.Notation(),
                $"Debug Service's keys are [{string.Join(", ", bound.Select(s => s.Display().Shown))}], not those kept under app.aspire.debug");
            Ui.Press(window, bound[0].First.Notation());
            Assert.Equal("No container run is under way: Run, Debug or Profile a container configuration first", window.Status);
            Assert.Same(window.Actions[AppActions.ServiceDebug], window.Actions["app.containers.service.debug"]);
            Assert.Same(window.Actions[AppActions.ServiceRun], window.Actions["app.aspire.runWithoutDebugger"]);
        }
        finally
        {
            // The keymap the views without a window read is the process's; the next step starts on the platform's own.
            window.ApplySettings(defaults);
            Ui.Settle();
        }
    }

    private static void A_windows_branch_menu_and_breakpoint_popup_show_the_shortcuts_its_own_keys_run(MainWindow window, AppSettings defaults)
    {
        string gitFolder = TestFolders.Create("actions-git-");
        File.WriteAllText(Path.Combine(gitFolder, "One.cs"), "class One\n{\n    int Two() => 2;\n}\n");
        TestGit.Init(gitFolder);
        Keymap platforms = AppActions.Keymap(new Dictionary<string, string[]>());
        Ui.SwitchFolder(window, gitFolder, "the Actions git repository folder");
        window.OpenFile("One.cs");
        Ui.Settle();
        Ui.WaitFor(() => window.Vcs.Repository is not null, "the folder's repository");

        string commitKeys = OperatingSystem.IsMacOS() ? "meta alt shift J" : "control alt shift J";
        string breakpointsKeys = OperatingSystem.IsMacOS() ? "meta alt shift U" : "control alt shift U";
        MainWindow other = new() { Width = 1200, Height = 800, StartsLanguageServer = false };
        other.Show();
        other.ApplySettings(other.Settings with
        {
            Shortcuts = new() { [AppActions.Commit] = [commitKeys], [AppActions.ViewBreakpoints] = [breakpointsKeys] },
        });
        try
        {
            string commit = platforms.ShortcutsFor(AppActions.Commit)[0].Display().Shown;
            Assert.True(window.Perform(AppActions.Branches));
            Ui.WaitFor(() => window.OpenContextMenu is not null, "the branch menu");
            Ui.Settle();
            // The keys stand in the item's own column, as every menu's do, written as the keymap writes them.
            MenuItem commitItem = window.OpenContextMenu!.Items.OfType<MenuItem>().Single(i => i.Header as string == "Commit…");
            string[] shown = [.. commitItem.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? string.Empty)];
            window.OpenContextMenu.Close();
            Assert.True(shown.Contains(commit),
                $"The branch menu does not show Commit's shortcut in this window's keymap, {commit}: [{string.Join(", ", shown)}]");

            Ui.Press(window, platforms.ShortcutsFor(AppActions.Commit)[0].First.Notation());
            Assert.True(window.DockHost.IsShown(ToolWindowIds.Commit), $"{commit}, which the branch menu shows for Commit, did not commit in this window");

            Passenger.App.Debugging.LineBreakpoint breakpoint = Toggled(window);
            window.ShowBreakpointPopup(breakpoint);
            Ui.Settle();
            string viewBreakpoints = platforms.ShortcutsFor(AppActions.ViewBreakpoints)[0].Display().Shown;
            string[] buttons = [.. window.Popup!.GetVisualDescendants().OfType<Button>().Select(b => b.Content as string ?? string.Empty)];
            Assert.True(buttons.Contains($"More ({viewBreakpoints})"),
                $"The breakpoint's popup does not show View Breakpoints' shortcut in this window's keymap, {viewBreakpoints}: [{string.Join(", ", buttons)}]");
        }
        finally
        {
            // The keymap the views without a window read is the process's; the next test starts on the platform's own.
            other.ApplySettings(defaults);
            other.Close();
        }
    }

    /// <summary>Passenger's quit is named in Find Action as the system names it, Quit Passenger on macOS (the application
    /// menu's) and Exit elsewhere (File's), and found by either word.</summary>
    private static void The_quit_is_named_as_the_system_names_it_and_found_in_Find_Action_by_Quit_and_by_Exit(MainWindow window)
    {
        IdeAction quit = window.Actions[AppActions.Exit]!;
        Assert.Equal(OperatingSystem.IsMacOS() ? "Quit Passenger" : "Exit", quit.Title.English);
        foreach (string asked in (string[])["Quit", "Exit"])
        {
            ActionPopup popup = FindAction(window);
            popup.Query = asked;
            Ui.Settle();
            Assert.True(popup.Rows.Any(a => a.Id == AppActions.Exit), $"Find Action does not list {quit.Title} for '{asked}', only [{string.Join(", ", popup.Rows.Select(a => a.Title))}]");
            Ui.Press(window, "ESCAPE");
        }
    }

    /// <summary>A row Find Action greys says why in its tip as the pointer rests on it, as a greyed menu item does, where
    /// it said so only once Enter ran it; a row that can run has no tip. Run Anything greys a configuration that cannot
    /// launch here the same way, its detail beside it as for every other row.</summary>
    private static void An_action_Find_Action_greys_says_why_in_its_rows_tip_and_so_does_a_configuration_Run_Anything_greys(MainWindow window)
    {
        string greyFolder = TestFolders.Create("actions-grey-");
        string notes = TestFolders.Write(greyFolder, "Notes.txt", "one\ntwo\n");
        TestFolders.Write(greyFolder, "Web/Web.csproj", TestProjects.Console());
        TestFolders.Write(greyFolder, "Web/Program.cs", "System.Console.WriteLine(1);\n");
        TestFolders.Write(greyFolder, "Web/Properties/launchSettings.json", """{"profiles":{"Web":{"commandName":"Project"},"Hosted":{"commandName":"IIS"}}}""");
        Ui.SwitchFolder(window, greyFolder, "the Actions folder with a launch profile");
        try
        {
            window.OpenFile(notes);
            Ui.Settle();
            ActionPopup popup = FindAction(window);
            popup.Query = "split";
            Ui.Settle();
            string why = window.Actions.WhyNot(AppActions.Unsplit, window.Actions.Context())?.Shown
                ?? throw new Xunit.Sdk.XunitException("Unsplit can run in a window with one editor, so nothing here is greyed");
            Control RowOf(string id)
            {
                string title = window.Actions[id]!.Title.Shown;
                ListBoxItem item = popup.GetVisualDescendants().OfType<ListBoxItem>().Single(i => i.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == title));
                return item.GetVisualDescendants().OfType<ShrinkingRow>().First();
            }
            Control unsplit = RowOf(AppActions.Unsplit);
            Ui.Hover(unsplit);
            Ui.WaitFor(() => ToolTip.GetIsOpen(unsplit), "the tip of Unsplit's row, greyed in Find Action");
            Assert.True(Ui.TipWords(unsplit).Text == why, $"Find Action greys Unsplit with the tip '{Ui.TipWords(unsplit).Text}', where it cannot run because '{why}'");
            Assert.True(ToolTip.GetTip(RowOf(AppActions.SplitRight)) is null, $"Find Action gives Split Right, which can run, the tip '{ToolTip.GetTip(RowOf(AppActions.SplitRight))}'");
            Ui.Press(window, "ESCAPE");

            Ui.WaitFor(() => window.Configurations.Any(c => c.Name.Contains("Hosted", StringComparison.Ordinal)), "the Hosted profile's run configuration");
            Ui.Run(window, AppActions.RunAnything);
            Passenger.App.Run.RunOffersPopup anything = Assert.IsType<Passenger.App.Run.RunOffersPopup>(window.Popup);
            Ui.Settle();
            Passenger.App.Run.RunOffer hosted = anything.Rows.Single(r => r.Label.English.Contains("Hosted", StringComparison.Ordinal));
            Control row = anything.GetVisualDescendants().OfType<ShrinkingRow>().First(r => ReferenceEquals(r.DataContext, hosted));
            string[] shown = [.. row.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? string.Empty)];
            Assert.True(hosted is { IsRefused: true, Tip: { } whole } && ToolTip.GetTip(row) as string == whole.Shown
                && window.Listed(hosted.Configuration!).WhyNot is { } refused && hosted.Detail.English.Contains(refused.English, StringComparison.Ordinal) && shown.Contains(hosted.Detail.Shown),
                $"Run Anything shows Hosted, which cannot launch here, as [{string.Join(" | ", shown)}] with the tip '{ToolTip.GetTip(row)}', where why shows beside it and whole in its tip");
            Ui.Press(window, "ESCAPE");
        }
        finally
        {
            window.EditorArea.CloseAll();
        }
    }

    /// <summary>What the window shows of the actions run: the status bar's words, those Find Action ran latest first, the
    /// windows it opened and what has its keys.</summary>
    private static string Said(MainWindow window) =>
        $"the status bar says '{window.Status}', Find Action ran last [{string.Join(", ", window.RecentActions)}], "
        + $"the window owns [{string.Join(", ", window.OwnedWindows.Select(w => $"{w.GetType().Name} '{w.Title}'"))}] "
        + $"and its keys are with {window.FocusManager?.GetFocusedElement()?.GetType().Name ?? "nothing"}";

    /// <summary>Find Action as its shortcut opens it, waiting with the keys in its query.</summary>
    private static ActionPopup FindAction(MainWindow window)
    {
        Assert.True(window.Perform(AppActions.FindAction));
        Ui.Settle();
        return Assert.IsType<ActionPopup>(window.Popup);
    }

    /// <summary>Beside the line numbers of a YAML file, where no program ever stops, the pointer shows no breakpoint to come and a
    /// click sets none, and Toggle Breakpoint is greyed saying why; each kind of file says of itself whether it holds any (#3625).</summary>
    private void No_breakpoint_is_set_in_a_file_no_program_stops_in()
    {
        string compose = TestFolders.Write(folder, "notes.yaml", "one: 1\ntwo: 2\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            window.OpenFile(compose);
            Ui.Settle();
            CodeEditor editor = window.EditorArea.CodeEditor;
            Point number = editor.GutterColumnPoint(editor.Gutter!.Marks, 1) - new Point((Passenger.App.Editors.MarkColumn.StripWidth / 2) + 8, 0);
            Point shown = editor.TranslatePoint(number, window)!.Value;
            Avalonia.Media.Color before = Ui.Pixel(window, shown);
            Ui.Hover(editor, number);
            Assert.True(Ui.Pixel(window, shown) == before, "The pointer beside a YAML file's line shows a breakpoint to come");
            Ui.Click(editor, number);
            Assert.Empty(editor.LineMarks);
            Assert.Empty(window.Debugger.Breakpoints.In(PathNames.Canonical(compose)));
            Ui.AskRefused(window, AppActions.ToggleBreakpoint, Refusals.NoCodeToStopIn("YAML"), editor, "Run");
        }
        finally
        {
            window.Close();
        }
        Cases.Each<(string Name, bool Holds)>(
        [
            ("Shop.cs", true), ("Shop.fs", true), ("Shop.vb", true), ("Shop.razor", true), ("MainWindow.axaml", true), ("shop.js", true), ("shop.tsx", true), ("index.html", true),
            ("player.gd", true), ("Orders.feature", true), ("compose.yaml", false), ("appsettings.json", false), ("README.md", false), ("Shop.csproj", false), ("nuget.config", false),
            ("Notes.txt", false), ("LICENSE", false), ("Dockerfile", false), ("site.css", false),
        ], row => Assert.True(Passenger.Languages.Language.ForPath(row.Name).HoldsBreakpoints == row.Holds, $"{row.Name}: a breakpoint can{(row.Holds ? "not" : string.Empty)} be set in it"));
    }

    /// <summary>A breakpoint's popup opens under its line, over it where the line stands near the editor's foot, and never across
    /// it, in a window as low as it goes too, where it is held to the room there and its buttons stay in sight (#3609).</summary>
    private void A_breakpoints_popup_opens_under_its_line_or_over_it_and_never_across_it()
    {
        string code = TestFolders.Write(folder, "Long.cs", "class Long\n{\n    void Run()\n    {\n" + string.Concat(Enumerable.Range(0, 200).Select(i => $"        System.Console.WriteLine({i});\n")) + "    }\n}\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            window.OpenFile(code);
            Ui.Settle();
            foreach (double tall in (double[])[window.Height, window.MinHeight])
            {
                window.Height = tall;
                Ui.Settle();
                CodeEditor editor = window.EditorArea.CodeEditor;
                editor.GoTo(new TextPosition(0, 0));
                Ui.Settle();
                int shown = (int)(editor.Bounds.Height / editor.LineHeight);
                foreach (int line in (int[])[5, shown / 2, shown - 2])
                {
                    editor.GoTo(new TextPosition(line, 0));
                    Ui.Settle();
                    window.ShowBreakpointPopup(Toggled(window));
                    Ui.Settle();
                    Border frame = window.Popup!.GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains(StyleClasses.Popup));
                    Rect popup = new(frame.TranslatePoint(default, window)!.Value, frame.Bounds.Size);
                    (double top, double foot) = editor.SpanOf(line);
                    double from = editor.TranslatePoint(new Point(0, top), window)!.Value.Y;
                    double to = editor.TranslatePoint(new Point(0, foot), window)!.Value.Y;
                    Assert.True(popup.Top >= to || popup.Bottom <= from, $"In a window {tall} high the popup of line {line + 1}'s breakpoint, {popup.Top:0} to {popup.Bottom:0}, stands across the line, {from:0} to {to:0}");
                    Assert.True(popup.Top >= 0 && popup.Bottom <= window.ClientSize.Height, $"In a window {tall} high the popup of line {line + 1}'s breakpoint runs past the window: {popup}");
                    Button done = window.Popup!.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains(StyleClasses.Primary));
                    Assert.True(popup.Contains(new Rect(done.TranslatePoint(default, window)!.Value, done.Bounds.Size)), $"In a window {tall} high the popup of line {line + 1}'s breakpoint cuts its Done button");
                    Ui.Press(window, "ESCAPE");
                    Ui.Run(window, AppActions.ToggleBreakpoint);
                }
            }
        }
        finally
        {
            window.Close();
        }
    }

    private static Passenger.App.Debugging.LineBreakpoint Toggled(MainWindow window)
    {
        Ui.Run(window, AppActions.ToggleBreakpoint);
        return Assert.Single(window.Debugger.Breakpoints.In(window.EditorArea.Active!.Path));
    }
}
