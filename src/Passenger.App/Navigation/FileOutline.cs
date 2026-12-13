using Passenger.Core;
using Passenger.Lsp;
using Passenger.Text;

namespace Passenger.App.Navigation;

/// <summary>Where a file's outline comes from, as Structure, File Structure and an agent's outline ask it: its language
/// server's symbols (<see cref="Served"/>), or Passenger's own reading of the file (a Godot scene's tree). Its rows are made
/// off the window's thread, a row equal to the one <c>before</c> has in its place being that one.</summary>
public abstract class FileOutline
{
    /// <summary>The outline of the file at <paramref name="path"/>; a server that cannot answer throws
    /// <see cref="LanguageServerFailed"/>.</summary>
    public abstract Task<Outline<SymbolRow>> ReadAsync(string path, Outline<SymbolRow>? before, CancellationToken cancel);

    /// <summary>The row the outline has chosen whatever the caret's line, as its rows hold no line of the file (a design's
    /// chosen component); null where the caret's member is.</summary>
    public virtual Func<SymbolRow, bool>? Chosen => null;

    /// <summary>Whether the outline is read at the caret alone, the rows holding it (a JSON file's members), a row's own
    /// rows read as its list opens: read again each time the caret rests (<see cref="ReadAtAsync"/>, <see cref="HeldAsync"/>).</summary>
    public virtual bool AtCaret => false;

    /// <summary>The outline as the navigation bar needs it with the caret at <paramref name="caret"/>: the whole outline,
    /// but where it is read at the caret alone (<see cref="AtCaret"/>).</summary>
    public virtual Task<Outline<SymbolRow>> ReadAtAsync(string path, TextPosition caret, Outline<SymbolRow>? before, CancellationToken cancel) =>
        ReadAsync(path, before, cancel);

    /// <summary>The rows directly under a row of an outline it read (-1, the file's top), as a list of them offers them.</summary>
    public virtual Task<IReadOnlyList<SymbolRow>> HeldAsync(Outline<SymbolRow> read, int parent, string path, CancellationToken cancel) =>
        Task.FromResult<IReadOnlyList<SymbolRow>>([.. read.ChildrenOf(parent).Select(i => read.Rows[i] with { Depth = 0 })]);

    /// <summary>Whether a row of an outline it read holds rows of its own (the file's top for -1).</summary>
    public virtual bool Holds(Outline<SymbolRow> read, int row) => row + 1 < read.Rows.Count && read.ParentOf(row + 1) == row;

    /// <summary>Whether the file holds anything to go to, as an outline it read says.</summary>
    public virtual bool HoldsAnything(Outline<SymbolRow> read) => read.Rows.Count > 0;

    /// <summary>A language server's document's outline: its types and members, a member's type after its name.</summary>
    public static FileOutline Served(LspDocument lsp) => new ServerOutline(lsp);

    /// <summary>The outline of rows Passenger read from a text itself (<see cref="OutlinePart"/>), each spanning the lines from
    /// where its part starts to where it ends, its rows leading to <paramref name="path"/>.</summary>
    internal static Outline<SymbolRow> OfParts(IReadOnlyList<OutlinePart> roots, TextSnapshot text, string path, Outline<SymbolRow>? before, CancellationToken cancel) =>
        Outline<SymbolRow>.Of<OutlinePart>(roots, part => part.Children, (part, depth) =>
        {
            int start = Math.Clamp(part.Start, 0, text.Length);
            SymbolRow row = new(part.Name, part.Detail, null, part.Kind, path, text.GetPosition(start), depth,
                text.GetLineFromOffset(Math.Clamp(part.End, start, text.Length)));
            return (row, row.Position.Line, row.EndLine ?? row.Position.Line);
        }, before, cancel);

    private sealed class ServerOutline(LspDocument lsp) : FileOutline
    {
        public override async Task<Outline<SymbolRow>> ReadAsync(string path, Outline<SymbolRow>? before, CancellationToken cancel)
        {
            IReadOnlyList<DocumentSymbol> symbols = await lsp.OutlineAsync(cancel);
            cancel.ThrowIfCancellationRequested();
            ServerLines lines = ServerLines.Of(lsp.Text.Snapshot);
            return await BackgroundWork.Run(() => ToolWindows.StructureView.OutlineOf(symbols, path, lines, before, cancel), cancel);
        }
    }
}

/// <summary>A row of an outline Passenger reads itself, as it will be made: its name, what follows it, what it is, where it
/// starts and ends in the text, and the rows under it.</summary>
internal sealed record OutlinePart(string Name, string? Detail, SymbolKind Kind, int Start, int End)
{
    public List<OutlinePart> Children { get; } = [];
}
