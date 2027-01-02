using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Editors;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>Getting to a file or a line from the keyboard, through the window.</summary>
public sealed class NavigationTests : IDisposable
{
    private readonly string folder = TestFolders.Create("nav-");

    public void Dispose() => TestFolders.Delete(folder);

    /// <summary>The gate's Go to File, Go to Line and the Explorer's keys, as one flow.</summary>
    [Gate]
    [AvaloniaFact]
    public void The_gates_go_to_file_go_to_line_and_the_explorers_keys_hold_as_one_flow()
    {
        Flow.StepApart<NavigationTests>("Go to File finds a file by its CamelHumps, and Enter opens it", t => t.Go_to_file_finds_a_file_by_its_camel_humps_and_enter_opens_it());
        Flow.StepApart<NavigationTests>("Page Down and Up in Go to File choose a page of results, keeping the choice in sight", t => t.Page_down_and_up_in_go_to_file_choose_a_page_of_results_keeping_the_choice_in_sight());
        Flow.StepApart<NavigationTests>("Go to File in twenty thousand files does no work for a file whose name cannot match", t => t.Go_to_file_in_twenty_thousand_files_does_no_work_for_a_file_whose_name_cannot_match());
        Flow.StepApart<NavigationTests>("Go to File with a slash in twenty thousand files copies nothing for a file and takes either slash", t => t.Go_to_file_with_a_slash_in_twenty_thousand_files_copies_nothing_for_a_file_and_takes_either_slash());
        Flow.StepApart<NavigationTests>("Go to File with a line after the name opens the file at that line and column", t => t.Go_to_file_with_a_line_after_the_name_opens_the_file_at_that_line_and_column());
        Flow.StepApart<NavigationTests>("Go to lists say what is not there before anything is typed, and show in bold what matched in a name", t => t.Go_to_lists_say_what_is_not_there_before_typing_and_show_in_bold_what_matched_in_a_name());
        Flow.StepApart<NavigationTests>("the searches over a folder's files say they are still being listed, and find once they are", t => t.The_searches_over_a_folders_files_say_they_are_still_being_listed_and_find_once_they_are());
        Flow.StepApart<NavigationTests>("Go to File with nothing typed offers the files opened before this one", t => t.Go_to_file_with_nothing_typed_offers_the_files_opened_before_this_one());
        Flow.StepApart<NavigationTests>("every list of recent files finds one by its folder and leaves out one deleted till an undo brings it back", t => t.Every_list_of_recent_files_finds_one_by_its_folder_and_leaves_out_one_deleted_till_an_undo_brings_it_back());
        Flow.StepApart<NavigationTests>("Go to Line takes a line and column counted from one", t => t.Go_to_line_takes_a_line_and_column_counted_from_one());
        Flow.StepApart<NavigationTests>("going to a line of a file that fits the view keeps its first line shown, and to a long file's end shows its last at the foot", t => t.Going_to_a_line_of_a_file_that_fits_the_view_keeps_its_first_line_shown_and_to_a_long_files_end_shows_its_last_at_the_foot());
        Flow.StepApart<NavigationTests>("the Explorer's shortcut gives it the keys on the open file's row", t => t.The_explorers_shortcut_gives_it_the_keys_on_the_open_files_row());
        Flow.StepApart<NavigationTests>("the Explorer chooses the file shown as Select Next Tab or a click on a tab shows another", t => t.The_explorer_chooses_the_file_shown_as_select_next_tab_or_a_click_on_a_tab_shows_another());
        Flow.StepApart<NavigationTests>("Focus Editor gives the keys back to the file shown", t => t.Focus_editor_gives_the_keys_back_to_the_file_shown());
    }

    /// <summary>Back and Forward step through the files opened from the Explorer, each at its caret, and those shown by
    /// a click on their tabs, each once, by the keys and by the mouse's buttons over the editor and a tool window; and
    /// Go to Related File switches between markup and its code-behind both ways.</summary>
    [AvaloniaFact]
    public void Back_and_forward_step_through_the_files_opened_and_shown_and_go_to_related_file_switches_markup_and_code()
    {
        Flow.StepApart<NavigationTests>("Back and Forward step through the files opened from the Explorer, each at its caret", t => t.Back_and_forward_step_through_the_files_opened_from_the_explorer_each_at_its_caret());
        Flow.StepApart<NavigationTests>("Back and Forward step through the files shown by a click on their tabs, each once", t => t.Back_and_forward_step_through_the_files_shown_by_a_click_on_their_tabs_each_once());
        Flow.StepApart<NavigationTests>("a click far from the caret leaves its place for Back, a near one and the arrows keeping Forward", t => t.A_click_far_from_the_caret_leaves_its_place_for_back_a_near_one_and_the_arrows_keeping_forward());
        Flow.StepApart<NavigationTests>("a scrollbar's mark, a step of Find and another split leave the place the person was at", t => t.A_scrollbars_mark_a_step_of_find_and_another_split_leave_the_place_the_person_was_at());
        Flow.StepApart<NavigationTests>("the mouse's back and forward buttons step back and forward over the editor and over a tool window", t => t.The_mouses_back_and_forward_buttons_step_back_and_forward_over_the_editor_and_over_a_tool_window());
        Flow.StepApart<NavigationTests>("the toolbar's Back and Forward step as their keys do, each greyed saying why where there is no place its way", t => t.The_toolbars_back_and_forward_step_as_their_keys_do_each_greyed_saying_why_where_there_is_no_place_its_way());
        Flow.StepApart<NavigationTests>("Go to Related File switches between markup and its code-behind both ways", t => t.Go_to_related_file_switches_between_markup_and_its_code_behind_both_ways());
    }

    private void Go_to_file_finds_a_file_by_its_camel_humps_and_enter_opens_it()
    {
        Write("src/Editor/CodeEditor.cs", "class CodeEditor { }");
        Write("src/Editor/Commands.cs", "class Commands { }");
        Write("notes/Changes.txt", "nothing");
        MainWindow window = Open();

        Ui.Press(window, Ui.Shortcut(AppActions.GoToFile));
        Assert.True(window.IsPopupOpen);
        window.KeyTextInput("CE");
        Ui.Settle();
        Ui.Press(window, "ENTER");

        Assert.False(window.IsPopupOpen);
        Assert.Equal("CodeEditor.cs", window.EditorArea.Active?.Name);
        window.Close();
    }

