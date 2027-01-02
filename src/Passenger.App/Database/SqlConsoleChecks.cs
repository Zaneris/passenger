using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.App.Database;

/// <summary>Each open SQL file a console of a connection, marked quietly where an UPDATE or DELETE reaches every row of its
/// table (<see cref="SqlWholeTables"/>), and once the connection was opened this session where it names a table, view or
/// column its schema does not hold (<see cref="SqlChecks"/>), as it opens, as its typing pauses and as the schema is read
/// again; off the window's thread, and never opening a connection. A UI-thread object.</summary>
internal sealed class SqlConsoleChecks(Func<OpenDocument, (DatabaseKind Kind, Task<SqlCatalog?> Catalog)?> live)
    : OpenFileChecks<object>(Editors.TypingPauses.SqlChecks)
{
    /// <summary>Who checks a console, as an agent is told while a check is under way.</summary>
    private const string Checker = "the console's connection's schema";

    private static readonly object Kept = new();

    protected override (string Checker, object Kept)? Follow(OpenDocument document) =>
        document.Language == Languages.Language.Sql && !document.IsReadOnly ? (Checker, Kept) : null;

    protected override async Task CheckAsync(OpenDocument document, object kept)
    {
        Reading reading = Begin(document);
        string text = document.Text.Snapshot.ToString();
        if (live(document) is not { } known)
        {
            Show(document, reading, []);
            return;
        }
        SqlCatalog? catalog = await known.Catalog;
        Show(document, reading, await BackgroundWork.Run(() => (IReadOnlyList<Marker>)
        [
            .. (catalog is null ? [] : SqlChecks.Of(text, known.Kind, catalog)).Select(p => Marked(p.Start, p.End, MarkerKind.Error, p.Message)),
            .. SqlWholeTables.Of(text, known.Kind).Select(w => Marked(w.Start, w.End, MarkerKind.Info, w.Said(rows: null))),
        ]));

        static Marker Marked(int start, int end, MarkerKind kind, Words said) => new(TextRange.FromBounds(start, end), kind, said.English) { Worded = said };
    }

    /// <summary>Each console checked again, its connection's schema read anew or its connection changed.</summary>
    public void SchemaChanged() => Changed();
}
