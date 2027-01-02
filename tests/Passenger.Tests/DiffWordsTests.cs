using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Passenger.App.Editors;
using Passenger.App;
using Passenger.App.Vcs;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;
using Passenger.Vcs;

namespace Passenger.Tests;

/// <summary>The words that changed inside changed lines, marked over a real working tree: in Show Diff's two sides (by
/// words at first, the diff's Settings choosing lines, characters or nothing, which the next diff keeps), in a change
/// bar's popup and the file beside it (Highlight Words turning them off), in the merge window's three panes, and in a
/// large file changed all over.</summary>
[AboutMacOS]
public sealed class DiffWordsTests : IDisposable
{
    private const string Original = "class Shop\n{\n    int count;\n\n    void Add() { count++; }\n}\n";

    private readonly string folder = TestFolders.Create("words-");

    public DiffWordsTests() => TestFolders.Prepare(() =>
    {
        File.WriteAllText(Path.Combine(folder, "Shop.cs"), Original);
        TestGit.Init(folder);
    }, folder);

    public void Dispose() => TestFolders.Delete(folder);

    /// <summary>Words marked in a diff as one flow, each step the check one test made in an instance of its own: one
    /// word changed marked alone on both sides and in the change popup, a word added and punctuation changed marked as
    /// themselves with the settings choosing lines, characters or nothing, the merge window marking each side's words
    /// in a conflict and in the base, and a 20,000-line file changed every twelfth line opening its diff with every
    /// word marked.</summary>
    [AvaloniaFact]
    public void A_diff_and_the_merge_window_mark_the_words_each_side_changed_as_the_settings_choose()
    {
        Flow.StepApart<DiffWordsTests>("a line with one word changed marks only that word on both sides of the diff and in the change popup", t => t.A_line_with_one_word_changed_marks_only_that_word_on_both_sides_of_the_diff_and_in_the_change_popup());
        Flow.StepApart<DiffWordsTests>("a word added and punctuation changed are marked as themselves and the diffs settings choose lines characters or nothing", t => t.A_word_added_and_punctuation_changed_are_marked_as_themselves_and_the_diffs_settings_choose_lines_characters_or_nothing());
        Flow.StepApart<DiffWordsTests>("the merge window marks the words each side changed in a conflict and in the base it shows as the result", t => t.The_merge_window_marks_the_words_each_side_changed_in_a_conflict_and_in_the_base_it_shows_as_the_result());
        Flow.StepApart<DiffWordsTests>("going to a difference brings its first differing words into view on both sides, however far along the line", t => t.Going_to_a_difference_brings_its_first_differing_words_into_view_on_both_sides());
        Flow.StepApart<DiffWordsTests>("the merge window opens with what a conflict is about in view in its three panes", t => t.The_merge_window_opens_with_what_a_conflict_is_about_in_view_in_its_three_panes());
        Flow.StepApart<DiffWordsTests>("a 20000 line file changed on every twelfth line opens its diff with every word marked", t => t.A_20000_line_file_changed_on_every_twelfth_line_opens_its_diff_with_every_word_marked());
    }

    private void A_line_with_one_word_changed_marks_only_that_word_on_both_sides_of_the_diff_and_in_the_change_popup()
    {
        MainWindow window = Open();
        CodeEditor editor = window.EditorArea.CodeEditor;
        Replace(editor, "int count", "int", "long");
        Ui.Landed(() => Marks(window).Count == 1, "a change bar on the changed line");
        string now = Text(window);

        Task<IDiffHost?> opening = window.ShowDiffAsync(window.EditorArea.Active!.Path);
        IDiffHost diff = Ui.Landed(opening, "the diff open")!;
        DiffView view = OpenDiffs.ViewOf(diff);
        Assert.Equal(DiffHighlighting.Words, view.Highlighting);
        Assert.Equal([new DiffHunk(2, 1, 2, 1)], view.Hunks);
        Assert.Equal(["int"], Marked(Original, view.Words.Left));
        Assert.Equal(["long"], Marked(now, view.Words.Right));
        Assert.All(view.Words.Left.Concat(view.Words.Right), w => Assert.Equal(ChangeMarkKind.Modified, w.Kind));
        diff.Close();

        ChangePopup popup = ClickBar(window, editor, 2);
        Assert.Equal("    int count;", popup.Before);
        Assert.Equal(["int"], Marked(popup.Before!, popup.WordsShown));
        Assert.Equal(["long"], Marked(now, editor.InlineChanges));

        popup.HighlightToggle.IsChecked = false;
        Ui.Settle();
        Assert.Empty(popup.WordsShown);
        Assert.Empty(editor.InlineChanges);
        Assert.False(window.Settings.ChangePopupWords);
        Ui.Press(window, "Escape");
        Assert.False(window.IsPopupOpen);
        ChangePopup again = ClickBar(window, editor, 2);
        Assert.False(again.HighlightToggle.IsChecked);
        Assert.Empty(again.WordsShown);
        Assert.Empty(editor.InlineChanges);

        again.HighlightToggle.IsChecked = true;
        Ui.Settle();
        Assert.Equal(["long"], Marked(now, editor.InlineChanges));
        Ui.Press(window, "Escape");
        Assert.Empty(editor.InlineChanges);
        window.Close();
    }

