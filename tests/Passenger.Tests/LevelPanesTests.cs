using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Passenger.App.Vcs;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;
using Passenger.Vcs;

namespace Passenger.Tests;

/// <summary>A diff's two panes and a merge's three as the wheel turns over any of them (#3853): turned to the end, the
/// longest stands with its last line at its foot and none is past the end of what it has to show the others by; turned
/// back, every one is at its top, wherever the added lines are.</summary>
public sealed class LevelPanesTests
{
    private static string Lines(string name, int count) => string.Concat(Enumerable.Range(1, count).Select(i => $"{name} {i}\n"));

    [AvaloniaFact]
    public void The_wheel_over_any_pane_takes_every_pane_to_its_end_and_back_to_its_top()
    {
        Cases.Each(new (string Name, string Old, string New)[]
        {
            ("200 lines come in near the end of 10", Lines("line", 10), Lines("line", 8) + Lines("new", 200) + "line 9\nline 10\n"),
            ("200 lines come in above the first of 10", Lines("line", 10), Lines("new", 200) + Lines("line", 10)),
            ("200 lines come in after the last of 10", Lines("line", 10), Lines("line", 10) + Lines("new", 200)),
            ("200 lines in a file that was empty", "", Lines("new", 200)),
            ("the last of 8 lines, with no line break after it, replaced by 200", Lines("line", 7) + "line 8", Lines("line", 7) + Lines("new", 200).TrimEnd('\n')),
            ("the last of 60 lines, with no line break after it, replaced by 200", Lines("line", 59) + "line 60", Lines("line", 59) + Lines("new", 200).TrimEnd('\n')),
            ("one line, with no line break after it, replaced by 200", "line 1", Lines("new", 200).TrimEnd('\n')),
            ("200 lines gone from the middle of 300", Lines("line", 50) + Lines("old", 200) + Lines("end", 50), Lines("line", 50) + Lines("end", 50)),
            ("one line changed of 100", Lines("line", 100), Lines("line", 49) + "changed\n" + Lines("line", 100)[Lines("line", 50).Length..]),
        }, row =>
        {
            TextDocument mine = new(row.New);
            DiffView view = new(Words.Verbatim("Notes.txt"), FileDiff.Compare(row.Old, mine.Snapshot), mine, editable: false);
            Turned(view, [("left", view.Left), ("right", view.Right)]);
        }, row => row.Name);

        Cases.Each(new (string Name, string Left, string Right)[]
        {
            ("200 lines come in on the left near the end of 10, and the right changes a line", Lines("line", 8) + Lines("new", 200) + "line 9\nline 10\n", "line 1\nchanged\n" + Lines("line", 10)["line 1\nline 2\n".Length..]),
            ("200 lines come in on the right above the first of 10", Lines("line", 10), Lines("new", 200) + Lines("line", 10)),
        }, row =>
        {
            ConflictSides sides = new(Words.Verbatim("Merging"), "main", "other", Words.Verbatim("Yours"), Words.Verbatim("Theirs"), Swapped: false);
            MergeView view = new(new MergeTexts("Notes.txt", Lines("line", 10), row.Left, row.Right, sides), "Notes.txt");
            Turned(view, [("left", view.Left), ("result", view.Result), ("right", view.Right)]);
        }, row => row.Name);
    }

    /// <summary>The wheel turned over each pane to the end and back.</summary>
    private static void Turned(Control view, (string Name, CodeEditor Pane)[] panes)
    {
        Window window = new() { Width = 1200, Height = 640, Content = view };
        window.Show();
        Ui.Settle();
        try
        {
            foreach ((string over, CodeEditor pane) in panes)
            {
                Turn(pane, -1);
                foreach ((string name, CodeEditor each) in panes)
                {
                    Assert.True(each.LastAtFoot <= 0 || each.ScrollOffset.Y >= each.LastAtFoot - 1,
                        $"The wheel turned to the end over the {over} leaves the {name} pane at {each.ScrollOffset.Y:0}, where its last line stands at its foot at {each.LastAtFoot:0}: the rest can't be reached from there");
                }
                (string longest, CodeEditor most) = panes.MaxBy(p => p.Pane.LastAtFoot);
                Assert.True(Math.Abs(most.ScrollOffset.Y - most.LastAtFoot) <= 1,
                    $"The wheel turned to the end over the {over} scrolls the {longest} pane to {most.ScrollOffset.Y:0}, past {most.LastAtFoot:0} where its last line stands at its foot: what shows below is empty");
                Turn(pane, 1);
                Assert.True(panes.All(p => p.Pane.ScrollOffset.Y == 0),
                    $"The wheel turned back over the {over} leaves the panes at {string.Join(", ", panes.Select(p => $"{p.Name} {p.Pane.ScrollOffset.Y:0}"))}: what stands above can't be reached from there");
            }
        }
        finally
        {
            window.Close();
        }

        void Turn(CodeEditor pane, int way)
        {
            Point at = pane.TranslatePoint(new Point(pane.Bounds.Width / 2, pane.Bounds.Height / 2), window)!.Value;
            for (int i = 0; i < 150; i++)
            {
                window.MouseWheel(at, new Vector(0, way));
            }
            Ui.Settle();
        }
    }
}