    /// <summary>Page Down and Page Up in Go to File's field choose a page of results below or above: the first Page Down
    /// chooses the last row in sight without scrolling, the next keeps the row it left in sight, and Page Up comes back the
    /// same way, stopping at the top.</summary>
    private void Page_down_and_up_in_go_to_file_choose_a_page_of_results_keeping_the_choice_in_sight()
    {
        for (int i = 0; i < 60; i++)
        {
            Write($"src/Item{i:00}.cs", "class Item { }");
        }
        MainWindow window = Open();

        Ui.Press(window, Ui.Shortcut(AppActions.GoToFile));
        window.KeyTextInput("Item");
        Ui.Settle();
        Passenger.App.Navigation.GoToFilePopup popup = Assert.IsType<Passenger.App.Navigation.GoToFilePopup>(window.Popup);
        ListBox results = popup.GetVisualDescendants().OfType<ListBox>().First();
        Assert.Equal(0, results.SelectedIndex);

        Ui.Press(window, "PAGE_DOWN");
        int page = results.SelectedIndex;
        Assert.True(page > 1 && InSight(results, 0) && InSight(results, page),
            $"Page Down chose row {page}, where it chooses the last of the rows in sight and scrolls nothing");
        Ui.Press(window, "PAGE_DOWN");
        Assert.True(results.SelectedIndex == 2 * page && InSight(results, page) && InSight(results, 2 * page),
            $"A second Page Down chose row {results.SelectedIndex}, where it moves a page more ({2 * page}) keeping the row it left in sight");
        Ui.Press(window, "PAGE_UP");
        Ui.Press(window, "PAGE_UP");
        Ui.Press(window, "PAGE_UP");
        Assert.True(results.SelectedIndex == 0 && InSight(results, 0), $"Page Up three times chose row {results.SelectedIndex}, where it stops at the first");
        Ui.Press(window, "DOWN");
        Assert.Equal(1, results.SelectedIndex);
        Ui.Press(window, "ENTER");
        Assert.Equal("Item01.cs", window.EditorArea.Active?.Name);
        window.Close();

        static bool InSight(ListBox list, int index) =>
            list.ContainerFromIndex(index) is Control row && row.TranslatePoint(default, list) is { } top
            && top.Y >= -0.5 && top.Y + row.Bounds.Height <= list.Bounds.Height + 0.5;
    }

    /// <summary>Go to File over a large folder costs a key little more than over a small one: a file whose name cannot match
    /// is passed over with nothing done for it, and the first letter, which a great many match, keeps only the best of them as
    /// it goes. What the window allocates is the count, not a time a busy machine stretches: each key over 20,000 files
    /// allocates on the UI thread less than 8 bytes for each file more than over 2,000, the least of three tries of it.</summary>
    private void Go_to_file_in_twenty_thousand_files_does_no_work_for_a_file_whose_name_cannot_match()
    {
        string small = TestFolders.Create("nav-small-");
        Files(small, 10);
        Files(folder, 100);
        MainWindow window = new() { Width = 1200, Height = 800 };
        window.Show();
        (long fewFirst, long few) = KeyInGoToFile(window, small, 2000);
        Ui.Press(window, "ESCAPE");
        (long manyFirst, long many) = KeyInGoToFile(window, folder, 20_000);
        TestContext.Current.TestOutputHelper?.WriteLine($"The key allocated {few / 1024} KB over 2,000 files, {many / 1024} KB over 20,000; the first letter {fewFirst / 1024} KB and {manyFirst / 1024} KB");
        Assert.True(many - few < 8 * 18_000,
            $"A key in Go to File over 20,000 files allocated {many / 1024} KB on the UI thread, against {few / 1024} KB over 2,000: 8 bytes or more for each file more");
        Assert.True(manyFirst - fewFirst < 8 * 18_000,
            $"The first letter in Go to File over 20,000 files allocated {manyFirst / 1024} KB on the UI thread, against {fewFirst / 1024} KB over 2,000: every match was sorted");
        // The rows standing show the next key's files: a list given new items takes each row out of the window and puts it back, styled anew.
        ListBox listed = window.Popup!.GetVisualDescendants().OfType<ListBox>().Single();
        Control[] rows = [.. listed.GetRealizedContainers()];
        int putBack = 0;
        foreach (Control row in rows)
        {
            row.AttachedToVisualTree += (_, _) => putBack++;
        }
        window.KeyTextInput("x");
        Ui.Settle();
        Assert.True(rows.Length > 1 && listed.ItemCount >= rows.Length && putBack == 0,
            $"A key in Go to File put {putBack} of its {rows.Length} rows into the window again to show {listed.ItemCount} files: each key styles every row anew");
        Ui.Press(window, "ENTER");
        Assert.Matches(@"^Validator7x\d+\.cs$", window.EditorArea.Active?.Name ?? string.Empty);
        window.Close();
    }

    /// <summary>A query with a slash in Go to File matches along each file's whole path, '/' and '\' alike, copying no
    /// path or query for it: over 20,000 files a key of either allocates on the UI thread under 8 bytes for each file more
    /// than over 2,000, the least of three tries, and both slashes offer the same files in the same order.</summary>
    private void Go_to_file_with_a_slash_in_twenty_thousand_files_copies_nothing_for_a_file_and_takes_either_slash()
    {
        string small = TestFolders.Create("nav-small-");
        Files(small, 10);
        Files(folder, 100);
        MainWindow window = new() { Width = 1200, Height = 800 };
        window.Show();
        (long fewSlash, long fewBackslash, string[] fewOffered) = SlashedKeys(window, small, 2000);
        (long manySlash, long manyBackslash, string[] manyOffered) = SlashedKeys(window, folder, 20_000);
        TestContext.Current.TestOutputHelper?.WriteLine($"A key after / allocated {fewSlash / 1024} KB over 2,000 files, {manySlash / 1024} KB over 20,000; after \\ {fewBackslash / 1024} KB and {manyBackslash / 1024} KB");
        Assert.True(manySlash - fewSlash < 8 * 18_000,
            $"A key after a / in Go to File over 20,000 files allocated {manySlash / 1024} KB on the UI thread, against {fewSlash / 1024} KB over 2,000: 8 bytes or more for each file more");
        Assert.True(manyBackslash - fewBackslash < 8 * 18_000,
            $"A key after a \\ in Go to File over 20,000 files allocated {manyBackslash / 1024} KB on the UI thread, against {fewBackslash / 1024} KB over 2,000: the query or each path was copied for each file");
        Assert.True(fewOffered.Length > 0 && manyOffered.Length > 0, "Go to File offered nothing for Features/Validator2x1");
        window.Close();
    }

