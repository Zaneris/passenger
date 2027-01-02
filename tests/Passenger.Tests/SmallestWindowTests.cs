using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Docking;
using Passenger.App.Editors;
using Passenger.App.Settings;
using Passenger.App.ToolWindows;
using Passenger.App.Vcs;

namespace Passenger.Tests;

/// <summary>At the smallest window (MainWindow.SmallestWidth wide and SmallestHeight tall) everything shown can be read
/// and reached: the Welcome page scrolls to each of its tiles, Find in Files stands inside the window, the toolbar's long
/// names give way with an ellipsis, shown whole in a tip, and never draw over each other or the window's buttons, what
/// the status bar says stands whole in front of the file's path, the Commit window sharing its column draws nothing over
/// its form, the empty editors' words stand inside them, editor tabs down a side leave the code its room, a Markdown
/// file's preview stands under its file, a tool window dropped on the editors is a tab there, a stripe with no icon
/// gives its room to the editors but while a window is dragged, and in the pseudo-locale a filter chip's, New Solution's
/// progress and wrapping words too long for their room end in an ellipsis, whole in their tip.</summary>
public sealed class SmallestWindowTests
{
    /// <summary>At the smallest window the Welcome tiles, Find in Files, the toolbar, the status bar, a refusal and the
    /// Commit window's form stand inside it, uncovered and reachable, and words cut short (a chip's, a dialog's progress,
    /// wrapping words) end in an ellipsis and show whole in a tip, as one flow, each step the check one test made.</summary>
    [AvaloniaFact]
    public void At_the_smallest_window_what_a_person_must_reach_stands_inside_it_and_takes_a_click()
    {
        Flow.StepApart<SmallestWindowTests>("at the smallest window every Welcome tile scrolls into view uncovered and takes a click", t => t.At_the_smallest_window_every_Welcome_tile_scrolls_into_view_uncovered_and_takes_a_click());
        Flow.StepApart<SmallestWindowTests>("at the smallest window Find in Files stands inside the window its results and preview giving way", t => t.At_the_smallest_window_Find_in_Files_stands_inside_the_window_its_results_and_preview_giving_way());
        Flow.StepApart<SmallestWindowTests>("at the smallest widths the toolbars long names end in an ellipsis and nothing on it draws over anything", t => t.At_the_smallest_widths_the_toolbars_long_names_end_in_an_ellipsis_and_nothing_on_it_draws_over_anything());
        Flow.StepApart<SmallestWindowTests>("at the smallest width a choices count keeps the status bars widgets inside the window", t => t.At_the_smallest_width_a_choices_count_keeps_the_status_bars_widgets_inside_the_window());
        Flow.StepApart<SmallestWindowTests>("at the smallest width a refusal stands whole in front of a deep files path", t => t.At_the_smallest_width_a_refusal_stands_whole_in_front_of_a_deep_files_path());
        Flow.StepApart<SmallestWindowTests>("at the smallest window the commit windows empty state never draws over its form which scrolls to commit", t => t.At_the_smallest_window_the_commit_windows_empty_state_never_draws_over_its_form_which_scrolls_to_commit());
        Flow.StepApart<SmallestWindowTests>("a path cut short shows whole in a tip only while cut short and a control over it keeps a tip of its own", t => t.A_path_cut_short_shows_whole_in_a_tip_only_while_cut_short_and_a_control_over_it_keeps_a_tip_of_its_own());
        Flow.StepApart<SmallestWindowTests>("at the smallest width projects of one long beginning read apart in the Explorer and no detail is cut to a scrap", t => t.At_the_smallest_width_projects_of_one_long_beginning_read_apart_in_the_Explorer_and_no_detail_is_cut_to_a_scrap());
        Flow.StepApart<SmallestWindowTests>("in the pseudo locale at the smallest width a filter chips and New Solutions progress words end in an ellipsis whole in their tips", t => t.In_the_pseudo_locale_at_the_smallest_width_a_filter_chips_and_New_Solutions_progress_words_end_in_an_ellipsis_whole_in_their_tips());
        Flow.StepApart<SmallestWindowTests>("in the pseudo locale at the smallest width wrapping words break only between words one wider than its room ending in an ellipsis whole in its tip", t => t.In_the_pseudo_locale_at_the_smallest_width_wrapping_words_break_only_between_words_one_wider_than_its_room_ending_in_an_ellipsis_whole_in_its_tip());
    }

