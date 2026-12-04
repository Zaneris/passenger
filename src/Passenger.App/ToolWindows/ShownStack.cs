using System.Buffers;
using System.Text;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.App.ToolWindows;

/// <summary>A .NET stack trace as the IDE shows it, one way wherever it shows one (an exception's card, a failed test's
/// details): each frame's file named from the open folder (<see cref="PathNames.Shown"/>), its place a link where the
/// console finds the file (<see cref="ConsoleLinks"/>), every line of the trace but a frame of the person's code dimmed,
/// a frame being theirs where it has a file of theirs to go to, as the debugger's Frames reads one
/// (<see cref="FrameRow.IsOwn"/>), and each run of others' frames folded into one, opening in place, as Frames folds one
/// (<see cref="Runs"/>).</summary>
public static class ShownStack
{
    /// <summary>A text with each frame's file named from the open folder ("at A.B() in src/A.cs:line 4"), every other line
    /// as written; the text itself where no frame's file is under the folder.</summary>
    public static string Named(string text, string? folder)
    {
        if (folder is null || !text.Contains(":line ", StringComparison.Ordinal))
        {
            return text;
        }
        StringBuilder? named = null;
        int done = 0;
        int found = text.IndexOf(":line ", StringComparison.Ordinal);
        while (found >= 0)
        {
            int start = TextNavigation.LineStart(text, found);
            int next = TextNavigation.NextLineStart(text, found);
            string line = text[start..TextNavigation.LineEnd(text, start)];
            if (ConsoleLinks.FramePath(line) is (int at, int length) && line.Substring(at, length) is { } path && PathNames.Shown(path, folder) is { } shown && shown != path)
            {
                (named ??= new()).Append(text, done, start + at - done).Append(shown);
                done = start + at + length;
            }
            found = next < text.Length ? text.IndexOf(":line ", next, StringComparison.Ordinal) : -1;
        }
        return named is null ? text : named.Append(text, done, text.Length - done).ToString();
    }

    /// <summary>Where a link the console found in a frame's line as written stands in the line as shown (<see cref="Named"/>):
    /// what ends after the frame's path moves by as much as naming the path from the folder changed it.</summary>
    public static FoundLink Moved(FoundLink link, string written, string shown)
    {
        if (shown.Length == written.Length || ConsoleLinks.FramePath(written) is not (int at, int length))
        {
            return link;
        }
        int moved = shown.Length - written.Length;
        int start = link.Start >= at + length ? link.Start + moved : link.Start;
        int end = link.Start + link.Length >= at + length ? link.Start + link.Length + moved : link.Start + link.Length;
        return link with { Start = start, Length = end - start };
    }

    /// <summary>Whether a line is one a stack trace is made of: a frame ("   at A.B()") or a line .NET writes between them
    /// ("--- End of stack trace from previous location ---").</summary>
    public static bool IsStackLine(ReadOnlySpan<char> line)
    {
        ReadOnlySpan<char> words = line.Trim();
        return words.StartsWith("at ", StringComparison.Ordinal) || (words.Length > 6 && words.StartsWith("---", StringComparison.Ordinal) && words.EndsWith("---", StringComparison.Ordinal));
    }

    /// <summary>Whether a line of a stack trace is dimmed: any but a frame whose place the console links to a file.</summary>
    public static bool IsDimmed(string line, ConsoleLinks links) =>
        IsStackLine(line) && !links.In(line).Any(link => link.Target is FileLink);

    /// <summary>Each run of a trace's lines holding two or more frames of no code of the person's (<see cref="IsDimmed"/>),
    /// the lines .NET writes between them in it, in order: its first line, how many lines, and what it says folded ("8 frames
    /// of .NET", <see cref="FrameRow.RunSaid"/>).</summary>
    public static IReadOnlyList<StackRun> Runs(IReadOnlyList<string> lines, Func<string, bool> dimmed)
    {
        List<StackRun> runs = [];
        int at = 0;
        while (at < lines.Count)
        {
            int end = at;
            while (end < lines.Count && dimmed(lines[end]))
            {
                end++;
            }
            string[] owners = [.. lines.Skip(at).Take(end - at).Select(MethodOf).OfType<string>().Select(FrameRow.OwnerOfType)];
            if (owners.Length >= 2)
            {
                runs.Add(new StackRun(at, end - at, FrameRow.RunSaid(owners.Length, [.. owners.Distinct()])));
            }
            at = Math.Max(end, at + 1);
        }
        return runs;
    }

    /// <summary>The runs of a text's lines dimmed (<see cref="Dimmed"/>, each a line's words) that fold
    /// (<see cref="Runs(IReadOnlyList{string}, Func{string, bool})"/>), by the text's lines.</summary>
    public static IReadOnlyList<StackRun> Runs(TextSnapshot text, IReadOnlyList<TextRange> dimmed)
    {
        List<StackRun> runs = [];
        int at = 0;
        while (at < dimmed.Count)
        {
            int first = text.GetLineFromOffset(dimmed[at].Start);
            int end = at + 1;
            while (end < dimmed.Count && text.GetLineFromOffset(dimmed[end].Start) == first + (end - at))
            {
                end++;
            }
            string[] lines = [.. dimmed.Skip(at).Take(end - at).Select(text.GetText)];
            runs.AddRange(Runs(lines, _ => true).Select(run => run with { First = first + run.First }));
            at = end;
        }
        return runs;
    }

    /// <summary>The method a frame's line names, qualified ("System.Linq.Enumerable.ToList"); null for another line.</summary>
    private static string? MethodOf(string line)
    {
        ReadOnlySpan<char> words = line.AsSpan().Trim();
        if (!words.StartsWith("at ", StringComparison.Ordinal))
        {
            return null;
        }
        words = words[3..];
        int open = words.IndexOf('(');
        return (open > 0 ? words[..open] : words).Trim().ToString();
    }

    /// <summary>The stretches of a text dimmed (<see cref="IsDimmed"/>), each a line's words, in order; a line is read into
    /// a pooled buffer, so one of no stack trace costs no string.</summary>
    public static IReadOnlyList<TextRange> Dimmed(TextSnapshot text, ConsoleLinks links)
    {
        List<TextRange>? dimmed = null;
        for (int line = 0; line < text.LineCount; line++)
        {
            LineSpan span = text.GetLine(line);
            char[] chars = ArrayPool<char>.Shared.Rent(Math.Max(1, span.Length));
            try
            {
                Span<char> words = chars.AsSpan(0, span.Length);
                text.CopyTo(span.Start, words);
                if (IsStackLine(words) && !links.In(words).Any(link => link.Target is FileLink))
                {
                    int indent = words.Length - words.TrimStart().Length;
                    (dimmed ??= []).Add(new TextRange(span.Start + indent, span.Length - indent));
                }
            }
            finally
            {
                ArrayPool<char>.Shared.Return(chars);
            }
        }
        return dimmed ?? (IReadOnlyList<TextRange>)[];
    }
}

/// <summary>A run of a stack trace's lines folded into one (<see cref="ShownStack.Runs"/>): its first line's place among
/// them, how many lines it holds, and what it says folded.</summary>
public readonly record struct StackRun(int First, int Count, Words Said);
