using Passenger.Core;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;

namespace Passenger.App.CSharp;

internal sealed partial class CSharpAssist
{
    /// <summary>The model's property that the member at an offset holds the attributes of (<c>[MetadataType]</c>'s class); null for any other.</summary>
    internal async Task<NamedSymbol?> TwinModelAsync(LspDocument lsp, int offset) =>
        (await lsp.SymbolAtAsync(offset))?.Renamed is { Id: ['P' or 'F', ':', ..] id, Path: { } path } && context.CSharp?.Session is { IsLoaded: true } session ? await session.TwinModelAsync(path, id) : null;

    /// <summary>The edits of what names a property for ASP.NET's model binding as it is renamed: strings (<c>[Bind(Include = "Title,Price")]</c>)
    /// and the member that holds its attributes; none for any other symbol. A server that fails to say fails the rename, which would leave them behind unsaid.</summary>
    internal async Task<IReadOnlyList<PlacedEdits>> BoundRenameAsync(NamedSymbol symbol, string name) =>
        symbol is not { Id: ['P', ':', ..] id, Path: { } path } || context.CSharp?.Session is not { IsLoaded: true } session ? []
            : [.. (await session.BoundNamesAsync(path, id)).GroupBy(p => PathNames.Canonical(p.Path), PathNames.Comparer).Select(file => new PlacedEdits(file.Key,
                [.. file.Select(p => new LspTextEdit(new LspRange(new LspPosition(p.Start.Line, p.Start.Character), new LspPosition(p.End.Line, p.End.Character)), name.TrimStart('@')))]))];
}
