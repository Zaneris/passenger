using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input.Platform;
using Avalonia.VisualTree;
using Microsoft.Data.Sqlite;
using Passenger.App;
using Passenger.App.Database;
using Passenger.App.Docking;
using Passenger.App.Run;
using Passenger.App.ToolWindows;
using Passenger.App.Vcs;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Vcs;

namespace Passenger.Tests;

/// <summary>What a key, a menu's item or Find Action acts on is what has the keys (#3804): a row chosen in any tool window,
/// never the code behind it.</summary>
public sealed class RowKeysTests : IDisposable
{
    private const string Code = "one\ntwo\nthree\nfour\n";
    private const string Held = "held on the clipboard";

    private readonly string folder = TestFolders.Create("row-keys-");

    public void Dispose() => TestFolders.Delete(folder);

    [AvaloniaFact]
    public void What_is_asked_for_on_a_row_acts_on_the_row_and_never_on_the_code_behind_it()
    {
        Flow.StepApart<RowKeysTests>("nothing an editing action does in any tool window changes the open file", t => t.No_editing_action_in_any_tool_window_changes_the_open_file());
        Flow.StepApart<RowKeysTests>("Cut, Copy and Paste on a row of Problems, Commit and the log", t => t.Copy_takes_what_a_row_names_and_Cut_and_Paste_there_say_why_not());
        Flow.StepApart<RowKeysTests>("refactorings asked for on a row are refused there", t => t.A_refactoring_asked_for_on_a_row_never_takes_the_symbol_at_the_caret());
        Flow.StepApart<RowKeysTests>("a connection's own keys and Rename, in every keymap", t => t.A_connections_keys_and_Rename_are_its_own_in_every_keymap());
    }