    /// <summary>In the pseudo-locale's longer words, with the window at its least width, DB Deck's empty tree, the Welcome
    /// page's title and a check box's words in Settings at its least width each break only between words, as WrappingWords,
    /// and in a room narrower than a word that word ends in an ellipsis, whole in its tip, where it broke inside the word
    /// with no hyphen at the room's edge, as a long compound did in German (#2464, #2470, #2472).</summary>
    private void In_the_pseudo_locale_at_the_smallest_width_wrapping_words_break_only_between_words_one_wider_than_its_room_ending_in_an_ellipsis_whole_in_its_tip()
    {
        string settings = TestFolders.Create("smallest-title-");
        MainWindow welcome = new() { Width = MainWindow.SmallestWidth, Height = MainWindow.SmallestHeight, StateFolder = settings };
        try
        {
            welcome.Show();
            welcome.Start(LaunchOptions.Empty);
            Passenger.Core.UiLanguage.Put(Passenger.Core.UiLanguage.Of(Passenger.Core.UiLanguage.PseudoTag, LanguageSetting.Carried)!);
            Ui.Settle();
            string title = Passenger.App.Welcome.WelcomeWords.WelcomeTitle.Shown;
            TextBlock titled = welcome.Welcome.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Classes.Contains(StyleClasses.WelcomeTitle));
            titled.BringIntoView();
            Ui.Settle();
            BetweenWords(titled, title, "The Welcome page's title", wider: false);

            SettingsDialog dialog = welcome.ShowSettings();
            try
            {
                dialog.Width = dialog.MinWidth;
                dialog.Page = SettingsDialog.PostfixPage;
                Ui.Settle();
                CheckBox box = dialog.Postfix.AutopopupBox;
                string said = SettingsWords.PostfixInAutopopup.Shown;
                BetweenWords(box.GetVisualDescendants().OfType<TextBlock>().Single(), said, "Settings' check box Show postfix templates in completion autopopup", wider: false);
                Assert.Equal(said, Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(box).GetName());
            }
            finally
            {
                dialog.Close();
            }
        }
        finally
        {
            welcome.Close();
            Passenger.Core.UiLanguage.Put(LanguageSetting.InForce(null));
            TestFolders.Delete(settings);
        }

        string folder = TestFolders.Create("smallest-empty-");
        File.WriteAllText(Path.Combine(folder, "Notes.txt"), "notes\n");
        MainWindow window = Ui.OpenFolder(folder, width: MainWindow.SmallestWidth, height: MainWindow.SmallestHeight, languageServer: false, autosaves: false);
        Passenger.Core.UiLanguage.Put(Passenger.Core.UiLanguage.Of(Passenger.Core.UiLanguage.PseudoTag, LanguageSetting.Carried)!);
        try
        {
            window.Perform(AppActions.ShowDatabase);
            string said = Passenger.App.Database.DatabaseWords.NoConnections.Shown;
            EmptyState empty = window.DatabaseExplorer.GetVisualDescendants().OfType<EmptyState>().Single();
            Ui.WaitFor(() => empty.Text == said && empty.IsEffectivelyVisible, () => $"DB Deck's tree to say it has no connections, where it says '{empty.Text}'");
            BetweenWords(empty.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == said), said, "DB Deck's empty tree", wider: false);

