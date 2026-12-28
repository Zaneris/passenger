using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Docking;
using Passenger.App.Settings;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Vcs;

namespace Passenger.Tests;

/// <summary>Every list answers alike (#3812, #3813): what is done with several rows chosen, how its filter reads what is typed
/// and what Escape does there, its trees opened and closed whole, and its order.</summary>
public sealed class EveryListTests : IDisposable
{
    private readonly string folder = TestFolders.Create("every-list-");

    public void Dispose() => TestFolders.Delete(folder);

    [AvaloniaFact]
    public void Lists_take_every_row_chosen_and_trees_open_whole_and_Escape_empties_a_search_before_anything_else()
    {
        Flow.StepApart<EveryListTests>("the Commit window's files in the alphabet's order, several deleted, ignored and copied at once", t => t.What_several_files_chosen_in_the_Commit_window_are_asked_takes_them_all_or_says_why_not());
        Flow.StepApart<EveryListTests>("Expand All and Collapse All in the Commit window, Branches and Stashes", t => t.Expand_all_and_collapse_all_open_and_close_whole_trees());
        Flow.StepApart<EveryListTests>("Escape in Settings' search", t => t.Escape_empties_the_settings_search_and_then_closes_settings());
        Flow.StepApart<EveryListTests>("what the NuGet window keeps of a folder", t => t.The_NuGet_windows_order_and_filters_come_back_with_the_folder());
    }

    private void What_several_files_chosen_in_the_Commit_window_are_asked_takes_them_all_or_says_why_not()
    {
        TestFolders.Write(folder, "Kept.txt", "kept\n");
        TestGit.Init(folder);
        string trash = TestFolders.Create("every-list-trash-");
        foreach (string name in (string[])["Zed.txt", "app.txt", "Beta.txt"])
        {
            TestFolders.Write(folder, name, $"{name}\n");
        }
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        Trash.Folder = trash;
        try
        {
            window.Perform(AppActions.ShowCommit);
            Ui.Landed(() => Files().Length == 3, "the new files");
            Assert.Equal(["app.txt", "Beta.txt", "Zed.txt"], Files().Select(r => r.Change.Name));
            ListBox list = window.CommitView.GetVisualDescendants().OfType<ListBox>().First(l => l.Items.Contains(Files()[0]));
            Choose(list, "app.txt", "Beta.txt");
            Assert.Equal(string.Join(System.Environment.NewLine, Files().Take(2).Select(r => r.Change.Path)), ListKeys.Copied(list));
            foreach (string key in (string[])["ENTER", "F4"])
            {
                Ui.Press(window, key);
                Assert.True(window.Status == Refusals.OneRowAlone.Shown && window.EditorArea.Active is null, $"{key} on two files chosen opened {window.EditorArea.Active?.Title}, saying {window.Status}");
            }
            List<string> asked = [];
            window.Confirm = (_, text, _) =>
            {
                asked.Add(text);
                return Task.FromResult(true);
            };
            Ui.Press(window, "DELETE");
            Ui.Landed(() => Files().Length == 1, () => $"Delete to take both files chosen, asked {asked.Count} times");
            Assert.True(asked.Count == 1 && !File.Exists(Path.Combine(folder, "app.txt")) && !File.Exists(Path.Combine(folder, "Beta.txt")), $"Delete on two files asked {asked.Count} times");

            TestFolders.Write(folder, "one.log", "1\n");
            TestFolders.Write(folder, "two.log", "2\n");
            Ui.Await(window.Vcs.RefreshAsync(), "the logs read");
            Ui.WaitFor(() => Files().Length == 3, () => $"the logs beside what is left, where the window lists {string.Join(", ", Files().Select(r => r.Change.Name))}");
            Choose(list, "one.log", "two.log");
            Ui.ChooseFromMenu(list, ActionTitles.AddToGitIgnore.Shown);
            Ui.WaitFor(() => File.Exists(Path.Combine(folder, ".gitignore")), "the .gitignore");
            string ignored = File.ReadAllText(Path.Combine(folder, ".gitignore"));
            Assert.True(ignored.Contains("one.log", StringComparison.Ordinal) && ignored.Contains("two.log", StringComparison.Ordinal), $"Add to .gitignore on two files wrote {ignored}");
        }
        finally
        {
            Trash.Folder = null;
            window.Close();
            TestFolders.Delete(trash);
        }

        CommitRow[] Files() => [.. window.CommitView.Rows.OfType<CommitRow>()];

        void Choose(ListBox list, params string[] names)
        {
            Ui.Click(Ui.Row(list, Files().Single(r => r.Change.Name == names[0])));
            foreach (string name in names[1..])
            {
                list.SelectedItems!.Add(Files().Single(r => r.Change.Name == name));
            }
            Ui.Settle();
        }
    }

