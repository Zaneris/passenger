using System.Buffers;
using System.Text;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.App.ToolWindows;

/// <summary>A .NET stack trace as the IDE shows it, one way wherever it shows one (an exception's card, a failed test's
/// details): each frame's file named from the open folder (<see cref="PathNames.Shown"/>), its place a link where the
/// console finds the file (<see cref="ConsoleLinks"/>), and every line of the trace but a frame of the person's code dimmed,
/// a frame being theirs where it has a file of theirs to go to, as the debugger's Frames reads one
/// (<see cref="FrameRow.IsOwn"/>).</summary>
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