    /// <summary>What a key typed after a query with a / and after the same with a \ allocates in Go to File over a folder,
    /// the least of three tries of each, a full list of the folder's validators offered after it either way; and what a
    /// longer query offers, which must be the same with either slash.</summary>
    private static (long Slash, long Backslash, string[] Offered) SlashedKeys(MainWindow window, string root, int files)
    {
        window.OpenFolder(root);
        Ui.WaitFor(() => window.FileIndex.Count >= files, $"the folder's {files} files indexed");
        long[] keys = new long[2];
        string[][] offered = new string[2][];
        foreach ((int at, string slash) in (ReadOnlySpan<(int, string)>)[(0, "/"), (1, "\\")])
        {
            Ui.Press(window, Ui.Shortcut(AppActions.GoToFile));
            window.KeyTextInput($"Features{slash}Vali");
            keys[at] = Least(window, "d");
            window.KeyTextInput("ator2x1");
            Ui.Settle();
            offered[at] = [.. Assert.IsType<Passenger.App.Navigation.GoToFilePopup>(window.Popup).Rows.Select(hit => Path.Combine(hit.Folder, hit.Name))];
            Ui.Press(window, "ESCAPE");
        }
        Assert.True(offered[0].SequenceEqual(offered[1]),
            $"Go to File offers [{string.Join(", ", offered[0].Take(5))}…] for Features/Validator2x1, and [{string.Join(", ", offered[1].Take(5))}…] for Features\\Validator2x1");
        return (keys[0], keys[1], offered[0]);
    }

    /// <summary>Areas of 200 empty files each, of eight kinds, in two folders by turns.</summary>
    private static void Files(string root, int areas)
    {
        string[] kinds = ["Controller", "Service", "Repository", "ViewModel", "Handler", "Validator", "Mapper", "Options"];
        for (int area = 0; area < areas; area++)
        {
            string dir = Path.Combine(root, $"Area{area}", area % 2 == 0 ? "Features" : "Infrastructure");
            Directory.CreateDirectory(dir);
            for (int i = 0; i < 200; i++)
            {
                File.WriteAllText(Path.Combine(dir, $"{kinds[i % kinds.Length]}{area}x{i}.cs"), string.Empty);
            }
        }
    }

    /// <summary>What the first letter of a query in Go to File (which three kinds of file in eight match) and the key that
    /// narrows its list to a few of a folder's validators allocate on the UI thread, the folder opened and its files
    /// indexed; the popup is left open on it.</summary>
    private static (long First, long Narrowing) KeyInGoToFile(MainWindow window, string root, int files)
    {
        window.OpenFolder(root);
        Ui.WaitFor(() => window.FileIndex.Count >= files, $"the folder's {files} files indexed");
        Ui.Press(window, Ui.Shortcut(AppActions.GoToFile));
        Assert.True(window.IsPopupOpen);
        long first = Least(window, "V");
        window.KeyTextInput("alAr");
        long key = Least(window, "7");
        Ui.Settle();
        return (first, key);
    }

    /// <summary>The least a key typed in Go to File's field allocates on the UI thread of three times, each taken back after:
    /// what else lands on that thread meanwhile (a frame the key's own wait draws) goes into one look, while what the key
    /// costs for each file goes into every one.</summary>
    private static long Least(MainWindow window, string key)
    {
        long least = long.MaxValue;
        for (int time = 0; time < 3; time++)
        {
            Ui.Settle();
            long before = GC.GetAllocatedBytesForCurrentThread();
            window.KeyTextInput(key);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
            Ui.Settle();
            if (time < 2)
            {
                Ui.Press(window, "BACK_SPACE");
            }
        }
        return least;
    }

    private void Go_to_file_with_a_line_after_the_name_opens_the_file_at_that_line_and_column()
    {
        Write("src/Editor/CodeEditor.cs", string.Join('\n', Enumerable.Range(1, 30).Select(i => $"// line {i} of the editor")));
        Write("src/Editor/Commands.cs", "class Commands { }");
        MainWindow window = Open();

        // A stack trace's "CodeEditor.cs:20" or "CodeEditor.cs:20:4", pasted or typed, finds the file and its place.
        Ui.Press(window, Ui.Shortcut(AppActions.GoToFile));
        window.KeyTextInput("CodeEditor.cs:20");
        Ui.Settle();
        Ui.Press(window, "ENTER");
        Assert.False(window.IsPopupOpen, "Go to File found nothing for a file's name with a line after it");
        Assert.Equal("CodeEditor.cs", window.EditorArea.Active?.Name);
        Assert.Equal(new TextPosition(19, 0), window.EditorArea.CodeEditor.CaretPosition);

        Ui.Press(window, Ui.Shortcut(AppActions.GoToFile));
        window.KeyTextInput("codeed:7:4");
        Ui.Settle();
        Ui.Press(window, "ENTER");
        Assert.Equal(new TextPosition(6, 3), window.EditorArea.CodeEditor.CaretPosition);

        Ui.Press(window, Ui.Shortcut(AppActions.GoToEverything));
        window.KeyTextInput("CodeEditor.cs:12");
        Ui.WaitFor(() => window.Popup is Passenger.App.Navigation.SymbolPopup { IsSettled: true } popup && popup.Rows.Count > 0, "Go to Everything's file");
        Ui.Press(window, "ENTER");
        Assert.Equal(new TextPosition(11, 0), window.EditorArea.CodeEditor.CaretPosition);
        window.Close();
    }

    /// <summary>Go to Everything and Go to File in a folder just opened say no file was opened yet, never that nothing matches,
    /// and once letters are typed each name found has those it was found by bold, following the query in a row that stays
    /// (#3568).</summary>
    private void Go_to_lists_say_what_is_not_there_before_typing_and_show_in_bold_what_matched_in_a_name()
    {
        Write("src/OrderBook.cs", "class OrderBook { }");
        MainWindow window = Open();
        foreach (string list in new[] { AppActions.GoToEverything, AppActions.GoToFile })
        {
            Ui.Press(window, Ui.Shortcut(list));
            string? said = null;
            Ui.WaitFor(() => (said = window.Popup switch
            {
                Passenger.App.Navigation.SymbolPopup everything => everything.Said,
                Passenger.App.Navigation.GoToFilePopup file => file.Said,
                _ => null,
            }) == Passenger.App.Navigation.NavigationWords.NoRecentFiles.Shown, () => $"{list} to say no file was opened yet, where it says '{said}'");
            foreach ((string typed, string bold) in (ReadOnlySpan<(string, string)>)[("or", "Or"), ("bo", "OrBo")])
            {
                window.KeyTextInput(typed);
                string[] shown = [];
                Ui.WaitFor(() => (shown = [.. window.Popup!.GetVisualDescendants().OfType<FoundName>().Where(n => n.IsEffectivelyVisible && n.Text == "OrderBook.cs")
                    .Select(n => string.Concat(n.TextLayout.TextLines[0].TextRuns.OfType<Avalonia.Media.TextFormatting.ShapedTextRun>()
                        .Where(r => r.Properties.Typeface.Weight == Avalonia.Media.FontWeight.Bold).Select(r => r.Text.ToString())))]) is [var only] && only == bold,
                    () => $"{list} to show '{bold}' of OrderBook.cs bold, where it shows [{string.Join(", ", shown)}]");
            }
            Ui.Press(window, "ESCAPE");
        }
        window.Close();
    }

