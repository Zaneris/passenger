using Passenger.Core;
using Passenger.Lsp;
using Passenger.Text;

namespace Passenger.App.Navigation;

/// <summary>A JSON file's outline as the navigation bar reads it: the members holding the caret, read from the file's own
/// tokens up to it (<see cref="JsonPath.At"/>), and a part's members read as its list opens (<see cref="JsonPath.In"/>), so
/// a pause in a file of any size costs the text before the caret, never an outline of all it holds. Its rows are named,
/// kinded and worded as the JSON language server's symbols are.</summary>
public sealed class JsonOutline(TextDocument document) : FileOutline
{
    /// <summary>Whether the file's top object or array held members as last read.</summary>
    private bool topHolds;

    public override bool AtCaret => true;

    public override Task<Outline<SymbolRow>> ReadAsync(string path, Outline<SymbolRow>? before, CancellationToken cancel) =>
        ReadAtAsync(path, default, before, cancel);

    public override async Task<Outline<SymbolRow>> ReadAtAsync(string path, TextPosition caret, Outline<SymbolRow>? before, CancellationToken cancel)
    {
        TextSnapshot text = document.Snapshot;
        int offset = text.GetOffset(caret);
        return await BackgroundWork.Run(() =>
        {
            IReadOnlyList<JsonMember> members = JsonPath.At(text, offset);
            topHolds = members.Count > 0 || JsonPath.TopHolds(text);
            // Each member holds the next: the rows reach to the file's end, read again as the caret rests elsewhere.
            int[] top = members.Count > 0 ? [0] : [];
            Func<int, IReadOnlyList<int>?> next = i => i + 1 < members.Count ? [i + 1] : null;
            return Outline<SymbolRow>.Of(top, next, (i, depth) => (Row(members[i], depth, path, text), text.GetPosition(members[i].Start), new TextPosition(int.MaxValue, int.MaxValue)), before, cancel);
        }, cancel);
    }

    public override async Task<IReadOnlyList<SymbolRow>> HeldAsync(Outline<SymbolRow> read, int parent, string path, CancellationToken cancel)
    {
        TextSnapshot text = document.Snapshot;
        int? start = parent < 0 ? null : text.GetOffset(read.Rows[parent].Position);
        return await BackgroundWork.Run(() => (IReadOnlyList<SymbolRow>)[.. JsonPath.In(text, start).Select(m => Row(m, 0, path, text))], cancel);
    }

    /// <summary>An object or array holds rows unless the server would call it empty ("{}", "[]").</summary>
    public override bool Holds(Outline<SymbolRow> read, int row) =>
        row < 0 ? topHolds : read.Rows[row] is { Kind: SymbolKind.Object or SymbolKind.Array, Detail: null };

    public override bool HoldsAnything(Outline<SymbolRow> read) => topHolds;

    private static SymbolRow Row(JsonMember member, int depth, string path, TextSnapshot text) =>
        new(member.Name, member.Detail is { } detail && detail != member.Name ? Words.Verbatim($": {detail}") : null, null, KindOf(member.Kind), path,
            text.GetPosition(member.Start), depth, member.End >= 0 ? text.GetPosition(member.End).Line : null);

    /// <summary>A value's kind as the protocol names it, an object the protocol's Object.</summary>
    private static SymbolKind KindOf(JsonKind kind) => kind switch
    {
        JsonKind.Object => SymbolKind.Object,
        JsonKind.Array => SymbolKind.Array,
        JsonKind.String => SymbolKind.String,
        JsonKind.Number => SymbolKind.Number,
        JsonKind.Boolean => SymbolKind.Boolean,
        _ => SymbolKind.Variable,
    };
}