    /// <summary>Every action of the editor's that changes text, asked of the menus with the keys in each tool window, on the
    /// first row of each list it shows and where it takes them with none: the open file stays as it was, its own Undo too.
    /// With the keys nowhere the same actions reach the code.</summary>
    private void No_editing_action_in_any_tool_window_changes_the_open_file()
    {
        MainWindow window = OpenWithChanges();
        try
        {
            Ui.ServeEveryWindow(window);
            // Delete on a changed file asks first, which is its list's test.
            window.Confirm = (_, _, _) => Task.FromResult(false);
            window.EditorArea.CodeEditor.Focus();
            window.KeyTextInput("typed ");
            string text = window.EditorArea.Active!.Text.Snapshot.ToString();
            Assert.Equal("typed " + Code, text);
            window.BottomPanel.Problems.Show([Broken]);
            List<string> changed = [];
            List<string> through = [];
            int lists = 0;
            int every = 0;
            // A terminal's keys are its shell's.
            foreach (ToolWindow tool in window.DockHost.Windows.Where(w => w.Action is not null && w.Id != ToolWindowIds.Terminal).ToList())
            {
                Assert.True(window.Perform(tool.Action!), $"{tool.Title}'s action did not run");
                Ui.Settle();
                AskAll(tool, "where it takes the keys");
                every += Refuses(tool);
                foreach (ListBox list in tool.Content.GetVisualDescendants().OfType<ListBox>().Where(l => l.IsEffectivelyVisible && l.ItemCount > 0).ToList())
                {
                    if (ListKeys.Hold(list, chooseFirst: true))
                    {
                        lists++;
                        AskAll(tool, $"on the first row of {list.Name ?? list.GetType().Name}");
                        Offers(tool, list);
                    }
                }
            }
            Assert.True(changed.Count == 0, $"With the keys in a tool window, these changed the file open in the editor: {string.Join("; ", changed)}");
            Assert.True(through.Count == 0, $"These lists let a change of the text through to the code behind them, or refuse it for another reason: {string.Join("; ", through)}");
            Assert.True(lists >= 4 && every >= 15, $"Only {lists} lists of {every} had a row to ask on");

            window.EditorArea.CodeEditor.Focus();
            window.FocusManager!.Focus(null);
            Assert.Null(window.FocusManager.GetFocusedElement());
            Assert.True(window.RunFromMenu(EditorActions.Duplicate), $"Duplicate with the keys nowhere was refused: {window.Status}");
            Assert.NotEqual(text, window.EditorArea.Active!.Text.Snapshot.ToString());

            // Copy ends each row's menu with its keys, whether its list's owner gave it a menu or not; the Explorer's copies files.
            void Offers(ToolWindow tool, ListBox list)
            {
                Keystroke copy = AppActions.Keymap().ShortcutsFor(EditorActions.Copy)[0].First;
                MenuItem[] menu = tool.Id == ToolWindowIds.Explorer ? [] : Ui.MenuOf(list);
                // A file's row has Copy Path among what can be done with the file, which copies what Copy would.
                bool offered = tool.Id == ToolWindowIds.Explorer || (menu.LastOrDefault() is { IsEnabled: true, InputGesture: { } keys } && new Keystroke(keys.Key, keys.KeyModifiers) == copy
                    || menu.Any(item => ListMenus.ActionOf(item) == AppActions.CopyPath && item.IsEnabled)) && !string.IsNullOrWhiteSpace(ListKeys.Copied(list));
                if (!offered)
                {
                    through.Add($"{list.Name ?? list.GetType().Name} in {tool.Title}, whose row's menu does not end in Copy or copies \"{ListKeys.Copied(list)}\"");
                }
            }

            // Every list and tree a window holds, with rows or none now: a change its rows don't take is refused naming the window.
            int Refuses(ToolWindow tool)
            {
                ListBox[] held = [.. tool.Content.GetVisualDescendants().OfType<ListBox>().Union(Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(tool.Content).OfType<ListBox>())];
                Words refused = Refusals.KeysInWindow(tool.Title);
                foreach (ListBox list in held)
                {
                    ActionContext on = new(window.EditorArea.Active, window.EditorArea.CodeEditor, list, tool, null);
                    string[] ids = [.. EditorActions.All.Select(a => a.Id).Where(id => EditorActions.IsChange(id) && id is not (EditorActions.Undo or EditorActions.Redo)
                        && ListKeys.Edits(list, id) is null && window.Actions.WhyNot(id, on) != refused && tool.Id != ToolWindowIds.Explorer)];
                    if (on.OnCode || ids.Length > 0)
                    {
                        through.Add($"{list.Name ?? list.GetType().Name} in {tool.Title} ({string.Join(", ", ids)})");
                    }
                }
                return held.Length;
            }

            void AskAll(ToolWindow tool, string where)
            {
                foreach ((string id, Words title) in EditorActions.All.Where(a => EditorActions.IsChange(a.Id)))
                {
                    // What a row takes of its own (a file cut in the Explorer, a bookmark deleted) is its list's test.
                    if (id is EditorActions.Delete or EditorActions.Backspace or EditorActions.Cut or EditorActions.Paste && window.Actions.WhyNot(id, window.Actions.Context()) is null
                        && window.Actions.Context().Focused is not CodeEditor && tool.Id is ToolWindowIds.Explorer or ToolWindowIds.Bookmarks)
                    {
                        continue;
                    }
                    window.RunFromMenu(id);
                    Ui.Settle();
                    if (window.EditorArea.Active?.Text.Snapshot.ToString() is var now && now != text)
                    {
                        changed.Add($"{title.English} in {tool.Title}, {where}");
                        window.EditorArea.Active!.Text.Edit([new Passenger.Text.TextEdit(0, now?.Length ?? 0, text)], window.EditorArea.Active.Selections, window.EditorArea.Active.Selections);
                    }
                }
            }
        }
        finally
        {
            Close(window);
        }
    }

    /// <summary>With a row of Problems, the Commit window and the Git log chosen, Copy by its key and from the menu takes what
    /// the row names (a problem's message, a file's path, a commit's hash), and Cut and Paste, by their keys and from the
    /// menu, change neither the file open in the editor nor the clipboard, saying where the keys are.</summary>
    private void Copy_takes_what_a_row_names_and_Cut_and_Paste_there_say_why_not()
    {
        MainWindow window = OpenWithChanges();
        try
        {
            window.BottomPanel.Problems.Show([Broken]);
            window.Perform(AppActions.ShowProblems);
            Ui.Settle();
            On(ToolWindowIds.Problems, r => r is ProblemRow { Problem: not null }, _ => Broken.Shown);
            window.Perform(AppActions.ShowCommit);
            Ui.Landed(() => window.CommitView.Rows.OfType<CommitRow>().Any(), "the changed files");
            On(ToolWindowIds.Commit, r => r is CommitRow, r => ((CommitRow)r).Change.Path);
            window.Perform(AppActions.ShowGit);
            Ui.Landed(() => window.GitLog.Rows.Count > 0, "the log");
            On(ToolWindowIds.Git, r => r is GraphRow, r => ((GraphRow)r).Commit.Hash);

            void On(string tool, Func<object, bool> which, Func<object, string> named)
            {
                ToolWindow shown = window.DockHost[tool];
                ListBox list = shown.Content.GetVisualDescendants().OfType<ListBox>().First(l => l.Items.Any(i => i is not null && which(i)));
                object row = list.Items.First(i => i is not null && which(i))!;
                foreach ((string how, Action<string> ask) in (ReadOnlySpan<(string, Action<string>)>)[("its keys", id => Ui.Press(window, Ui.Shortcut(id))), ("the Edit menu", id => window.RunFromMenu(id))])
                {
                    Ui.Click(Ui.Row(list, row));
                    Assert.True(shown.Content.IsKeyboardFocusWithin, $"A click on a row of {shown.Title} left the keys elsewhere");
                    Clip(window, Held);
                    foreach (string id in (string[])[EditorActions.Cut, EditorActions.Paste])
                    {
                        ask(id);
                        Ui.Settle();
                        Assert.True(window.EditorArea.Active!.Text.Snapshot.ToString() == Code, $"{id} by {how} on a row of {shown.Title} changed the file open in the editor");
                        Assert.True(Clipped(window) == Held, $"{id} by {how} on a row of {shown.Title} put \"{Clipped(window)}\" on the clipboard");
                        Assert.Equal(Refusals.KeysInWindow(shown.Title).Shown, window.Status);
                    }
                    ask(EditorActions.Copy);
                    Ui.Settle();
                    Assert.True(Clipped(window) == named(row), $"Copy by {how} on a row of {shown.Title} put \"{Clipped(window)}\" on the clipboard, not \"{named(row)}\"");
                }
            }
        }
        finally
        {
            Close(window);
        }
    }