    private void Expand_all_and_collapse_all_open_and_close_whole_trees()
    {
        TestFolders.Write(folder, "src/one/One.txt", "one\n");
        TestFolders.Write(folder, "src/two/Two.txt", "two\n");
        TestGit.Init(folder);
        TestGit.Run(folder, "branch", "feature/a/login");
        TestGit.Run(folder, "branch", "feature/b/logout");
        TestGit.Run(folder, "tag", "v1");
        TestFolders.Write(folder, "src/one/One.txt", "one, stashed\n");
        TestGit.Run(folder, "stash");
        TestFolders.Write(folder, "src/one/One.txt", "one, edited\n");
        TestFolders.Write(folder, "src/two/Two.txt", "two, edited\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            window.Perform(AppActions.ShowCommit);
            Ui.Landed(() => window.CommitView.Rows.OfType<CommitRow>().Count() == 2, "the changed files");
            Whole(ToolWindowIds.Commit, window.CommitView.GetVisualDescendants().OfType<TreeList>().First(l => l.IsEffectivelyVisible && l.ItemCount > 0));
            window.Perform(AppActions.ShowGit);
            Ui.Landed(() => window.GitBranches.Select("v1"), "the branches");
            Whole(ToolWindowIds.Git, window.GitBranches.GetVisualDescendants().OfType<TreeList>().First());
            window.Perform(AppActions.ShowCommit);
            window.CommitView.ShowStashes(true);
            Ui.Landed(() => window.CommitView.Stashes.Rows.Count > 0, "the stash");
            Whole(ToolWindowIds.Commit, window.CommitView.Stashes.GetVisualDescendants().OfType<TreeList>().First());
        }
        finally
        {
            window.Close();
        }

        void Whole(string tool, TreeList tree)
        {
            Assert.True(ListKeys.Hold(tree, chooseFirst: true), $"{window.DockHost[tool].Title}'s tree has no row");
            Assert.True(window.Perform(AppActions.CollapseAll), $"Collapse All in {window.DockHost[tool].Title}: {window.Actions.WhyNot(AppActions.CollapseAll, window.Actions.Context())?.English}");
            Ui.Settle();
            Assert.True(Rows(tree).All(r => !r.IsExpanded), $"Collapse All left a row of {window.DockHost[tool].Title} open");
            Assert.True(tree.IsKeyboardFocusWithin && tree.SelectedItem is not null, $"Collapse All in {window.DockHost[tool].Title} left the keys on no row");
            Assert.True(window.Perform(AppActions.ExpandAll));
            Ui.WaitFor(() => Rows(tree).All(r => r.IsExpanded || !r.Expands), $"Expand All to open every row of {window.DockHost[tool].Title}");
            Assert.Contains(Rows(tree), r => r.Depth > 0);
        }

        static IEnumerable<ITreeRow> Rows(TreeList tree) => tree.Items.OfType<ITreeRow>();
    }