    /// <summary>A search begun while the folder is first walked, as a large one just opened is, never says that nothing matches, and its
    /// results come with the list, no key pressed again (#4252).</summary>
    private void The_searches_over_a_folders_files_say_they_are_still_being_listed_and_find_once_they_are()
    {
        Write("src/OrderBook.cs", "class OrderBook { }");
        MainWindow window = Open();
        Ui.Settle();
        Passenger.App.Workspace.FileIndex index = window.Session.Index;
        string root = index.Root!, listed = Passenger.App.Navigation.NavigationWords.FilesStillListed.Shown;
        foreach (string list in new[] { AppActions.GoToFile, AppActions.GoToEverything, AppActions.FindInFiles })
        {
            TaskCompletionSource walked = new(TaskCreationOptions.RunContinuationsAsynchronously);
            index.Clear();
            Task held = index.HoldNextWalk(walked.Task);
            index.Build(root);
            Assert.True(held.IsCompleted, "The walk was not held, so this shows nothing");
            try
            {
                Ui.Press(window, Ui.Shortcut(list), settle: false);
                Ui.PumpUntil(() => window.Popup is not null, $"{list}'s popup");
                window.KeyTextInput("OrderBook");
                Ui.PumpUntil(() => window.Popup!.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text == listed), $"{list} to say that the files are still being listed");
                Assert.DoesNotContain(window.Popup!.GetVisualDescendants().OfType<TextBlock>(), t => t.IsEffectivelyVisible && t.Text == SharedWords.NothingMatches.Shown);
            }
            finally
            {
                walked.TrySetResult();
            }
            Ui.WaitFor(() => window.Popup switch
            {
                Passenger.App.Navigation.GoToFilePopup file => file.Rows.Any(r => r.Name == "OrderBook.cs"),
                Passenger.App.Navigation.SymbolPopup everything => everything.Rows.Any(r => r.Name == "OrderBook.cs"),
                Passenger.App.Navigation.FindInFilesPopup text => text.Found.Matches.Count == 1,
                _ => false,
            }, $"{list} to find OrderBook once the files are listed");
            Assert.DoesNotContain(window.Popup!.GetVisualDescendants().OfType<TextBlock>(), t => t.IsEffectivelyVisible && t.Text == listed);
            Ui.Press(window, "ESCAPE");
        }
        window.Close();
    }

    private void Go_to_file_with_nothing_typed_offers_the_files_opened_before_this_one()
    {
        Write("First.cs", "class First { }");
        Write("Second.cs", "class Second { }");
        MainWindow window = Open();
        window.OpenFile("First.cs");
        window.OpenFile("Second.cs");
        Ui.Settle();

        Ui.Press(window, Ui.Shortcut(AppActions.GoToFile));
        Ui.Press(window, "ENTER");

        Assert.Equal("First.cs", window.EditorArea.Active?.Name);
        window.Close();
    }

    /// <summary>Recent Files, Go to File and Go to Everything list the same files, none the one in front: a file deleted is in none of them, and in
    /// each again once an Undo puts it back; and a folder's name narrows Recent Files as it does Go to File.</summary>
    private void Every_list_of_recent_files_finds_one_by_its_folder_and_leaves_out_one_deleted_till_an_undo_brings_it_back()
    {
        Write("models/Going.cs", "class Going { }");
        string going = Path.Combine(folder, "models", "Going.cs");
        Write("Kept.cs", "class Kept { }");
        Write("Shown.cs", "class Shown { }");
        Write("Behind.cs", "class Behind { }");
        MainWindow window = Open();
        window.OpenFile(going);
        window.OpenFile("Kept.cs");
        window.OpenFile("Shown.cs");
        // As an agent opens one: a tab the person never had in front.
        Assert.Null(window.EditorArea.Open(Path.Combine(folder, "Behind.cs"), focus: false, behind: true));
        Ui.Settle();
        Assert.All(Lists(), listed => Assert.Equal(["Kept.cs", "Going.cs"], listed.Names));

        Passenger.App.Navigation.SymbolPopup recent = window.ShowRecentFiles();
        recent.Query = "models/";
        Ui.WaitFor(() => recent.IsSettled && recent.Rows.Select(r => r.Name).SequenceEqual(["Going.cs"]),
            () => $"the recent files of a folder alone, where [{string.Join(", ", recent.Rows.Select(r => r.Name))}] are listed");
        Ui.Press(window, "ESCAPE");

        File.Delete(going);
        Ui.WaitFor(() => !window.Session.Recent.Paths.Any(p => Path.GetFileName(p) == "Going.cs"), "the file deleted to leave the recent files");
        Assert.All(Lists(), listed => Assert.True(listed.Names is ["Kept.cs"], $"{listed.List} lists [{string.Join(", ", listed.Names)}] with Going.cs deleted"));
        File.WriteAllText(going, "class Going { }");
        Ui.WaitFor(() => window.Session.Recent.Paths.Any(p => Path.GetFileName(p) == "Going.cs"), "the file put back to be recent again");
        Assert.All(Lists(), listed => Assert.Equal(["Kept.cs", "Going.cs"], listed.Names));

        // Replaced by another recent file under its name, it is listed once, where the later of the two stood.
        string kept = Path.Combine(folder, "Kept.cs");
        File.Delete(kept);
        Ui.WaitFor(() => !window.Session.Recent.Paths.Any(p => Path.GetFileName(p) == "Kept.cs"), "the file deleted to leave the recent files");
        window.EditorArea.MoveFile(going, kept);
        Ui.WaitFor(() => window.Session.Recent.Paths.Any(p => Path.GetFileName(p) == "Kept.cs"), "the file moved to be recent under its new name");
        Ui.Settle();
        Assert.All(Lists(), listed => Assert.True(listed.Names is ["Kept.cs"], $"{listed.List} lists [{string.Join(", ", listed.Names)}] once one recent file took another's name"));
        window.Close();

        (string List, string[] Names)[] Lists()
        {
            List<(string, string[])> lists = [];
            foreach (string list in new[] { AppActions.RecentFiles, AppActions.GoToFile, AppActions.GoToEverything })
            {
                Ui.Run(window, list);
                Ui.WaitFor(() => window.Popup is Passenger.App.Navigation.GoToFilePopup || window.Popup is Passenger.App.Navigation.SymbolPopup { IsSettled: true }, $"{list}'s files");
                lists.Add((list, window.Popup is Passenger.App.Navigation.SymbolPopup symbols ? [.. symbols.Rows.Select(r => r.Name)] : [.. ((Passenger.App.Navigation.GoToFilePopup)window.Popup!).Rows.Select(r => r.Name)]));
                Ui.Press(window, "ESCAPE");
            }
            return [.. lists];
        }
    }

    private void Go_to_line_takes_a_line_and_column_counted_from_one()
    {
        Write("Lines.txt", string.Join('\n', Enumerable.Range(1, 40).Select(i => $"line number {i}")));
        MainWindow window = Open();
        window.OpenFile("Lines.txt");
        Ui.Settle();

        Ui.Press(window, Ui.Shortcut(AppActions.GoToLine));
        window.KeyTextInput("25:6");
        Ui.Settle();
        Ui.Press(window, "ENTER");

        Assert.False(window.IsPopupOpen);
        Assert.Equal(new TextPosition(24, 5), window.EditorArea.CodeEditor.CaretPosition);
        // It leaves the place it went from behind, as every navigation does (#3802).
        Ui.Run(window, AppActions.Back);
        Assert.Equal(0, window.EditorArea.CodeEditor.CaretPosition.Line);

        // Go to File starts from the word chosen, as the other lists do.
        window.EditorArea.CodeEditor.Selections = SelectionSet.Single(new Selection(0, 4));
        Ui.Run(window, AppActions.GoToFile);
        Passenger.App.Navigation.GoToFilePopup files = Assert.IsType<Passenger.App.Navigation.GoToFilePopup>(window.Popup);
        Assert.Equal("line", files.Query);
        Assert.Contains(files.Rows, r => r.FullPath.EndsWith("Lines.txt", StringComparison.Ordinal));
        Ui.Press(window, "ESCAPE");

        // With no C# server a file's outline is its own parse, in File Structure as in the navigation bar.
        Write("Till.cs", "class Till\n{\n    int Count() => 1;\n}\n");
        window.OpenFile("Till.cs");
        Ui.Settle();
        Ui.Run(window, AppActions.FileStructure);
        Passenger.App.Navigation.SymbolPopup outline = Assert.IsType<Passenger.App.Navigation.SymbolPopup>(window.Popup);
        Ui.WaitFor(() => outline.Rows.Count == 2, () => $"Till.cs's class and method in File Structure, which says '{outline.Said}'");
        Ui.Press(window, "ESCAPE");
        window.Close();
    }

    private void Going_to_a_line_of_a_file_that_fits_the_view_keeps_its_first_line_shown_and_to_a_long_files_end_shows_its_last_at_the_foot()
    {
        Write("Long.txt", string.Join('\n', Enumerable.Range(1, 300).Select(i => $"line number {i}")));
        MainWindow window = Open();
        window.OpenFile("Long.txt");
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;
        GoToLine(window, "299");
        double foot = 300 * editor.LineHeight - editor.Bounds.Height;
        Assert.True(Math.Abs(editor.ScrollOffset.Y - foot) < 1,
            $"Going to line 299 of 300 scrolled to {editor.ScrollOffset.Y / editor.LineHeight:0.#} lines down, not to the last line at the view's foot ({foot / editor.LineHeight:0.#}), leaving the view empty below the file's end");

        // A file a line shorter than the view holds, gone to near its end.
        int fits = (int)(editor.Bounds.Height / editor.LineHeight) - 1;
        Write("Short.txt", string.Join('\n', Enumerable.Range(1, fits).Select(i => $"line number {i}")));
        window.OpenFile("Short.txt");
        Ui.Settle();
        editor = window.EditorArea.CodeEditor;
        GoToLine(window, (fits - 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.True(editor.ScrollOffset.Y == 0,
            $"Going to line {fits - 1} of a file of {fits}, which fits the view, scrolled its first {editor.ScrollOffset.Y / editor.LineHeight:0.#} lines out of sight");
        window.Close();
    }

    private static void GoToLine(MainWindow window, string line)
    {
        Ui.Press(window, Ui.Shortcut(AppActions.GoToLine));
        window.KeyTextInput(line);
        Ui.Settle();
        Ui.Press(window, "ENTER");
        Ui.Settle();
    }

    private void The_explorers_shortcut_gives_it_the_keys_on_the_open_files_row()
    {
        Write("One.cs", "class One { }");
        Write("Two.cs", "class Two { }");
        MainWindow window = Open();
        window.OpenFile("Two.cs");
        Ui.Settle();
        Assert.True(window.EditorArea.CodeEditor.IsFocused);

        Ui.Run(window, AppActions.FocusExplorer);
        Assert.False(window.EditorArea.CodeEditor.IsFocused, "The Explorer's shortcut left the keys with the editor");
        Ui.Press(window, "UP");
        Assert.Equal("One.cs", window.ExplorerView.Selected?.Name);
        Ui.Press(window, "ENTER");
        Assert.Equal("One.cs", window.EditorArea.Active?.Name);
        window.Close();
    }

    private void The_explorer_chooses_the_file_shown_as_select_next_tab_or_a_click_on_a_tab_shows_another()
    {
        Write("One.cs", "class One { }");
        Write("Two.cs", "class Two { }");
        MainWindow window = Open();
        window.OpenFile("One.cs");
        window.OpenFile("Two.cs");
        Ui.Settle();
        Assert.Equal("Two.cs", window.ExplorerView.Selected?.Name);

        Ui.Run(window, AppActions.NextTab);
        Assert.Equal("One.cs", window.EditorArea.Active?.Name);
        Assert.True(window.ExplorerView.Selected?.Name == "One.cs", $"Select Next Tab showed One.cs and left the Explorer on {window.ExplorerView.Selected?.Name}");

        Control two = window.EditorArea.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == "Two.cs" && t.Classes.Contains(StyleClasses.TabName));
        Ui.Click(two);
        Assert.Equal("Two.cs", window.EditorArea.Active?.Name);
        Assert.True(window.ExplorerView.Selected?.Name == "Two.cs", $"A click on Two.cs's tab left the Explorer on {window.ExplorerView.Selected?.Name}");
        window.Close();
    }

    private void Focus_editor_gives_the_keys_back_to_the_file_shown()
    {
        Write("One.cs", "class One { }");
        MainWindow window = Open();
        window.OpenFile("One.cs");
        Ui.Settle();
        Ui.Run(window, AppActions.FocusExplorer);
        Assert.False(window.EditorArea.CodeEditor.IsFocused);

        // As ide_action runs it, or a shortcut the person gives it.
        Assert.True(window.Perform(AppActions.FocusEditor));
        Ui.Settle();
        Assert.True(window.EditorArea.CodeEditor.IsFocused, "Focus Editor left the keys in the Explorer");
        window.KeyTextInput("sealed ");
        Assert.Equal("sealed class One { }", window.EditorArea.CodeEditor.Document.Snapshot.ToString());
        window.Close();
    }

    /// <summary>Back and Forward step through the files opened one after another from the Explorer, each at the caret it
    /// was left at, as they do through the places a navigation left.</summary>
    private void Back_and_forward_step_through_the_files_opened_from_the_explorer_each_at_its_caret()
    {
        WriteFiles("A.cs", "B.cs", "C.cs");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        FromExplorer(window, "A.cs");
        Down(window, 2);
        FromExplorer(window, "B.cs");
        Down(window, 5);
        FromExplorer(window, "C.cs");
        Down(window, 7);

        Step(window, AppActions.Back, "B.cs", 5, "Back from C.cs, opened from the Explorer after B.cs,");
        Step(window, AppActions.Back, "A.cs", 2, "A second Back");
        Step(window, AppActions.Forward, "B.cs", 5, "Forward after two Backs");
        Step(window, AppActions.Forward, "C.cs", 7, "A second Forward");
        window.Close();
    }

    /// <summary>The mouse's Back and Forward side buttons step as Back and Forward do, wherever in the window they are
    /// pressed: over the editor, whose caret they leave where the step puts it, and over a tool window.</summary>
    private void The_mouses_back_and_forward_buttons_step_back_and_forward_over_the_editor_and_over_a_tool_window()
    {
        WriteFiles("A.cs", "B.cs", "C.cs");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        FromExplorer(window, "A.cs");
        Down(window, 2);
        FromExplorer(window, "B.cs");
        Down(window, 5);
        FromExplorer(window, "C.cs");
        Down(window, 7);
        CodeEditor editor = window.EditorArea.CodeEditor;

        Side(window, editor, MouseButton.XButton1, "B.cs", 5, "Back's button over the editor in C.cs");
        Side(window, window.ExplorerView, MouseButton.XButton1, "A.cs", 2, "Back's button over the Explorer");
        Side(window, window.ExplorerView, MouseButton.XButton2, "B.cs", 5, "Forward's button over the Explorer");
        Side(window, editor, MouseButton.XButton2, "C.cs", 7, "Forward's button over the editor in B.cs");
        window.Close();
    }

    /// <summary>The toolbar's Back and Forward run their actions, each greyed while there is no place its way, its tip saying
    /// why after its name and keys: both as the first file opens, Back once a second file left the first behind, Forward
    /// once Back put it ahead. Every button of the toolbar greys so, as its action does, saying its action's why: Stop with
    /// nothing to stop among them, and Refresh in Problems from the moment that window is first shown.</summary>
    private void The_toolbars_back_and_forward_step_as_their_keys_do_each_greyed_saying_why_where_there_is_no_place_its_way()
    {
        WriteFiles("A.cs", "B.cs");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        Button back = window.FindControl<Button>("BackButton")!;
        Button forward = window.FindControl<Button>("ForwardButton")!;
        string noBack = SharedWords.Refused(ActionTips.Named(ActionTitles.Back, ActionTips.Keys(AppActions.Back)), Refusals.NoPlaceBefore).Shown;
        string noForward = SharedWords.Refused(ActionTips.Named(ActionTitles.Forward, ActionTips.Keys(AppActions.Forward)), Refusals.NoPlaceAfter).Shown;
        FromExplorer(window, "A.cs");
        Down(window, 2);
        Ui.Settle();
        Greyed(back, noBack, "the first file opened");
        Greyed(forward, noForward, "the first file opened");
        window.DockHost.Show(ToolWindowIds.Problems);
        Ui.Settle();
        Button refresh = window.ProblemsWindow.Refresh;
        Assert.False(refresh.IsEnabled, "Refresh in Problems, first shown where no C# language server runs, looks ready to be clicked");
        foreach (Button button in (Button[])[.. new[] { "BuildButton", "RunButton", "DebugButton", "ProfileButton", "StopButton", "SearchButton", "SettingsButton" }
            .Select(name => window.FindControl<Button>(name)!), refresh])
        {
            string action = Passenger.App.ActionButtons.GetAction(button)!;
            Passenger.Core.Words? why = window.Actions.WhyNot(action, window.Actions.Context());
            Assert.True(button.IsEnabled == (why is null) && (why is null || ToolTip.GetTip(button) as string == SharedWords.Refused(ActionTips.Named(window.Actions[action]!.Title, ActionTips.Keys(action)), why).Shown),
                $"{AutomationProperties.GetName(button)} is {(button.IsEnabled ? "enabled" : "greyed")}, its tip \"{ToolTip.GetTip(button)}\", where its action says {why?.Shown ?? "it runs"}");
        }
        Assert.False(window.FindControl<Button>("StopButton")!.IsEnabled, "The toolbar's Stop can be clicked with nothing to stop");
        FromExplorer(window, "B.cs");
        Down(window, 4);
        Ui.Settle();
        Greyed(forward, noForward, "B.cs opened after A.cs");
        Ui.Click(back);
        Shows(window, "A.cs", 2, "The toolbar's Back from B.cs");
        Greyed(back, noBack, "Back to the first file");
        Ui.Click(forward);
        Shows(window, "B.cs", 4, "The toolbar's Forward after its Back");
        Greyed(forward, noForward, "Forward to the last file");
        Assert.True(back.IsEnabled, $"The toolbar's Back is greyed after Forward put A.cs behind again: {ToolTip.GetTip(back)}");
        window.Close();

        static void Greyed(Button button, string tip, string after) =>
            Assert.True(!button.IsEnabled && ToolTip.GetTip(button) as string == tip,
                $"After {after} the toolbar's {AutomationProperties.GetName(button)} is {(button.IsEnabled ? "enabled" : "greyed")}, its tip \"{ToolTip.GetTip(button)}\", not greyed saying \"{tip}\"");
    }

    /// <summary>The file and line the window shows after <paramref name="what"/>.</summary>
    private static void Shows(MainWindow window, string file, int line, string what)
    {
        TextPosition caret = window.EditorArea.CodeEditor.CaretPosition;
        Assert.True(window.EditorArea.Active?.Name == file && caret.Line == line,
            $"{what} showed {window.EditorArea.Active?.Name} at line {caret.Line + 1}, not {file} at line {line + 1}");
    }

    /// <summary>A click on a tab leaves the file shown for Back as a navigation does; a file left again keeps one place
    /// behind, where it was left last.</summary>
    private void Back_and_forward_step_through_the_files_shown_by_a_click_on_their_tabs_each_once()
    {
        WriteFiles("A.cs", "B.cs", "C.cs");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        window.OpenFile("A.cs");
        window.OpenFile("B.cs");
        window.OpenFile("C.cs");
        Ui.Settle();
        ClickTab(window, "A.cs");
        Down(window, 3);
        ClickTab(window, "B.cs");
        Down(window, 6);

        Step(window, AppActions.Back, "A.cs", 3, "Back after a click on A.cs's tab, then on B.cs's,");
        Step(window, AppActions.Back, "C.cs", 0, "A second Back, to the file A.cs's tab was clicked from,");
        Step(window, AppActions.Back, "B.cs", 0, "A third Back, to B.cs as C.cs opened over it,");
        Step(window, AppActions.Back, "B.cs", 0, "A fourth Back, past A.cs left twice and kept once,");
        Step(window, AppActions.Forward, "C.cs", 0, "Forward after the Backs");
        Step(window, AppActions.Forward, "A.cs", 3, "A second Forward");
        Step(window, AppActions.Forward, "B.cs", 6, "A third Forward");
        window.Close();
    }

    /// <summary>Go to Related File goes from a XAML file to its code-behind and back by its keys, and from a Razor
    /// component's code-behind to its markup and back; a file with neither beside it greys it, saying why.</summary>
    private void Go_to_related_file_switches_between_markup_and_its_code_behind_both_ways()
    {
        Write("Views/MainWindow.axaml", "<Window xmlns=\"https://github.com/avaloniaui\" />\n");
        Write("Views/MainWindow.axaml.cs", "namespace Shop.Views;\n\npublic partial class MainWindow { }\n");
        Write("Pages/Counter.razor", "<h1>Counter</h1>\n");
        Write("Pages/Counter.razor.cs", "namespace Shop.Pages;\n\npublic partial class Counter { }\n");
        Write("Notes.cs", "class Notes { }\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        Assert.Null(window.OpenFile("Views/MainWindow.axaml"));
        Ui.Settle();
        Ui.Press(window, Ui.Shortcut(AppActions.GoToRelated));
        Assert.Equal("MainWindow.axaml.cs", window.EditorArea.Active?.Name);
        Ui.Press(window, Ui.Shortcut(AppActions.GoToRelated));
        Assert.Equal("MainWindow.axaml", window.EditorArea.Active?.Name);

        Assert.Null(window.OpenFile("Pages/Counter.razor.cs"));
        Ui.Settle();
        Ui.Run(window, AppActions.GoToRelated);
        Assert.Equal("Counter.razor", window.EditorArea.Active?.Name);
        Ui.Run(window, AppActions.GoToRelated);
        Assert.Equal("Counter.razor.cs", window.EditorArea.Active?.Name);

        Assert.Null(window.OpenFile("Notes.cs"));
        Ui.Settle();
        Ui.Press(window, Ui.Shortcut(AppActions.GoToRelated));
        Assert.Equal("Notes.cs", window.EditorArea.Active?.Name);
        Assert.Equal("Notes.cs has no code-behind or markup beside it", window.Status);
        window.Close();
    }

    /// <summary>The group's active tab, named so, lies wholly inside its strip's sight.</summary>
    private static void InSight(EditorGroup group, string name)
    {
        ScrollViewer strip = group.TabStrip.GetVisualDescendants().OfType<ScrollViewer>().First();
        Border tab = strip.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains(StyleClasses.Tab) && b.Classes.Contains(StyleClasses.Active));
        Assert.Equal(name, tab.GetVisualDescendants().OfType<TextBlock>().First(t => t.Classes.Contains(StyleClasses.TabName)).Text);
        double left = tab.TranslatePoint(default, strip)?.X ?? double.NaN;
        Assert.True(left >= -0.5 && left + tab.Bounds.Width <= strip.Viewport.Width + 0.5,
            $"{name}'s tab, the active one, lies from {left:0.#} to {left + tab.Bounds.Width:0.#}, out of the strip's sight (0 to {strip.Viewport.Width:0.#})");
    }

    private void Write(string relative, string text) => TestFolders.Write(folder, relative, text);

    /// <summary>A click more than ten lines from the caret puts the place it left behind (#3820), a drag the place it began away
    /// from; a nearer click and the arrows leave Forward as it was, and a click with Shift or Alt leaves no place.</summary>
    private void A_click_far_from_the_caret_leaves_its_place_for_back_a_near_one_and_the_arrows_keeping_forward()
    {
        MainWindow window = OpenLong();
        ClickLine(window, 20);
        ClickLine(window, 300);
        ClickLine(window, 600);
        Step(window, AppActions.Back, "B.cs", 300, "Back after clicks on lines 21, 301 and 601");
        ClickLine(window, 308);
        ClickLine(window, 306);
        Down(window, 1);
        Step(window, AppActions.Forward, "B.cs", 600, "Forward after a near click and an arrow");
        Step(window, AppActions.Back, "B.cs", 307, "Back from there");
        Step(window, AppActions.Back, "B.cs", 20, "Back once more");
        Step(window, AppActions.Back, "B.cs", 0, "Back to where the file opened");
        Step(window, AppActions.Back, "A.cs", 0, "Back past the file's places");

        window.OpenFile("B.cs");
        Ui.Settle();
        ClickLine(window, 40);
        Point from = Spot(window, 200);
        Ui.Drag(window, from, from + new Point(0, 5 * window.EditorArea.CodeEditor.LineHeight));
        Assert.False(window.EditorArea.CodeEditor.Selections.Primary.IsEmpty, "The drag selected nothing");
        ClickLine(window, 400, RawInputModifiers.Shift);
        ClickLine(window, 500, RawInputModifiers.Alt);
        Step(window, AppActions.Back, "B.cs", 40, "Back after a drag from line 201 and clicks with Shift and Alt");
        window.Close();
    }

    /// <summary>A press on a mark of the scrollbar and a step of Find leave places as a far click does, the keys of a query one
    /// place however many matches they pass; and a click into another split of the file leaves the caret of the split the
    /// person was in, never that split's own.</summary>
    private void A_scrollbars_mark_a_step_of_find_and_another_split_leave_the_place_the_person_was_at()
    {
        MainWindow window = OpenLong();
        ClickLine(window, 20);
        CodeEditor editor = window.EditorArea.CodeEditor;
        Assert.True(window.Perform(AppActions.Find));
        Ui.Settle();
        // Each key goes on to a match further down: line 101's, 201's, then 401's, before one at 501 and one near it.
        window.KeyTextInput("n");
        window.KeyTextInput("e");
        window.KeyTextInput("w");
        Ui.Settle();
        Assert.Equal(400, editor.CaretPosition.Line);
        Assert.True(window.Perform(AppActions.FindNext));
        Assert.True(window.Perform(AppActions.FindNext));
        Ui.Settle();
        Assert.Equal(505, editor.CaretPosition.Line);
        Ui.Press(window, "ESCAPE");
        Step(window, AppActions.Back, "B.cs", 400, "Back after a query typed and two steps of Find");
        Step(window, AppActions.Back, "B.cs", 20, "Back to before the query's first key");

        editor.SetMarkers([new Marker(new TextRange(editor.Document.Snapshot.GetLineStart(350), 4), MarkerKind.Error, "wrong")]);
        Ui.Settle();
        Point mark = editor.TranslatePoint(editor.StripePoint(Assert.Single(editor.StripeMarks, m => m.Kind == StripeMarkKind.Error)), window)!.Value;
        Ui.Click(window, mark);
        Assert.Equal(350, editor.CaretPosition.Line);
        Step(window, AppActions.Back, "B.cs", 20, "Back after a press on the scrollbar's mark");

        Assert.True(window.Perform(AppActions.SplitRight));
        Ui.Settle();
        ClickLine(window, 550);
        EditorGroup left = window.EditorArea.Groups[0];
        ClickLine(window, 300, group: left);
        Assert.Same(left, window.EditorArea.ActiveGroup);
        Step(window, AppActions.Back, "B.cs", 550, "Back after a click into the other split, whose caret was at line 21,");
        Step(window, AppActions.Forward, "B.cs", 300, "Forward from there");

        EditorGroup right = window.EditorArea.Groups[1];
        ClickLine(window, 450, group: left);
        ClickLine(window, 100, group: right);
        Step(window, AppActions.Back, "B.cs", 450, "Back after a click into the split whose caret was at line 551");
        Step(window, AppActions.Back, "B.cs", 300, "Back once more, past no place of that split's own,");
        window.Close();
    }

    /// <summary>A window on A.cs, then B.cs of 700 lines, its caret at the first, both opened from the Explorer.</summary>
    private MainWindow OpenLong()
    {
        WriteFiles("A.cs");
        Dictionary<int, string> found = new() { [100] = "n", [200] = "ne", [400] = "newer", [500] = "newer", [505] = "newer" };
        Write("B.cs", string.Join('\n', Enumerable.Range(0, 700).Select(i => found.TryGetValue(i, out string? word) ? $"byte {word};" : $"byte b{i};")));
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        FromExplorer(window, "A.cs");
        FromExplorer(window, "B.cs");
        return window;
    }

    /// <summary>How many clicks were made, each on another row of the view than the last, so no two are a double click.</summary>
    private int clicks;

    /// <summary>A click on a line of the file shown, scrolled to as a wheel does, the caret staying where it was meanwhile.</summary>
    private void ClickLine(MainWindow window, int line, RawInputModifiers modifiers = RawInputModifiers.None, EditorGroup? group = null)
    {
        CodeEditor editor = (group ?? window.EditorArea.ActiveGroup).Editor;
        Point at = Spot(window, line, editor);
        window.MouseDown(at, MouseButton.Left, modifiers);
        window.MouseUp(at, MouseButton.Left, modifiers);
        Ui.Settle();
        Assert.True(modifiers == RawInputModifiers.Alt || editor.CaretPosition.Line == line, $"A click on line {line + 1} put the caret on line {editor.CaretPosition.Line + 1}");
    }

    private Point Spot(MainWindow window, int line, CodeEditor? editor = null)
    {
        editor ??= window.EditorArea.CodeEditor;
        editor.ScrollTo(new Vector(0, Math.Max(0, (line - 3 - (clicks++ % 6)) * editor.LineHeight)));
        Ui.Settle();
        Point at = editor.PointOf(editor.Document.Snapshot.GetOffset(new TextPosition(line, 2))) + new Point(1, editor.LineHeight / 2);
        return editor.TranslatePoint(at, window) ?? throw new Xunit.Sdk.XunitException("The editor is not laid out in its window");
    }

    /// <summary>Files of ten numbered lines each, none a comment, so none folds.</summary>
    private void WriteFiles(params string[] names)
    {
        foreach (string name in names)
        {
            Write(name, string.Join('\n', Enumerable.Range(1, 10).Select(i => $"int line{i} = {i};")));
        }
    }

    /// <summary>A file opened by a double-click on its row in the Explorer, the keys then in its editor.</summary>
    private static void FromExplorer(MainWindow window, string name)
    {
        Ui.DoubleClick(Ui.Row(window.ExplorerView, window.ExplorerView.Tree.Rows.First(r => r.Name == name)));
        Assert.True(window.EditorArea.Active?.Name == name, $"A double-click on {name} in the Explorer showed {window.EditorArea.Active?.Name}");
    }

    private static void ClickTab(MainWindow window, string name)
    {
        Ui.Click(window.EditorArea.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == name && t.Classes.Contains(StyleClasses.TabName)));
        Assert.True(window.EditorArea.Active?.Name == name, $"A click on {name}'s tab showed {window.EditorArea.Active?.Name}");
    }

    /// <summary>The caret moved down some lines by the Down key, in the file shown.</summary>
    private static void Down(MainWindow window, int lines)
    {
        CodeEditor editor = window.EditorArea.CodeEditor;
        Assert.True(editor.IsKeyboardFocusWithin, $"The keys are not in {window.EditorArea.Active?.Name}'s editor");
        int from = editor.CaretPosition.Line;
        for (int i = 0; i < lines; i++)
        {
            Ui.Press(window, "DOWN");
        }
        Assert.True(editor.CaretPosition.Line == from + lines, $"Down {lines} times in {window.EditorArea.Active?.Name} moved its caret from line {from + 1} to {editor.CaretPosition.Line + 1}");
    }

    /// <summary>A side button of the mouse pressed over a part of the window, more times with no pause or right after a
    /// click there when asked, and the file and line it shows then.</summary>
    private static void Side(MainWindow window, Control over, MouseButton button, string file, int line, string what, int times = 1, bool afterClick = false)
    {
        Ui.SideClick(over, button, times: times, afterClick: afterClick);
        Shows(window, file, line, what);
    }

    /// <summary>Back or Forward by its keys, and the file and line it shows.</summary>
    private static void Step(MainWindow window, string action, string file, int line, string what)
    {
        Ui.Press(window, Ui.Shortcut(action));
        Shows(window, file, line, what);
    }

    private MainWindow Open() => Ui.OpenFolder(folder);
}
