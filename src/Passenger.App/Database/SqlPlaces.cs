using System.Runtime.CompilerServices;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.App.Database;

/// <summary>Where a SQL file's statements start, kept as the file changes, so the statement around the caret is read from
/// the nearest start before what changed rather than from the file's start: a key in a long script costs its statement,
/// not the script. A start stands while nothing before it changes, since whether a place starts a statement depends on
/// the text before it alone. One for each file, made as it is first asked of (<see cref="Of"/>).</summary>
internal sealed class SqlPlaces
{
    private static readonly ConditionalWeakTable<TextDocument, SqlPlaces> Kept = [];

    /// <summary>How far past the caret a read first looks for the next statement's start.</summary>
    private const int FirstReach = 4096;

    private readonly TextDocument document;
    private readonly List<int> starts = [0];

    /// <summary>The database whose statements the starts are, which a SQL file's connection may change.</summary>
    private DatabaseKind kind = DatabaseKind.Sqlite;

    /// <summary>The starts before it stand as they were read.</summary>
    private int standing;

    private SqlPlaces(TextDocument document)
    {
        this.document = document;
        document.Changed += (_, e) => standing = Math.Min(standing, TextEdit.Reach(e.Edits).From);
    }

    public static SqlPlaces Of(TextDocument document) => Kept.GetValue(document, made => new SqlPlaces(made));

    /// <summary>The text from a statement's start standing at or before <paramref name="caret"/> through the end of the
    /// statement the caret stands in, and where in the file it begins: what the caret's statement, the literal it may stand
    /// in and the one before it on its line read alike there and in the whole file. Read as <paramref name="of"/>'s
    /// statements, else as the last read's.</summary>
    public (int From, string Text) Around(int caret, DatabaseKind? of = null)
    {
        if (of is { } given && given != kind)
        {
            kind = given;
            starts.RemoveRange(1, starts.Count - 1);
            standing = 0;
        }
        TextSnapshot text = document.Snapshot;
        caret = Math.Clamp(caret, 0, text.Length);
        // The start before the last standing at the caret, as the statement before the caret's may end on its line.
        int at = Sorted.FirstAfter(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(starts), Math.Min(caret, standing - 1)) - 2;
        int from = starts[Math.Max(0, at)];
        for (long reach = FirstReach; ; reach *= 2)
        {
            int end = (int)Math.Min(text.Length, caret + reach);
            string read = text.GetText(from, end - from);
            List<(int Start, int End)> found = SqlText.Statements(read, kind);
            // Two statements begun past the caret, so the first of them, which the caret may stand before, ends in what was read.
            if (end < text.Length && found.Count(s => from + s.Start > caret) < 2)
            {
                continue;
            }
            starts.RemoveRange(Math.Max(0, at) + 1, starts.Count - Math.Max(0, at) - 1);
            starts.AddRange(found.Select(s => from + s.Start).Where(s => s > from));
            standing = end;
            return (from, read);
        }
    }
}