    private void A_word_added_and_punctuation_changed_are_marked_as_themselves_and_the_diffs_settings_choose_lines_characters_or_nothing()
    {
        MainWindow window = Open();
        CodeEditor editor = window.EditorArea.CodeEditor;
        Replace(editor, "void Add() { count++; }", "void Add() { count++; }", "public void Add() { count += 2; }");
        Ui.Landed(() => Marks(window).Count == 1, "a change bar on the changed line");
        string now = Text(window);

        Task<IDiffHost?> opening = window.ShowDiffAsync(window.EditorArea.Active!.Path);
        IDiffHost diff = Ui.Landed(opening, "the diff open")!;
        DiffView view = OpenDiffs.ViewOf(diff);
        // "public " is new (green, on the file's side alone); "++" became " += 2".
        Assert.Equal(["++"], Marked(Original, view.Words.Left));
        Assert.Equal(["public ", " += 2"], Marked(now, view.Words.Right));
        Assert.Equal([ChangeMarkKind.Added, ChangeMarkKind.Modified], view.Words.Right.Select(w => w.Kind));

        Ui.ChooseFromMenu(view.SettingsButton, "Lines");
        Assert.Equal(DiffHighlighting.Lines, view.Highlighting);
        Assert.Empty(view.Words.Left);
        Assert.Empty(view.Words.Right);
        Assert.Single(view.Right.ChangeMarks);

        Ui.ChooseFromMenu(view.SettingsButton, "Characters");
        Ui.Settle();
        Assert.Equal(["public ", " ", "= 2"], Marked(now, view.Words.Right));

        Ui.ChooseFromMenu(view.SettingsButton, "None");
        Assert.Empty(view.Right.ChangeMarks);
        Assert.Empty(view.Left.ChangeMarks);
        Assert.Empty(view.Words.Right);
        Assert.Equal(DiffHighlighting.None, window.Settings.DiffHighlighting);
        diff.Close();

        // The next diff opens as chosen last; Ctrl+Shift+D (Cmd+Shift+D), Rider's key, opens its settings.
        opening = window.ShowDiffAsync(window.EditorArea.Active!.Path);
        diff = Ui.Landed(opening, "the diff open again")!;
        view = OpenDiffs.ViewOf(diff);
        Assert.Equal(DiffHighlighting.None, view.Highlighting);
        view.Right.Focus();
        Ui.Press(OpenDiffs.KeysOf(diff), OperatingSystem.IsMacOS() ? "meta shift D" : "control shift D");
        Assert.True(view.SettingsButton.ContextMenu?.IsOpen, "Ctrl+Shift+D (Cmd+Shift+D) did not open the diff's settings");
        view.SettingsButton.ContextMenu!.Close();
        diff.Close();
        window.Close();
    }

