using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input.Platform;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Docking;
using Passenger.App.Run;
using Passenger.App.ToolWindows;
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

    private static Problem Broken => new(ProblemSeverity.Error, "The name 'x' does not exist", null, null, default, "Hello");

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
