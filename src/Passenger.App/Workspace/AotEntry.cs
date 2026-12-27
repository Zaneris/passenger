using Passenger.App.Packages;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Lsp;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App.Workspace;

/// <summary>What the native AOT compiler found, at a place of an open file: at a call, all it brings into the program from one
/// package (<paramref name="From"/>), or, of the person's own code, one finding (<paramref name="Code"/>).</summary>
/// <param name="Lines">The statement's lines, from the first to the last.</param>
/// <param name="Stale">Whether the statement was edited since the build it was found in.</param>
public sealed record AotEntry(LspRange At, (int First, int Last) Lines, string? From, string? Code, bool Stale, Words Said)
{
    /// <summary>The entries of a file, from the text built to the text now.</summary>
    public static IReadOnlyList<AotEntry> In(string path, IReadOnlyList<AotProgram> programs, TextSnapshot built, TextSnapshot now)
    {
        ServerLines then = ServerLines.Of(built), here = ServerLines.Of(now);
        IReadOnlyList<DiffHunk> hunks = ReferenceEquals(built, now) ? [] : LineDiff.Hunks(LineDiff.Lines(built.ToString()), LineDiff.Lines(now.ToString()));
        List<AotEntry> entries = [];
        foreach (AotProgram program in programs)
        {
            foreach (AotCall call in program.Calls.Where(c => PathNames.Same(c.Site.File, path)))
            {
                AotSite site = call.Site;
                Add(TextRange.FromBounds(then.OffsetOf(site.Line - 1, site.Column - 1), then.OffsetOf(site.EndLine - 1, site.EndColumn - 1)), site.Called, call.From, null, Brought(program, call));
            }
            foreach (AotFinding own in program.Findings.Where(f => f.File is { } file && PathNames.Same(file, path)))
            {
                LineSpan line = built.GetLine(Math.Clamp(built.GetPosition(then.OffsetOf(own.Line - 1, 0)).Line, 0, built.LineCount - 1));
                Add(new TextRange(line.Start, line.Length), string.Empty, null, own.Code, Words.Verbatim(own.Message));
            }
        }
        // A project of several programs, or one built for two of them, says each thing once.
        return [.. entries.DistinctBy(e => (e.At, e.From, e.Code, e.Said.English))];

        void Add(TextRange statement, string called, string? from, string? code, Words said)
        {
            int first = built.GetPosition(statement.Start).Line, last = Math.Max(first, built.GetPosition(statement.End).Line);
            if (LineDiff.Moved(hunks, first, last) is not { } at)
            {
                return;
            }
            bool stale = at.Changed;
            LineSpan start = now.GetLine(Math.Min(at.First, now.LineCount - 1)), end = now.GetLine(Math.Min(at.Last, now.LineCount - 1));
            TextRange mark = stale ? TextRange.Trimmed(now, new TextRange(start.Start, start.Length))
                : Named(now, TextRange.FromBounds(start.Start + (statement.Start - built.GetLine(first).Start), end.Start + (statement.End - built.GetLine(last).Start)), called);
            entries.Add(new AotEntry(new LspRange(here.PositionOf(mark.Start), here.PositionOf(mark.End)), (here.PositionOf(start.Start).Line, here.PositionOf(end.Start).Line), from, code, stale,
                stale ? PackagesWords.AotBeforeEdit(said) : said));
        }
    }

    /// <summary>The name of what a statement calls, where the statement writes it, first where it calls or makes it; else the
    /// statement's first line.</summary>
    private static TextRange Named(TextSnapshot text, TextRange statement, string called)
    {
        string written = text.GetText(statement), name = called.StartsWith("get_", StringComparison.Ordinal) || called.StartsWith("set_", StringComparison.Ordinal) ? called[4..] : called;
        int found = -1;
        for (int at = name.Length == 0 ? -1 : written.IndexOf(name, StringComparison.Ordinal); at >= 0; at = written.IndexOf(name, at + 1, StringComparison.Ordinal))
        {
            int end = at + name.Length;
            if ((at == 0 || !WordCharacters.IsWord(written[at - 1])) && (end == written.Length || !WordCharacters.IsWord(written[end])))
            {
                found = found < 0 ? at : found;
                if (written[end..].TrimStart() is ['(' or '<' or '{', ..])
                {
                    found = at;
                    break;
                }
            }
        }
        if (found >= 0)
        {
            return new TextRange(statement.Start + found, name.Length);
        }
        int line = written.IndexOfAny(['\r', '\n']);
        return TextRange.Trimmed(text, new TextRange(statement.Start, line < 0 ? statement.Length : line));
    }

    private static Words Brought(AotProgram program, AotCall call)
    {
        AotFinding first = program.Findings[call.Findings[0]];
        return PackagesWords.AotBrought(call: Words.Code(call.Site.Called), package: Words.Verbatim(call.From), count: call.Findings.Count,
            codes: Plural.Listed(Words.Names([.. call.Findings.Select(f => program.Findings[f].Code).Distinct().Order(StringComparer.Ordinal)])), member: Words.Code(first.Member ?? first.Code));
    }
}
