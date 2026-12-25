using System.Globalization;
using System.Text.Json;
using Avalonia.Headless.XUnit;
using Passenger.Core;
using Passenger.Editor;
using Passenger.TestTables;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>How Vim mode moves the view round the cursor, against the Vim tools/vim.sh builds in a window of as many rows and
/// columns as the editor shows whole: zt, zz, zb and their kin, the view moved sideways, and 'scrolloff' and
/// 'sidescrolloff' round every way the cursor or the view moves. Where that Vim is missing, it skips saying how to build
/// it.</summary>
public sealed class VimViewTests
{
    private const int Lines = 200;

    /// <summary>Keys that end with the view and the cursor's line settled: a jump far off, which Vim centres and the editor
    /// scrolls to, is always followed by a z command.</summary>
    private static readonly string[] UpAndDown =
    [
        "100Gzt", "100Gzz", "100Gzb", "100Gz<CR>", "100Gz.", "100Gz-", "100Gwzt", "150zt", "150zz", "150zb", "150z<CR>", "2zt", "3zz", "5zb", "200zt", "999zt", "200zb", "198zz",
        "100ztH", "100ztM", "100ztL", "100zt2H", "100zt5H", "100zt5L", "ggH", "gg2H", "200zbL",
        "100ztj", "100zt3k", "100zb3j", "100zbk", "100zzj", "100zt<C-e>", "100zt5<C-e>", "100zz<C-e>", "100zb<C-y>", "100zb5<C-y>", "100zz<C-y>",
        "100zz<C-d>", "100zz<C-u>", "100zt<C-f>", "100zb<C-b>", "100ztvzz", "100ztV110zz", "100zzvz<CR>", "100zz120zt''zt",
    ];

    [AvaloniaFact]
    public void Vim_mode_moves_the_view_round_the_cursor_as_vim_does()
    {
        string vim = Ui.Await(VimTests.PinnedVimAsync(), "the pinned Vim found");
        EditorRig rig = new(string.Concat(Enumerable.Range(1, Lines).Select(i => $"    line {i} abc\n")));
        rig.Editor.UsesVim = true;
        Compare(rig, vim, [.. new[] { 0, 3, 999 }.SelectMany(kept => UpAndDown.Select(keys => ($"scrolloff={kept}", keys)))], (top, _, line, column) => $"line {top} at the top, the cursor at {line}:{column}");
        rig.Window.Close();
    }

    [AvaloniaFact]
    public void Vim_mode_moves_the_view_sideways_as_vim_does()
    {
        string vim = Ui.Await(VimTests.PinnedVimAsync(), "the pinned Vim found");
        EditorRig rig = new(string.Concat(Enumerable.Range(1, 9).Select(i => i == 5 ? string.Concat(Enumerable.Repeat("abcdefghi ", 60)) + "\n" : $"    line {i} abc\n")));
        rig.Editor.UsesVim = true;
        int shown = rig.Editor.ColumnsInSight;
        string far = (2 * shown).ToString(CultureInfo.InvariantCulture);
        string[] keys =
        [
            "5G7|zl", "5G7|5zl", "5G7|30zl", "5G7|zh", "5G7|zL", "5G7|2zL", "5G7|zH", "5G7|zs", "5G7|ze", "5G7|30zlzh", "5G7|30zl10zh", "3G7|30zl", "3G7|zs", "5G0zs",
            $"5G{far}|zs", $"5G{far}|ze", $"5G{far}|zszH", $"5G{far}|zszh", $"5G{far}|zszl", $"5G{far}|zezl", $"5G{far}|zezh", $"5G{far}|ze5h", $"5G{far}|zs5l", $"5G{far}|zs5h", $"5G{far}|ze5l",
            $"5G{far}|zsv20zl", "5G$zs", "5G$ze", "5G$zs0",
        ];
        Compare(rig, vim, [.. new[] { 0, 5 }.SelectMany(kept => keys.Select(k => ($"sidescrolloff={kept}", k)))], (_, left, line, column) => $"column {left} at the left, the cursor at {line}:{column}");
        rig.Window.Close();
    }

    /// <summary>The sticky lines stand over the view's top: zt puts the line right under them, zz in the middle of what they
    /// leave and scrolloff's rows count from there, wherever in nested code.</summary>
    [AvaloniaFact]
    public void Vim_mode_counts_the_view_from_below_the_sticky_lines()
    {
        EditorRig rig = StickyLinesTests.Pinning(StickyLinesTests.Nested(20), height: 420);
        CodeEditor editor = rig.Editor;
        editor.UsesVim = true;
        foreach (int kept in new[] { 0, 2 })
        {
            editor.RunVimCommand($"set scrolloff={kept}");
            for (int line = 60; line < 98; line++)
            {
                Run(editor, $"{line}zt");
                Assert.True(Line(editor) == line, $"{line}zt left the cursor on line {Line(editor)}");
                FirstBelowPinned(editor, line - kept, $"With scrolloff={kept}, {line}zt");
                Run(editor, "zz");
                InTheMiddle(editor, line, $"With scrolloff={kept}, {line}zz");
                Run(editor, $"{line}ztk");
                FirstBelowPinned(editor, line - 1 - kept, $"With scrolloff={kept}, k from line {line} at the top");
            }
        }
        rig.Window.Close();
    }

