using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.App.AgentMode;

/// <summary>A file's change in one column, as the chat panel shows a change and Git's own diff does: each changed stretch
/// with three lines around it, a removed line on the theme's deleted ground marked −, an added one on its added ground
/// marked +, each with its old and new line numbers in the code font; a gap between stretches says how many lines it
/// passes over. Read top to bottom, no second pane to follow.</summary>
public static class UnifiedDiff
{
    /// <summary>The lines shown around each change.</summary>
    public const int Around = 3;

    /// <summary>The most lines drawn of one file, so a huge change stays a page.</summary>
    public const int MostLines = 3000;

    /// <summary>How wide each line number stands, in the code font's digits.</summary>
    private const double NumberWidth = 44;

    /// <summary>A file's change from <paramref name="before"/> to <paramref name="after"/>, scrolling both ways.</summary>
    public static Control Of(string before, string after)
    {
        string[] old = LineDiff.Lines(before);
        string[] now = LineDiff.Lines(after);
        IReadOnlyList<DiffHunk> hunks = LineDiff.Hunks(old, now);
        StackPanel rows = new() { Margin = new Thickness(0, Gaps.Normal) };
        int drawn = 0;
        int oldDone = 0;
        foreach (DiffHunk hunk in hunks)
        {
            int from = Math.Max(oldDone, hunk.OldStart - Around);
            if (from > oldDone)
            {
                rows.Children.Add(Gap(from - oldDone));
            }
            int shift = hunk.NewStart - hunk.OldStart;
            for (int i = from; i < hunk.OldStart && drawn < MostLines; i++, drawn++)
            {
                rows.Children.Add(Row(i + 1, i + 1 + shift, ' ', old[i], null));
            }
            for (int i = 0; i < hunk.OldCount && drawn < MostLines; i++, drawn++)
            {
                rows.Children.Add(Row(hunk.OldStart + i + 1, null, '−', old[hunk.OldStart + i], TokenKeys.Diff_Deleted));
            }
            for (int i = 0; i < hunk.NewCount && drawn < MostLines; i++, drawn++)
            {
                rows.Children.Add(Row(null, hunk.NewStart + i + 1, '+', now[hunk.NewStart + i], TokenKeys.Diff_Added));
            }
            int past = hunk.OldStart + hunk.OldCount;
            int to = Math.Min(old.Length, past + Around);
            int shiftAfter = hunk.NewStart + hunk.NewCount - past;
            for (int i = past; i < to && drawn < MostLines; i++, drawn++)
            {
                rows.Children.Add(Row(i + 1, i + 1 + shiftAfter, ' ', old[i], null));
            }
            oldDone = to;
        }
        if (hunks.Count == 0)
        {
            rows.Children.Add(MutedText.Caption("No line changed."));
        }
        else if (oldDone < old.Length)
        {
            rows.Children.Add(Gap(old.Length - oldDone));
        }
        if (drawn >= MostLines)
        {
            rows.Children.Add(MutedText.Caption($"Only the first {MostLines} lines of the change are shown."));
        }
        return new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = rows,
        };
    }

    /// <summary>The lines a gap between changes passes over, said once.</summary>
    private static Control Gap(int lines)
    {
        TextBlock words = new TextBlock { Classes = { StyleClasses.Code, StyleClasses.Muted }, Text = lines == 1 ? "⋯ 1 line" : $"⋯ {lines} lines" }.InCodeFont();
        words.Margin = new Thickness(Gaps.Normal, Gaps.Tight);
        return words;
    }

    private static Control Row(int? oldNumber, int? newNumber, char mark, string text, string? ground)
    {
        TextBlock left = Number(oldNumber);
        TextBlock right = Number(newNumber);
        TextBlock marked = new TextBlock { Classes = { StyleClasses.Code }, Text = mark.ToString(), Margin = new Thickness(Gaps.Small, 0) }.InCodeFont();
        TextBlock line = new TextBlock { Classes = { StyleClasses.Code }, Text = text.Length == 0 ? " " : text }.InCodeFont();
        StackPanel row = new() { Orientation = Orientation.Horizontal, Children = { left, right, marked, line } };
        Border band = new() { Child = row };
        if (ground is not null)
        {
            band.Bind(Border.BackgroundProperty, band.GetResourceObservable(ground));
        }
        return band;
    }

    private static TextBlock Number(int? number) => new TextBlock
    {
        Classes = { StyleClasses.Code, StyleClasses.Muted },
        Text = number?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "",
        Width = NumberWidth,
        TextAlignment = TextAlignment.Right,
        Margin = new Thickness(0, 0, Gaps.Tight, 0),
    }.InCodeFont();
}
