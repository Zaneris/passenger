using Passenger.App.Vcs;
using Passenger.Editor;
using Passenger.Text;
using Passenger.Vcs;

namespace Passenger.App.AgentMode;

/// <summary>Agent mode's diff of a file: one column, as a change reads in a task's steps and its review, coloured as every
/// diff of the window is (<see cref="DiffPanes"/>).</summary>
public static class ChangeDiff
{
    /// <summary>A change in one column: the new text with the lines it removed back in their places, in the file's colours,
    /// removed lines tinted and signed as deleted and added ones as added, each other line numbered as the file numbers it
    /// now (<see cref="ChangeNumbers"/>), read-only; at the change's first line.</summary>
    public static CodeEditor Of(string path, FileDiff diff, string after)
    {
        string[] old = LineDiff.Lines(diff.Head);
        string[] now = LineDiff.Lines(after);
        List<string> lines = [];
        List<int?> numbers = [];
        List<ChangeMark> marks = [];
        int at = 0;
        void Now(int from, int count)
        {
            for (int line = from; line < from + count && line < now.Length; line++)
            {
                lines.Add(now[line]);
                numbers.Add(line + 1);
            }
        }
        foreach (DiffHunk hunk in diff.Hunks)
        {
            Now(at, hunk.NewStart - at);
            if (hunk.OldCount > 0)
            {
                marks.Add(new ChangeMark(lines.Count, hunk.OldCount, ChangeMarkKind.Deleted));
                foreach (string removed in old.Skip(hunk.OldStart).Take(hunk.OldCount))
                {
                    lines.Add(removed);
                    numbers.Add(null);
                }
            }
            if (hunk.NewCount > 0)
            {
                marks.Add(new ChangeMark(lines.Count, hunk.NewCount, ChangeMarkKind.Added));
                Now(hunk.NewStart, hunk.NewCount);
            }
            at = hunk.NewStart + hunk.NewCount;
        }
        Now(at, now.Length - at);
        CodeEditor pane = new() { IsReadOnly = true, ChangeBackgrounds = true };
        pane.Show(new TextDocument(string.Join('\n', lines)), SelectionSet.Single(0), default);
        // The file's own numbers, then the signs: a removed line has no number, as the file no longer has it.
        pane.SetGutterColumns([], [new ChangeNumbers(numbers), new DiffSigns(pane)]);
        pane.SetChangeMarks(marks);
        DiffPanes.ColourAlone(pane, path);
        if (marks.Count > 0)
        {
            pane.GoTo(new TextPosition(marks[0].Line, 0));
        }
        return pane;
    }

}