    /// <summary>Each refactoring, Move Statement and their kin, which act at the caret, grey with the keys on a row of the
    /// Explorer, Problems or Bookmarks, naming the window with them, and are back once the code has the keys; Rename on a file
    /// renames the file.</summary>
    private void A_refactoring_asked_for_on_a_row_never_takes_the_symbol_at_the_caret()
    {
        TestFolders.Write(folder, "Program.cs", "int one = 1;\nSystem.Console.WriteLine(one);\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            window.OpenFile("Program.cs");
            Ui.Settle();
            window.EditorArea.CodeEditor.Focus();
            string[] atCaret =
            [
                .. window.Actions.All.Where(a => a.Menus.Any(m => m.Path == MainMenu.Refactor) && a.Id != AppActions.Rename).Select(a => a.Id),
                AppActions.Generate, AppActions.SurroundWith, AppActions.CompleteStatement, AppActions.MoveStatementUp, AppActions.MoveStatementDown,
                AppActions.MoveElementLeft, AppActions.MoveElementRight, AppActions.Unwrap, AppActions.AutoIndentLines, AppActions.FillArgumentsWithDoubles,
            ];
            Assert.Contains(AppActions.SafeDelete, atCaret);
            Assert.Contains(AppActions.Move, atCaret);
            Ui.Run(window, AppActions.ToggleBookmark);
            window.BottomPanel.Problems.Show([Broken]);
            foreach (string show in (string[])[AppActions.FocusExplorer, AppActions.ShowProblems, AppActions.ShowBookmarks])
            {
                window.EditorArea.CodeEditor.Focus();
                Assert.True(window.Perform(show));
                Ui.Settle();
                ActionContext on = window.Actions.Context();
                Words refused = Refusals.KeysInWindow(Assert.IsType<ToolWindow>(on.ToolWindow).Title);
                string[] offered = [.. atCaret.Where(id => window.Actions.WhyNot(id, on) != refused).Select(id => $"{id} ({window.Actions.WhyNot(id, on)?.English ?? "enabled"})")];
                Assert.True(offered.Length == 0, $"With the keys in {on.ToolWindow!.Title}, these would act on the code at the caret, or say another reason: {string.Join(", ", offered)}");
                Assert.True(show == AppActions.FocusExplorer || window.Actions.WhyNot(AppActions.Rename, on) == refused, $"Rename in {on.ToolWindow.Title} would act on the code at the caret");
            }
            window.EditorArea.CodeEditor.Focus();
            Assert.Null(window.Actions.WhyNot(AppActions.MoveStatementDown, window.Actions.Context())?.Shown);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>On a connection of DB Deck's in each keymap Passenger carries, F2 opens its settings, as its menu shows, and
    /// Rename the name of the connection, never a rename in the editor. One found in the folder's files takes the name given it as
    /// Passenger's own, kept as its other settings are: through a refresh and in a window opened anew, the file untouched, and
    /// it takes the file's own name again.</summary>
    private void A_connections_keys_and_Rename_are_its_own_in_every_keymap()
    {
        using (SqliteConnection made = new($"Data Source={Path.Combine(folder, "weather.db")};Pooling=False"))
        {
            made.Open();
            using SqliteCommand create = made.CreateCommand();
            create.CommandText = "CREATE TABLE forecast (day TEXT PRIMARY KEY)";
            create.ExecuteNonQuery();
        }
        TestFolders.Write(folder, "Notes.txt", Code);
        string settings = TestFolders.Create("row-keys-settings-");
        MainWindow window = Open(settings);
        try
        {
            foreach (KeymapPreset preset in Enum.GetValues<KeymapPreset>())
            {
                window.ApplySettings(window.Settings with { Keymap = preset });
                Ui.Settle();
                Choose("weather.db");
                Ui.Press(window, "F2");
                Ui.WaitFor(() => window.OwnedWindows.OfType<DatabaseConnectionDialog>().Any(), $"F2 in {preset}'s keymap to open the connection's settings, the popup shown being {window.Popup}");
                window.OwnedWindows.OfType<DatabaseConnectionDialog>().Single().Close();
                Ui.Settle();
                Choose("weather.db");
                // Where F2 is Rename's own key, a connection's Edit has it, as its menu shows.
                if (Ui.Shortcut(AppActions.Rename) == "F2")
                {
                    window.Perform(AppActions.Rename);
                    Ui.Settle();
                }
                else
                {
                    Ui.Run(window, AppActions.Rename);
                }
                Assert.True(window.Popup is NamePopup { Text: "weather.db" }, $"Rename in {preset}'s keymap on a connection opened {window.Popup?.ToString() ?? "nothing"}, saying {window.Status}");
                Ui.Press(window, "ESCAPE");
            }
            window.ApplySettings(window.Settings with { Keymap = KeymapPreset.VisualStudio });
            Ui.Settle();

            Choose("weather.db");
            Named("Rain");
            Ui.Await(window.Database.RefreshAsync(), "the folder's connections read again");
            Ui.Settle();
            Assert.Equal(["Rain"], window.Database.Sources.Select(s => s.Name));
            Close(window);
            window = Open(settings);
            Assert.True(window.Database.Sources.Select(s => s.Name).SequenceEqual(["Rain"]),
                $"A connection found in the folder's files and named Rain is {string.Join(", ", window.Database.Sources.Select(s => s.Name))} in a window opened anew");
            Assert.True(File.Exists(Path.Combine(folder, "weather.db")), "Renaming the connection to a database file renamed the file");
            Choose("Rain");
            Named("weather.db");
        }
        finally
        {
            window.ApplySettings(window.Settings with { Keymap = KeymapPreset.VisualStudio });
            Close(window);
        }

        void Choose(string name)
        {
            DatabaseNode row = window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == name);
            Ui.Click(Ui.Row(window.DatabaseExplorer.GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "DatabaseTree"), row));
        }

        void Named(string name)
        {
            Ui.Run(window, AppActions.Rename);
            Assert.IsType<NamePopup>(window.Popup).Text = string.Empty;
            window.KeyTextInput(name);
            Ui.Press(window, "ENTER");
            Assert.True(window.DatabaseExplorer.Rows.Any(r => r.Title == name), $"Renamed {name}, the connection reads {string.Join(", ", window.DatabaseExplorer.Rows.Select(r => r.Title))}");
        }
    }