    private void Escape_empties_the_settings_search_and_then_closes_settings()
    {
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            SettingsDialog dialog = window.ShowSettings();
            Ui.Settle();
            dialog.KeyTextInput("font");
            Ui.Settle();
            Ui.Press(dialog, "ESCAPE");
            Assert.True(dialog.IsVisible && dialog.GetVisualDescendants().OfType<TextBox>().First(b => b.Classes.Contains(StyleClasses.Search)).Text is null or "",
                "Escape in the settings' search, with words in it, closed Settings or left the words");
            Ui.Press(dialog, "ESCAPE");
            Ui.WaitFor(() => !dialog.IsVisible, "a second Escape to close Settings");
        }
        finally
        {
            window.Close();
        }
    }

    private void The_NuGet_windows_order_and_filters_come_back_with_the_folder()
    {
        TestFolders.Write(folder, "Notes.txt", "notes\n");
        string settings = TestFolders.Create("every-list-settings-");
        MainWindow window = Ui.Keeping(folder, settings);
        window.NuGet.ProjectOrder = ProjectOrder.NewestVersionFirst;
        window.NuGet.ProjectsShown = ProjectsShown.Installed;
        window.Close();
        window = Ui.Keeping(folder, settings);
        try
        {
            Assert.Equal((ProjectOrder.NewestVersionFirst, ProjectsShown.Installed), (window.NuGet.ProjectOrder, window.NuGet.ProjectsShown));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A list whose menu takes a row out does it by Delete too (<see cref="ListActs.Remove"/>), or is named here with why not.</summary>
    [Fact]
    public void Delete_does_what_a_lists_Remove_does()
    {
        Dictionary<string, string> without = new(StringComparer.Ordinal)
        {
            ["ContainersView.cs"] = "Remove takes a running container at once until it asks (#3809)", ["RemotesDialog.cs"] = "a remote's is #3808's",
            ["MigrationsView.cs"] = "Remove Last Migration takes the last, whichever row is chosen", ["NuGetView.cs"] = "a package is removed from a project, on that project's line",
            ["SettingsDialog.Keymap.cs"] = "an action's shortcuts are removed one by one, from its menu", ["SettingsDialog.cs"] = "a page is not removed",
            ["FormProperties.cs"] = "a handler is removed from an event's own row, whose value Delete edits", ["UnstashPopup.cs"] = "its keys are its own, as a popup's",
            ["ConflictsDialog.cs"] = "names how a side changed a file, removing none",
        };
        Regex lists = new(@"ListMenus\.Attach\(|ListKeys\.Act\(|TreeKeys\.Attach|RunRows\.Toggles");
        Regex removes = new(@"(?:AppActions|Words|ActionTitles)\.\w*(?:Remove|Delete|Drop)\w*");
        List<string> found = [];
        int read = 0;
        foreach ((string relative, string path) in SourceFiles.CSharp())
        {
            string name = Path.GetFileName(path);
            if (relative.Contains("Passenger.App/", StringComparison.Ordinal) && File.ReadAllText(path) is var text && lists.IsMatch(text) && removes.IsMatch(text))
            {
                read++;
                if (!text.Contains("Remove = ", StringComparison.Ordinal) && !without.ContainsKey(name))
                {
                    found.Add(relative);
                }
            }
        }
        Assert.True(read > 12 && found.Count == 0, $"Of {read} lists whose menus take something out, Delete does nothing in {string.Join(", ", found)}: give each ListActs.Remove, or say here why not");
    }

    /// <summary>Each view with a search or a filter reads what is typed there as <see cref="TypedWords"/> does, each word on its
    /// own, or its reader does, named here with why it is another's.</summary>
    [Fact]
    public void Every_filter_takes_each_word_typed_on_its_own()
    {
        Dictionary<string, string> elsewhere = new(StringComparer.Ordinal)
        {
            ["ProblemsView.cs"] = "ProblemFilter reads it", ["TestsView.cs"] = "TestTree reads it", ["CoverageView.cs"] = "MeasuredTree reads it", ["CodeMetricsView.cs"] = "MeasuredTree reads it",
            ["ExplorerView.axaml.cs"] = "ExplorerFilter reads it", ["StepLibraryView.cs"] = "StepFilter reads tags and words", ["SettingsDialog.cs"] = "WordSearch passes over the little words",
            ["BreakpointViews.cs"] = "ExceptionTypes reads it", ["AttachToProcessDialog.cs"] = "DotnetProcess reads it",
            ["NewItemDialog.cs"] = "each word fits its own part of a template", ["NewProjectDialog.cs"] = "each word fits its own part of a template",
            ["UnityPackagesView.cs"] = "Unity's registries search", ["ThemeExplorer.cs"] = "Open VSX searches", ["DatabaseTableTab.cs"] = "a value of one column, compared as its operator says",
        };
        Regex made = new(@"\bSearchBox\.(?:Finding|Searching|Of)\(");
        List<string> found = [];
        int read = 0;
        foreach ((string relative, string path) in SourceFiles.CSharp())
        {
            string name = Path.GetFileName(path);
            if (!relative.Contains("Passenger.App/", StringComparison.Ordinal) || name == "SearchBox.cs" || File.ReadAllText(path) is var text && !made.IsMatch(text))
            {
                continue;
            }
            read++;
            // A view in several files reads its filter in any of them.
            string all = string.Concat(Directory.GetFiles(Path.GetDirectoryName(path)!, name.Split('.')[0] + "*.cs").Select(File.ReadAllText));
            if (!elsewhere.ContainsKey(name) && !all.Contains("TypedWords", StringComparison.Ordinal))
            {
                found.Add(relative);
            }
        }
        Assert.True(read > 15 && found.Count == 0, $"Of {read} views with a search, these read what is typed there their own way, where every filter takes each word by TypedWords: {string.Join(", ", found)}");
    }
}