            // No room the least window leaves is narrower than one of these words, as one a person narrows a side to may be.
            WrappingWords narrow = new() { Text = said, TextAlignment = Avalonia.Media.TextAlignment.Center };
            Window narrowed = new() { Width = 60, Height = 300, Content = narrow };
            try
            {
                narrowed.Show();
                Ui.Settle();
                BetweenWords(narrow, said, "DB Deck's empty tree's words in a room narrower than a word");
            }
            finally
            {
                narrowed.Close();
            }
        }
        finally
        {
            window.Close();
            Passenger.Core.UiLanguage.Put(LanguageSetting.InForce(null));
            TestFolders.Delete(folder);
        }

        // WrappingWords wrapped only between words, the last, where wider than their room, ending in an ellipsis, whole in their tip.
        static void BetweenWords(TextBlock words, string said, string what, bool wider = true)
        {
            Assert.Equal(said, words.Text);
            string[] inside = [.. words.TextLayout.TextLines.Select(line => (line, end: line.FirstTextSourceIndex + line.Length))
                .Where(at => !at.line.HasCollapsed && at.end < said.Length && Passenger.Text.WordCharacters.IsWord(said[at.end - 1]) && Passenger.Text.WordCharacters.IsWord(said[at.end]))
                .Select(at => said[at.line.FirstTextSourceIndex..at.end])];
            Assert.True(words is WrappingWords && words.TextLayout.TextLines.Count > 1 && (TrimmedTip.IsCutShort(words) || !wider) && inside.Length == 0,
                $"{what}, a {words.GetType().Name} of {words.TextLayout.TextLines.Count} lines {words.Bounds.Width:0} px wide, {(TrimmedTip.IsCutShort(words) ? "ends" : "does not end")} "
                + $"a word wider than it in an ellipsis and breaks {inside.Length} lines inside a word ({string.Join(" | ", inside)}), where its words wrap between words "
                + $"as WrappingWords{(wider ? " and one too wide ends in an ellipsis" : string.Empty)}");
            if (!wider)
            {
                return;
            }
            // On its first line, which shows where words cut below their room (an empty state's) hide the rest.
            Ui.Hover(words, new Point(words.Bounds.Width / 2, words.TextLayout.TextLines[0].Height / 2));
            Ui.WaitFor(() => ToolTip.GetIsOpen(words), $"the tip of {what}, cut short");
            Assert.True(Ui.TipWords(words).Text == TrimmedTip.Parted(said), $"The tip of {what} says '{Ui.TipWords(words).Text}', not '{said}' whole");
        }
    }

    /// <summary>In the pseudo-locale's longer words, with the window at its least width, the Git log's chip filtering it
    /// to a branch of a long name, and New Solution's progress under the dialog at its least width, held once dotnet new
    /// made the project, each end their words in an ellipsis, whole in their tip, and lay nothing past their room
    /// (LayoutFaults), where each ran on past it, cut mid-letter at the edge (#2464).</summary>
    private void In_the_pseudo_locale_at_the_smallest_width_a_filter_chips_and_New_Solutions_progress_words_end_in_an_ellipsis_whole_in_their_tips()
    {
        const string Branch = "feature/JIRA-12345-rework-the-inventory-reconciliation-pipeline-for-every-warehouse-region";
        string folder = TestFolders.Create("smallest-chip-");
        string place = TestFolders.Create("smallest-progress-");
        File.WriteAllText(Path.Combine(folder, "Notes.txt"), "notes\n");
        TestGit.Init(folder);
        TestGit.Run(folder, "branch", Branch);
        MainWindow window = Ui.OpenFolder(folder, width: MainWindow.SmallestWidth, height: MainWindow.SmallestHeight, languageServer: false, autosaves: false);
        Passenger.Core.UiLanguage.Put(Passenger.Core.UiLanguage.Of(Passenger.Core.UiLanguage.PseudoTag, LanguageSetting.Carried)!);
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            window.Perform(AppActions.ShowGit);
            BranchesPanel branches = window.GitBranches;
            Ui.Landed(() => branches.Select(Branch), $"{Branch} listed among the branches");
            branches.Activate(branches.Selected!);
            Ui.Settle();
            FilterChip chip = window.GitLog.GetVisualDescendants().OfType<FilterChip>().Single();
            Cut(chip, ToolWindowWords.BranchFiltered(Branch).Shown, "The Git log's branch filter");

            Assert.True(window.Perform(AppActions.NewSolution), $"New Solution did not open: {Ui.Said(window)}");
            Ui.Settle();
            Passenger.App.Templates.NewProjectDialog dialog = Assert.Single(window.OwnedWindows.OfType<Passenger.App.Templates.NewProjectDialog>());
            Ui.WaitFor(() => dialog.TemplatesRead.IsCompleted, "dotnet new's templates to be read", TimeSpan.FromMinutes(3));
            dialog.Width = dialog.MinWidth;
            dialog.Folder = place;
            dialog.SolutionName = "InventoryReconciliation";
            Task held = dialog.HoldNextMade(release.Task);
            Ui.Click(dialog.CreateButton, settle: false);
            Ui.PumpUntil(() => held.IsCompleted || dialog.Problem is not null, "dotnet new to make InventoryReconciliation", TimeSpan.FromMinutes(5));
            Assert.True(dialog.Problem is null, $"InventoryReconciliation was not made: {dialog.Problem}");
            Ui.Settle();
            ShrinkingRow working = dialog.GetVisualDescendants().OfType<ProgressBar>().Single(b => b.IsEffectivelyVisible).GetVisualParent<ShrinkingRow>()!;
            Cut(working, working.Children.OfType<TextBlock>().Single().Text!, "New Solution's progress");
            dialog.Cancel();
            Ui.Settle();
        }
        finally
        {
            release.TrySetResult();
            window.Close();
            Passenger.Core.UiLanguage.Put(LanguageSetting.InForce(null));
            TestFolders.Delete(folder);
            TestFolders.Delete(place);
        }

        // The words in a part, too long for its room: an ellipsis at their end, nothing laid past it, and whole in their tip.
        void Cut(Control part, string words, string what)
        {
            TextBlock shown = part.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == words);
            List<string> faults = LayoutFaults.Of(TopLevel.GetTopLevel(part)!, part, $"{what}, in the pseudo-locale at {MainWindow.SmallestWidth} wide,");
            Assert.True(TrimmedTip.IsCutShort(shown) && faults.Count == 0,
                $"{what} shows '{words}' {(TrimmedTip.IsCutShort(shown) ? "with" : "with no")} ellipsis in its {shown.Bounds.Width:0} px, where words longer than their room end in one:\n{string.Join("\n", faults)}");
            Ui.Hover(shown);
            string? tip = null;
            Ui.WaitFor(() => ToolTip.GetIsOpen(shown) && (tip = ToolTip.GetTip(shown) as string) is not null, $"the tip of {what}'s words, cut short");
            Assert.True(tip == TrimmedTip.Parted(words), $"The tip of {what}'s words says '{tip}', not '{words}' whole");
        }
    }

    /// <summary>A field's path note cut short shows its whole path in a tip, wrapping inside it after a separator, never
    /// inside a part, following the path as it changes, and none once its path is short enough to show whole; one under a
    /// control whose tip is no words (a card of its own) shows that tip as it is, one under a control of words above them.</summary>
    private void A_path_cut_short_shows_whole_in_a_tip_only_while_cut_short_and_a_control_over_it_keeps_a_tip_of_its_own()
    {
        string path = Path.Combine("Workspace", "Contoso.Inventory.Management", "Reconciliation", "Service.Api", "Output");
        TextBlock note = FormRows.Note(path, path: true);
        TextBlock carded = FormRows.Note(path, path: true);
        TextBlock card = new() { Text = "A card of its own" };
        Border holder = new() { Child = carded };
        ToolTip.SetTip(holder, card);
        TextBlock named = FormRows.Note(path, path: true);
        Border worded = new() { Child = named };
        Passenger.Editor.ShownWords.Set(worded, ToolTip.TipProperty, Passenger.Core.Words.Verbatim("Runs here"));
        Button elsewhere = new() { Content = "Elsewhere" };
        // A label of two runs (a tree's type, then its member) narrower than its words.
        TextBlock parted = new() { TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis, Inlines = [new Avalonia.Controls.Documents.Run("Workspace.Contoso.Inventory."),
            new Avalonia.Controls.Documents.Run("Reconcile(Service)")] };
        Window window = new() { Width = 220, Height = 220, Content = new StackPanel { Children = { note, holder, worded, parted, elsewhere } } };
        try
        {
            window.Show();
            Ui.Settle();
            Assert.True(TrimmedTip.IsCutShort(note) && TrimmedTip.IsCutShort(carded), "The notes show the long path whole, so nothing here is cut short");
            Ui.Hover(note);
            Ui.WaitFor(() => ToolTip.GetIsOpen(note), "the whole path's tip");
            TextBlock shown = Ui.TipWords(note);
            string said = shown.Text ?? string.Empty;
            Assert.True(said == TrimmedTip.Parted(path) && !shown.TextLayout.TextLines.Any(line => line.HasCollapsed), $"The tip of the cut path says '{said}', not the whole path");
            string[] lines = [.. shown.TextLayout.TextLines.Select(line => said[line.FirstTextSourceIndex..Math.Min(said.Length, line.FirstTextSourceIndex + line.Length)])];
            Assert.True(lines.Length > 1 && lines[..^1].All(line => line.EndsWith(TrimmedTip.PartBreak)),
                $"The tip's path wraps inside a part rather than after a separator: {string.Join(" | ", lines)}");
            // An open tip follows the words it shows whole, and the tip of a control around them, as they change.
            string other = Path.Combine("Workspace", "Fabrikam.Logistics.Planning", "Scheduling", "Worker.Service", "Output");
            note.Text = other;
            Ui.Settle();
            Assert.True(ToolTip.GetIsOpen(note) && Ui.TipWords(note).Text == TrimmedTip.Parted(other),
                $"The open tip of the cut path says '{Ui.TipWords(note).Text}' once the path became '{other}'");
            Ui.Hover(named);
            Ui.WaitFor(() => ToolTip.GetIsOpen(worded), "the tip of the control around a cut path");
            Assert.Equal($"{TrimmedTip.Parted(path)}\n\nRuns here", Ui.TipWords(worded).Text);
            named.Text = other;
            Passenger.Editor.ShownWords.Set(worded, ToolTip.TipProperty, Passenger.Core.Words.Verbatim("Runs there"));
            Ui.Settle();
            Assert.True(ToolTip.GetIsOpen(worded) && Ui.TipWords(worded).Text == $"{TrimmedTip.Parted(other)}\n\nRuns there",
                $"The open tip over a cut path says '{Ui.TipWords(worded).Text}' once its path and its own words changed");

            // Its runs' words, cut short wherever, end in an ellipsis and stand whole in its tip.
            Ui.Hover(parted);
            Ui.WaitFor(() => ToolTip.GetIsOpen(parted), "the tip of the label of two runs");
            Assert.True(TrimmedTip.IsCutShort(parted) && Ui.TipWords(parted).Text == TrimmedTip.Parted("Workspace.Contoso.Inventory.Reconcile(Service)"),
                $"The cut label of two runs tips '{Ui.TipWords(parted).Text}', not its whole words");
            Ui.Hover(carded);
            Ui.WaitFor(() => ToolTip.GetIsOpen(holder), "the card over the cut path");
            Assert.Same(card, ToolTip.GetTip(holder));
            Assert.Null(ToolTip.GetTip(carded));

            Ui.Hover(elsewhere);
            Ui.WaitFor(() => !ToolTip.GetIsOpen(note) && !ToolTip.GetIsOpen(holder) && !ToolTip.GetIsOpen(worded), "the tips to close");
            Assert.Null(ToolTip.GetTip(note));
            note.Text = "Output";
            Ui.Settle();
            Assert.False(TrimmedTip.IsCutShort(note), "A note of one short folder is cut short");
            Ui.Hover(note, new Point(6, note.Bounds.Height / 2));
            Assert.Null(ToolTip.GetTip(note));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Projects whose names share a long beginning keep their ends as the Explorer cuts them, giving up the middle, and a
    /// row's detail is shown whole or not at all, gone before its name gives a letter; the row's tip has both whole (#3561).</summary>
    private void At_the_smallest_width_projects_of_one_long_beginning_read_apart_in_the_Explorer_and_no_detail_is_cut_to_a_scrap()
    {
        string folder = Passenger.Core.PathNames.Canonical(TestFolders.Create("smallest-names-"));
        const string Beginning = "Contoso.Enterprise.Warehousing.Fulfilment.Integration.";
        string[] names = [Beginning + "Abstractions", Beginning + "Implementation", "Shop"];
        foreach (string name in names)
        {
            TestFolders.Write(folder, $"{name}/{name}.csproj", TestProjects.Library());
        }
        TestFolders.Write(folder, "Warehouse.slnx", $"<Solution>\n{string.Concat(names.Select(n => $"  <Project Path=\"{n}/{n}.csproj\" />\n"))}</Solution>\n");
        MainWindow window = Ui.OpenFolder(folder, MainWindow.SmallestWidth, MainWindow.SmallestHeight, languageServer: false);
        try
        {
            Ui.WaitFor(() => window.ExplorerView.Tree.Rows.Count(r => r.Kind == Passenger.App.Explorer.NodeKind.Project && r.Detail is not null) == names.Length, "the projects shown, their framework beside them");
            Ui.Settle();
            Passenger.App.Explorer.ErrorName[] shown = [.. names.Select(n => Label<Passenger.App.Explorer.ErrorName>(n))];
            string[] read = [.. shown.Select(n => string.Concat(n.TextLayout.TextLines.SelectMany(l => l.TextRuns).Select(r => r.Text.ToString())))];
            Assert.True(TrimmedTip.IsCutShort(shown[0]) && read[0].EndsWith("Abstractions", StringComparison.Ordinal) && read[1].EndsWith("Implementation", StringComparison.Ordinal)
                && read.Take(2).All(r => r.StartsWith("Contoso…", StringComparison.Ordinal)), $"The Explorer shows two projects of one long beginning as '{read[0]}' and '{read[1]}'");
            Assert.Equal("Shop", read[2]);
            foreach (string name in names)
            {
                TextBlock detail = Label<Passenger.App.Explorer.ErrorName>(name).FindAncestorOfType<ShrinkingRow>()!.Children.OfType<TextBlock>().Last();
                Assert.True(detail.Text == TestProjects.Framework && !TrimmedTip.IsCutShort(detail) && detail.Opacity == (name == "Shop" ? 1 : 0),
                    $"{name}'s framework beside it, '{detail.Text}', is {(TrimmedTip.IsCutShort(detail) ? "cut to a scrap" : detail.Opacity == 0 ? "not shown" : "shown")}");
            }
            Ui.Hover(shown[0]);
            Control row = shown[0].FindAncestorOfType<ShrinkingRow>()!;
            Ui.WaitFor(() => ToolTip.GetIsOpen(row), "the tip of a project's row");
            string tip = Ui.TipWords(row).Text!;
            Assert.True(tip.Contains(TrimmedTip.Parted(names[0]), StringComparison.Ordinal) && tip.Contains(TrimmedTip.Parted(TestProjects.Framework), StringComparison.Ordinal),
                $"The tip of a project's row whose name is cut and whose framework has no room says '{tip}'");
        }
        finally
        {
            window.Close();
            TestFolders.Delete(folder);
        }

        T Label<T>(string name) where T : TextBlock => window.ExplorerView.GetVisualDescendants().OfType<T>().Single(t => t.Text == name && t.IsEffectivelyVisible);
    }

    private void At_the_smallest_window_every_Welcome_tile_scrolls_into_view_uncovered_and_takes_a_click()
    {
        string settings = TestFolders.Create("smallest-welcome-");
        MainWindow window = new() { Width = MainWindow.SmallestWidth, Height = MainWindow.SmallestHeight, StateFolder = settings };
        try
        {
            window.Show();
            window.Start(LaunchOptions.Empty);
            Ui.Settle();
            Button[] tiles = [.. window.Welcome.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains(StyleClasses.WelcomeAction))];
            Assert.Equal(5, tiles.Length);
            TextBox search = window.Welcome.GetVisualDescendants().OfType<TextBox>().Single(t => t.Classes.Contains(StyleClasses.WelcomeSearch));
            foreach (Button tile in tiles)
            {
                tile.BringIntoView();
                Ui.Settle();
                Rect at = Placed(window, tile);
                Visual? hit = window.InputHitTest(at.Center) as Visual;
                Assert.True(hit is not null && hit.GetSelfAndVisualAncestors().Contains(tile),
                    $"The {Words(tile)} tile at {at} is covered by {hit?.GetType().Name ?? "nothing"} at the smallest window: a click on it misses");
                Assert.False(Placed(window, search).Intersects(at), $"The recent search box at {Placed(window, search)} draws over the {Words(tile)} tile at {at}");
            }
        }
        finally
        {
            window.Close();
            TestFolders.Delete(settings);
        }
    }

    private void At_the_smallest_window_Find_in_Files_stands_inside_the_window_its_results_and_preview_giving_way()
    {
        string folder = TestFolders.Create("smallest-find-");
        TestFolders.Write(folder, "Greeter.cs", string.Concat(Enumerable.Range(1, 40).Select(i => $"// Greet line {i}\n")));
        MainWindow window = Ui.OpenFolder(folder, width: MainWindow.SmallestWidth, height: MainWindow.SmallestHeight, languageServer: false, autosaves: false);
        try
        {
            window.OpenFile(Path.Combine(folder, "Greeter.cs"));
            Ui.Settle();
            Ui.Run(window, AppActions.FindInFiles);
            Ui.WaitFor(() => window.GetVisualDescendants().OfType<Passenger.App.Navigation.FindInFilesPopup>().Any(p => p.IsEffectivelyVisible), "Find in Files");
            Passenger.App.Navigation.FindInFilesPopup popup = window.GetVisualDescendants().OfType<Passenger.App.Navigation.FindInFilesPopup>().Single();
            window.KeyTextInput("Greet");
            Ui.WaitFor(() => popup.Matches.Count == 40, () => $"Find in Files' 40 matches ({popup.Status})");
            Border frame = popup.GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains(StyleClasses.Popup));
            Rect at = Placed(window, frame);
            Assert.True(at.Top >= 0 && at.Bottom <= window.ClientSize.Height,
                $"Find in Files' frame stands from {at.Top:0.#} to {at.Bottom:0.#} in a window {window.ClientSize.Height:0.#} tall: its preview hangs past the window's foot");
        }
        finally
        {
            window.Close();
            TestFolders.Delete(folder);
        }
    }

    private void At_the_smallest_widths_the_toolbars_long_names_end_in_an_ellipsis_and_nothing_on_it_draws_over_anything()
    {
        string folder = TestFolders.Create($"smallest-toolbar-{new string('W', 56)}-");
        string fileName = $"{new string('W', 72)}.cs";
        string file = Path.Combine(folder, fileName);
        File.WriteAllText(Path.Combine(folder, "Contoso.Inventory.Management.Service.Api.csproj"), TestProjects.Console());
        File.WriteAllText(file, "System.Console.WriteLine(1);\n");
        TestGit.Init(folder);
        TestGit.Run(folder, "checkout", "-q", "-b", "feature/JIRA-12345-rework-the-inventory-reconciliation-pipeline");
        MainWindow window = Ui.OpenFolder(folder, width: 1080, height: MainWindow.SmallestHeight, languageServer: false, autosaves: false);
        try
        {
            Ui.WaitFor(() => window.Configurations.Count > 0, "the project's run configuration");
            foreach (double width in (double[])[1080, MainWindow.SmallestWidth])
            {
                window.Width = width;
                Ui.Settle();
                // The window's own buttons too (Windows' and Linux's), whose clicks a part drawn over them would take.
                Control[] parts = [.. ((Panel)Named(window, "ToolbarStart")).Children.Concat(((Panel)Named(window, "ToolbarEnd")).Children)
                    .Concat(((Panel)Named(window, "WindowButtons")).Children)
                    .Where(c => c.IsEffectivelyVisible && c.Bounds.Width > 0 && !ShrinkingRow.HasGone(c))];
                foreach (Control one in parts)
                {
                    foreach (Control other in parts.Where(o => o != one && Placed(window, o).Left > Placed(window, one).Left))
                    {
                        Assert.True(Placed(window, one).Right <= Placed(window, other).Left + 0.5,
                            $"At {width} wide the toolbar's {Name(one)} ({Placed(window, one).Left:0.#} to {Placed(window, one).Right:0.#}) draws over its {Name(other)} from {Placed(window, other).Left:0.#}");
                    }
                }
                foreach (string name in (string[])["ProjectName", "BranchName", "RunConfigName"])
                {
                    TextBlock words = (TextBlock)Named(window, name);
                    Assert.True(words.IsEffectivelyVisible && words.Bounds.Width >= 14,
                        $"At {width} wide the toolbar's {name} has {words.Bounds.Width:0.#} units: '{words.Text}' vanishes with no ellipsis");
                }
            }

            TextBlock project = (TextBlock)Named(window, "ProjectName");
            Button projectButton = (Button)Named(window, "ProjectButton");
            Assert.True(TrimmedTip.IsCutShort(project), $"The toolbar shows the project's name '{project.Text}' whole at {MainWindow.SmallestWidth} wide, so nothing here is cut short");
            string description = Assert.IsType<string>(ToolTip.GetTip(projectButton));
            Ui.Hover(projectButton);
            Ui.WaitFor(() => ToolTip.GetIsOpen(projectButton), "the project's tip");
            Assert.Equal($"{TrimmedTip.Parted(project.Text!)}\n\n{description}", Ui.TipWords(projectButton).Text);

            Ui.WaitFor(() => window.ExplorerView.Locate(file), "the long file to be shown in the Explorer");
            Ui.Settle();
            TextBlock label = window.ExplorerView.GetVisualDescendants().OfType<TextBlock>()
                .Single(text => text.Text == fileName && text.IsEffectivelyVisible);
            Assert.True(TrimmedTip.IsCutShort(label), "The Explorer shows the long file's name whole, so nothing here is cut short");
            Ui.Hover(label);
            Ui.WaitFor(() => ToolTip.GetIsOpen(label) && !ToolTip.GetIsOpen(projectButton), "the Explorer name's tip to replace the project's");
            Assert.Equal(TrimmedTip.Parted(fileName), Ui.TipWords(label).Text);
            Assert.Equal(description, ToolTip.GetTip(projectButton));
        }
        finally
        {
            window.Close();
            TestFolders.Delete(folder);
        }
    }

    /// <summary>At the smallest width, with a choice's count after the caret's place (1:20 (14 chars)) and Git's changes
    /// beside it, the status bar's widgets and words all stand inside the window, nothing over another, the path and what
    /// the bar says giving way first (LayoutFaults); where the last widgets ran past the window's edge.</summary>
    private void At_the_smallest_width_a_choices_count_keeps_the_status_bars_widgets_inside_the_window()
    {
        (string folder, string notes) = Changed("smallest-status-choice-");
        MainWindow window = Ui.OpenFolder(folder, width: MainWindow.SmallestWidth, height: MainWindow.SmallestHeight, languageServer: false, autosaves: false);
        try
        {
            window.OpenFile(notes);
            Ui.Settle();
            window.EditorArea.CodeEditor.Selections = Passenger.Text.SelectionSet.Single(new Passenger.Text.Selection(5, 19));
            Ui.WaitFor(() => Named(window, "GitChangesButton").IsEffectivelyVisible, "Git's changed file in the status bar");
            List<string> faults = LayoutFaults.Of(window, Named(window, "StatusBarFrame"), $"At {MainWindow.SmallestWidth} wide with 14 characters chosen, the status bar");
            Assert.True(faults.Count == 0, string.Join("\n", faults));
        }
        finally
        {
            window.Close();
            TestFolders.Delete(folder);
        }
    }

    /// <summary>A folder in Git whose Notes.txt is changed since its commit.</summary>
    private static (string Folder, string Notes) Changed(string prefix)
    {
        string folder = TestFolders.Create(prefix);
        string notes = Path.Combine(folder, "Notes.txt");
        File.WriteAllText(notes, "find the words here\nand the words here again\n");
        TestGit.Init(folder);
        File.WriteAllText(notes, "find the words here\nand the words over there again\nline three\n");
        return (folder, notes);
    }

    private void At_the_smallest_width_a_refusal_stands_whole_in_front_of_a_deep_files_path()
    {
        string folder = TestFolders.Create("smallest-status-");
        string deep = Path.Combine(folder, "Source", "Features", "Payments", "Processing", "RefundCalculator.cs");
        Directory.CreateDirectory(Path.GetDirectoryName(deep)!);
        File.WriteAllText(deep, "class RefundCalculator\n{\n}\n");
        MainWindow window = Ui.OpenFolder(folder, width: MainWindow.SmallestWidth, height: MainWindow.SmallestHeight, languageServer: false, autosaves: false);
        try
        {
            window.OpenFile(deep);
            Ui.Settle();
            Assert.NotEmpty(window.Breadcrumbs);
            Ui.Run(window, AppActions.Build);
            Ui.WaitFor(() => window.Status is { Length: > 0 }, "Build's refusal in the status bar");
            TextBlock said = (TextBlock)Named(window, "StatusText");
            Assert.True(said.IsEffectivelyVisible && said.TextLayout.TextLines.All(l => !l.HasCollapsed) && said.Bounds.Width > 0,
                $"The status bar cuts '{window.Status}' to {said.Bounds.Width:0.#} units behind the file's path: it is read only by hovering");
        }
        finally
        {
            window.Close();
            TestFolders.Delete(folder);
        }
    }

    /// <summary>At the smallest window, the Commit window sharing its column with Bookmarks: in a folder of no repository it
    /// shows its words and Create Git Repository whole, taking a click, and nothing of a form no repository can use; in a
    /// repository with nothing to commit its words are cut where the form begins, never drawn over it, and the form,
    /// taller than the window leaves it, scrolls to its Commit button.</summary>
    private void At_the_smallest_window_the_commit_windows_empty_state_never_draws_over_its_form_which_scrolls_to_commit()
    {
        string plain = TestFolders.Create("smallest-commit-plain-");
        string repository = TestFolders.Create("smallest-commit-git-");
        foreach (string folder in (string[])[plain, repository])
        {
            File.WriteAllText(Path.Combine(folder, "Program.cs"), "System.Console.WriteLine(1);\n");
        }
        TestGit.Init(repository);
        try
        {
            MainWindow window = Ui.OpenFolder(plain, width: MainWindow.SmallestWidth, height: MainWindow.SmallestHeight, languageServer: false, autosaves: false);
            CommitView commit = Shown(window);
            Assert.Null(window.Vcs.Repository);
            Assert.False(Form(commit).IsEffectivelyVisible, "In a folder of no repository the Commit window shows Amend, Sign and the message, none of which it can use");
            EmptyState empty = commit.GetVisualDescendants().OfType<EmptyState>().Single();
            foreach (Control shown in empty.GetVisualChildren().OfType<Control>().Where(c => c.IsEffectivelyVisible))
            {
                Assert.True(Drawn(window, shown) == Placed(window, shown),
                    $"The Commit window's '{Words(shown)}' at {Placed(window, shown)} is cut to {Drawn(window, shown)} in a window with room for it");
            }
            Button create = empty.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == ActionTitles.CreateRepository.English);
            Visual? hit = window.InputHitTest(Placed(window, create).Center) as Visual;
            Assert.True(hit is not null && hit.GetSelfAndVisualAncestors().Contains(create),
                $"Create Git Repository at {Placed(window, create)} is covered by {hit?.GetType().Name ?? "nothing"}: a click on it misses");
            window.Close();

            window = Ui.OpenFolder(repository, width: MainWindow.SmallestWidth, height: MainWindow.SmallestHeight, languageServer: false, autosaves: false);
            commit = Shown(window);
            Assert.True(window.Vcs.Repository is not null && commit.Rows.Count == 0, $"A repository with nothing to commit lists {commit.Rows.Count} rows");
            ScrollViewer form = Form(commit);
            Assert.True(form.Extent.Height > form.Viewport.Height + 1,
                $"The form ({form.Extent.Height:0.#} tall) fits the {form.Viewport.Height:0.#} the Commit window leaves it: the test no longer reaches a short window");
            empty = commit.GetVisualDescendants().OfType<EmptyState>().Single();
            Assert.Equal("No changes", empty.Text);
            foreach (Control shown in empty.GetVisualChildren().OfType<Control>().Where(c => c.IsEffectivelyVisible))
            {
                Assert.False(Drawn(window, shown).Intersects(Drawn(window, form)),
                    $"The Commit window's '{Words(shown)}' draws at {Drawn(window, shown)}, over its form at {Drawn(window, form)}");
            }
            Button commitButton = form.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Commit");
            commitButton.BringIntoView();
            Ui.Settle();
            Assert.True(commitButton.Bounds.Height > 0 && Drawn(window, commitButton) == Placed(window, commitButton),
                $"The Commit button at {Placed(window, commitButton)}, scrolled to, is shown only as {Drawn(window, commitButton)}");
            window.Close();
        }
        finally
        {
            TestFolders.Delete(plain);
            TestFolders.Delete(repository);
        }

        static CommitView Shown(MainWindow window)
        {
            window.Perform(AppActions.ShowCommit);
            window.Perform(AppActions.ShowBookmarks);
            Ui.Settle();
            return window.CommitView;
        }

        static ScrollViewer Form(CommitView commit) =>
            commit.GetLogicalDescendants().OfType<CheckBox>().Single(c => c.Content as string == "Amend").FindLogicalAncestorOfType<ScrollViewer>()!;
    }

    private static Control Named(MainWindow window, string name) =>
        window.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c.Name == name) ?? throw new Xunit.Sdk.XunitException($"The window has no {name}");

    private static string Name(Control control) => control.Name ?? control.GetType().Name;

    private static string Words(Control control) => string.Join(" ", control.GetSelfAndVisualDescendants().OfType<TextBlock>().Select(t => t.Text).Take(1));

    private static Rect Placed(Visual window, Visual control) => new(control.TranslatePoint(default, window)!.Value, control.Bounds.Size);

    /// <summary>What of the control is drawn: its place cut by every visual above it that clips.</summary>
    private static Rect Drawn(Visual window, Visual control) =>
        control.GetSelfAndVisualAncestors().TakeWhile(v => v != window).Where(v => v.ClipToBounds)
            .Aggregate(Placed(window, control), (drawn, clip) => drawn.Intersect(Placed(window, clip)));
}