    private void The_merge_window_marks_the_words_each_side_changed_in_a_conflict_and_in_the_base_it_shows_as_the_result()
    {
        Git("switch", "-q", "-c", "feature");
        File.WriteAllText(Path.Combine(folder, "Shop.cs"), Original.Replace("int count", "short count", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Short");
        Git("switch", "-q", "main");
        File.WriteAllText(Path.Combine(folder, "Shop.cs"), Original.Replace("int count", "long count", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Long");
        ChildResult merged = Ui.Await(Waiting.Apart(() => ChildProcesses.RunAsync(ChildProcesses.Command("git", ["merge", "feature"], folder), limit: TimeSpan.FromMinutes(1))),
            "git merge feature");
        Assert.False(merged.Succeeded, "The merge was to stop for its conflict");

        MainWindow window = Open();
        Task<bool> merging = window.MergeAsync(Path.Combine(window.Folder!, "Shop.cs"));
        Ui.Landed(() => window.Frontmost is MergeWindow, "the merge window");
        MergeView view = ((MergeWindow)window.Frontmost).View;
        Assert.Equal(["long"], Marked(view.Left.Document.Snapshot.ToString(), view.Left.InlineChanges));
        Assert.Equal(["short"], Marked(view.Right.Document.Snapshot.ToString(), view.Right.InlineChanges));
        Assert.Equal(["int"], Marked(view.Result.Document.Snapshot.ToString(), view.Result.InlineChanges));
        Assert.All(view.Left.InlineChanges.Concat(view.Right.InlineChanges).Concat(view.Result.InlineChanges), w => Assert.Equal(ChangeMarkKind.Conflict, w.Kind));

        view.Accept(0, MergeSide.Left);
        Ui.Settle();
        Assert.Empty(view.Left.InlineChanges);
        Assert.Empty(view.Result.InlineChanges);
        Assert.Equal(["short"], Marked(view.Right.Document.Snapshot.ToString(), view.Right.InlineChanges));
        window.Confirm = (_, _, _) => Task.FromResult(true);
        ((MergeWindow)window.Frontmost).Close();
        Ui.Landed(() => merging.IsCompleted, "the merge window closed");
        window.Close();
    }

    /// <summary>A line whose difference is far past a pane's right edge, as a price at the end of a long list.</summary>
    private static string Far(string price) => $"    Sell(\"{string.Concat(Enumerable.Repeat("apples and pears, ", 14))}\", {price});";

    private static string Prices(string first, string last) =>
        string.Join('\n', Enumerable.Range(0, 60).Select(i => i switch { 10 => Far(first), 30 => "    Close(false);", 50 => Far(last), _ => $"    Row({i});" })) + "\n";

    /// <summary>A change going to which leaves what differs out of sight reads as two lines alike (#3603): the diff opened, and
    /// Next Difference after it, bring the first differing words into view in both panes at once, whatever is highlighted; a
    /// difference at the line's start brings the panes back.</summary>
    private void Going_to_a_difference_brings_its_first_differing_words_into_view_on_both_sides()
    {
        string file = Path.Combine(folder, "Prices.txt");
        File.WriteAllText(file, Prices("0.75m", "1.20m"));
        Git("add", "-A");
        Git("commit", "-q", "-m", "Prices");
        File.WriteAllText(file, Prices("0.9m", "1.35m").Replace("Close(false)", "Close(true)", StringComparison.Ordinal));
        MainWindow window = Open();
        window.OpenFile(file);
        Ui.Landed(() => Marks(window).Count == 3, "a bar for each line changed");
        Task<IDiffHost?> opening = window.ShowDiffAsync(window.EditorArea.Active!.Path);
        IDiffHost shown = Ui.Landed(opening, "the diff open")!;
        DiffView view = OpenDiffs.ViewOf(shown);
        view.Right.GoTo(new TextPosition(0, 0));
        view.Right.Focus();
        Ui.Settle();

        Next("0.75m", "0.9m");
        Next("false", "true");
        Assert.True(view.Left.ScrollOffset.X == 0 && view.Right.ScrollOffset.X == 0, $"A difference that fits the panes left them scrolled {view.Left.ScrollOffset.X:0} and {view.Right.ScrollOffset.X:0} across");
        Ui.ChooseFromMenu(view.SettingsButton, "Lines");
        view.Right.Focus();
        Next("1.20m", "1.35m");
        shown.Close();
        window.Close();

        void Next(string was, string now)
        {
            Ui.Press(OpenDiffs.KeysOf(shown), "F7");
            InSight(view.Left, was);
            InSight(view.Right, now);
        }
    }

    /// <summary>The merge window opened on a conflict in one price at the end of a long line shows the three prices, one a pane.</summary>
    private void The_merge_window_opens_with_what_a_conflict_is_about_in_view_in_its_three_panes()
    {
        string file = Path.Combine(folder, "Prices.txt");
        File.WriteAllText(file, Prices("0.75m", "1.20m"));
        Git("add", "-A");
        Git("commit", "-q", "-m", "Prices");
        Git("switch", "-q", "-c", "cheaper");
        File.WriteAllText(file, Prices("0.60m", "1.20m"));
        Git("commit", "-q", "-am", "Cheaper");
        Git("switch", "-q", "main");
        File.WriteAllText(file, Prices("0.90m", "1.20m"));
        Git("commit", "-q", "-am", "Dearer");
        ChildResult merged = Ui.Await(Waiting.Apart(() => ChildProcesses.RunAsync(ChildProcesses.Command("git", ["merge", "cheaper"], folder), limit: TimeSpan.FromMinutes(1))),
            "git merge cheaper");
        Assert.False(merged.Succeeded, "The merge was to stop for its conflict");
        MainWindow window = Open();
        Task<bool> merging = window.MergeAsync(Path.Combine(window.Folder!, "Prices.txt"));
        Ui.Landed(() => window.Frontmost is MergeWindow, "the merge window");
        MergeWindow merge = (MergeWindow)window.Frontmost;
        Ui.Settle();
        InSight(merge.View.Left, "0.90m");
        InSight(merge.View.Result, "0.75m");
        InSight(merge.View.Right, "0.60m");
        window.Confirm = (_, _, _) => Task.FromResult(true);
        merge.Close();
        Ui.Landed(() => merging.IsCompleted, "the merge window closed");
        window.Close();
    }

    /// <summary>Holds that words of a pane's text stand whole between its gutter and its right edge, on a row it shows.</summary>
    private static void InSight(CodeEditor pane, string words)
    {
        int at = pane.Document.Snapshot.ToString().IndexOf(words, StringComparison.Ordinal);
        Point from = pane.PointOf(at);
        Point to = pane.PointOf(at + words.Length);
        Assert.True(from.X > pane.PointOf(0).X + pane.ScrollOffset.X - 1 && to.X <= pane.Bounds.Width && from.Y >= 0 && from.Y < pane.Bounds.Height,
            $"What differs, {words}, stands from {from.X:0} to {to.X:0} across and {from.Y:0} down in a pane {pane.Bounds.Width:0} by {pane.Bounds.Height:0}, so its line reads as the other pane's");
    }

    /// <summary>A 20,000-line file changed on every twelfth line opens its diff with every word changed marked; and a rewrite
    /// of every line opens with no words marked.</summary>
    private void A_20000_line_file_changed_on_every_twelfth_line_opens_its_diff_with_every_word_marked()
    {
        string generated = Path.Combine(folder, "Generated.txt");
        string[] lines = [.. Enumerable.Range(0, 20000).Select(i => $"    int value{i} = Compute({i}, \"label {i}\");")];
        File.WriteAllText(generated, string.Join("\n", lines) + "\n");
        Git("add", "-A");
        Git("commit", "-q", "-m", "Generated");
        File.WriteAllText(generated, string.Join("\n", lines.Select((l, i) => i % 12 == 5 ? l.Replace("Compute", "Measure", StringComparison.Ordinal) : l)) + "\n");
        MainWindow window = Open();
        window.OpenFile(generated);
        Ui.Landed(() => Marks(window).Count == 1667, "a bar for each line changed");

        // The comparison the bars came from is the diff's; its 1,667 changes' words are worked out off the window's thread.
        Task<IDiffHost?> opening = window.ShowDiffAsync(window.EditorArea.Active!.Path);
        IDiffHost shown = Ui.Landed(opening, "the diff open")!;
        DiffView view = OpenDiffs.ViewOf(shown);
        Ui.Settle();
        Assert.True(view.Words.Right.Count == 1667, $"Once its work had landed the diff marked {view.Words.Right.Count} words of the 1,667 changed");
        Assert.All(Marked(view.Right.Document.Snapshot.ToString(), view.Words.Right), w => Assert.Equal("Measure", w));

        shown.Close();
        window.Perform(AppActions.CloseTab);
        File.WriteAllText(generated, string.Join("\n", lines.Select(l => l.Replace("int", "long", StringComparison.Ordinal))) + "\n");
        window.OpenFile(generated);
        Ui.Landed(() => Marks(window).Count == 1, "one bar over the whole rewrite");
        opening = window.ShowDiffAsync(window.EditorArea.Active!.Path);
        shown = Ui.Landed(opening, "the rewrite's diff open")!;
        Assert.Empty(OpenDiffs.ViewOf(shown).Words.Right);
        shown.Close();
        window.Close();
    }

    private MainWindow Open()
    {
        MainWindow window = Ui.OpenFolder(folder);
        window.OpenFile(Path.Combine(folder, "Shop.cs"));
        Ui.Settle();
        return window;
    }

    /// <summary>Selects a word inside a stretch of the open file and types over it, as the person would.</summary>
    private static void Replace(CodeEditor editor, string within, string word, string with)
    {
        string text = editor.Document.Snapshot.ToString();
        int at = text.IndexOf(within, StringComparison.Ordinal) + within.IndexOf(word, StringComparison.Ordinal);
        editor.Select(new TextRange(at, word.Length));
        ((Window)TopLevel.GetTopLevel(editor)!).KeyTextInput(with);
        Ui.Settle();
    }

    /// <summary>Clicks a line's change bar and gives the popup it opens.</summary>
    private static ChangePopup ClickBar(MainWindow window, CodeEditor editor, int line)
    {
        Ui.Click(editor, editor.GutterColumnPoint(editor.Gutter!.Changes, line), settle: false);
        Ui.Landed(() => window.Popup is ChangePopup, "the change's popup");
        return (ChangePopup)window.Popup!;
    }

    /// <summary>The text each mark covers.</summary>
    private static string[] Marked(string text, IEnumerable<InlineChange> marks) => [.. marks.Select(m => text.Substring(m.Range.Start, m.Range.Length))];

    private static IReadOnlyList<ChangeMark> Marks(MainWindow window) => window.EditorArea.Active?.ChangeMarks ?? [];

    private static string Text(MainWindow window) => window.EditorArea.Active!.Text.Snapshot.ToString();

    private string Git(params string[] arguments) => TestGit.Run(folder, arguments);
}