    /// <summary>Whatever moves the cursor or the view in Vim mode, the cursor's line is whole in sight after it, never under the
    /// sticky lines: keys of every kind in turn at random, in nested code, with the fewest and the most lines pinned.</summary>
    [AvaloniaFact]
    public void Vim_mode_never_leaves_the_cursor_under_the_sticky_lines()
    {
        string[] moves =
        [
            "gg", "G", "j", "k", "7j", "9k", "25j", "31k", "{", "}", "3{", "2}", "%", "[{", "]}", "w", "b", "20b", "30w", "$", "0", "''", VimKeys.CtrlO, VimKeys.CtrlI, "n", "N", "*", "#", "gj", "5gk",
            "H", "M", "L", "3H", "4L", "zt", "zz", "zb", "z<CR>", "z.", "z-", VimKeys.CtrlE, VimKeys.CtrlY, "6<C-e>", "6<C-y>", VimKeys.CtrlD, VimKeys.CtrlU, VimKeys.CtrlF, VimKeys.CtrlB, "ma", "'a", "`a", "zl", "zh",
            "dd", "3dd", "p", "P", "5>>", "yyp", "J", "u", VimKeys.CtrlR, "oif (a)<CR>{<Esc>", "Ob();<Esc>", "ix<BS><Esc>", "V8jzt<Esc>", "v12kzb<Esc>", "V20j<Esc>", "zc", "zo", "zM", "zR",
        ];
        Random random = new(3714);
        foreach (int most in new[] { 1, 3, CodeEditor.MostStickyLines })
        {
            foreach (int kept in new[] { 0, 2, 999 })
            {
                EditorRig rig = StickyLinesTests.Pinning(StickyLinesTests.Nested(20), height: 420);
                CodeEditor editor = rig.Editor;
                editor.StickyLineLimit = most;
                editor.UsesVim = true;
                editor.RunVimCommand($"set scrolloff={kept}");
                string before = "the text's start";
                for (int step = 0; step < 250; step++)
                {
                    string keys = random.Next(4) == 0 ? $"{random.Next(1, 380)}G" : moves[random.Next(moves.Length)];
                    Run(editor, keys);
                    StickyLinesTests.InSight(rig, $"With at most {most} pinned and scrolloff={kept}, step {step}, {keys} after {before},");
                    before = keys;
                }
                rig.Window.Close();
            }
        }
    }

    /// <summary>Holds that a line (from 1) is the first below the pinned lines, or the second where no scroll makes it the first,
    /// the headings pinned over it being more than those over the line before it.</summary>
    private static void FirstBelowPinned(CodeEditor editor, int line, string how)
    {
        int first = StickyLinesTests.FirstInSight(editor) + 1;
        if (first == line)
        {
            return;
        }
        int pinned = editor.StickyLines.Count;
        bool possible = false;
        for (int top = Math.Max(0, line - 1 - CodeEditor.MostStickyLines); top < line && !possible; top++)
        {
            editor.ScrollTo(new Avalonia.Vector(0, top * editor.LineHeight));
            Ui.Settle();
            possible = StickyLinesTests.FirstInSight(editor) + 1 == line;
        }
        Assert.True(first == line - 1 && !possible, $"{how} left line {first} the first below the {pinned} pinned, not {line}{(possible ? ", which a scroll shows there" : string.Empty)}");
    }