    private static Problem Broken => new(ProblemSeverity.Error, "The name 'x' does not exist", null, null, default, "Hello");

    /// <summary>The folder in a window keeping its state in <paramref name="settings"/>, DB Deck shown with its connections found.</summary>
    private MainWindow Open(string settings)
    {
        MainWindow window = Ui.Keeping(folder, settings);
        window.OpenFile("Notes.txt");
        window.ShowToolWindow(ToolWindowIds.Database);
        Ui.WaitFor(() => window.Database.Discovered && !window.Database.Busy && window.Database.Sources.Count > 0, () => window.Database.Said.English);
        return window;
    }

    /// <summary>A repository with a commit, one file changed since and another open in the editor, the keys in it.</summary>
    private MainWindow OpenWithChanges()
    {
        TestFolders.Write(folder, "Notes.txt", Code);
        TestFolders.Write(folder, "Other.txt", "other\n");
        TestGit.Init(folder);
        TestFolders.Write(folder, "Other.txt", "other, edited\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false, autosaves: false);
        window.OpenFile("Notes.txt");
        Ui.Settle();
        window.EditorArea.CodeEditor.Focus();
        return window;
    }

    private static void Close(MainWindow window)
    {
        window.Confirm = (_, _, _) => Task.FromResult(true);
        window.Close();
        Ui.Settle();
    }

    private static void Clip(MainWindow window, string text) => Ui.Await(window.Clipboard!.SetTextAsync(text), "the text on the clipboard");

    private static string? Clipped(MainWindow window) => Ui.Await(window.Clipboard!.TryGetTextAsync(), "the clipboard's text");
}