    /// <summary>Holds that the cursor's line (from 1) stands where M finds the middle, or a row off where no scroll has it
    /// there, the lines pinned changing with each that would.</summary>
    private static void InTheMiddle(CodeEditor editor, int line, string how)
    {
        int row = Row(editor);
        int top = (int)Math.Round(editor.ScrollOffset.Y / editor.LineHeight);
        Run(editor, "M");
        if (Line(editor) == line)
        {
            return;
        }
        int middle = Row(editor);
        bool possible = false;
        for (int at = Math.Max(0, top - 3); at <= top + 3 && !possible; at++)
        {
            Run(editor, $"{line}G");
            editor.ScrollTo(new Avalonia.Vector(0, at * editor.LineHeight));
            Run(editor, "M");
            possible = Line(editor) == line;
        }
        Assert.True(Math.Abs(row - middle) == 1 && !possible, $"{how} put the line on row {row} of the view, where M finds the middle on row {middle}{(possible ? ", which another scroll makes the line's" : string.Empty)}");
    }

    private static int Line(CodeEditor editor) => editor.CaretPosition.Line + 1;

    private static int Row(CodeEditor editor) => (int)Math.Round(editor.PointOf(editor.Selections.Primary.Caret).Y / editor.LineHeight);

    /// <summary>Keys in Vim's notation, pressed by :normal, and the frame after them drawn.</summary>
    private static void Run(CodeEditor editor, string keys)
    {
        editor.RunVimCommand("normal " + VimKeys.Recorded(VimKeys.Written(keys, "\\")));
        Ui.Settle();
    }

    /// <summary>Each case's option set and keys pressed from the text's start in the editor and in Vim, what each then shows
    /// put in words by <paramref name="said"/>: the first line and column shown whole, and the cursor's line and column.</summary>
    private static void Compare(EditorRig rig, string vim, IReadOnlyList<(string Option, string Keys)> cases, Func<int, int, int, int, string> said)
    {
        CodeEditor editor = rig.Editor;
        List<string> mine = [];
        foreach ((string option, string keys) in cases)
        {
            editor.RunVimCommand("set scrolloff=0 sidescrolloff=0");
            Run(editor, "gg0");
            editor.RunVimCommand("set " + option);
            Run(editor, keys);
            TextPosition caret = editor.CaretPosition;
            mine.Add(said((int)Math.Ceiling((editor.ScrollOffset.Y / editor.LineHeight) - 0.05) + 1, (int)Math.Ceiling((editor.ScrollOffset.X / Advance(editor)) - 0.05), caret.Line + 1, caret.Column + 1));
        }
        IReadOnlyList<string> vims = Ui.Await(ViewsAsync(vim, rig.Text, editor.WholeRows, editor.ColumnsInSight, cases, said), "Vim to press the same keys");
        string[] differing = [.. cases.Zip(mine, vims).Where(c => c.Second != c.Third).Select(c => $"{c.First.Option}, {c.First.Keys}: {c.Second}, where Vim has {c.Third}")];
        Assert.True(differing.Length == 0, $"In a view of {editor.WholeRows} rows and {editor.ColumnsInSight} columns Vim mode moved it otherwise than Vim in {differing.Length} of {cases.Count} cases:\n{string.Join("\n", differing)}");
    }

    /// <summary>A column's width, by where the text's second column stands from its first.</summary>
    private static double Advance(CodeEditor editor) => editor.PointOf(1).X - editor.PointOf(0).X;

    private static async Task<IReadOnlyList<string>> ViewsAsync(string vim, string text, int rows, int columns, IReadOnlyList<(string Option, string Keys)> cases, Func<int, int, int, int, string> said)
    {
        string folder = TestFolders.Create("vim-view");
        string given = Path.Combine(folder, "cases.json");
        string results = Path.Combine(folder, "results.json");
        string script = Path.Combine(folder, "view.vim");
        await File.WriteAllTextAsync(given, JsonSerializer.Serialize(new { text = text.TrimEnd('\n').Split('\n'), cases = cases.Select(c => new[] { c.Option, VimKeys.Recorded(VimKeys.Written(c.Keys, "\\")) }) }));
        await File.WriteAllTextAsync(script, $$"""
            set nocp noswapfile nosol nowrap laststatus=0 cmdheight=1 sidescroll=1 sw=4 ts=4 et nomore shortmess=aoOstTWAIcCqFS
            set columns={{columns.ToString(CultureInfo.InvariantCulture)}} lines={{(rows + 1).ToString(CultureInfo.InvariantCulture)}}
            let s:given = json_decode(join(readfile('{{given}}'), "\n"))
            let s:results = []
            call setline(1, s:given.text)
            for s:case in s:given.cases
              set scrolloff=0 sidescrolloff=0
              execute "normal! \<Esc>gg0"
              redraw
              execute 'set ' . s:case[0]
              execute 'normal! ' . s:case[1]
              redraw
              let s:view = winsaveview()
              call add(s:results, [s:view.topline, s:view.leftcol, s:view.lnum, s:view.col + 1, winheight(0), winwidth(0)])
            endfor
            call writefile([json_encode(s:results)], '{{results}}')
            qa!
            """);
        ChildResult ran = await ChildProcesses.RunAsync(ChildProcesses.Command(vim, ["-u", "NONE", "-N", "-i", "NONE", "-n", "-X", "--not-a-term", "-S", script], folder), limit: VimTests.VimLimit.Scaled());
        Assert.True(File.Exists(results), $"Vim wrote no results, so nothing could be compared (it exited with {ran.ExitCode}): {ran.Error}");
        int[][] views = JsonSerializer.Deserialize<int[][]>(await File.ReadAllTextAsync(results))!;
        Assert.True(views.Length == cases.Count && views.All(v => v[4] == rows && v[5] == columns), $"Vim's window did not take the editor's {rows} rows and {columns} columns, or it answered {views.Length} of {cases.Count} cases");
        return [.. views.Select(v => said(v[0], v[1], v[2], v[3]))];
    }
}
